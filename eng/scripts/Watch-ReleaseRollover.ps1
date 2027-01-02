[CmdletBinding()]
param ([switch] $PlanOnly)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Invoke-RolloverWatchApi {
    param ([string[]] $Arguments)
    $response = @(& gh api @Arguments)
    if ($LASTEXITCODE -ne 0) { throw "Release rollover watch could not read or update '$($Arguments[0])'." }
    $response -join "`n" | ConvertFrom-Json
}

$roles = & (Join-Path $PSScriptRoot 'Get-ReleaseRolloverPlan.ps1') -ResolveStateOnly | ConvertFrom-Json
if ($roles.repository -cne 'https://github.com/dotnet/maui.git') {
    throw 'The rollover watch requires the canonical MAUI repository.'
}
if (!$PlanOnly -and ($env:GITHUB_ACTIONS -cne 'true' -or $env:GITHUB_REPOSITORY -cne 'dotnet/maui' -or
    $env:GITHUB_REF -cne 'refs/heads/main')) {
    throw 'Only the trusted default-branch workflow may publish rollover incidents.'
}

$repo = 'repos/dotnet/maui'
$web = 'https://github.com/dotnet/maui'
$tracking = 'release-tracking-prs.yml'
$trackingName = 'Release Tracking PRs'
$cycle = "$($roles.releaseBand)-sr$($roles.currentSr)"
$pages = @(Invoke-RolloverWatchApi @("$repo/pulls", '--method', 'GET', '--paginate', '--slurp',
    '-f', 'state=closed', '-f', "base=$($roles.fixBranch)", '-f', "head=dotnet:$($roles.candidateBranch)", '-F', 'per_page=100'))
$merged = @(foreach ($page in $pages) {
    foreach ($pr in $page) {
        if ($pr.merged_at -and $pr.head.repo -and $pr.head.repo.full_name -ceq 'dotnet/maui' -and
            $pr.head.ref -ceq $roles.candidateBranch -and $pr.base.ref -ceq $roles.fixBranch) { $pr }
    }
})
$candidate = $merged | Sort-Object { [DateTimeOffset]$_.merged_at }, { [int]$_.number } -Descending | Select-Object -First 1
if (!$candidate) {
    Write-Output "No same-repository candidate merge to monitor for $cycle."
    return
}
$merge = $candidate.merge_commit_sha
if ($merge -cnotmatch '^[0-9a-f]{40}$' -or [int]$candidate.number -lt 1) {
    throw "The merged candidate for $cycle has no verifiable merge SHA or PR number."
}
$since = ([DateTimeOffset]$candidate.merged_at).UtcDateTime.ToString('yyyy-MM-ddTHH:mm:ssZ')
$age = [DateTimeOffset]::UtcNow - [DateTimeOffset]$candidate.merged_at
$runPages = @(Invoke-RolloverWatchApi @("$repo/actions/workflows/$tracking/runs", '--method', 'GET', '--paginate', '--slurp',
    '-f', "created=>=$since", '-F', 'per_page=100'))
$runs = @(foreach ($page in $runPages) {
    foreach ($item in $page.workflow_runs) {
        if (!$item.head_repository -or $item.head_repository.full_name -cne 'dotnet/maui') { continue }
        if (($item.head_branch -ceq $roles.featureBranch -and $item.event -cin @('push', 'schedule', 'workflow_dispatch', 'workflow_run')) -or
            ($item.event -ceq 'workflow_run' -and $item.head_branch -ceq $roles.fixBranch) -or
            ($item.event -ceq 'pull_request_target' -and $item.head_branch -ceq $roles.candidateBranch -and
                $item.head_sha -ceq $candidate.head.sha)) { $item }
    }
})
$run = $runs | Sort-Object { [DateTimeOffset]$_.created_at }, { [long]$_.id } -Descending | Select-Object -First 1
$staging = "automation/release/$cycle"
$stagingRef = @(& git ls-remote --heads -- $roles.repository "refs/heads/$staging")
if ($LASTEXITCODE -ne 0) { throw "Could not verify staging ref '$staging'." }
$staged = $false
if ($stagingRef.Count -gt 0) {
    if ($stagingRef.Count -ne 1 -or $stagingRef[0] -cnotmatch "^(?<sha>[0-9a-f]{40})`trefs/heads/$([regex]::Escape($staging))$") {
        throw "Unexpected ref response for '$staging'."
    }
    $comparison = Invoke-RolloverWatchApi @("$repo/compare/$merge...$($Matches.sha)")
    $staged = $comparison.merge_base_commit.sha -ceq $merge
}

$runLink = if ($run) { "[$trackingName run $($run.id)]($web/actions/runs/$($run.id)) (``$($run.event)``)" } else { 'No run found' }
$cause = $null
$repair = $null
if ($run -and $run.status -ceq 'completed' -and $run.conclusion -cnotin @('success', 'skipped')) {
    if ($run.conclusion -ceq 'startup_failure') {
        $cause = 'GitHub recorded a startup failure before any reconciliation job could run.'
        $repair = 'Open the run annotations and fix the event or Actions policy error. Verify that a trusted `net11` push can wake the default-branch workflow; do not enable a blocked trigger as a workaround.'
    } else {
        $cause = "Reconciliation finished with **$($run.conclusion)**."
        $repair = 'Open the failed job and fix the first error before retrying. If a protected ref, approval, or concurrent edit blocked reconciliation, use the reviewed PR path or let the other run finish; do not reset release refs.'
        if ($run.conclusion -ceq 'failure') {
            $log = @(& gh run view "$($run.id)" -R dotnet/maui --log-failed) -join "`n"
            if ($LASTEXITCODE -ne 0) {
                Write-Warning "Failed job logs for run $($run.id) were unavailable; follow the linked run."
            } elseif ($log -match 'Unsupported default package branding|Only existing ci\.main or servicing package branding|central branch-label policy') {
                $cause = 'The release configuration validator rejected the package branding.'
                $repair = 'Compare `eng/Versions.props` on the candidate, its merge, and the prepared next candidate with the supported CI label layout. Correct the validator or prepare a reviewed metadata repair without rewriting the approved merge.'
            } elseif ($log -match '(gh api repos/dotnet/maui/git/refs(?: --method POST -f ref=refs/heads/\S+ -f sha=[0-9a-f]{40}|/heads/\S+ --method PATCH -f sha=[0-9a-f]{40} -F force=false))') {
                $command = $Matches[1]
                $cause = 'GitHub refused to let the Actions token create a release branch (HTTP 403 or a workflow-scope timeout).'
                $repair = "A maintainer creates or fast-forwards the branch to the prepared commit, which is already on GitHub, and reruns the workflow. Repeat for each branch a later run reports:`n`n``````shell`n$command`ngh workflow run release-tracking-prs.yml -R dotnet/maui --ref main`n```````n`nDo not create it at any other commit."
            } elseif ($log -match 'Unable to determine if workflow can be created or updated|refusing to allow.*workflow|protected branch hook declined') {
                $cause = 'GitHub rejected a release-automation ref write.'
                $repair = 'Check the rejected ref and permission or timeout message in the job log. Restore the intended workflow access or let the GitHub timeout clear, then retry without bypassing branch protection or resetting either lane.'
            } elseif ($log -match 'requires the exact two-parent candidate integration merge') {
                $cause = 'The candidate was not integrated with the required two-parent Git merge.'
                $repair = 'Have a maintainer prepare a new reviewed candidate integration using **Create a merge commit**, not squash or rebase. Do not rewrite the protected integration branch.'
            } elseif ($log -match "Git operation 'merge-(base|tree)' failed|requires a clean Git merge") {
                $cause = 'Git could not verify release ancestry or verify the approved candidate history against the integration branch.'
                $repair = 'Compare the pinned candidate, its merge and the integration branch, then resolve the differences in a reviewed merge that preserves history. Do not reset either lane.'
            }
        }
    }
} elseif ($run -and $run.status -cne 'completed' -and
    ([DateTimeOffset]::UtcNow - [DateTimeOffset]$run.created_at).TotalMinutes -ge 30) {
    $cause = 'Reconciliation has not completed within 30 minutes.'
    $repair = 'Check whether the linked run is stuck in the queue, waiting on concurrency, or running a job. Cancel a confirmed stale run before retrying.'
} elseif (!$staged -and $age.TotalMinutes -ge 15 -and (!$run -or $run.status -ceq 'completed')) {
    if (!$run) {
        $cause = 'No release tracking run started after the candidate merge.'
        $repair = "Check [Forward servicing fixes]($web/actions/workflows/forward-servicing-fixes.yml) for the corresponding ``$($roles.fixBranch)`` push, then check the release tracking trigger and Actions permissions."
    } else {
        $cause = "Reconciliation finished with **$($run.conclusion)** but did not stage this candidate."
        $repair = 'Check the reconciler output, the candidate tracking marker and version metadata, and whether the approved merge is still on the integration branch.'
    }
}
if (!$cause) {
    if ($staged) { Write-Output "Staging verified for $cycle at $merge; no rollover incident detected." }
    elseif ($run -and $run.status -cne 'completed') { Write-Output "Waiting for release tracking run $($run.id) for $cycle at $merge." }
    else { Write-Output "The candidate merge for $cycle is within the rollout grace period; no run observed yet." }
    return
}

$marker = "<!-- maui-release-rollover-incident: $merge -->"
$body = @"
$marker
### What went wrong

$cause

- Candidate: [#$($candidate.number)]($web/pull/$($candidate.number)), merge ``$merge``
- Workflow: $runLink
- ``$staging`` contains the candidate merge: **$staged**

### How to recover

1. $repair
2. When the blocker is fixed and no equivalent run is active, use **Run workflow** on ``main`` in [Release Tracking PRs]($web/actions/workflows/$tracking).
3. Verify that staging contains the candidate merge and that the reviewed normalization PR is available. A real release cut and publication still require the normal maintainer steps.
"@
if ($PlanOnly) {
    Write-Output $body
    return
}

$issuePages = @(Invoke-RolloverWatchApi @("$repo/issues", '--method', 'GET', '--paginate', '--slurp',
    '-f', 'state=all', '-f', 'creator=github-actions[bot]', '-f', 'labels=area-infrastructure', '-F', 'per_page=100'))
$issues = @(foreach ($page in $issuePages) {
    foreach ($issue in $page) {
        if ($issue.user.login -ceq 'github-actions[bot]' -and ([string]$issue.body).Contains($marker)) { $issue }
    }
})
if ($issues.Count -gt 1) { throw "More than one rollover incident exists for $merge; reconcile them before updating." }
if (!$issues.Count) {
    $reported = Invoke-RolloverWatchApi @("$repo/issues", '--method', 'POST',
        '-f', "title=[Release rollover] $cycle candidate needs attention", '-f', "body=$body", '-f', 'labels[]=area-infrastructure')
} elseif ($issues[0].body -cne $body) {
    $reported = Invoke-RolloverWatchApi @("$repo/issues/$($issues[0].number)", '--method', 'PATCH', '-f', "body=$body")
} else {
    $reported = $issues[0]
}
Write-Output "Rollover incident: $($reported.html_url)"
