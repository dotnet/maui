#!/usr/bin/env pwsh
<#
.SYNOPSIS
Trusted half of `/review run-ui-tests`: validates the AI selection, queues maui-pr-uitests,
publishes "skipped" check runs and posts the PR comment.

.DESCRIPTION
Runs in an isolated job (never in the agent's sandbox). The agent's output is only a proposal:
platforms and categories are validated against the inventory from the trusted checkout, the
caller's permission and the PR head are re-checked, and only then is maui-pr-uitests started.

GitHub Actions has no way to queue an Azure DevOps build: Microsoft Entra refuses the federated
identity (AADSTS53003, Conditional Access) and Azure Pipelines ignores `/azp run` from bots. So
the run is dispatched through the pipeline's CI trigger instead: a commit pushed to a
run-tests/* branch, made of the PR's test-merge tree with eng/pipelines and .github replaced by the
target branch's trusted copies, plus eng/pipelines/common/run-tests-request.yml carrying the
validated selection. GitHub recomputes the test-merge only when the PR head changes, so when the target branch
has moved since, the PR head is merged into its current tip instead (Get-FreshTestMerge). maui-pr-uitests builds it with only the selected tests and without the
MAUI variable group, like a pull-request build from a fork (see eng/pipelines/ci-uitests.yml).

That build reports its checks on the dispatch commit, so a "maui-pr-uitests (selected run)"
check on the PR head follows it (Update-RunTestsResults.ps1 completes it), and anything not
selected is published as a check run with conclusion "skipped".

.PARAMETER PipelineSource
For trials only: build with the pipeline and workflows of this commit instead of the target
branch tip (for example a branch that adds dispatch support before it is merged).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateRange(1, 2147483647)][int]$PrNumber,
    [Parameter(Mandatory)][string]$ContextPath,
    [string]$AgentOutputPath,
    [string]$ProposalJson,
    # proposal.json files handed over by the agentic workflows, one per model
    # (one run_selected_ui_tests item each, plus the trusted `model` id).
    [string[]]$ProposalPath,
    # The /review run-ui-tests run to credit in the comment and checks.
    [string]$WorkflowRunUrl,
    [string]$OutputDirectory = $(if ($env:RUNNER_TEMP) { Join-Path $env:RUNNER_TEMP 'run-tests' } else { Join-Path ([IO.Path]::GetTempPath()) 'run-tests' }),
    [string]$Repository = $(if ($env:GITHUB_REPOSITORY) { $env:GITHUB_REPOSITORY } else { 'dotnet/maui' }),
    [string]$Actor = $env:GITHUB_ACTOR,
    [string]$PipelineYamlPath = "$PSScriptRoot/../../eng/pipelines/common/ui-tests.yml",
    # Azure DevOps definition of the suite's pipeline (maui-pr-uitests 313, maui-pr-devicetests 314).
    [int]$DefinitionId,
    # Names the dispatch branch; unique per request.
    [string]$DispatchRunId = $(if ($env:GITHUB_RUN_ID) { $env:GITHUB_RUN_ID } else { [string][DateTimeOffset]::UtcNow.ToUnixTimeSeconds() }),
    # How long to wait for Azure Pipelines to start the build of the dispatch branch.
    [int]$DispatchWaitSeconds = 600,
    [string]$PipelineSource,
    # Do not queue, publish statuses or comment; write the planned outputs to OutputDirectory.
    [switch]$DryRun,
    # Queue and comment but do not create check runs (the Checks API needs a GitHub App token).
    [switch]$SkipChecks,
    # Do not dispatch maui-pr-uitests (e.g. a fork of the repository); still publish checks and comment.
    [switch]$SkipQueue,
    # maui-expert-autopilot started this run: leave out the requester line.
    [switch]$OmitRequester
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/RunTests.Common.ps1"

$runUrl = if ($WorkflowRunUrl -cmatch '^https://github\.com/[\w.-]+/[\w.-]+/actions/runs/\d+$') { $WorkflowRunUrl } elseif ($env:GITHUB_RUN_ID) { "$($env:GITHUB_SERVER_URL ?? 'https://github.com')/$Repository/actions/runs/$($env:GITHUB_RUN_ID)" } else { "https://github.com/$Repository" }
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

function Invoke-GhJson {
    param([string[]]$Arguments, [string]$InputJson)
    if ($InputJson) {
        $raw = $InputJson | & gh api @Arguments --input -
    } else {
        $raw = & gh api @Arguments
    }
    if ($LASTEXITCODE -ne 0) { throw "gh api $($Arguments -join ' ') failed." }
    if (-not $raw) { return $null }
    return ($raw -join "`n") | ConvertFrom-Json -Depth 50
}

function Select-ProposalFields {
    # Only the fields the agent may set; anything else in its output is ignored. The device_* fields
    # carry the device test half of a `/review run-tests` (both suites) proposal.
    param([System.Collections.IDictionary]$Item)
    $proposal = @{}
    foreach ($key in $script:RunTestsProposalKeys) {
        if ($Item.Contains($key)) { $proposal[$key] = $Item[$key] }
        if ($Item.Contains("device_$key")) { $proposal["device_$key"] = $Item["device_$key"] }
    }
    return $proposal
}

function Get-Proposals {
    # model id -> proposal, in a stable model order.
    $proposals = [ordered]@{}
    if ($ProposalJson) { $proposals['gpt-6.2-sol'] = Select-ProposalFields ($ProposalJson | ConvertFrom-Json -AsHashtable) }
    foreach ($path in @($ProposalPath | Where-Object { $_ })) {
        if (-not (Test-Path -LiteralPath $path)) { throw "Proposal file $path does not exist." }
        if ((Get-Item -LiteralPath $path).Length -gt 65536) { throw 'The proposal file is unexpectedly large.' }
        $item = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -AsHashtable -Depth 5
        $model = [string]$item['model']
        if (-not $script:RunTestsModels.Contains($model)) { throw "Proposal $path names an unknown model '$model'." }
        $proposals[$model] = Select-ProposalFields $item
    }
    if ($AgentOutputPath -and (Test-Path -LiteralPath $AgentOutputPath)) {
        $output = Get-Content -LiteralPath $AgentOutputPath -Raw | ConvertFrom-Json -AsHashtable -Depth 20
        $items = @($output.items | Where-Object { $_.type -eq 'run_selected_ui_tests' })
        # The tool is documented as call-once; use the last call if the agent corrected itself.
        if ($items.Count) { $proposals['gpt-6.2-sol'] = Select-ProposalFields $items[-1] }
    }
    $ordered = [ordered]@{}
    foreach ($model in $script:RunTestsModels.Keys) { if ($proposals.Contains($model)) { $ordered[$model] = $proposals[$model] } }
    return $ordered
}

$context = Get-Content -LiteralPath $ContextPath -Raw | ConvertFrom-Json -Depth 30
if ([int]$context.prNumber -ne $PrNumber) { throw 'The collected context belongs to a different PR.' }
# /review run-ui-tests (UI tests), /review run-device-tests (device tests) or /review run-tests
# (both, in one comment); the trusted context says which.
$combined = $context.PSObject.Properties['suite'] -and $context.suite -ceq 'all'
# @() keeps a single suite an array: an if expression unwraps it to a string, and $suites[0] would be its first letter.
$suites = @(if ($combined) {
    $context.suites | Where-Object { $_ -cin @('ui', 'device') } | Select-Object -Unique
} elseif ($context.PSObject.Properties['suite'] -and $context.suite -ceq 'device') { 'device' } else { 'ui' })
if (-not $suites.Count) { throw 'The collected context names no test suite to run.' }
# Suites that run in full without an AI selection (the readiness gate's maui-pr run).
$fullSuites = @(if ($combined -and $context.PSObject.Properties['fullSuites']) { $context.fullSuites | Where-Object { $_ -ceq 'mauipr' } | Select-Object -Unique })
$definitionOverride = $DefinitionId
$proposals = Get-Proposals

function Get-SuiteContext([string]$Suite) {
    # A combined context keeps each suite's inventory and hints under `ui` / `device`.
    if (-not $combined) { return $context }
    $suiteContext = [ordered]@{}
    foreach ($property in $context.PSObject.Properties) { if ($property.Name -notin 'ui', 'device') { $suiteContext[$property.Name] = $property.Value } }
    foreach ($property in $context.$Suite.PSObject.Properties) { $suiteContext[$property.Name] = $property.Value }
    $suiteContext.suite = $Suite
    return [pscustomobject]$suiteContext
}

function Resolve-SuiteSelection([string]$Suite) {
    <#
    .SYNOPSIS
    Validates each model's proposal for one suite and returns { inventory; selection; selectionError }.
    #>
    if ($Suite -eq 'mauipr') {
        return @{ inventory = [pscustomobject]@{ categories = @(); extraCategories = @(); platforms = @(Get-RunTestsPlatformIds) }; selection = New-RunTestsMauiPrSelection; selectionError = $null }
    }
    $context = Get-SuiteContext $Suite
    $runnable = $null
    if ($Suite -eq 'device') {
        # Device test categories were read by the trusted context step (base checkout plus the PR head);
        # Get-RunTestsDeviceCategories keeps identifiers only.
        $deviceCategories = [ordered]@{}
        foreach ($project in $script:RunTestsDeviceProjects.Keys) {
            if (-not $script:RunTestsDeviceProjects[$project].categories) { continue }
            $names = @($context.inventory.projects.$project | Where-Object { $_ -is [string] -and $_.StartsWith("$project.") } | ForEach-Object { $_.Substring($project.Length + 1) })
            $deviceCategories[$project] = @(Get-RunTestsDeviceCategories (($names | ForEach-Object { "const string $_ = `"$_`";" }) -join "`n"))
        }
        $inventory = Get-RunTestsDeviceInventory $deviceCategories
    } else {
        $inventory = Get-RunTestsInventory -PipelineYamlPath $PipelineYamlPath
        # Which categories have enabled tests on each platform, from this trusted checkout, plus the
        # categories the PR's own changed tests enable (evaluated per platform at the PR head).
        $runnable = Get-RunTestsRunnableCategories -TestsRoot "$PSScriptRoot/../../src/Controls/tests"
    }
    if ($Suite -eq 'ui' -and $context.PSObject.Properties['changedTestRunnable'] -and $context.changedTestRunnable) {
        foreach ($platform in Get-RunTestsPlatformIds) {
            $extra = @($context.changedTestRunnable.$platform | Where-Object { $_ -is [string] -and $_ -cmatch '^[A-Za-z0-9_]{1,64}$' })
            if ($extra.Count) { $runnable[$platform] = @(@($runnable[$platform]) + $extra | Sort-Object -Unique) }
        }
    }
    if ($Suite -eq 'ui' -and $context.PSObject.Properties['changedTestScanComplete'] -and $context.changedTestScanComplete -eq $false) {
        # Some changed UI test files were not inspected, so an AI-selected category may be enabled only
        # by them. Keep every AI-selected category rather than pruning it as "no enabled tests".
        Write-Host 'Not every changed UI test file was inspected; keeping all AI-selected categories.'
        $runnable = $null
    }
    # Only AI-selected tests run: each model's proposal is validated on its own, then the union is taken.
    $resolved = [ordered]@{}
    foreach ($model in $proposals.Keys) {
        $proposal = Get-RunTestsSuiteProposal -Proposal $proposals[$model] -Suite $Suite -Combined:$combined
        $resolved[$model] = Resolve-RunTestsSelection -Proposal $proposal -Inventory $inventory -Runnable $runnable
    }
    $selection = Merge-RunTestsSelections -Selections $resolved -Inventory $inventory
    $selectionError = if ($proposals.Count -eq 0) {
        "No AI model produced a test selection, so nothing was queued. Comment ``/review $($script:RunTestsCommand)`` again, or use ``/azp run $($script:RunTestsPipelineName)`` for the full suite."
    }
    $selection | ConvertTo-Json -Depth 10 | Set-Content (Join-Path $OutputDirectory $(if ($combined) { "selection-$Suite.json" } else { 'selection.json' })) -Encoding utf8
    return @{ inventory = $inventory; selection = $selection; selectionError = $selectionError }
}

# Re-check the caller and the PR: the agent may have taken minutes and the PR may have moved.
if (-not $DryRun -and $Actor) {
    $permission = Invoke-GhJson @("repos/$Repository/collaborators/$Actor/permission")
    if ($permission.permission -notin @('admin', 'maintain', 'write')) {
        throw "@$Actor no longer has write access; nothing was queued."
    }
}
function Get-RunTestsPipelineAt([string]$Ref) {
    $raw = & gh api -H 'Accept: application/vnd.github.raw' "repos/$Repository/contents/$($script:RunTestsPipelinePath)?ref=$Ref" 2>$null
    if ($LASTEXITCODE -ne 0) { return '' }
    return ($raw -join "`n")
}

function Get-VerifiedPullRequest {
    <#
    .SYNOPSIS
    Reads the PR and confirms GitHub's test-merge commit really merges the selected head.
    After a push GitHub recomputes the merge asynchronously; until then merge_commit_sha can
    still point at a merge of the previous head, so wait for it rather than trusting it.
    #>
    $attempt = 0
    while ($true) {
        $attempt++
        $current = Invoke-GhJson @("repos/$Repository/pulls/$PrNumber")
        $mergeCommit = $null
        if ($current.state -eq 'open' -and $current.merge_commit_sha) {
            $mergeCommit = Invoke-GhJson @("repos/$Repository/git/commits/$($current.merge_commit_sha)")
        }
        $state = Get-RunTestsMergeState -PullRequest $current -MergeCommit $mergeCommit -HeadSha $context.headSha -BaseRef $context.baseRef
        if ($state -ne 'wait') { return @{ pr = $current; merge = ($state -eq 'ready'); mergeCommit = $mergeCommit } }
        # A missing or outdated merge of the head itself normally settles within a minute or two.
        if ($attempt -ge 12) { return @{ pr = $current; merge = $false; mergeCommit = $null } }
        Write-Host "Waiting for GitHub to compute the test-merge commit for $($context.headSha.Substring(0, 8)) (attempt $attempt)..."
        Start-Sleep -Seconds 15
    }
}

function Get-FreshTestMerge {
    <#
    .SYNOPSIS
    GitHub recomputes a PR's test-merge commit only when the PR head changes, so a PR not pushed
    since its target branch moved is still merged into the old base: a build break already fixed
    there keeps failing its tests. Returns a test-merge of the same head into the current tip of the
    target branch, made by adding the files the target branch changed since the old base to the
    stale merge. When the PR changes any of those files, that is not a trivial merge: returns the
    stale merge unchanged.
    #>
    param([Parameter(Mandatory)]$PullRequest, [Parameter(Mandatory)]$MergeCommit)
    $oldBase = [string]@($MergeCommit.parents)[0].sha
    $tip = [string](Invoke-GhJson @("repos/$Repository/git/ref/heads/$($PullRequest.base.ref)")).object.sha
    if ($tip -cnotmatch '^[0-9a-f]{40}$' -or $tip -ceq $oldBase) { return $MergeCommit }
    $range = "$($oldBase.Substring(0, 8))..$($tip.Substring(0, 8))"
    $compare = Invoke-GhJson @("repos/$Repository/compare/$oldBase...$tip")
    # The compare API lists at most 300 files.
    if ($compare.status -ne 'ahead' -or @($compare.files).Count -ge 300) {
        Write-Host "Building GitHub's test-merge on $($oldBase.Substring(0, 8)): $($PullRequest.base.ref) moved by $range ($($compare.status), $(@($compare.files).Count) files)."
        return $MergeCommit
    }
    if ([int]$PullRequest.changed_files -ge 3000) { return $MergeCommit }
    $prPaths = @(& gh api --paginate "repos/$Repository/pulls/$($PullRequest.number)/files" --jq '.[] | .filename, (.previous_filename // empty)')
    if ($LASTEXITCODE -ne 0) { throw 'Could not list the files of the PR.' }
    $baseFiles = @($compare.files)
    $overlap = @($baseFiles | ForEach-Object { $_.filename; $_.previous_filename } | Where-Object { $_ -and $_ -cin $prPaths } | Sort-Object -Unique)
    if ($overlap.Count) {
        Write-Host "Building GitHub's test-merge on $($oldBase.Substring(0, 8)): this PR and $range both change $($overlap -join ', ')."
        return $MergeCommit
    }
    # The new entries keep each file's mode (for example executable scripts) from its directory at the tip.
    $directories = @{}
    $entries = foreach ($file in $baseFiles) {
        if ($file.status -ceq 'renamed' -and $file.previous_filename) {
            @{ path = $file.previous_filename; mode = '100644'; type = 'blob'; sha = $null }
        }
        if ($file.status -ceq 'removed') {
            @{ path = $file.filename; mode = '100644'; type = 'blob'; sha = $null }
            continue
        }
        $directory = if ($file.filename.Contains('/')) { $file.filename.Substring(0, $file.filename.LastIndexOf('/')) } else { '' }
        if (-not $directories.ContainsKey($directory)) {
            $treeish = if ($directory) { "${tip}:$(($directory -split '/' | ForEach-Object { [uri]::EscapeDataString($_) }) -join '/')" } else { $tip }
            $directories[$directory] = @((Invoke-GhJson @("repos/$Repository/git/trees/$treeish")).tree)
        }
        $name = $file.filename.Substring($file.filename.LastIndexOf('/') + 1)
        $entry = @($directories[$directory] | Where-Object { $_.path -ceq $name })[0]
        if (-not $entry) { throw "$($file.filename) is missing at $tip." }
        @{ path = $file.filename; mode = $entry.mode; type = $entry.type; sha = $entry.sha }
    }
    $treeSha = $MergeCommit.tree.sha
    if (@($entries).Count) {
        $treeSha = (Invoke-GhJson @('-X', 'POST', "repos/$Repository/git/trees") -InputJson (@{ base_tree = $treeSha; tree = @($entries) } | ConvertTo-Json -Depth 5)).sha
    }
    $message = "Test-merge of $($PullRequest.head.sha) into $($PullRequest.base.ref) at $tip (GitHub's merged $oldBase)."
    $fresh = Invoke-GhJson @('-X', 'POST', "repos/$Repository/git/commits") -InputJson (@{ message = $message; tree = $treeSha; parents = @($tip, $PullRequest.head.sha) } | ConvertTo-Json)
    Write-Host "GitHub's test-merge merged $($PullRequest.base.ref) at $($oldBase.Substring(0, 8)); building $($fresh.sha.Substring(0, 8)), the same head merged into $($tip.Substring(0, 8)) ($($baseFiles.Count) files changed since)."
    return $fresh
}

function Get-RunTestsTreeEntry {
    <#
    .SYNOPSIS
    The entry at a slash-separated path under a git tree, or $null.
    #>
    param([Parameter(Mandatory)][string]$TreeSha, [Parameter(Mandatory)][string]$Path)
    $entry = $null
    foreach ($segment in $Path -split '/') {
        $entry = @((Invoke-GhJson @("repos/$Repository/git/trees/$TreeSha")).tree | Where-Object { $_.path -ceq $segment })[0]
        if (-not $entry) { return $null }
        $TreeSha = $entry.sha
    }
    return $entry
}

function New-RunTestsDispatch {
    <#
    .SYNOPSIS
    Pushes the dispatch commit for this request and returns { sha; branch } (or { error }).
    #>
    param([Parameter(Mandatory)]$PullRequest, [Parameter(Mandatory)]$MergeCommit, [Parameter(Mandatory)]$Selection)
    # The trusted half: pipeline and workflows of the PR's target branch. Never another branch's: its
    # pipeline would build this PR's code with that branch's SDK and test lanes (a net11 PR built as net12).
    # The PR's own code still comes from its test-merge commit.
    $sourceSha = $PipelineSource
    if (-not $sourceSha) {
        $sourceSha = (Invoke-GhJson @("repos/$Repository/git/ref/heads/$($PullRequest.base.ref)")).object.sha
    }
    if (-not (Test-RunTestsPipelineSupportsDispatch (Get-RunTestsPipelineAt $sourceSha))) {
        return @{ error = "``$($PullRequest.base.ref)`` can't build ``/review $($script:RunTestsCommand)`` dispatches yet ($($script:RunTestsPipelinePath) there does not build $($script:RunTestsDispatchBranchPrefix)* branches). Use ``/azp run $($script:RunTestsPipelineName)`` for the full suite." }
    }
    if ([string]$sourceSha -cnotmatch '^[0-9a-f]{40}$') { throw 'Could not resolve the trusted pipeline commit.' }
    $source = Invoke-GhJson @("repos/$Repository/git/commits/$sourceSha")
    # PR code with the trusted pipeline and scripts (and for device tests the Helix project and
    # Windows runner that apply the selection) of the target branch.
    $entries = foreach ($path in $script:RunTestsTrustedPaths) {
        $entry = Get-RunTestsTreeEntry -TreeSha $source.tree.sha -Path $path
        if (-not $entry) { throw "The trusted commit has no $path." }
        @{ path = $path; mode = $entry.mode; type = $entry.type; sha = $entry.sha }
    }
    $overlay = @{ base_tree = $MergeCommit.tree.sha; tree = @($entries) } | ConvertTo-Json -Depth 5
    $tree = Invoke-GhJson @('-X', 'POST', "repos/$Repository/git/trees") -InputJson $overlay
    # GITHUB_TOKEN may not create a branch whose workflows differ from the default branch's, so a
    # release-branch dispatch is refused (HTTP 403). Workflows don't build anything here; take them,
    # and the parent, from the default branch so the commit changes no workflow from either.
    $parentSha = $sourceSha
    $defaultBranch = [string]$PullRequest.base.repo.default_branch
    if ($defaultBranch -and $defaultBranch -cne $PullRequest.base.ref) {
        $parentSha = (Invoke-GhJson @("repos/$Repository/git/ref/heads/$defaultBranch")).object.sha
        $default = Invoke-GhJson @("repos/$Repository/git/commits/$parentSha")
        $workflows = Get-RunTestsTreeEntry -TreeSha $default.tree.sha -Path '.github/workflows'
        if (-not $workflows) { throw "$defaultBranch has no .github/workflows." }
        $patch = @{ path = '.github/workflows'; mode = $workflows.mode; type = $workflows.type; sha = $workflows.sha }
        $tree = Invoke-GhJson @('-X', 'POST', "repos/$Repository/git/trees") -InputJson (@{ base_tree = $tree.sha; tree = @($patch) } | ConvertTo-Json -Depth 5)
    }
    $yaml = New-RunTestsSuiteRequestYaml -Selection $Selection -Inventory $inventory -PrNumber $PrNumber -HeadSha $PullRequest.head.sha
    $request = @{ base_tree = $tree.sha; tree = @(@{ path = $script:RunTestsRequestPath; mode = '100644'; type = 'blob'; content = $yaml }) } | ConvertTo-Json -Depth 5
    $tree = Invoke-GhJson @('-X', 'POST', "repos/$Repository/git/trees") -InputJson $request

    $message = "/review $($script:RunTestsCommand) dispatch for #$PrNumber at $($PullRequest.head.sha.Substring(0, 8))`n`n" +
        "Test-merge $($MergeCommit.sha) with $($script:RunTestsTrustedPaths -join ', ') from $sourceSha.`nRequested in $runUrl"
    $commit = Invoke-GhJson @('-X', 'POST', "repos/$Repository/git/commits") -InputJson (@{ message = $message; tree = $tree.sha; parents = @($parentSha) } | ConvertTo-Json)
    $branch = Get-RunTestsDispatchBranch -PrNumber $PrNumber -RunId $DispatchRunId
    try {
        Invoke-GhJson @('-X', 'POST', "repos/$Repository/git/refs") -InputJson (@{ ref = "refs/heads/$branch"; sha = $commit.sha } | ConvertTo-Json) | Out-Null
    } catch {
        # Say what the rejected commit changes, so a refusal (e.g. HTTP 403) can be diagnosed from the log.
        Write-Host "Creating $branch at $($commit.sha) (parent $parentSha, trusted $sourceSha, test-merge $($MergeCommit.sha) of base $(@($MergeCommit.parents)[0].sha)) was refused."
        try {
            $files = @((Invoke-GhJson @("repos/$Repository/compare/$parentSha...$($commit.sha)")).files | ForEach-Object { "$($_.status) $($_.filename)" })
            Write-Host "The dispatch commit changes $($files.Count) file(s) from its parent:`n$(($files | Select-Object -First 100) -join "`n")"
        } catch { Write-Host 'Could not compare the dispatch commit with its parent.' }
        throw
    }
    Write-Host "Pushed dispatch commit $($commit.sha) to $branch."
    return @{ sha = $commit.sha; branch = $branch }
}

function Wait-RunTestsDispatchBuild {
    <#
    .SYNOPSIS
    The maui-pr-uitests build Azure Pipelines started for the dispatch commit (public API, no credentials).
    #>
    param([Parameter(Mandatory)][string]$Branch, [Parameter(Mandatory)][string]$Sha)
    $deadline = [DateTime]::UtcNow.AddSeconds($DispatchWaitSeconds)
    $uri = "https://dev.azure.com/dnceng-public/public/_apis/build/builds?definitions=$DefinitionId&branchName=$([uri]::EscapeDataString("refs/heads/$Branch"))&api-version=7.1"
    while ($true) {
        try {
            $found = @((Invoke-RestMethod -Uri $uri -TimeoutSec 30).value | Where-Object { $_.sourceVersion -ceq $Sha })
            if ($found.Count) { return $found[0] }
        } catch {
            Write-Warning "Could not list $($script:RunTestsPipelineName) builds: $($_.Exception.Message)"
        }
        if ([DateTime]::UtcNow -ge $deadline) { return $null }
        Write-Host "Waiting for Azure Pipelines to start $($script:RunTestsPipelineName) for $Branch..."
        Start-Sleep -Seconds 15
    }
}

$verified = Get-VerifiedPullRequest
$pr = $verified.pr
if ($verified.merge -and -not $DryRun -and -not $SkipQueue) {
    try {
        $verified.mergeCommit = Get-FreshTestMerge -PullRequest $pr -MergeCommit $verified.mergeCommit
    } catch {
        Write-Warning "Could not merge the PR into the current $($pr.base.ref); building GitHub's test-merge: $($_.Exception.Message)"
    }
}

function Invoke-SuiteRun {
    <#
    .SYNOPSIS
    Dispatches one suite's selection and publishes its checks. Returns what its comment shows.
    #>
    param([Parameter(Mandatory)][string]$Suite)
    Set-RunTestsSuite $Suite -Combined:$combined
    $DefinitionId = if ($definitionOverride) { $definitionOverride } else { $script:RunTestsDefinitionId }
    $resolvedSuite = Resolve-SuiteSelection $Suite
    $inventory = $resolvedSuite.inventory
    $selection = $resolvedSuite.selection
    $selectionError = $resolvedSuite.selectionError
    $queueError = $null
    if ($selectionError) {
        $queueError = $selectionError
    } elseif ($pr.state -ne 'open') {
        $queueError = 'The PR is no longer open.'
    } elseif ($pr.head.sha -cne $context.headSha) {
        $queueError = "The PR was updated while tests were being selected (selected for $($context.headSha.Substring(0, 8)), now $($pr.head.sha.Substring(0, 8))). Comment ``/review $($script:RunTestsCommand)`` again."
        # Report against the commit the selection was made for.
        $pr.head.sha = $context.headSha
    } elseif ($context.baseRef -and $pr.base.ref -cne $context.baseRef) {
        # Retargeting keeps the head SHA, but the models selected tests for the diff against the old base.
        $queueError = "The PR's target branch changed while tests were being selected (selected against ``$($context.baseRef)``, now ``$($pr.base.ref)``). Comment ``/review $($script:RunTestsCommand)`` again."
    } elseif ($selection.mode -ne 'none' -and -not $verified.merge -and $pr.mergeable -eq $false) {
        $queueError = "This PR has merge conflicts with ``$($pr.base.ref)``, so there is no test-merge commit to build. Resolve the conflicts, then comment ``/review $($script:RunTestsCommand)`` again."
    } elseif ($selection.mode -ne 'none' -and -not $verified.merge) {
        $queueError = "GitHub has no test-merge commit for this PR head (it may have merge conflicts, or GitHub is still computing it). Resolve conflicts or retry ``/review $($script:RunTestsCommand)``."
    }

    $build = $null
    $dispatch = $null
    if (-not $queueError -and $selection.mode -ne 'none') {
        New-RunTestsSuiteRequestYaml -Selection $selection -Inventory $inventory -PrNumber $PrNumber -HeadSha $pr.head.sha |
            Set-Content (Join-Path $OutputDirectory (Split-Path -Leaf $script:RunTestsRequestPath)) -Encoding utf8
        if ($DryRun) {
            Write-Host 'Dry run: dispatch request written; nothing pushed.'
        } elseif ($SkipQueue) {
            Write-Host "$($script:RunTestsPipelineName) dispatch is not available in this repository; publishing the selection only."
        } else {
            try {
                $dispatch = New-RunTestsDispatch -PullRequest $pr -MergeCommit $verified.mergeCommit -Selection $selection
                if ($dispatch.error) {
                    $queueError = $dispatch.error
                    $dispatch = $null
                } else {
                    $build = Wait-RunTestsDispatchBuild -Branch $dispatch.branch -Sha $dispatch.sha
                    if ($build) {
                        Write-Host "$($script:RunTestsPipelineName) build $($build.id) is building the dispatch commit: $($build._links.web.href)"
                    } else {
                        $queueError = "Azure Pipelines did not start $($script:RunTestsPipelineName) for the dispatch branch ``$($dispatch.branch)`` within $([int]($DispatchWaitSeconds / 60)) minutes. Comment ``/review $($script:RunTestsCommand)`` again, or use ``/azp run $($script:RunTestsPipelineName)`` for the full suite."
                        & gh api -X DELETE "repos/$Repository/git/refs/heads/$($dispatch.branch)" 2>$null | Out-Null
                        $dispatch = $null
                    }
                }
            } catch {
                Write-Warning "Dispatching $($script:RunTestsPipelineName) failed: $($_.Exception.Message)"
                $queueError = "Pushing the $($script:RunTestsPipelineName) dispatch commit failed; see the workflow log."
                $build = $null
                $dispatch = $null
            }
        }
    }

    $platformText = if ($selection.platforms.Count) { ($selection.platforms | ForEach-Object { Get-RunTestsPlatformName $_ }) -join ', ' } else { 'none' }
    $buildUrl = if ($build) { [string]$build._links.web.href } else { $runUrl }
    $selectionSummary = @(
        "**Mode:** $($selection.mode)  ",
        "**Platforms:** $platformText  ",
        "**Categories:** $(if ($selection.mode -eq 'full') { 'all' } elseif ($selection.mode -eq 'none') { 'none' } else { Format-RunTestsCategoryList $selection.expandedCategories })",
        '',
        $selection.summary,
        '',
        $(if ($build) { "Azure DevOps run: [$($script:RunTestsPipelineName) #$($build.id)]($buildUrl)" } elseif ($queueError) { "Not queued: $queueError" } elseif ($SkipQueue) { 'Selection only: Azure DevOps dispatch is not available in this repository.' } else { '' })
    ) -join "`n"

    if (-not $DryRun -and -not $SkipChecks) {
        $sha = $pr.head.sha
        # Commit statuses, not check runs: see Publish-RunTestsStatus.
        $title = if ($queueError) { "$($script:RunTestsKind) were not queued" } elseif ($selection.mode -eq 'none') { "No $($script:RunTestsKind) selected" } elseif ($selection.mode -eq 'full') { "Full $($script:RunTestsPipelineName) suite selected" } else { "$(Format-RunTestsCount $selection.expandedCategories.Count 'category' 'categories') on $platformText" }
        Publish-RunTestsStatus -Repository $Repository -Sha $sha -Context $script:RunTestsSelectionCheckName `
            -State $(if ($queueError) { 'failure' } else { 'success' }) -Description $title -TargetUrl $(if ($build) { $buildUrl } else { $runUrl })
        if ($build -and $dispatch) {
            # maui-pr-uitests reports its own checks on the dispatch commit; this status follows it on the PR.
            Publish-RunTestsStatus -Repository $Repository -Sha $sha -Context $script:RunTestsRunCheckName -State pending `
                -Description "#$($build.id) is running" -TargetUrl $buildUrl
        }
        Write-Host "Published the selection status on $sha."
    }

    return @{ suite = $Suite; selection = $selection; inventory = $inventory; build = $build; dispatch = $dispatch; queueError = $queueError }
}

$runs = [ordered]@{}
foreach ($suite in @($suites) + @($fullSuites)) { $runs[$suite] = Invoke-SuiteRun $suite }

if ($combined) {
    $modelNames = @($proposals.Keys | ForEach-Object { $script:RunTestsModels[$_] })
    $notes = @($context.PSObject.Properties['notes']?.Value | Where-Object { $_ -is [string] })
    $comment = New-RunTestsCombinedComment -Runs $runs -PullRequest $pr -WorkflowRunUrl $runUrl -ModelNames $modelNames `
        -Requester $Actor -OmitRequester:$OmitRequester -Notes $notes -SelectionOnly:$SkipQueue
} else {
    $run = $runs[$suites[0]]
    $comment = New-RunTestsComment -Selection $run.selection -Inventory $run.inventory -PullRequest $pr -WorkflowRunUrl $runUrl `
        -Build $run.build -QueueError $run.queueError -Requester $Actor -OmitRequester:$OmitRequester -Dispatch $run.dispatch -SelectionOnly:$SkipQueue
}
$commentPath = Join-Path $OutputDirectory 'comment.md'
$comment | Set-Content -LiteralPath $commentPath -Encoding utf8
if ($DryRun) {
    Write-Host "Dry run complete. Outputs are in $OutputDirectory."
    return
}
$posted = Invoke-GhJson @('-X', 'POST', "repos/$Repository/issues/$PrNumber/comments") -InputJson (@{ body = $comment } | ConvertTo-Json)
Write-Host "Posted the $($script:RunTestsCommand) comment on #$PrNumber."
Hide-RunTestsOutdatedComments -Repository $Repository -PrNumber $PrNumber -KeepId $posted.id
foreach ($run in $runs.Values) { if ($run.queueError) { Write-Host "::warning::$($run.suite): $($run.queueError)" } }
