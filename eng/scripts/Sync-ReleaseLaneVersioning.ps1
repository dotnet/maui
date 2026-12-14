[CmdletBinding()]
param (
    [string] $StatePath = (Join-Path $PSScriptRoot '../release-rollover.json'),
    [switch] $PlanOnly
)

# Keeps the active candidate and inflight lanes on prerelease (ci.inflight) package
# versions. Only release/*-srN branches are stabilized at cut. A stabilized lane makes
# signed nightlies stable, so Arcade publishes them only to isolated darc-pub-* feeds
# instead of the dotnet11 dogfood feed. When a lane drifts, a repair PR restores
# StabilizePackageVersion=false; the automation never approves or merges it.

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Import-Module (Join-Path $PSScriptRoot 'MauiReleaseConfiguration.psm1') -Force

$repository = 'dotnet/maui'
$versionsPath = 'eng/Versions.props'
$stabilizationPattern = '(?<open><StabilizePackageVersion(?: [^<>]*)?>)(?<value>[^<]*)(?<close></StabilizePackageVersion>)'

function Invoke-LaneVersioningApi {
    param ([string[]] $Arguments, [System.Collections.IDictionary] $InputObject, [switch] $AllowNotFound)

    $output = @(if ($PSBoundParameters.ContainsKey('InputObject')) {
        $InputObject | ConvertTo-Json -Depth 8 | & gh api @Arguments --input - 2>&1
    } else {
        & gh api @Arguments 2>&1
    })
    if ($LASTEXITCODE -ne 0) {
        if ($AllowNotFound -and ($output -join "`n") -cmatch 'HTTP 404') { return $null }
        throw "Lane versioning request failed: $($Arguments[0]). $($output -join "`n")"
    }
    if ($output.Count -gt 0) { return ($output -join "`n" | ConvertFrom-Json) }
}

function Get-LaneRef {
    param ([string] $Branch)

    $ref = Invoke-LaneVersioningApi -AllowNotFound @("repos/$repository/git/ref/heads/$([Uri]::EscapeDataString($Branch))")
    if ($null -eq $ref) { return $null }
    if ($ref.ref -cne "refs/heads/$Branch" -or $ref.object.type -cne 'commit' -or
        $ref.object.sha -cnotmatch '^[0-9a-f]{40}$') {
        throw "Unexpected commit reference for release lane '$Branch'."
    }
    return $ref.object.sha
}

function Get-LaneVersionsFile {
    param ([string] $Ref)

    $file = Invoke-LaneVersioningApi @("repos/$repository/contents/$versionsPath", '--method', 'GET', '-f', "ref=$Ref")
    if ($file.type -cne 'file' -or $file.encoding -cne 'base64') {
        throw "'$versionsPath' at '$Ref' is not a regular base64-encoded file."
    }
    [pscustomobject]@{
        blobSha = [string] $file.sha
        content = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String(($file.content -replace '\s', '')))
    }
}

function Get-RepairedContent {
    param ([string] $Content, [string] $Role, [int] $Sr, [string] $Band)

    $version = Get-MauiReleaseVersion -Content $Content
    if (!$version.stable) { return $null }

    $expected = Get-MauiReleaseVersionContent -Content $Content -ReleaseBand $Band -Sr $Sr -Role $Role
    # Repair only the stabilization flag; any other difference needs human review.
    $normalize = { param ($text) [Regex]::Replace($text, $stabilizationPattern, '${open}${close}') }
    if ((& $normalize $expected) -cne (& $normalize $Content)) {
        throw "'$versionsPath' differs from the canonical $Role configuration beyond StabilizePackageVersion; review it manually."
    }
    if ((Get-MauiReleaseVersion -Content $expected).stable) {
        throw "Canonical $Role configuration unexpectedly remains stabilized."
    }
    return $expected
}

function Sync-LaneRepair {
    param ([string] $Lane, [string] $Role, [int] $Sr, [string] $Band)

    $result = [ordered]@{ lane = $Lane; role = $Role; status = 'missing'; laneSha = $null; pullRequest = $null }
    $laneSha = Get-LaneRef $Lane
    if ($null -eq $laneSha) { return [pscustomobject]$result }
    $result.laneSha = $laneSha

    $head = "automation/lane-versioning/$Lane"
    $open = @(Invoke-LaneVersioningApi @(
        "repos/$repository/pulls", '--method', 'GET', '-f', 'state=open',
        '-f', "base=$Lane", '-f', "head=dotnet:$head", '-F', 'per_page=10'))
    $open = @($open | Where-Object { $null -ne $_ })
    if ($open.Count -gt 1) { throw "Multiple open lane-versioning PRs target '$Lane'." }

    $repaired = Get-RepairedContent -Content (Get-LaneVersionsFile $laneSha).content -Role $Role -Sr $Sr -Band $Band
    if ($null -eq $repaired) {
        $result.status = 'prerelease'
        if ($open.Count -eq 1) {
            $result.status = 'repaired-elsewhere'
            $result.pullRequest = $open[0].html_url
            if (!$PlanOnly) {
                $null = Invoke-LaneVersioningApi @("repos/$repository/issues/$($open[0].number)/comments", '--method', 'POST',
                    '-f', "body=``$Lane`` no longer stabilizes packages at $laneSha, so this repair is no longer needed.")
                $null = Invoke-LaneVersioningApi @("repos/$repository/pulls/$($open[0].number)", '--method', 'PATCH', '-f', 'state=closed')
                $null = Invoke-LaneVersioningApi -AllowNotFound @("repos/$repository/git/refs/heads/$head", '--method', 'DELETE')
            }
        }
        return [pscustomobject]$result
    }

    $result.status = 'stabilized'
    $headSha = Get-LaneRef $head
    if ($null -ne $headSha) {
        $comparison = Invoke-LaneVersioningApi @("repos/$repository/compare/$laneSha...$headSha")
        $current = $comparison.behind_by -eq 0 -and $comparison.ahead_by -eq 1 -and
            (Get-MauiReleaseVersion -Content (Get-LaneVersionsFile $headSha).content).stable -eq $false
        if ($current) {
            $result.status = 'repair-pending'
        } elseif ($open.Count -eq 1 -and $comparison.ahead_by -gt 1) {
            # Someone else pushed to the automation head; never overwrite their commits.
            throw "Lane-versioning PR $($open[0].html_url) has additional commits; update it manually."
        }
    }

    $title = "[Release automation] Restore prerelease package versions on $Lane"
    $body = @(
        "``$Lane`` sets ``StabilizePackageVersion`` to ``true`` in ``$versionsPath`` at $laneSha.",
        '',
        "Only ``release/*-srN`` branches are stabilized, at cut. On a $Role lane, stable versions make the signed nightlies publish stable packages only to isolated ``darc-pub-*`` feeds, so no ``ci.inflight`` nightly reaches the dogfood feed.",
        '',
        "This PR restores ``false``, as produced by the canonical $Role configuration in ``eng/scripts/MauiReleaseConfiguration.psm1``. It was created by ``eng/scripts/Sync-ReleaseLaneVersioning.ps1``, which never approves or merges. If the lane is fixed another way, the automation closes this PR."
    ) -join "`n"

    if (!$PlanOnly -and $result.status -cne 'repair-pending') {
        if ($null -eq $headSha) {
            $null = Invoke-LaneVersioningApi @("repos/$repository/git/refs", '--method', 'POST',
                '-f', "ref=refs/heads/$head", '-f', "sha=$laneSha")
        } else {
            # The head is automation-owned (at most one repair commit); restart it from the live lane.
            $null = Invoke-LaneVersioningApi @("repos/$repository/git/refs/heads/$head", '--method', 'PATCH',
                '-f', "sha=$laneSha", '-F', 'force=true')
        }
        $file = Get-LaneVersionsFile $head
        $null = Invoke-LaneVersioningApi @("repos/$repository/contents/$versionsPath", '--method', 'PUT') -InputObject @{
            message = "Restore prerelease package versions on $Lane"
            content = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($repaired))
            sha = $file.blobSha
            branch = $head
        }
        $result.status = 'repair-updated'
    }

    if ($open.Count -eq 1) {
        $result.pullRequest = $open[0].html_url
    } elseif (!$PlanOnly) {
        $created = Invoke-LaneVersioningApi @("repos/$repository/pulls", '--method', 'POST',
            '-f', "base=$Lane", '-f', "head=$head", '-f', "title=$title", '-f', "body=$body")
        $result.pullRequest = $created.html_url
        $result.status = 'repair-opened'
    }
    return [pscustomobject]$result
}

$roles = & (Join-Path $PSScriptRoot 'Get-ReleaseRolloverPlan.ps1') -StatePath $StatePath -ResolveStateOnly |
    ConvertFrom-Json
$state = Get-Content -LiteralPath $StatePath -Raw | ConvertFrom-Json
if ($roles.repository -cne "https://github.com/$repository.git") {
    throw 'Lane versioning repair requires the canonical repository.'
}

$lanes = @(@{ lane = $roles.inflightBranch; role = 'inflight'; sr = [int] $roles.currentSr + 1 })
if ($state.candidateNamingPolicy -ceq 'candidate') {
    $lanes = @(@{ lane = $roles.candidateBranch; role = 'candidate'; sr = [int] $roles.currentSr }) + $lanes
}

$results = foreach ($lane in $lanes) {
    Sync-LaneRepair -Lane $lane.lane -Role $lane.role -Sr $lane.sr -Band $roles.releaseBand
}
[ordered]@{ planOnly = [bool] $PlanOnly; stateSha256 = $roles.stateSha256; lanes = @($results) } | ConvertTo-Json -Depth 4
