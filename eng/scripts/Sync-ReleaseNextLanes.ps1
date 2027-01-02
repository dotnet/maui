[CmdletBinding()]
param (
    [string] $StatePath = (Join-Path $PSScriptRoot '../release-rollover.json'),
    [string] $RepositoryPath = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path,
    [Parameter(Mandatory)][string] $OutputDirectory,
    [string] $SandboxPrefix,
    [Alias('CompleteRelease')][switch] $StageRelease = $true
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (!$StageRelease) { throw 'Next-lane activation requires staging and reviewed normalization.' }
Import-Module (Join-Path $PSScriptRoot 'MauiReleaseConfiguration.psm1') -Force
$roles = & (Join-Path $PSScriptRoot 'Get-ReleaseRolloverPlan.ps1') -StatePath $StatePath -ResolveStateOnly |
    ConvertFrom-Json
$state = Get-Content -LiteralPath $StatePath -Raw | ConvertFrom-Json
if ($roles.repository -cne 'https://github.com/dotnet/maui.git' -or $state.candidateNamingPolicy -cne 'candidate') {
    throw 'Next-lane creation requires the canonical repository and an approved candidate naming policy.'
}
$repository = 'dotnet/maui'
$scope = if ($SandboxPrefix) { $SandboxPrefix } else { 'production' }
if ($SandboxPrefix) {
    if ($SandboxPrefix -cnotmatch '^release-rollover-trial/[a-z0-9][a-z0-9-]{0,40}$' -or
        $roles.fixBranch -cne "$SandboxPrefix/main" -or $roles.featureBranch -cne "$SandboxPrefix/features") {
        throw 'An isolated next-lane trial must keep both branch roles inside its own namespace.'
    }
}
$lanePrefix = if ($SandboxPrefix) { "$SandboxPrefix/" } else { '' }
$receiptPrefix = if ($SandboxPrefix) { "$SandboxPrefix/automation/release-lanes" } else { 'automation/release-lanes' }

function Invoke-NextLaneApi {
    param([string[]] $Arguments)
    $output = @(& gh api @Arguments)
    if ($LASTEXITCODE -ne 0) { throw "Next-lane GitHub request failed: $($Arguments[0])." }
    $output -join "`n" | ConvertFrom-Json
}

function Get-NextLaneRef {
    param([string] $Branch)
    $output = @(& git -C $RepositoryPath ls-remote --heads -- $roles.repository "refs/heads/$Branch")
    if ($LASTEXITCODE -ne 0) { throw "Cannot inspect release lane '$Branch'." }
    if ($output.Count -eq 0) { return $null }
    if ($output.Count -ne 1 -or $output[0] -cnotmatch "^(?<sha>[0-9a-f]{40})`trefs/heads/$([regex]::Escape($Branch))$") {
        throw "Unexpected ref response for '$Branch'."
    }
    $Matches.sha
}

function Get-NextLaneGit {
    param([string[]] $Arguments)
    $output = @(& git -C $RepositoryPath @Arguments)
    if ($LASTEXITCODE -ne 0) { throw "Next-lane Git operation '$($Arguments[0])' failed." }
    ($output -join "`n").Trim()
}

function Fetch-NextLaneCommit {
    param([string[]] $Commits)
    foreach ($commit in $Commits) {
        if ($commit -cnotmatch '^[0-9a-f]{40}$') { throw 'Next-lane sources must be pinned full commit SHAs.' }
    }
    $arguments = @('fetch', '--quiet', '--no-tags')
    if ((Get-NextLaneGit @('rev-parse', '--is-shallow-repository')) -ceq 'true') { $arguments += '--unshallow' }
    $null = Get-NextLaneGit ($arguments + @('--', $roles.repository) + $Commits)
}

function Get-ApprovedCandidateMerge {
    param([int] $Sr, [int] $Number = 0, [switch] $PreviouslyRecorded)
    $candidateBranch = "${lanePrefix}candidate/$($roles.releaseBand)-sr$Sr"
    if (!$Number) {
        $pages = @(Invoke-NextLaneApi @("repos/$repository/pulls", '--method', 'GET', '--paginate', '--slurp',
            '-f', 'state=closed', '-f', "base=$($roles.fixBranch)", '-f', "head=dotnet:$candidateBranch", '-F', 'per_page=100'))
        $matches = @(foreach ($page in $pages) {
            foreach ($pr in $page) {
                if ($pr.merged_at -and
                    ([string]$pr.body).Contains("<!-- maui-release-tracking:${scope}:candidate -->")) { $pr }
            }
        })
        $fixesSha = Get-NextLaneRef $roles.fixBranch
        if (!$fixesSha) { throw 'The configured release integration branch is missing.' }
        Fetch-NextLaneCommit @($fixesSha)
        foreach ($candidatePr in ($matches | Sort-Object @{ Expression = { [DateTimeOffset]$_.merged_at }; Descending = $true },
            @{ Expression = { [int]$_.number }; Descending = $true })) {
            $candidatePr = Invoke-NextLaneApi @("repos/$repository/pulls/$($candidatePr.number)")
            if (!$candidatePr.merged -or !$candidatePr.merged_at -or $candidatePr.merged_by.type -cne 'User' -or
                $null -eq $candidatePr.head.repo -or $null -eq $candidatePr.base.repo -or
                $candidatePr.head.repo.full_name -cne $repository -or $candidatePr.base.repo.full_name -cne $repository -or
                $candidatePr.head.ref -cne $candidateBranch -or $candidatePr.base.ref -cne $roles.fixBranch) { continue }
            Fetch-NextLaneCommit @($candidatePr.head.sha, $candidatePr.merge_commit_sha)
            $null = & git -C $RepositoryPath merge-base --is-ancestor $candidatePr.merge_commit_sha $fixesSha
            $ancestryExitCode = $LASTEXITCODE
            if ($ancestryExitCode -eq 1) {
                Write-Warning "Historical candidate PR #$($candidatePr.number) is outside the pinned integration branch history; it does not advance release lanes."
                continue
            }
            if ($ancestryExitCode -ne 0) { throw 'Cannot verify candidate integration ancestry.' }
            $candidateVersion = Get-MauiReleaseVersion -Content (
                Get-MauiReleaseFile -RepositoryPath $RepositoryPath -Commit $candidatePr.head.sha -Path 'eng/Versions.props')
            $candidateTemplate = Get-MauiReleaseFile -RepositoryPath $RepositoryPath -Commit $candidatePr.head.sha -Path '.github/ISSUE_TEMPLATE/bug-report.yml'
            $tag = "$($candidateVersion.major).0.$($candidateVersion.patch)"
            if ((Get-MauiReleasedVersionContent -Content $candidateTemplate -Tag $tag) -cne $candidateTemplate) {
                Write-Warning "Historical candidate PR #$($candidatePr.number) predates candidate version metadata preparation; it does not advance release lanes."
                continue
            }
            $Number = $candidatePr.number
            break
        }
        if (!$Number) { return $null }
    }
    $proof = Invoke-NextLaneApi @("repos/$repository/pulls/$Number")
    if (!$proof.merged -or !$proof.merged_at -or $null -eq $proof.head.repo -or
        $proof.head.repo.full_name -cne $repository -or $proof.head.ref -cne $candidateBranch -or
        $null -eq $proof.base.repo -or $proof.base.repo.full_name -cne $repository -or
        $proof.base.ref -cne $roles.fixBranch -or
        !([string]$proof.body).Contains("<!-- maui-release-tracking:${scope}:candidate -->") -or
        $proof.head.sha -cnotmatch '^[0-9a-f]{40}$' -or $proof.merge_commit_sha -cnotmatch '^[0-9a-f]{40}$' -or
        $proof.merged_by.type -cne 'User') {
        throw 'Candidate integration is not a verified same-repository maintainer merge.'
    }
    if (!$PreviouslyRecorded) {
        $permission = Invoke-NextLaneApi @("repos/$repository/collaborators/$($proof.merged_by.login)/permission")
        if ($permission.permission -cnotin @('write', 'maintain', 'admin')) {
            throw 'The candidate merger does not have verified current repository write permission.'
        }
    }
    return $proof
}

function Assert-CurrentLaneSource {
    param([int] $Sr, [string] $Source)
    $latest = Get-ApprovedCandidateMerge -Sr $Sr
    if (!$latest -or $latest.merge_commit_sha -cne $Source) {
        throw 'A newer candidate merge superseded this release plan; retry from its authoritative source.'
    }
}

function Get-LanePlanValue {
    param([object] $Plan, [string] $Name)
    if ($Plan -and $Name -in $Plan.PSObject.Properties.Name) { $Plan.$Name } else { $null }
}

function Get-VerifiedLaneReceipt {
    param([string] $Commit, [int] $Sr)
    Fetch-NextLaneCommit @($Commit)
    $saved = Get-MauiReleaseLaneReceipt -RepositoryPath $RepositoryPath -Commit $Commit
    if ($saved.schemaVersion -ne 1 -or $saved.scope -cne $scope -or
        $saved.releaseBand -cne $roles.releaseBand -or $saved.sr -ne $Sr -or
        $saved.fixBranch -cne $roles.fixBranch -or $saved.featureBranch -cne $roles.featureBranch -or
        [string]$saved.pullRequest -cnotmatch '^[1-9][0-9]*$') {
        throw 'The durable next-lane receipt does not match the configured route.'
    }
    $legacyInflight = @{}
    $savedInflight = Get-LanePlanValue $saved.plan 'inflightSha'
    if ($savedInflight) { $legacyInflight.Inflight = $savedInflight }
    Fetch-NextLaneCommit (@($saved.plan.mergeSha, $saved.plan.candidateSha) + @($legacyInflight.Values))
    $reproduced = New-MauiReleaseNextLanePlan -RepositoryPath $RepositoryPath -ReleaseBand $roles.releaseBand `
        -Sr $Sr -Merge $saved.plan.mergeSha -Candidate $saved.plan.candidateSha @legacyInflight `
        -SandboxPrefix $SandboxPrefix
    $expected = [ordered]@{
        schemaVersion = 1; scope = $scope; releaseBand = $roles.releaseBand; sr = $Sr
        fixBranch = $roles.fixBranch; featureBranch = $roles.featureBranch
        pullRequest = [int]$saved.pullRequest; plan = $reproduced
    }
    if ('supersedes' -in $saved.PSObject.Properties.Name) { $expected.supersedes = $saved.supersedes }
    if ((New-MauiReleaseLaneReceipt -RepositoryPath $RepositoryPath -Record $expected) -cne $Commit) {
        throw 'The saved next-lane receipt does not reproduce the verified candidate plan.'
    }
    $saved
}

function Set-ManagedLaneRef {
    param([string] $Branch, [string] $Commit, [string] $Expected, [int] $Sr, [string] $Source)
    Assert-CurrentLaneSource -Sr $Sr -Source $Source
    $current = [string](Get-NextLaneRef $Branch)
    if ("$current" -cne "$Expected") {
        throw "Managed lane '$Branch' changed concurrently (expected '$Expected', found '$current'); retry without overwriting it."
    }
    $null = Get-NextLaneGit @('-c', 'credential.helper=', '-c', 'credential.helper=!gh auth git-credential',
        'push', '--quiet', "--force-with-lease=refs/heads/${Branch}:$Expected", '--',
        $roles.repository, "${Commit}:refs/heads/$Branch")
    if ((Get-NextLaneRef $Branch) -cne $Commit) { throw "Managed lane '$Branch' publication was not verified." }
    Assert-CurrentLaneSource -Sr $Sr -Source $Source
}

function Sync-ReplacementLane {
    param([string] $Branch, [string] $Commit, [string[]] $Previous, [int] $Sr, [string] $Source)
    $live = Get-NextLaneRef $Branch
    if ($live -and $live -cne $Commit -and $live -cin $Previous) {
        Set-ManagedLaneRef -Branch $Branch -Commit $Commit -Expected $live -Sr $Sr -Source $Source
    } else {
        Assert-CurrentLaneSource -Sr $Sr -Source $Source
        Publish-NextLaneRef -Branch $Branch -Commit $Commit -AllowDescendants
    }
}

function Publish-NextLaneRef {
    param([string] $Branch, [string] $Commit, [switch] $AllowDescendants)
    $current = Get-NextLaneRef $Branch
    if ($current) {
        if ($current -cne $Commit) {
            if (!$AllowDescendants) { throw "The create-once receipt '$Branch' already exists at a different commit." }
            Fetch-NextLaneCommit @($current)
            $null = Get-NextLaneGit @('merge-base', '--is-ancestor', $Commit, $current)
        }
        return
    }
    $output = @(& gh api "repos/$repository/git/refs" --method POST -f "ref=refs/heads/$Branch" -f "sha=$Commit")
    if ($LASTEXITCODE -ne 0) {
        # GitHub can refuse the Actions token for net11-based refs (HTTP 403 or a workflow-scope
        # timeout). The commit is already on GitHub through the receipt, so a maintainer can create it.
        if ((Get-NextLaneRef $Branch) -cne $Commit) {
            $command = "gh api repos/dotnet/maui/git/refs --method POST -f ref=refs/heads/$Branch -f sha=$Commit"
            Write-Host "::error title=Manual release branch creation required::$command"
            throw "Could not create next-lane target '$Branch'. A maintainer can create it at the prepared commit, then rerun Release tracking PRs: $command"
        }
        Write-Warning "Recovered creation of '$Branch' after an ambiguous API response."
    }
    if ((Get-NextLaneRef $Branch) -cne $Commit) { throw "Next-lane target '$Branch' did not match its prepared commit." }
}

function Assert-ConsumedInflightSource {
    param([int] $Sr, [string] $Commit)
    # Candidate-only cycles consume no inflight source.
    if (!$Commit) { return }
    $branch = "${lanePrefix}inflight/$($roles.releaseBand)-sr$($Sr + 1)"
    $live = Get-NextLaneRef $branch
    if ($live -and $live -cne $Commit) {
        $message = "Consumed inflight '$branch' advanced after its checkpoint. Reconcile the new source into both replacement lanes before retiring that route; no ready result is inferred from the older receipt."
        $replacements = @(
            Get-NextLaneRef "${lanePrefix}candidate/$($roles.releaseBand)-sr$($Sr + 1)"
            Get-NextLaneRef "${lanePrefix}inflight/$($roles.releaseBand)-sr$($Sr + 2)"
        )
        if (@($replacements | Where-Object { $_ }).Count -ne 2) { throw $message }
        Fetch-NextLaneCommit (@($live) + $replacements)
        if ((Get-NextLaneGit @('merge-base', $Commit, $live)) -cne $Commit) { throw $message }
        foreach ($replacement in $replacements) {
            if ((Get-NextLaneGit @('merge-base', $live, $replacement)) -cne $live) { throw $message }
        }
    }
}

function Sync-StagedReleasePr {
    param([string] $Branch, [object] $Plan, [int] $Sr,
        [ValidateSet('normalization', 'state')][string] $Kind)
    $normalization = $Kind -ceq 'normalization'
    $canonicalState = $Kind -ceq 'state'
    $reviewRequired = $normalization -or $canonicalState
    $legacyHead = "${lanePrefix}automation/$Kind/$($roles.releaseBand)-sr$Sr"
    $head = Get-MauiReleaseGenerationHead -Head $legacyHead -Source $Plan.mergeSha
    $marker = "<!-- maui-release-${Kind}:${scope}:$($roles.releaseBand)-sr$Sr -->"
    $commit = if ($canonicalState) { $Plan.stateSha } else { $Plan.normalizedSha }
    # State proposals can have identical commits across sources, so also check provenance.
    $legacyPages = @(Invoke-NextLaneApi @('repos/dotnet/maui/pulls', '--method', 'GET', '--paginate', '--slurp',
        '-f', 'state=all', '-f', "base=$Branch", '-f', "head=dotnet:$legacyHead", '-F', 'per_page=100'))
    $legacy = @(foreach ($page in $legacyPages) { foreach ($pr in $page) {
        if ($pr.head.sha -ceq $commit -and ([string]$pr.body).Contains($marker) -and
            (!$canonicalState -or ([string]$pr.body).Contains("Staged source: ``$($Plan.mergeSha)``."))) { $pr }
    } })
    if ($legacy.Count) { $head = $legacyHead }
    $pages = @(Invoke-NextLaneApi @('repos/dotnet/maui/pulls', '--method', 'GET', '--paginate', '--slurp',
        '-f', 'state=open', '-f', "base=$Branch", '-f', "head=dotnet:$head", '-F', 'per_page=100'))
    $open = @(foreach ($page in $pages) { foreach ($pr in $page) { $pr } })
    if ($open.Count -gt 1 -or ($open.Count -eq 1 -and !([string]$open[0].body).Contains($marker))) {
        throw "The staged $Kind route is duplicate or unmanaged; refusing adoption."
    }
    if ($open.Count) {
        if ($open[0].head.sha -cne $commit -or $null -eq $open[0].head.repo -or
            $open[0].head.repo.full_name -cne $repository -or $open[0].head.ref -cne $head -or
            $open[0].base.ref -cne $Branch) {
            throw "The $Kind PR differs from its pinned staging route or commit."
        }
        return [pscustomobject]@{
            number = $open[0].number; url = $open[0].html_url
            status = if ($reviewRequired) { 'awaiting-approval' } else { 'unchanged' }
        }
    }
    $pages = @(Invoke-NextLaneApi @('repos/dotnet/maui/pulls', '--method', 'GET', '--paginate', '--slurp',
        '-f', 'state=closed', '-f', "base=$Branch", '-f', "head=dotnet:$head", '-F', 'per_page=100'))
    $closed = @(foreach ($page in $pages) { foreach ($pr in $page) { $pr } })
    $merged = @($closed | Where-Object {
        $_.merged_at -and $_.head.sha -ceq $commit -and ([string]$_.body).Contains($marker)
    })
    $flattened = @()
    if ($normalization -and $merged.Count) {
        $verified = @(foreach ($candidate in $merged) {
            $proof = Invoke-NextLaneApi @("repos/$repository/pulls/$($candidate.number)")
            if (!$proof.merged -or !$proof.merged_at -or $proof.merged_by.type -cne 'User' -or
                $null -eq $proof.head.repo -or $proof.head.repo.full_name -cne $repository -or
                $proof.head.ref -cne $head -or $proof.head.sha -cne $commit -or
                $proof.base.ref -cne $Branch -or !([string]$proof.body).Contains($marker) -or
                $proof.merge_commit_sha -cnotmatch '^[0-9a-f]{40}$') {
                throw 'CI normalization is not the verified same-repository maintainer merge.'
            }
            Fetch-NextLaneCommit @($proof.merge_commit_sha)
            $parents = (Get-NextLaneGit @('show', '-s', '--format=%P', $proof.merge_commit_sha)).Trim().Split(' ')
            if ($parents.Count -eq 2 -and $parents[1] -ceq $commit) {
                $candidate
            } else {
                # Squash and rebase merges land the tree but not the pinned commit, so a
                # replacement PR is needed for the receipt's normalization ancestry.
                Write-Warning "CI normalization PR #$($candidate.number) was not merged with Create a merge commit; its pinned commit is not in $Branch."
                $flattened += $candidate
            }
        })
        if ($verified.Count -gt 1) { throw 'Multiple CI normalization merges match the pinned commit; refusing adoption.' }
        $merged = $verified
    }
    if ($merged.Count -eq 1) {
        return [pscustomobject]@{ number = $merged[0].number; url = $merged[0].html_url; status = 'merged' }
    }
    $unreviewed = @($closed | Where-Object { $_.number -notin @($flattened | ForEach-Object { $_.number }) })
    if ($unreviewed.Count) { throw "The $Kind PR was closed without the expected approved merge; a maintainer must review before recreation." }
    $sourceSr = if ($canonicalState) { $Plan.integratedSr } else { $Sr }
    Assert-CurrentLaneSource -Sr $sourceSr -Source $Plan.mergeSha
    Publish-NextLaneRef -Branch $head -Commit $commit
    $description = if ($canonicalState) {
        @(
            $marker
            ''
            "Advance canonical **``eng/release-rollover.json``** from SR$($Plan.previousSr) to SR$Sr after verified staging, reviewed normalization and next-lane preparation."
            ''
            "Staged source: ``$($Plan.mergeSha)``. Next candidate: ``$($Plan.nextCandidate)``."
            'No real release branch or servicing review is required for this state update. Independently, the publication workflow opens a servicing PR against staging; after reviewing it and using Create a merge commit, a maintainer manually cuts the real release at that exact merge. Staging alone never authorizes signing.'
            ''
            "Only ``currentSr`` changes. ``nightlyMode`` remains **$($Plan.nightlyMode)**; SDK, package metadata, branch roles, release contents and access rules are unchanged."
            ''
            '**Review and required CI are mandatory. Automation never updates the default branch, approves, retargets or merges this PR.**'
            'If nightlyMode is candidate, advancing currentSr also moves nightly builds to the new candidate lane. Before merging, verify that lane has its protections, internal mirror, schedule, signed artifacts and existing feed/channel wiring deployed.'
            'The first legacy-to-versioned switch is a separate owner-reviewed state change after that deployment evidence exists; this PR does not guess or certify it.'
        ) -join "`n"
    } elseif ($normalization) {
        @(
            $marker
            ''
            "Restore **``$Branch``** to the next-cycle CI version after pinning the exact SR$Sr staging source."
            ''
            "Approved candidate merge: ``$($Plan.mergeSha)``. Prepared normalization: ``$commit``."
            "This pinned child commit changes only version metadata: patch $(($Sr + 1) * 10), CI/non-stable settings, and that same plain version in both bug-template dropdowns. SDK band and release contents are unchanged."
            ''
            '**A maintainer must review this PR, run required CI and use Create a merge commit. Do not squash or rebase.**'
            'The reconciler does not update the protected integration ref, approve, retarget or merge this PR. Next-lane activation and forward-flow preparation wait for the normalization ancestry to be verified.'
            'The automation/release staging ref starts at this candidate source and advances through its separately reviewed servicing PR. A newer maintainer candidate merge supersedes the old generation, never a concurrent unrelated edit. After servicing is merged with Create a merge commit, the real release branch is manually cut at its exact merge. This normalization PR does not authorize signing.'
            if ($flattened.Count) {
                ''
                "Replaces $(($flattened | ForEach-Object { "#$($_.number)" }) -join ', '), which landed the same tree without the pinned commit (squash or rebase merge). This PR may show no remaining file changes; merging it with Create a merge commit records the required ancestry."
            }
        ) -join "`n"
    }
    $template = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../.github/PULL_REQUEST_TEMPLATE.md') -Raw
    $body = @'
<!-- Please let the below note in for people that find this PR -->
> [!NOTE]
> Are you waiting for the changes in this PR to be merged?
> It would be very helpful if you could [test the resulting artifacts](https://github.com/dotnet/maui/wiki/Testing-PR-Builds) from this PR and let us know in a comment if this change resolves your issue. Thank you!

'@ + $template.Replace('<!-- Enter description of the fix in this section -->',
        "<!-- Enter description of the fix in this section -->`n`n$description").Replace('Fixes #', 'N/A - staged release configuration.')
    $title = if ($canonicalState) {
        "[Release state] Advance $($roles.releaseBand) to SR$Sr"
    } elseif ($normalization) {
        "[Release housekeeping] $($roles.releaseBand) SR$($Sr + 1) CI normalization"
    } else { "[Servicing] $($roles.releaseBand) SR$Sr" }
    Assert-CurrentLaneSource -Sr $sourceSr -Source $Plan.mergeSha
    $created = Invoke-NextLaneApi @('repos/dotnet/maui/pulls', '--method', 'POST',
        '-f', "base=$Branch", '-f', "head=$head", '-f', "title=$title",
        '-f', "body=$body", '-F', 'draft=true')
    if ($created.number -le 0 -or $created.head.ref -cne $head -or $created.head.sha -cne $commit -or
        $created.base.ref -cne $Branch -or !([string]$created.body).Contains($marker)) {
        throw "The created $Kind PR did not match its prepared route and source; retry reconciliation."
    }
    [pscustomobject]@{
        number = $created.number; url = $created.html_url
        status = if ($reviewRequired) { 'awaiting-approval' } else { 'created' }
    }
}

function Sync-StagedNormalizationPr {
    param([string] $Branch, [object] $Plan, [int] $Sr)
    Sync-StagedReleasePr -Branch $Branch -Plan $Plan -Sr $Sr -Kind normalization
}

function Get-NextLaneServicingProof {
    param([string] $Staging, [object] $Plan)
    if (!$Staging -or $Staging -ceq $Plan.mergeSha) { return $null }
    Fetch-NextLaneCommit @($Staging)
    $pages = @(Invoke-NextLaneApi @("repos/$repository/commits/$Staging/pulls", '--method', 'GET',
        '--paginate', '--slurp', '-F', 'per_page=100'))
    $matches = @(foreach ($page in $pages) {
        foreach ($pr in $page) {
            if ($pr.merged_at -and $pr.merge_commit_sha -ceq $Staging -and
                $pr.base.ref.StartsWith("${lanePrefix}automation/release/", [StringComparison]::Ordinal)) { $pr }
        }
    })
    if ($matches.Count -ne 1) { throw 'Advanced staging has no unique reviewed servicing PR.' }
    Invoke-NextLaneApi @("repos/$repository/pulls/$($matches[0].number)")
}

function Sync-CanonicalReleaseStatePr {
    param([object[]] $Cycles, [int] $NextSr)
    if ($SandboxPrefix -or !$StageRelease -or !$Cycles.Count -or
        $NextSr -le $roles.currentSr -or @($Cycles | Where-Object { !$_.nextLanesReady }).Count) {
        throw 'Canonical state preparation requires completed production rollover cycles.'
    }
    $last = $Cycles[-1]
    if ($last.integratedSr -ne ($NextSr - 1) -or !$last.stagingSha) {
        throw 'The canonical cycle must follow the last verified staging source.'
    }
    $source = Get-NextLaneRef $roles.featureBranch
    if (!$source) { throw 'The canonical state target branch is missing.' }
    Fetch-NextLaneCommit @($source)
    $content = Get-MauiReleaseFile -RepositoryPath $RepositoryPath -Commit $source -Path 'eng/release-rollover.json'
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData(
        [Text.Encoding]::UTF8.GetBytes($content))).ToLowerInvariant()
    if ($hash -cne $roles.stateSha256) {
        throw 'Canonical release state changed during rollover; retry from the latest trusted state.'
    }
    $stateTargets = @(
        @{ branch = $roles.fixBranch; sha = $last.preparedNormalizationSha },
        @{ branch = $last.nextCandidate; sha = $last.nextCandidateSha }
    )
    if ($last.nextInflightSha) { $stateTargets += @{ branch = $last.nextInflight; sha = $last.nextInflightSha } }
    foreach ($target in $stateTargets) {
        $live = Get-NextLaneRef $target.branch
        if (!$live) { throw "Canonical state cannot advance before '$($target.branch)' exists." }
        Fetch-NextLaneCommit @($live)
        $null = Get-NextLaneGit @('merge-base', '--is-ancestor', $target.sha, $live)
    }
    if ((Get-NextLaneRef $last.stagingBranch) -cne $last.stagingSha) {
        throw 'Canonical state cannot advance after the verified staging snapshot changes; retry.'
    }
    $pattern = [regex]::new('("currentSr"\s*:\s*)([1-9][0-9]*)')
    $matches = $pattern.Matches($content)
    if ($matches.Count -ne 1 -or [int]$matches[0].Groups[2].Value -ne $roles.currentSr) {
        throw 'Canonical state must contain exactly the configured currentSr value.'
    }
    $updated = $pattern.Replace($content, [Text.RegularExpressions.MatchEvaluator]{
        param($match)
        $match.Groups[1].Value + $NextSr.ToString([Globalization.CultureInfo]::InvariantCulture)
    })
    $head = Get-MauiReleaseGenerationHead -Head "automation/state/$($roles.releaseBand)-sr$NextSr" -Source $last.candidateMerge
    $existing = Get-NextLaneRef $head
    if ($existing) {
        Fetch-NextLaneCommit @($existing)
        $parents = (Get-NextLaneGit @('show', '-s', '--format=%P', $existing)).Split(' ')
        if ($parents.Count -ne 1 -or
            (Get-NextLaneGit @('diff', '--name-only', $parents[0], $existing)) -cne 'eng/release-rollover.json' -or
            (Get-MauiReleaseFile -RepositoryPath $RepositoryPath -Commit $parents[0] -Path 'eng/release-rollover.json') -cne $content -or
            (Get-MauiReleaseFile -RepositoryPath $RepositoryPath -Commit $existing -Path 'eng/release-rollover.json') -cne $updated) {
            throw 'The canonical state head differs from its expected single-file update; refusing overwrite.'
        }
        $null = Get-NextLaneGit @('merge-base', '--is-ancestor', $parents[0], $source)
        $prepared = $existing
    } else {
        $prepared = (New-MauiReleaseContentCommit -RepositoryPath $RepositoryPath -Parent $source `
            -Changes @{ 'eng/release-rollover.json' = $updated } `
            -Message "Advance canonical $($roles.releaseBand) to SR$NextSr").sha
    }
    if ((Get-NextLaneRef $roles.featureBranch) -cne $source) {
        throw 'The canonical target moved before state-PR preparation; retry without overwriting it.'
    }
    Assert-ConsumedInflightSource -Sr $last.integratedSr -Commit $last.inflightSourceSha
    if (!$existing) {
        Assert-CurrentLaneSource -Sr $last.integratedSr -Source $last.candidateMerge
        # An empty lease permits creation only, never replacement of another proposal.
        $null = Get-NextLaneGit @('-c', 'credential.helper=', '-c', 'credential.helper=!gh auth git-credential',
            'push', '--quiet', "--force-with-lease=refs/heads/${head}:", '--', $roles.repository, "${prepared}:refs/heads/$head")
        if ((Get-NextLaneRef $head) -cne $prepared) { throw 'The canonical state head publication was not verified.' }
    }
    $proposal = [pscustomobject]@{
        stateSha = $prepared; previousSr = $roles.currentSr; nightlyMode = $roles.nightlyMode
        mergeSha = $last.candidateMerge; nextCandidate = $last.nextCandidate; nextInflight = $last.nextInflight
        integratedSr = $last.integratedSr
    }
    Sync-StagedReleasePr -Branch $roles.featureBranch -Plan $proposal -Sr $NextSr -Kind state
}

$null = New-Item -ItemType Directory -Force -Path $OutputDirectory
$outputPath = (Resolve-Path -LiteralPath $OutputDirectory).Path
$results = [Collections.Generic.List[object]]::new()
$trackingSr = [int]$roles.currentSr
for ($attempt = 0; $attempt -lt 100; $attempt++) {
    $housekeepingPending = $false
    $receiptBranch = "$receiptPrefix/$($roles.releaseBand)-sr$trackingSr"
    $receiptSha = Get-NextLaneRef $receiptBranch
    $record = $null
    if ($receiptSha) {
        $record = Get-VerifiedLaneReceipt -Commit $receiptSha -Sr $trackingSr
    }
    $proof = Get-ApprovedCandidateMerge -Sr $trackingSr
    if ($null -eq $proof) {
        if ($record) { throw 'The recorded release source is no longer an eligible candidate merge; reconcile the integration history.' }
        break
    }
    $sameSource = $record -and $record.plan.mergeSha -ceq $proof.merge_commit_sha
    $previousPlans = [Collections.Generic.List[object]]::new()
    $previousReceipt = if ($record -and !$sameSource) { $receiptSha } elseif (
        $record -and 'supersedes' -in $record.PSObject.Properties.Name) { $record.supersedes } else { $null }
    $visited = [Collections.Generic.HashSet[string]]::new()
    while ($previousReceipt) {
        if (!$visited.Add($previousReceipt) -or $visited.Count -gt 100) { throw 'Superseded receipt traversal exceeded its bound.' }
        $previousRecord = Get-VerifiedLaneReceipt -Commit $previousReceipt -Sr $trackingSr
        $previousPlans.Add($previousRecord.plan)
        $previousReceipt = if ('supersedes' -in $previousRecord.PSObject.Properties.Name) { $previousRecord.supersedes } else { $null }
    }
    $previousCandidates = @($previousPlans | ForEach-Object { $_.nextCandidateSha })
    $previousInflights = @($previousPlans | ForEach-Object { Get-LanePlanValue $_ 'nextInflightSha' } | Where-Object { $_ })
    $fixesSha = Get-NextLaneRef $roles.fixBranch
    if (!$fixesSha) { throw 'The configured release integration branch is missing.' }
    $candidateBranch = "${lanePrefix}candidate/$($roles.releaseBand)-sr$trackingSr"
    # Only an unchanged legacy receipt keeps its pinned inflight; new cycles are candidate-only.
    $inflightSha = if ($sameSource) { Get-LanePlanValue $record.plan 'inflightSha' } else { $null }
    $legacyInflight = @{}
    if ($inflightSha) { $legacyInflight.Inflight = $inflightSha }
    Fetch-NextLaneCommit (@($proof.merge_commit_sha, $proof.head.sha, $fixesSha) + @($legacyInflight.Values))
    $null = Get-NextLaneGit @('merge-base', '--is-ancestor', $proof.merge_commit_sha, $fixesSha)
    $plan = New-MauiReleaseNextLanePlan -RepositoryPath $RepositoryPath -ReleaseBand $roles.releaseBand `
        -Sr $trackingSr -Merge $proof.merge_commit_sha -Candidate $proof.head.sha @legacyInflight -SandboxPrefix $SandboxPrefix
    $planInflight = Get-LanePlanValue $plan 'inflightSha'
    $planNextInflight = Get-LanePlanValue $plan 'nextInflightSha'
    $expectedRecord = [ordered]@{
        schemaVersion = 1; scope = $scope; releaseBand = $roles.releaseBand; sr = $trackingSr
        fixBranch = $roles.fixBranch; featureBranch = $roles.featureBranch
        pullRequest = [int]$proof.number; plan = $plan
    }
    if ($record -and !$sameSource) {
        $expectedRecord.supersedes = $receiptSha
    } elseif ($record -and 'supersedes' -in $record.PSObject.Properties.Name) {
        $expectedRecord.supersedes = $record.supersedes
    }
    $expectedReceipt = New-MauiReleaseLaneReceipt -RepositoryPath $RepositoryPath -Record $expectedRecord
    if ($sameSource) {
        if ($expectedReceipt -cne $receiptSha) { throw 'The saved next-lane receipt does not reproduce the verified candidate plan.' }
    } else {
        # Later fixes may land on the integration branch after the approved merge; the plan
        # depends only on the pinned merge, whose ancestry was verified above.
        $liveCandidate = Get-NextLaneRef $candidateBranch
        if ($liveCandidate -and $liveCandidate -cne $proof.head.sha) {
            throw 'The pinned candidate source moved during next-lane preparation.'
        }
        foreach ($target in @(
                @{ branch = "${lanePrefix}candidate/$($roles.releaseBand)-sr$($trackingSr + 1)"; sha = $plan.nextCandidateSha }
            )) {
            $existing = Get-NextLaneRef $target.branch
            if ($existing -and $existing -cne $target.sha -and $existing -cnotin $previousCandidates) {
                throw "An unmanaged or concurrently edited next lane '$($target.branch)' already exists."
            }
        }
        if ((Get-NextLaneRef $roles.fixBranch) -cne $fixesSha) {
            throw 'The release integration source moved before checkpoint publication.'
        }
        Set-ManagedLaneRef -Branch $receiptBranch -Commit $expectedReceipt -Expected $receiptSha `
            -Sr $trackingSr -Source $plan.mergeSha
        if ((Get-NextLaneRef $receiptBranch) -cne $expectedReceipt) { throw 'Next-lane receipt publication was not verified.' }
    }
    Assert-ConsumedInflightSource -Sr $trackingSr -Commit $planInflight
    Assert-CurrentLaneSource -Sr $trackingSr -Source $plan.mergeSha
    $nextCandidate = "${lanePrefix}candidate/$($roles.releaseBand)-sr$($trackingSr + 1)"
    $nextInflight = "${lanePrefix}inflight/$($roles.releaseBand)-sr$($trackingSr + 2)"
    $completion = $null
    $normalizationPr = $null
    $releaseBranch = "${lanePrefix}release/$($roles.releaseBand)-sr$trackingSr"
    $stagingBranch = "${lanePrefix}automation/release/$($roles.releaseBand)-sr$trackingSr"
    if ($StageRelease) {
        $currentFixes = Get-NextLaneRef $roles.fixBranch
        $currentRelease = Get-NextLaneRef $releaseBranch
        $currentStaging = Get-NextLaneRef $stagingBranch
        if (!$currentFixes) { throw 'The integration branch disappeared before release completion.' }
        Fetch-NextLaneCommit @($currentFixes)
        if ($currentStaging -and $currentStaging -cne $plan.mergeSha) {
            $oldStaging = @($previousPlans | Where-Object { $_.mergeSha -ceq $currentStaging }).Count -gt 0
            foreach ($previousPlan in $previousPlans) {
                if ($oldStaging) { break }
                $oldProof = Get-NextLaneServicingProof -Staging $currentStaging -Plan $previousPlan
                if ($oldProof -and $oldProof.head.sha -ceq (New-MauiReviewedServicingCommit -RepositoryPath $RepositoryPath `
                    -LanePlan $previousPlan -ReleaseBand $roles.releaseBand -Sr $trackingSr -SandboxPrefix $SandboxPrefix).sha) {
                    $null = Assert-MauiReviewedServicingMerge -RepositoryPath $RepositoryPath -LanePlan $previousPlan `
                        -ReleaseBand $roles.releaseBand -Sr $trackingSr -Commit $currentStaging `
                        -PullRequest $oldProof -SandboxPrefix $SandboxPrefix
                    $oldStaging = $true
                    break
                }
            }
            if ($oldStaging) {
                Set-ManagedLaneRef -Branch $stagingBranch -Commit $plan.mergeSha -Expected $currentStaging `
                    -Sr $trackingSr -Source $plan.mergeSha
                $currentStaging = $plan.mergeSha
            }
        }
        # A historical real release never gates staging or independent next-cycle work.
        $servicingProof = Get-NextLaneServicingProof -Staging $currentStaging -Plan $plan
        $completion = Get-MauiReleaseCompletionPlan -RepositoryPath $RepositoryPath -LanePlan $plan `
            -ReleaseBand $roles.releaseBand -Sr $trackingSr -Fixes $currentFixes -Staging $currentStaging `
            -ServicingPullRequest $servicingProof -SandboxPrefix $SandboxPrefix
        # A missing staging ref starts at this candidate source.
        if ($completion.createStaging) {
            Assert-CurrentLaneSource -Sr $trackingSr -Source $plan.mergeSha
            Publish-NextLaneRef -Branch $stagingBranch -Commit $completion.stagingSha
        }
        if ($completion.restoreFixes) {
            if ((Get-NextLaneRef $roles.fixBranch) -cne $currentFixes) {
                throw 'The integration branch moved after release planning; no housekeeping was applied.'
            }
        }
        $normalizationPr = Sync-StagedNormalizationPr -Branch $roles.fixBranch -Plan $plan -Sr $trackingSr
        $housekeepingPending = $normalizationPr.status -cne 'merged'
        $verifiedFixes = Get-NextLaneRef $roles.fixBranch
        $verifiedStaging = Get-NextLaneRef $stagingBranch
        if (!$verifiedFixes -or $verifiedStaging -cne $completion.stagingSha) {
            throw 'The exact staging source or housekeeping branch could not be verified.'
        }
        Fetch-NextLaneCommit @($verifiedFixes)
        if (!$housekeepingPending -and !(Test-MauiReleaseAncestor -RepositoryPath $RepositoryPath `
                -Ancestor $plan.normalizedSha -Descendant $verifiedFixes)) {
            throw "'$($roles.fixBranch)' does not contain prepared CI normalization $($plan.normalizedSha). Merge its normalization PR with Create a merge commit; squash and rebase merges cannot resume the pinned receipt."
        }
    }
    if (!$housekeepingPending) {
        $followingReceipt = Get-NextLaneRef "$receiptPrefix/$($roles.releaseBand)-sr$($trackingSr + 1)"
        $followingMerge = if (!$followingReceipt) { Get-ApprovedCandidateMerge -Sr ($trackingSr + 1) } else { $null }
        if (!$followingReceipt -and !$followingMerge) {
            Sync-ReplacementLane -Branch $nextCandidate -Commit $plan.nextCandidateSha -Previous $previousCandidates `
                -Sr $trackingSr -Source $plan.mergeSha
            if ($planNextInflight) {
                Sync-ReplacementLane -Branch $nextInflight -Commit $planNextInflight -Previous $previousInflights `
                    -Sr $trackingSr -Source $plan.mergeSha
            }
        }
    }
    $results.Add([pscustomobject]@{
        integratedSr = $trackingSr; candidateMerge = $plan.mergeSha; receipt = $expectedReceipt
        inflightSourceSha = $planInflight
        preparedNormalizationSha = $plan.normalizedSha
        nextCandidate = $nextCandidate; nextCandidateSha = $plan.nextCandidateSha
        nextInflight = if ($planNextInflight) { $nextInflight } else { $null }; nextInflightSha = $planNextInflight
        stagingBranch = if ($StageRelease) { $stagingBranch } else { $null }
        stagingSha = if ($StageRelease) { $verifiedStaging } else { $null }
        releaseBranch = $releaseBranch
        releaseSha = if ($StageRelease) { $currentRelease } else { $null }
        completion = $completion
        normalizationPullRequest = $normalizationPr
        nextLanesReady = !$housekeepingPending
    })
    if ($housekeepingPending) { break }
    $trackingSr++
}
if ($attempt -ge 100) { throw 'Next-lane receipt traversal exceeded its bound; review the configured starting cycle.' }
foreach ($cycle in $results) {
    Assert-CurrentLaneSource -Sr $cycle.integratedSr -Source $cycle.candidateMerge
    Assert-ConsumedInflightSource -Sr $cycle.integratedSr -Commit $cycle.inflightSourceSha
}
$state.currentSr = $trackingSr
$effectiveStatePath = Join-Path $outputPath 'tracking-state.json'
$state | ConvertTo-Json | Set-Content -LiteralPath $effectiveStatePath -Encoding utf8
$tracking = & (Join-Path $PSScriptRoot 'Sync-ReleaseTrackingPullRequests.ps1') `
    -StatePath $effectiveStatePath -SandboxPrefix $SandboxPrefix | ConvertFrom-Json
foreach ($cycle in $results) {
    Assert-CurrentLaneSource -Sr $cycle.integratedSr -Source $cycle.candidateMerge
    Assert-ConsumedInflightSource -Sr $cycle.integratedSr -Commit $cycle.inflightSourceSha
}
$forward = if ($StageRelease -and $results.Count -and !$housekeepingPending) {
    & (Join-Path $PSScriptRoot 'Sync-ServicingForwardPullRequest.ps1') -StatePath $StatePath `
        -SandboxPrefix $SandboxPrefix | ConvertFrom-Json
} else { $null }
$canonicalStatePr = if ($StageRelease -and !$SandboxPrefix -and $results.Count -and !$housekeepingPending) {
    Sync-CanonicalReleaseStatePr -Cycles $results.ToArray() -NextSr $trackingSr
} else { $null }
foreach ($cycle in $results) {
    Assert-CurrentLaneSource -Sr $cycle.integratedSr -Source $cycle.candidateMerge
}
$result = [ordered]@{
    scope = $scope
    status = if ($housekeepingPending) { 'waiting-for-normalization-approval' } elseif ($results.Count) { 'next-lanes-ready' } else { 'waiting-for-candidate-merge' }
    configuredReleaseSr = $roles.currentSr
    trackingSr = $trackingSr
    releaseStagingEnabled = [bool]$StageRelease
    releaseStagingCreated = @($results | Where-Object { $_.completion -and $_.completion.createStaging }).Count -gt 0
    releaseCutCreated = $false
    integrationBranchChanged = $false
    cycles = @($results.ToArray())
    trackingPullRequests = $tracking
    forwardPullRequest = $forward
    canonicalStatePullRequest = $canonicalStatePr
}
$result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $outputPath 'release-next-lanes-result.json') -Encoding utf8
$result | ConvertTo-Json -Depth 10
