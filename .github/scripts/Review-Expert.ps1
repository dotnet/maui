#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Trusted context, publication validation, and completion for /review expert-review.
.DESCRIPTION
    Never executes PR code. Analysis and GitHub publication run in separate jobs.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Gather', 'Snapshot', 'Prepare', 'Publish', 'Complete')]
    [string]$Stage,

    [Parameter(Mandatory = $true)]
    [ValidateRange(1, [int]::MaxValue)]
    [int]$PRNumber,

    [ValidatePattern('^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$')]
    [string]$Repository = 'dotnet/maui',

    [string]$Actor = $env:GITHUB_ACTOR,
    [string]$OutputDirectory,
    [string]$ContextDirectory,
    [string]$ResultDirectory,
    [string]$AgentOutputPath
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/shared/Copy-BoundedDiagnosticFile.ps1"

function Write-ExpertJson {
    param([string]$Path, [AllowNull()][object]$Value)

    $parent = Split-Path -Parent $Path
    [void][IO.Directory]::CreateDirectory($parent)
    $json = ConvertTo-Json -InputObject $Value -Depth 50
    [IO.File]::WriteAllText($Path, "$json`n", [Text.UTF8Encoding]::new($false))
}

function Get-ExpertPublicationBody {
    param([string]$Body)

    $script = @'
const fs = require("node:fs");
const log = message => process.stderr.write("[native-sanitizer] " + JSON.stringify(String(message)) + "\n");
global.core = { info: log, warning: log };
const { sanitizeContent } = require(process.argv[1]);
process.stdout.write(JSON.stringify(sanitizeContent(JSON.parse(fs.readFileSync(0, "utf8")).trim())));
'@
    $result = (ConvertTo-Json -InputObject $Body -Compress) |
        & node -e $script "$env:RUNNER_TEMP/gh-aw/actions/sanitize_content.cjs"
    if ($LASTEXITCODE -ne 0) { throw 'The pinned publication sanitizer failed.' }
    $value = ConvertFrom-Json -InputObject ($result -join "`n") -NoEnumerate
    if ($value -isnot [string] -or [string]::IsNullOrWhiteSpace($value)) {
        throw 'The pinned publication sanitizer returned an invalid body.'
    }
    return $value
}

function Read-ExpertJson {
    param([string]$Path, [long]$MaxBytes = 16MB)

    $item = Get-Item -LiteralPath $Path
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $item.Length -gt $MaxBytes) {
        throw 'Review input must be a bounded regular JSON file.'
    }
    return ,(ConvertFrom-Json -InputObject ([IO.File]::ReadAllText($item.FullName)) -AsHashtable -NoEnumerate)
}

function Copy-ExpertInput {
    param([string]$Source, [string]$Destination, [long]$MaxBytes)

    $copy = Copy-BoundedDiagnosticFile -Source $Source -Destination $Destination -MaxBytes $MaxBytes
    if ($copy.Truncated) { throw 'Review input exceeded its publication limit; truncated JSON is not evidence.' }
    return $Destination
}

function Invoke-ExpertGh {
    param([string[]]$Arguments, [AllowNull()][object]$Body)

    $stderr = [IO.Path]::GetTempFileName()
    try {
        for ($attempt = 1; $attempt -le 3; $attempt++) {
            $raw = if ($null -ne $Body) {
                (ConvertTo-Json -InputObject $Body -Depth 50 -Compress) |
                    & gh api @Arguments --input - 2>$stderr
            } else {
                & gh api @Arguments 2>$stderr
            }
            $exitCode = $LASTEXITCODE
            if ($exitCode -eq 0) { break }
            $diagnostic = [IO.File]::ReadAllText($stderr)
            $http = [regex]::Match($diagnostic, '\(HTTP ([0-9]{3})\)')
            $httpStatus = if ($http.Success) { [int]$http.Groups[1].Value } else { 0 }
            $transport = -not $httpStatus -and $diagnostic -match
                '(?i)dial tcp|TLS handshake timeout|i/o timeout|connection reset by peer|unexpected EOF'
            $category = if ($httpStatus) {
                "HTTP $httpStatus"
            } elseif ($transport) { 'network transport failure' } else { 'unclassified CLI failure' }
            # Never echo raw API/CLI diagnostics: they can contain credentials or PR-controlled text.
            $retryable = $httpStatus -in @(502, 503, 504) -or $transport
            if ($null -eq $Body -and $retryable -and $attempt -lt 3) {
                Write-Warning "GitHub evidence read failed ($category; exit $exitCode); retrying attempt $($attempt + 1)/3."
                Start-Sleep -Seconds (2 * $attempt)
                continue
            }
            throw "GitHub API collection/publication failed for $($Arguments[0]) ($category; exit $exitCode; attempt $attempt)."
        }
        $text = $raw -join "`n"
        if ([string]::IsNullOrWhiteSpace($text)) { throw 'GitHub returned no JSON evidence.' }
        return ,(ConvertFrom-Json -InputObject $text -AsHashtable -NoEnumerate)
    } finally {
        Remove-Item -LiteralPath $stderr -Force
    }
}

function Get-ExpertPages {
    param([string]$Endpoint)

    $items = [Collections.Generic.List[object]]::new()
    for ($page = 1; $page -le 31; $page++) {
        $separator = if ($Endpoint.Contains('?')) { '&' } else { '?' }
        $batch = Invoke-ExpertGh -Arguments @("$Endpoint${separator}per_page=100&page=$page")
        if ($batch -isnot [array]) { throw 'GitHub returned an invalid paginated evidence shape.' }
        if ($page -eq 31 -and $batch.Count) {
            throw 'Review evidence exceeded the pagination limit; earlier feedback must not be silently omitted.'
        }
        foreach ($item in $batch) { $items.Add($item) }
        if ($batch.Count -lt 100) { return ,$items.ToArray() }
    }
    throw 'Review evidence exceeded the pagination limit; earlier feedback must not be silently omitted.'
}

function Assert-ExpertPermission {
    param([string]$Login)

    if ($Login -notmatch '^[A-Za-z0-9][A-Za-z0-9-]*$') { throw 'A human review requester is required.' }
    $permission = Invoke-ExpertGh -Arguments @("repos/$Repository/collaborators/$Login/permission")
    if ($permission.permission -notin @('admin', 'maintain', 'write')) {
        throw 'The expert-review requester does not have current repository write access.'
    }
}

function Invoke-ExpertGit {
    param([string[]]$Arguments)

    $raw = & git --no-pager -c core.hooksPath=/dev/null `
        -c filter.lfs.required=false -c filter.lfs.smudge= -c filter.lfs.process= @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Pinned review git operation failed: $($Arguments[0])." }
    return ($raw -join "`n")
}

function Assert-ExpertPath {
    param([object]$Path)

    if ($Path -isnot [string] -or [string]::IsNullOrWhiteSpace($Path) -or
        $Path -match '[\x00-\x1f\x7f\\]' -or $Path.StartsWith('/') -or
        $Path -match '^[A-Za-z]:' -or @($Path.Split('/') | Where-Object { $_ -in @('', '.', '..') }).Count) {
        throw 'A finding or source path is not a contained repository-relative path.'
    }
}

function Get-ExpertContext {
    $context = Read-ExpertJson -Path (Join-Path $ContextDirectory 'context.json')
    if ($context.repository -cne $Repository -or $context.pr_number -ne $PRNumber -or
        $context.schema_version -ne 1) { throw 'Review context does not match the trusted request.' }
    foreach ($key in @('head_sha', 'base_sha', 'merge_base_sha', 'infrastructure_sha')) {
        if ($context[$key] -notmatch '^[0-9a-f]{40}$') { throw 'Review context contains an invalid pinned revision.' }
    }
    if ($env:GITHUB_SHA -and $context.infrastructure_sha -cne $env:GITHUB_SHA) {
        throw 'Review infrastructure does not match the workflow revision.'
    }
    return $context
}

function Test-ExpertRunTestsResult {
    # `/review run-tests` result comments are CI test tables (often 25-30 KB each, re-posted on every run). The
    # review doesn't compare CI outcomes, and on a long Autopilot loop they were ~90% of prior-feedback.json, which
    # the reviewer and every dimension worker re-read on each model call.
    param($Item)
    return $Item.user.type -ceq 'Bot' -and ([string]$Item.body).TrimStart().StartsWith('<!-- review-run-tests')
}

function Get-ExpertFeedback {
    # Keep what the review and the publication checks read. Full API objects repeat dozens of URLs per comment,
    # and each diff_hunk repeats the file from its hunk start, so a long-running PR's feedback outgrew the bound.
    $project = {
        param($Item)
        $entry = [ordered]@{
            user = [ordered]@{ id = $Item.user.id; login = $Item.user.login; type = $Item.user.type }
        }
        foreach ($field in @('id', 'body', 'state', 'author_association', 'commit_id', 'original_commit_id',
            'path', 'line', 'original_line', 'start_line', 'original_start_line', 'side', 'start_side',
            'diff_hunk', 'in_reply_to_id', 'pull_request_review_id', 'created_at', 'updated_at', 'submitted_at')) {
            if ($Item.ContainsKey($field)) { $entry[$field] = $Item[$field] }
        }
        # The hunk ends at the commented line; its last lines are the context that matters.
        if ($entry.diff_hunk) {
            $lines = ([string]$entry.diff_hunk) -split "`n"
            if ($lines.Count -gt 20) { $entry.diff_hunk = ($lines[0], '...') + $lines[-19..-1] -join "`n" }
        }
        $entry
    }
    return @{
        reviews = @(foreach ($item in (Get-ExpertPages "repos/$Repository/pulls/$PRNumber/reviews")) { & $project $item })
        inline = @(foreach ($item in (Get-ExpertPages "repos/$Repository/pulls/$PRNumber/comments")) { & $project $item })
        comments = @(foreach ($item in (Get-ExpertPages "repos/$Repository/issues/$PRNumber/comments")) {
            if (-not (Test-ExpertRunTestsResult $item)) { & $project $item }
        })
    }
}

function Get-ExpertSeverity {
    param([string]$Body)
    $match = [regex]::Match($Body, '^\s*\*\*\[(critical|major|moderate|minor)\]')
    if ($match.Success) { return $match.Groups[1].Value }
    return ''
}

function Test-ExpertBlocking {
    # Only these send a PR back for another MAUI Autopilot fix round; the final review before "ready" asks
    # for critical only. Moderate and minor findings are suggestions for the author.
    param([string]$Body, [bool]$CriticalOnly)
    $severity = Get-ExpertSeverity $Body
    return $severity -ceq 'critical' -or (-not $CriticalOnly -and $severity -ceq 'major')
}

function Get-ExpertDeclinedThreads {
    # Expert findings that a MAUI Autopilot fix round answered "Not changed" (with a reason) or left for a maintainer
    # to decide ("Needs a maintainer decision").
    param([object[]]$Inline)
    $replies = @{}
    foreach ($comment in $Inline) {
        if ($comment.in_reply_to_id -and $comment.user.login -ceq 'github-actions[bot]' -and
            ([string]$comment.body) -match 'MAUI Autopilot' -and
            ([string]$comment.body) -match "$([char]0x274C) (Not changed|Needs a maintainer decision)") {
            $replies[[string]$comment.in_reply_to_id] = $true
        }
    }
    return @(foreach ($comment in $Inline) {
        if (-not $comment.in_reply_to_id -and $comment.user.login -ceq 'github-actions[bot]' -and
            (Get-ExpertSeverity ([string]$comment.body)) -and $replies.ContainsKey([string]$comment.id)) {
            $line = if ($comment.line) { $comment.line } else { $comment.original_line }
            [pscustomobject]@{ id = $comment.id; path = [string]$comment.path; line = [int]$line }
        }
    })
}

function Find-ExpertDeclinedMatch {
    # A re-raised finding is usually reworded, so match the place: same file, within 10 lines. Critical
    # findings are always published.
    param([object]$Finding, [object[]]$Declined)
    if ((Get-ExpertSeverity ([string]$Finding.body)) -ceq 'critical') { return $null }
    return @($Declined | Where-Object {
        $_.path -ceq $Finding.path -and [Math]::Abs($_.line - [int]$Finding.line) -le 10
    }) | Select-Object -First 1
}

function Get-ExpertCarriedResults {
    # An Autopilot review that stopped part-way (for example at the per-run AI credits cap) keeps the dimension
    # results it finished. A retry on the same code reuses them instead of paying for them again.
    param([string]$Head, [string]$Base, [int[]]$Dimensions, [string]$Directory)

    $carried = @{}
    $since = [DateTime]::UtcNow.AddDays(-7).ToString('yyyy-MM-ddTHH:mm:ssZ')
    try {
        $runs = Invoke-ExpertGh -Arguments @("repos/$Repository/actions/workflows/copilot-review-expert.lock.yml/runs?event=workflow_dispatch&status=failure&per_page=100&created=%3E%3D$since")
    } catch {
        Write-Warning 'Earlier expert-review attempts could not be listed; reviewing every dimension.'
        return $carried
    }
    foreach ($run in @($runs.workflow_runs | Sort-Object { [string]$_.created_at } -Descending)) {
        $id = [long]$run.id
        if ($id -eq [long]$env:GITHUB_RUN_ID -or $run.head_branch -cne 'main') { continue }
        $download = Join-Path ([IO.Path]::GetTempPath()) "expert-carry-$id"
        Remove-Item -LiteralPath $download -Recurse -Force -ErrorAction SilentlyContinue
        & gh run download $id -R $Repository -n "expert-context-$id" -D (Join-Path $download 'context') 2>$null | Out-Null
        if ($LASTEXITCODE -ne 0) { continue }
        try {
            $earlier = Read-ExpertJson (Join-Path $download 'context/context.json') 1MB
        } catch { continue }
        if ($earlier.pr_number -ne $PRNumber -or $earlier.head_sha -cne $Head -or $earlier.base_sha -cne $Base) { continue }
        & gh run download $id -R $Repository -n "expert-results-$id" -D (Join-Path $download 'results') 2>$null | Out-Null
        if ($LASTEXITCODE -ne 0) { continue }
        foreach ($dimension in $Dimensions) {
            $file = Get-ChildItem -LiteralPath (Join-Path $download 'results') -Recurse -File -Filter "$dimension.json" |
                Where-Object { $_.Directory.Name -ceq 'dimensions' } | Select-Object -First 1
            if (-not $file -or $file.Length -gt 1MB) { continue }
            try { $worker = Read-ExpertJson $file.FullName 1MB } catch { continue }
            # Same contract the publisher enforces; only finished results are carried.
            if ($worker -isnot [Collections.IDictionary] -or
                (($worker.Keys | Sort-Object) -join ',') -cne 'complete,dimension,findings' -or
                $worker.dimension -ne $dimension -or $worker.complete -isnot [bool] -or -not $worker.complete -or
                $worker.findings -isnot [array]) { continue }
            [void][IO.Directory]::CreateDirectory($Directory)
            Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $Directory "$dimension.json")
            $carried[$dimension] = $id
        }
        Remove-Item -LiteralPath $download -Recurse -Force -ErrorAction SilentlyContinue
        # The newest matching attempt is the one the retry continues.
        break
    }
    return $carried
}

function Get-ExpertRequest {
    if (-not $env:GITHUB_EVENT_PATH) { throw 'A trusted GitHub event is required for request completion.' }
    if ($env:GITHUB_RUN_ATTEMPT -cne '1') { throw 'Use a fresh expert-review request, not a workflow rerun.' }
    $event = Read-ExpertJson -Path $env:GITHUB_EVENT_PATH
    if ($event.repository.full_name -cne $Repository -or
        $env:GITHUB_REF -cne "refs/heads/$($event.repository.default_branch)") {
        throw 'Expert-review infrastructure must run from the repository default branch.'
    }
    if ($env:GITHUB_EVENT_NAME -eq 'issue_comment') {
        if ($event.action -cne 'created' -or -not $event.issue.pull_request -or
            $event.issue.number -ne $PRNumber -or $event.comment.user.type -cne 'User' -or
            $event.comment.body -notmatch '^\s*/review\s+expert-review(?:er)?(?:-with-gate)?\s*$') {
            throw 'Not an exact newly created human expert-review PR command.'
        }
        $login = [string]$event.comment.user.login
    } elseif ($env:GITHUB_EVENT_NAME -eq 'workflow_dispatch') {
        if ([string]$event.inputs.pr_number -cne [string]$PRNumber) { throw 'Dispatch target does not match the request.' }
        $login = $env:GITHUB_ACTOR
        # maui-expert-autopilot rounds are dispatched by github-actions[bot] (only workflows in this
        # repository can) on behalf of the maintainer who started the loop.
        if ($login -ceq 'github-actions[bot]' -and $event.sender.type -ceq 'Bot') {
            $login = [string]$event.inputs.requested_by
        }
    } else {
        throw 'Unsupported expert-review event.'
    }
    Assert-ExpertPermission -Login $login
    return @{ event = $event; actor = $login }
}

function Get-ExpertDiscussionContent {
    param([Collections.IDictionary]$Feedback)

    $content = [ordered]@{}
    foreach ($surface in @('reviews', 'inline', 'comments')) {
        $content[$surface] = @(
            foreach ($item in ($Feedback[$surface] | Sort-Object -Property id)) {
                $entry = [ordered]@{
                    author_id = $item.user.id
                    author = $item.user.login
                    author_type = $item.user.type
                }
                foreach ($field in @('id', 'body', 'state', 'commit_id', 'original_commit_id',
                    'path', 'line', 'original_line', 'start_line', 'original_start_line',
                    'side', 'start_side', 'diff_hunk', 'in_reply_to_id', 'pull_request_review_id',
                    'created_at', 'updated_at', 'submitted_at')) {
                    $entry[$field] = $item[$field]
                }
                $entry
            }
        )
    }
    return $content
}

function Get-ExpertRunUrl {
    if (-not $env:GITHUB_RUN_ID -or $env:GITHUB_RUN_ID -notmatch '^[1-9][0-9]*$') {
        throw 'A trusted GitHub run identity is required.'
    }
    return "$env:GITHUB_SERVER_URL/$Repository/actions/runs/$env:GITHUB_RUN_ID"
}

function Get-ExpertFindings {
    param([object]$Value, [Collections.Generic.HashSet[string]]$Paths)

    if ($Value -isnot [array] -or $Value.Count -gt 17) { throw 'Findings must be a JSON array containing at most 17 entries.' }
    $result = [Collections.Generic.List[object]]::new()
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($finding in $Value) {
        if ($finding -isnot [Collections.IDictionary] -or
            (($finding.Keys | Sort-Object) -join ',') -cne 'body,line,path') {
            throw 'Every finding must contain exactly path, line, and body.'
        }
        Assert-ExpertPath $finding.path
        if (-not $Paths.Contains($finding.path) -or
            ($finding.line -isnot [long] -and $finding.line -isnot [int]) -or
            $finding.line -lt 1 -or $finding.line -gt [int]::MaxValue -or
            $finding.body -isnot [string] -or $finding.body.Length -gt 16000 -or
            $finding.body -cnotmatch '^\*\*\[(critical|major|moderate|minor)\]\s+[^*]+\*\*') {
            throw 'A finding has an invalid diff path, line, or severity/dimension body.'
        }
        if ($finding.body -match '^\*\*\[(?!major\])[^\]]+\]\s+Input and Path Correctness\*\*') {
            throw 'Input and Path Correctness findings must retain their major severity cap.'
        }
        # Undisclosed changes are major; a change the PR description already discloses is moderate at most.
        if ($finding.body -match '^\*\*\[critical\]\s+Behavioral Change Disclosure\*\*') {
            throw 'Behavioral Change Disclosure findings must not exceed their major severity cap.'
        }
        $entry = [ordered]@{ path = $finding.path; line = [int]$finding.line; body = $finding.body }
        $key = ConvertTo-Json -InputObject $entry -Compress
        if (-not $seen.Add($key)) { throw 'The expert output contains duplicate findings.' }
        $result.Add($entry)
    }
    return ,$result.ToArray()
}

function Test-ExpertJsonEqual {
    param([AllowNull()][object]$Left, [AllowNull()][object]$Right)

    if ($null -eq $Left -or $null -eq $Right) { return $null -eq $Left -and $null -eq $Right }
    if ($Left -is [Collections.IDictionary] -and $Right -is [Collections.IDictionary]) {
        if ($Left.PSBase.Count -ne $Right.PSBase.Count) { return $false }
        foreach ($key in $Left.Keys) {
            if (-not $Right.Contains($key) -or -not (Test-ExpertJsonEqual $Left[$key] $Right[$key])) { return $false }
        }
        return $true
    }
    if ($Left -is [array] -and $Right -is [array]) {
        if ($Left.Count -ne $Right.Count) { return $false }
        for ($i = 0; $i -lt $Left.Count; $i++) {
            if (-not (Test-ExpertJsonEqual $Left[$i] $Right[$i])) { return $false }
        }
        return $true
    }
    return $Left.GetType() -eq $Right.GetType() -and $Left -ceq $Right
}

function Get-ExpertDimensions {
    param([object]$Value)

    if ($Value -isnot [array] -or -not $Value.Count -or $Value.Count -gt 32) {
        throw 'The routed dimension list must be a nonempty bounded array.'
    }
    $ids = [Collections.Generic.HashSet[int]]::new()
    foreach ($id in $Value) {
        if (($id -isnot [long] -and $id -isnot [int]) -or $id -lt 1 -or $id -gt 32 -or -not $ids.Add($id)) {
            throw 'Routed dimensions must be distinct integers from 1 through 32.'
        }
    }
    foreach ($id in @(5, 6)) {
        if (-not $ids.Contains($id)) { throw 'An always-active expert dimension was omitted.' }
    }
    return $ids
}

function Get-ExpertDimensionNames {
    $rulebook = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../agents/maui-expert-reviewer.md'))
    $names = @{}
    foreach ($heading in [regex]::Matches($rulebook, '(?m)^### ([1-9][0-9]?)\. (.+?) `\[(?:critical|major|moderate|minor)\]`\r?$')) {
        $id = [int]$heading.Groups[1].Value
        if ($id -gt 32 -or $names.ContainsKey($id)) {
            throw 'The trusted expert rulebook contains an invalid or duplicate dimension heading.'
        }
        $names.Add($id, $heading.Groups[2].Value)
    }
    if ($names.Count -ne 32) { throw 'The trusted expert rulebook must name all 32 dimensions.' }
    return $names
}

function Get-ExpertExpectedDimensions {
    param([string[]]$Paths, [string]$Diff)

    $rulebook = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../agents/maui-expert-reviewer.md'))
    $start = $rulebook.IndexOf('## Dimension Routing', [StringComparison]::Ordinal)
    $end = $rulebook.IndexOf('## Review Workflow', [StringComparison]::Ordinal)
    if ($start -lt 0 -or $end -le $start) { throw 'Canonical dimension routing is missing.' }
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData(
        [Text.Encoding]::UTF8.GetBytes($rulebook.Substring($start, $end - $start)))).ToLowerInvariant()
    if ($hash -cne '9f3b4b896feb908ba5f0601be15413ef32d2b8ec87d4d98265c9a6f79aaa3b8a') {
        throw 'Canonical routing changed; update the trusted dimension mapping before reviewing.'
    }
    $rules = @(
        @{ pattern = '^src/Core/src/Layouts/'; ids = @(1, 2, 5) }
        @{ pattern = '^src/Core/src/Handlers/'; ids = @(3, 7, 4) }
        @{ pattern = '^src/Core/src/(PropertyMapper|CommandMapper)[^/]*\.cs$|^src/Core/src/MappingCustomizationSequence\.cs$'; ids = @(3) }
        @{ pattern = '^src/(Core|Controls)/tests/(.+/)?[^/]*Mapper[^/]*Tests\.cs$'; ids = @(3) }
        @{ pattern = '^src/Core/src/Platform/Android/'; ids = @(11, 8, 22) }
        @{ pattern = '^src/Core/src/Platform/iOS/'; ids = @(15, 2, 11, 23) }
        @{ pattern = '^src/Core/src/Platform/Windows/'; ids = @(14, 8, 24) }
        @{ pattern = '^src/Controls/src/Core/Handlers/Items/(Android/|[^/]+\.Android\.cs$)'; ids = @(20, 2, 11) }
        @{ pattern = '^src/Controls/src/Core/Handlers/Items/[^/]+\.Windows\.cs$'; ids = @(21, 14) }
        @{ pattern = '^src/Controls/src/Core/Handlers/Items2/'; ids = @(19, 1, 11) }
        @{ pattern = '^src/Controls/src/Core/Handlers/Items/(iOS/|[^/]+\.iOS\.cs$)'; ids = @(19) }
        @{ pattern = '^src/Controls/src/Core/Items/[^/]+\.cs$'; ids = @(21, 12, 6) }
        @{ pattern = '^src/Controls/src/Core/Handlers/(?!Items(?:2)?/)'; ids = @(3, 9, 10) }
        @{ pattern = '^src/Controls/src/Core/(.+/)?[^/]+\.Mapper\.cs$'; ids = @(3) }
        @{ pattern = '^src/Controls/src/Core/(Handlers/)?Shell/'; ids = @(25, 5, 6) }
        @{ pattern = '^src/Controls/src/Core/(View|Page|Layout|VisualElement|Element)/'; ids = @(7, 4, 12) }
        @{ pattern = '^src/Controls/src/Core/[^/]*Gesture[^/]*/'; ids = @(28, 5) }
        @{ pattern = '^src/Controls/src/Core/Image[^/]*/|^src/Core/src/ImageSources/'; ids = @(27, 2) }
        @{ pattern = '^src/Controls/src/Xaml/'; ids = @(26, 18) }
        @{ pattern = '^src/Controls/src/(BindingSourceGen|SourceGen)/'; ids = @(26, 18, 7) }
        @{ pattern = '^eng/|^src/Controls/src/Build\.Tasks/'; ids = @(29, 6) }
        @{ pattern = '^src/SingleProject/Resizetizer/src/'; ids = @(31, 29) }
        @{ pattern = '^src/Controls/src/Build\.Tasks/|^eng/(cake|scripts)/'; ids = @(31) }
        @{ pattern = '^src/Controls/src/Core/HybridWebView/|^src/Core/src/Handlers/HybridWebView/'; ids = @(31, 10) }
        @{ pattern = '^src/Core/src/Handlers/WebView/|^src/Controls/src/Core/WebView/'; ids = @(31, 5) }
        @{ pattern = '^src/Essentials/src/(FilePicker|MediaPicker|FileSystem)/'; ids = @(31) }
        @{ pattern = '^src/Essentials/src/(AppActions|Launcher|WebAuthenticator)/|^src/Controls/src/Core/AppLinkEntry\.cs$'; ids = @(31, 5) }
        @{ pattern = '^src/Controls/src/Core/Shell/(ShellUriHandler|ShellNavigationManager)\.cs$'; ids = @(31, 5) }
        @{ pattern = '^src/(Core|Controls|Essentials)/src/'; ids = @(32) }
        @{ pattern = '^src/Controls/tests/[^/]+/snapshots/.+\.(png|jpe?g)$'; ids = @(32, 6) }
    )
    $ids = [Collections.Generic.HashSet[int]]::new()
    foreach ($id in @(5, 6)) { [void]$ids.Add($id) }
    foreach ($path in $Paths) {
        foreach ($rule in $rules) {
            if ($path -match $rule.pattern) {
                foreach ($id in $rule.ids) { [void]$ids.Add($id) }
            }
        }
        if ($path -match 'PublicAPI\.(Shipped|Unshipped)\.txt$') { [void]$ids.Add(7) }
        if ($path -match '(^|/)Compatibility/') { [void]$ids.Add(12) }
        if ($path -match '\.cs$') { [void]$ids.Add(12) }
        if ($path -match 'AutomationProperties|SemanticProperties') {
            [void]$ids.Add(30); [void]$ids.Add(10)
        }
    }
    if ($Diff -match 'AutomationProperties|SemanticProperties') {
        [void]$ids.Add(30); [void]$ids.Add(10)
    }
    if ($Diff -match '\[ElementHandler\b|Reflection|Type\.GetType|Activator\.CreateInstance|RequiresDynamicCode|RequiresUnreferencedCode|DynamicallyAccessedMembers|FeatureGuard|UnconditionalSuppressMessage|IL[23]0[0-9]{2}') {
        [void]$ids.Add(18)
    }
    if ($Diff -match '(?i)default|DefaultValue|BindableProperty\.Create|(?m)^-(?!-).*\bpublic\b') {
        [void]$ids.Add(12)
    }
    if ($Diff -match '(?i)archive|extract|unzip|ArgumentList|ProcessStartInfo|Process\.Start|Start-Process|Join-Path|GetFullPath|Path\.(Combine|Join)|deserializ|ConvertFrom-Json|JsonSerializer|JsonConvert|Uri\b|deep.?link|credential|connection.?string|password|private.?key|access.?token|gh[pousr]_[A-Za-z0-9]{20}|github_pat_|AKIA[0-9A-Z]{16}') {
        [void]$ids.Add(31)
    }
    # Complexity Reduction: 300 or more added lines of shipped source (src/**/src/**, not tests or samples).
    $added = 0
    foreach ($file in [regex]::Split($Diff, '(?m)^(?=diff --git )')) {
        if ($file -notmatch '^diff --git a/\S+ b/(src/\S+?/src/\S+)' -or $Matches[1] -match '(?i)/(tests?|samples)/') { continue }
        $added += [regex]::Matches($file, '(?m)^\+(?!\+\+ )').Count
    }
    if ($added -ge 300) { [void]$ids.Add(16) }
    return ,@($ids | Sort-Object)
}

function Get-ExpertBlameRanges {
    param([string]$FileDiff, [int]$LineCount, [int]$Context = 15)

    # Merge-base lines each hunk modifies or removes (or the insertion point), with context.
    $ranges = [Collections.Generic.List[int[]]]::new()
    foreach ($hunk in [regex]::Matches($FileDiff, '(?m)^@@ -(\d+)(?:,(\d+))? \+')) {
        $start = [int]$hunk.Groups[1].Value
        $count = if ($hunk.Groups[2].Success) { [int]$hunk.Groups[2].Value } else { 1 }
        $last = if ($count -gt 0) { $start + $count - 1 } else { $start }
        $from = [Math]::Max(1, $start - $Context)
        $to = [Math]::Min($LineCount, $last + $Context)
        if ($from -le $to) { $ranges.Add(@($from, $to)) }
    }
    $merged = [Collections.Generic.List[int[]]]::new()
    foreach ($range in $ranges | Sort-Object { $_[0] }) {
        if ($merged.Count -and $range[0] -le $merged[$merged.Count - 1][1] + 1) {
            $merged[$merged.Count - 1][1] = [Math]::Max($merged[$merged.Count - 1][1], $range[1])
        } else {
            $merged.Add(@($range[0], $range[1]))
        }
    }
    return ,@($merged | ForEach-Object { "$($_[0]),$($_[1])" })
}

function Get-ExpertHistory {
    param([string[]]$Paths, [string]$MergeBase, [string]$Head, [Collections.Generic.List[string]]$Gaps)

    # Blame only the merge-base lines around each changed hunk: whole-file --line-porcelain blame of one
    # large file is megabytes, and every agent that reads it pays for it on each later request.
    $history = [Collections.Generic.List[object]]::new()
    $historyBytes = 0
    $limit = 256KB
    foreach ($path in $Paths | Select-Object -First 50) {
        $commits = Invoke-ExpertGit -Arguments @('log', '-15', '--format=%H %as %an: %s', $Head, '--', $path)
        $blame = ''
        $ranges = @()
        $exists = $true
        try { [void](Invoke-ExpertGit -Arguments @('cat-file', '-e', "${MergeBase}:$path")) } catch { $exists = $false }
        if ($exists) {
            $mode = Invoke-ExpertGit -Arguments @('ls-tree', '--format=%(objectmode)', $MergeBase, '--', $path)
            if ($mode -in @('100644', '100755')) {
                $lineCount = @((Invoke-ExpertGit -Arguments @('show', "${MergeBase}:$path")) -split "`n").Count
                $fileDiff = Invoke-ExpertGit -Arguments @('diff', '-U0', '--no-ext-diff', '--no-textconv', $MergeBase, $Head, '--', $path)
                $ranges = Get-ExpertBlameRanges -FileDiff $fileDiff -LineCount $lineCount
                if ($ranges.Count) {
                    $arguments = @('blame', '--porcelain')
                    foreach ($range in $ranges) { $arguments += @('-L', $range) }
                    $blame = Invoke-ExpertGit -Arguments ($arguments + @($MergeBase, '--', $path))
                }
            }
        }
        $bytes = [Text.Encoding]::UTF8.GetByteCount($commits) + [Text.Encoding]::UTF8.GetByteCount($blame)
        if ($blame -and $historyBytes + $bytes -gt $limit) {
            $Gaps.Add("Pinned history exceeded its $($limit / 1KB) KB bound; $path has commits but no precomputed blame.")
            $blame = ''
            $ranges = @()
            $bytes = [Text.Encoding]::UTF8.GetByteCount($commits)
        }
        if ($historyBytes + $bytes -gt $limit) {
            $Gaps.Add("Pinned history exceeded its $($limit / 1KB) KB bound; later files have no precomputed history.")
            break
        }
        $historyBytes += $bytes
        $history.Add([ordered]@{ path = $path; commits = $commits; blame_revision = $MergeBase; blame_ranges = $ranges; blame = $blame })
    }
    if ($Paths.Count -gt 50) { $Gaps.Add('Pinned history covers only the first 50 changed files.') }
    return ,$history.ToArray()
}

function Write-ExpertRulebookSlices {
    param([int[]]$Dimensions, [string]$Directory)

    # Each dimension worker needs the principles, its own CHECK rules and the exclusions, not all 32
    # dimensions plus the orchestrator's routing and workflow.
    $rulebook = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../agents/maui-expert-reviewer.md'))
    $first = $rulebook.IndexOf("`n### 1. ", [StringComparison]::Ordinal)
    $notFlag = $rulebook.IndexOf("`n## What NOT to Flag", [StringComparison]::Ordinal)
    $routing = $rulebook.IndexOf("`n## Dimension Routing", [StringComparison]::Ordinal)
    if ($first -lt 0 -or $notFlag -le $first -or $routing -le $notFlag) { throw 'The trusted rulebook layout changed.' }
    $preamble = $rulebook.Substring(0, $first + 1)
    $exclusions = $rulebook.Substring($notFlag + 1, $routing - $notFlag - 1)
    $sections = [regex]::Matches($rulebook.Substring(0, $notFlag + 1), '(?ms)^### ([1-9][0-9]?)\. .*?(?=^### |\z)')
    [void][IO.Directory]::CreateDirectory($Directory)
    foreach ($id in $Dimensions) {
        $section = @($sections | Where-Object { [int]$_.Groups[1].Value -eq $id })
        if ($section.Count -ne 1) { throw "The trusted rulebook has no section for dimension $id." }
        [IO.File]::WriteAllText((Join-Path $Directory "dimension-$id.md"),
            "$preamble`n$($section[0].Value.TrimEnd())`n`n$exclusions", [Text.UTF8Encoding]::new($false))
    }
}

function Get-ExpertUnfinishedDimensions {
    # The dimensions an incomplete review didn't finish, from its "Dimensions that didn't finish" line (the publication
    # sanitizer strips HTML comments, so it is visible): an empty array for a complete review, or $null when the review
    # assessed nothing or predates the line (the next review then covers everything).
    param([string]$Body)

    $incomplete = [regex]::Match($Body, 'Source assessment incomplete \((\d+)/(\d+) dimensions\)')
    # Complete, or every dimension finished and only the final check of potential findings didn't.
    if (-not $incomplete.Success -or $incomplete.Groups[1].Value -eq $incomplete.Groups[2].Value) { return ,@() }
    $line = [regex]::Match($Body, "(?m)^Dimensions that didn't finish \(the next Autopilot review runs them again\): (.*)$")
    if ([int]$incomplete.Groups[1].Value -eq 0 -or -not $line.Success) { return $null }
    return ,[int[]]@([regex]::Matches($line.Groups[1].Value, '(?:^|; )(\d+) ') | ForEach-Object { [int]$_.Groups[1].Value })
}

function Get-ExpertIncrementalScope {
    param([Collections.IDictionary]$Feedback, [string[]]$Paths, [string]$Head, [int[]]$FullDimensions)

    # An Autopilot re-review after a fix round re-runs only the dimensions that had findings in the previous
    # review and those the code changed since it routes to, on that change. The rest were clean on unchanged code.
    $command = '^\s*/review\s+autopilot\s*$'
    $starts = @(@($Feedback.comments | Where-Object {
        ($_.user.type -ceq 'User' -and [string]$_.body -match $command) -or
        ($_.user.login -ceq 'github-actions[bot]' -and ([string]$_.body).StartsWith("## MAUI Autopilot $([char]0x2014) Started"))
    }) | ForEach-Object { [string]$_.created_at } | Sort-Object)
    if (-not $starts.Count) { return $null }
    $loopStart = $starts[-1]
    $previous = @($Feedback.reviews | Where-Object {
        $_.user.login -ceq 'github-actions[bot]' -and ([string]$_.body).StartsWith('## Expert Review') -and
        [string]$_.submitted_at -gt $loopStart
    } | Sort-Object { [string]$_.submitted_at }) | Select-Object -Last 1
    if (-not $previous -or [string]$previous.commit_id -notmatch '^[0-9a-f]{40}$' -or $previous.commit_id -ceq $Head) { return $null }
    # A partly incomplete review keeps the re-review scoped: the dimensions it didn't finish run again.
    $unfinished = Get-ExpertUnfinishedDimensions ([string]$previous.body)
    if ($null -eq $unfinished) { return $null }
    $names = Get-ExpertDimensionNames
    $ids = @{}
    foreach ($id in $names.Keys) { $ids[$names[$id]] = $id }
    # Every dimension with a finding in the previous review: the fix round answered those. Earlier findings
    # were answered in earlier rounds and re-checked by the reviews since.
    $found = [Collections.Generic.HashSet[int]]::new()
    foreach ($comment in @($Feedback.inline | Where-Object {
        $_.user.login -ceq 'github-actions[bot]' -and $_.pull_request_review_id -eq $previous.id })) {
        $match = [regex]::Match([string]$comment.body, '^\*\*\[(?:critical|major|moderate|minor)\]\s+([^*]+?)\*\*')
        if ($match.Success -and $ids.ContainsKey($match.Groups[1].Value)) { [void]$found.Add($ids[$match.Groups[1].Value]) }
    }
    $count = [regex]::Match([string]$previous.body, '^## Expert Review\s+\S+\s+(\d+)')
    if ($count.Success -and [int]$count.Groups[1].Value -gt 0 -and -not $found.Count) { return $null }
    try {
        [void](Invoke-ExpertGit -Arguments @('fetch', '--no-tags', 'origin', $previous.commit_id))
        $delta = @((Invoke-ExpertGit -Arguments (@('diff', '--name-only', '-z', $previous.commit_id, $Head, '--') + $Paths)) -split "`0" |
            Where-Object { $_ })
        $deltaDiff = if ($delta.Count) {
            Invoke-ExpertGit -Arguments (@('diff', '--no-ext-diff', '--no-textconv', $previous.commit_id, $Head, '--') + $delta)
        } else { '' }
    } catch { return $null }
    $deltaDimensions = Get-ExpertExpectedDimensions -Paths $delta -Diff $deltaDiff
    $selected = [Collections.Generic.HashSet[int]]::new()
    foreach ($id in @(5, 6) + @($found) + @($deltaDimensions) + @($unfinished)) {
        if ($FullDimensions -contains $id) { [void]$selected.Add($id) }
    }
    if ($selected.Count -ge $FullDimensions.Count) { return $null }
    return [ordered]@{
        kind = 'incremental'
        previous_head = [string]$previous.commit_id
        dimensions = @($selected | Sort-Object)
        carried_dimensions = @($FullDimensions | Where-Object { -not $selected.Contains($_) })
        changed_paths = $delta
        delta_diff = $deltaDiff
    }
}

function Invoke-ExpertGather {
    if (-not $OutputDirectory) { throw 'Gather requires an output directory.' }
    if ($env:GITHUB_OUTPUT) { 'ready=false' >> $env:GITHUB_OUTPUT }
    Assert-ExpertPermission -Login $Actor
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    if (@(Get-ChildItem -LiteralPath $OutputDirectory -Force).Count) {
        throw 'Gather requires a new or empty frozen-context directory.'
    }
    $pr = Invoke-ExpertGh -Arguments @("repos/$Repository/pulls/$PRNumber")
    if ($pr.state -cne 'open' -or $pr.base.repo.full_name -cne $Repository) {
        throw 'Expert review requires an open PR in the requested repository.'
    }
    $head = [string]$pr.head.sha
    $base = [string]$pr.base.sha
    foreach ($sha in @($head, $base)) {
        if ($sha -notmatch '^[0-9a-f]{40}$') { throw 'GitHub did not return valid PR revisions.' }
    }
    $infrastructure = Invoke-ExpertGit -Arguments @('rev-parse', 'HEAD')
    if ($env:GITHUB_SHA -and $infrastructure -cne $env:GITHUB_SHA) {
        throw 'The collector checkout is not the trusted workflow revision.'
    }
    [void](Invoke-ExpertGit -Arguments @('fetch', '--no-tags', 'origin', $base, $head))
    $mergeBase = Invoke-ExpertGit -Arguments @('merge-base', $base, $head)
    $diff = Invoke-ExpertGit -Arguments @('diff', '--no-ext-diff', '--no-textconv', '--find-renames', $mergeBase, $head, '--')
    $paths = @((Invoke-ExpertGit -Arguments @('diff', '--name-only', '-z', $mergeBase, $head, '--')) -split "`0" |
        Where-Object { $_ })
    foreach ($path in $paths) { Assert-ExpertPath $path }
    $expectedDimensions = Get-ExpertExpectedDimensions -Paths $paths -Diff $diff
    Write-ExpertJson (Join-Path $OutputDirectory 'changed-paths.json') $paths
    [IO.File]::WriteAllText((Join-Path $OutputDirectory 'pr.diff'), $diff, [Text.UTF8Encoding]::new($false))
    $files = Get-ExpertPages "repos/$Repository/pulls/$PRNumber/files"
    $feedback = Get-ExpertFeedback
    Write-ExpertJson (Join-Path $OutputDirectory 'files.json') $files
    Write-ExpertJson (Join-Path $OutputDirectory 'prior-feedback.json') $feedback

    $gaps = [Collections.Generic.List[string]]::new()
    $history = Get-ExpertHistory -Paths $paths -MergeBase $mergeBase -Head $head -Gaps $gaps
    Write-ExpertJson (Join-Path $OutputDirectory 'history.json') $history
    $scope = if ($env:EXPERT_REVIEW_SCOPE -ceq 'incremental') {
        Get-ExpertIncrementalScope -Feedback $feedback -Paths $paths -Head $head -FullDimensions $expectedDimensions
    }
    if ($scope) {
        $expectedDimensions = $scope.dimensions
        [IO.File]::WriteAllText((Join-Path $OutputDirectory 'delta.diff'), [string]$scope.delta_diff, [Text.UTF8Encoding]::new($false))
        $scope.Remove('delta_diff')
    }
    Write-ExpertRulebookSlices -Dimensions $expectedDimensions -Directory (Join-Path $OutputDirectory 'rules')
    if ($files.Count -ne $paths.Count -or $files.Count -ne $pr.changed_files) {
        $gaps.Add('GitHub changed-file metadata is incomplete; use the full pinned git diff and source.')
    }
    $issues = [Collections.Generic.List[object]]::new()
    $pattern = '(?i)(?:fix(?:es|ed)?|close[sd]?|resolve[sd]?)\s+(?:' +
        [regex]::Escape("$env:GITHUB_SERVER_URL/$Repository/issues/") + '|#)([1-9][0-9]*)'
    $issueNumbers = @([regex]::Matches([string]$pr.body, $pattern) |
        ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique)
    foreach ($number in $issueNumbers | Select-Object -First 20) {
        $issue = Invoke-ExpertGh -Arguments @("repos/$Repository/issues/$number")
        $issues.Add(@{ number = $number; url = $issue.html_url; title = $issue.title; body = $issue.body })
    }
    if ($issueNumbers.Count -gt 20) { $gaps.Add('Linked-issue collection exceeded the bounded 20-issue limit.') }
    Write-ExpertJson (Join-Path $OutputDirectory 'narrative.json') @{
        title = $pr.title; body = $pr.body; author = $pr.user.login; issues = $issues.ToArray()
    }

    $implementationPaths = @($paths | Where-Object {
        $_ -match '\.(cs|xaml)$' -and $_ -notmatch '(?i)(Tests|TestCases|tests|snapshots|samples)/' -and
        $_ -notmatch '\.(Designer|g)\.cs$'
    })
    $riskDirectory = Join-Path $OutputDirectory 'regression-check'
    if ($implementationPaths.Count) {
        # It makes one or more sequential gh calls per recent PR touching each file, which can exceed the
        # collector step's 10-minute limit on long-lived files. Bound it so the review proceeds with a recorded gap.
        $riskArguments = @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'Find-RegressionRisks.ps1'),
            '-PRNumber', $PRNumber, '-Repo', $Repository, '-BaseBranch', $base,
            '-DiffFile', (Join-Path $OutputDirectory 'pr.diff'), '-StrictEvidence',
            '-ChangedPathsFile', (Join-Path $OutputDirectory 'changed-paths.json'), '-OutputDir', $riskDirectory)
        $riskProcess = Start-Process -FilePath 'pwsh' -ArgumentList $riskArguments -NoNewWindow -PassThru `
            -RedirectStandardOutput (Join-Path $OutputDirectory 'regression-collection.log') `
            -RedirectStandardError (Join-Path $OutputDirectory 'regression-collection.err.log')
        $null = $riskProcess.Handle
        $riskFinished = $riskProcess.WaitForExit(300000)
        if (-not $riskFinished) { $riskProcess.Kill($true); $riskProcess.WaitForExit() }
        if (-not $riskFinished) {
            $gaps.Add('Historical regression cross-reference exceeded its 5-minute bound; do not infer CLEAN from missing evidence.')
        } elseif ($riskProcess.ExitCode -ne 0) {
            $gaps.Add('Historical regression cross-reference failed; do not infer CLEAN from missing evidence.')
        } else {
            $risks = Read-ExpertJson (Join-Path $riskDirectory 'risks.json')
            if ($risks.pr_number -ne $PRNumber -or $risks.result -notin @('CLEAN', 'OVERLAP', 'REVERT')) {
                throw 'Regression cross-reference returned invalid evidence.'
            }
        }
    }
    $current = Invoke-ExpertGh -Arguments @("repos/$Repository/pulls/$PRNumber")
    Assert-ExpertPermission -Login $Actor
    if ($current.state -cne 'open' -or $current.head.sha -cne $head -or $current.base.sha -cne $base) {
        throw 'The PR changed during context collection; request a fresh expert review.'
    }
    $context = [ordered]@{
        schema_version = 1; repository = $Repository; pr_number = $PRNumber
        actor = $Actor; head_sha = $head; base_sha = $base; merge_base_sha = $mergeBase
        infrastructure_sha = $infrastructure; paths = $paths; gaps = $gaps.ToArray()
        expected_dimensions = $expectedDimensions
    }
    if ($scope) { $context.review_scope = $scope }
    if ($env:EXPERT_REVIEW_SCOPE -ceq 'final') { $context.final_review = $true }
    if ($env:EXPERT_REVIEW_SCOPE -ceq 'incremental') {
        $carried = Get-ExpertCarriedResults -Head $head -Base $base -Dimensions @($expectedDimensions) `
            -Directory (Join-Path $OutputDirectory 'resumed')
        if ($carried.Count) {
            $context.resumed_dimensions = @($carried.Keys | Sort-Object)
            $context.resumed_from_run = @($carried.Values)[0]
            Write-Host "Reusing $($carried.Count) finished dimension result(s) from expert-review run $($context.resumed_from_run)."
        }
    }
    Write-ExpertJson (Join-Path $OutputDirectory 'context.json') $context
    foreach ($file in Get-ChildItem -LiteralPath $OutputDirectory -File) {
        if ($file.Length -gt 16MB) { throw 'A context file exceeds the bounded review evidence limit.' }
    }
    if ($env:GITHUB_OUTPUT) {
        "head_sha=$head" >> $env:GITHUB_OUTPUT
        "base_sha=$base" >> $env:GITHUB_OUTPUT
        'ready=true' >> $env:GITHUB_OUTPUT
    }
    Write-Host "Gathered frozen expert-review context for PR #$PRNumber."
}

function Invoke-ExpertSnapshot {
    $context = Get-ExpertContext
    if (-not $OutputDirectory -or (Test-Path -LiteralPath $OutputDirectory)) {
        throw 'Snapshot requires a new isolated source directory.'
    }
    if ((Invoke-ExpertGit -Arguments @('rev-parse', 'HEAD')) -cne $context.infrastructure_sha) {
        throw 'The expert adapter checkout is not the trusted infrastructure revision.'
    }
    [void](Invoke-ExpertGit -Arguments @('fetch', '--no-tags', 'origin', $context.base_sha, $context.head_sha))
    if ((Invoke-ExpertGit -Arguments @('merge-base', $context.base_sha, $context.head_sha)) -cne $context.merge_base_sha) {
        throw 'The source snapshot does not match the frozen diff.'
    }
    [void](Invoke-ExpertGit -Arguments @('worktree', 'add', '--detach', $OutputDirectory, $context.head_sha))
    Write-ExpertJson (Join-Path $ContextDirectory 'source-location.json') @{
        path = [IO.Path]::GetFullPath($OutputDirectory)
        head_sha = $context.head_sha
    }
    Write-Host "Prepared isolated pinned source for PR #$PRNumber; no PR code was executed."
}

function Invoke-ExpertPrepare {
    if ($env:GITHUB_RUN_ATTEMPT -cne '1') { throw 'Earlier-attempt artifacts cannot authorize expert-review publication.' }
    $context = Get-ExpertContext
    Assert-ExpertPermission -Login $context.actor
    if (-not $OutputDirectory -or -not $ResultDirectory -or -not $AgentOutputPath) {
        throw 'Publication requires context, result, agent-output, and validation directories.'
    }
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    $imported = Join-Path $OutputDirectory 'imported'
    $output = Read-ExpertJson (Copy-ExpertInput $AgentOutputPath (Join-Path $imported 'agent-output.json') 4MB) 4MB
    $rawFindings = Read-ExpertJson (Copy-ExpertInput (Join-Path $ResultDirectory 'inline-findings.json') `
        (Join-Path $imported 'inline-findings.json') 512KB) 512KB
    $state = Read-ExpertJson (Copy-ExpertInput (Join-Path $ResultDirectory 'review-state.json') `
        (Join-Path $imported 'review-state.json') 1MB) 1MB
    if ($output.items -isnot [array] -or $output.items.Count -ne 1 -or
        $output.items[0].type -cne 'submit_pull_request_review' -or
        $output.items[0].event -cne 'COMMENT' -or
        $output.items[0].data -isnot [Collections.IDictionary]) {
        throw 'The expert agent must submit exactly one structured COMMENT review.'
    }
    $message = $output.items[0]
    foreach ($key in @('item_number', 'pull_request_number', 'target')) {
        if ($message.Contains($key) -and [string]$message[$key] -cne [string]$PRNumber) {
            throw 'Expert output selected an unexpected publication target.'
        }
    }
    foreach ($key in @('target_repo', 'target-repo', 'repo', 'repository')) {
        if ($message.Contains($key) -and $message[$key] -cne $Repository) {
            throw 'Expert output selected an unexpected publication repository.'
        }
    }
    if (-not (Test-ExpertJsonEqual $rawFindings $message.data.findings) -or
        -not (Test-ExpertJsonEqual $state $message.data.review_state)) {
        throw 'The staged output does not match the required persisted reviewer artifacts.'
    }
    if (($state.schema_version -isnot [long] -and $state.schema_version -isnot [int]) -or
        $state.schema_version -ne 1 -or $state.validation_complete -isnot [bool] -or
        $state.unplaced_findings -isnot [array] -or $state.unplaced_findings.Count -gt 17 -or
        $state.input_path_exceptions -isnot [array] -or $state.input_path_exceptions.Count -gt 2) {
        throw 'The reviewer completion metadata is invalid.'
    }
    $paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($path in $context.paths) { Assert-ExpertPath $path; [void]$paths.Add($path) }
    $findings = Get-ExpertFindings $rawFindings $paths
    $dimensions = Get-ExpertDimensions $state.activated_dimensions
    $expectedDimensions = Get-ExpertExpectedDimensions -Paths $context.paths `
        -Diff ([IO.File]::ReadAllText((Join-Path $ContextDirectory 'pr.diff')))
    $routed = @(Get-ExpertDimensions $context.expected_dimensions | Sort-Object)
    $incremental = $context.Contains('review_scope') -and $context.review_scope.kind -ceq 'incremental'
    # An incremental re-review routes a subset of the full routing; a full review routes exactly it.
    $routingValid = if ($incremental) { -not @($routed | Where-Object { $expectedDimensions -notcontains $_ }).Count }
        else { ($routed -join ',') -ceq ($expectedDimensions -join ',') }
    if (-not $routingValid -or (@($dimensions | Sort-Object) -join ',') -cne ($routed -join ',')) {
        throw 'Submitted dimensions do not match trusted frozen-path and conditional routing.'
    }
    $dimensionNames = Get-ExpertDimensionNames
    $gaps = [Collections.Generic.List[string]]::new()
    $limitations = [Collections.Generic.List[string]]::new()
    foreach ($gap in $context.gaps) { $limitations.Add([string]$gap) }
    $completed = 0
    $unfinished = [Collections.Generic.List[int]]::new()
    $candidates = @{}
    foreach ($id in $dimensions | Sort-Object) {
        $source = Join-Path $ResultDirectory "dimensions/$id.json"
        if (-not (Test-Path -LiteralPath $source)) {
            $gaps.Add("The $($dimensionNames[$id]) check did not return a saved result.")
            $unfinished.Add($id)
            continue
        }
        $worker = Read-ExpertJson (Copy-ExpertInput $source (Join-Path $imported "dimensions/$id.json") 1MB) 1MB
        if ($worker -isnot [Collections.IDictionary] -or
            (($worker.Keys | Sort-Object) -join ',') -cne 'complete,dimension,findings' -or
            ($worker.dimension -isnot [long] -and $worker.dimension -isnot [int]) -or
            $worker.dimension -ne $id -or $worker.complete -isnot [bool]) {
            throw 'An independent dimension artifact has an invalid identity or completion flag.'
        }
        $workerFindings = Get-ExpertFindings $worker.findings $paths
        for ($index = 0; $index -lt $workerFindings.Count; $index++) {
            $candidates.Add("${id}:$index", $workerFindings[$index])
        }
        if ($worker.complete) {
            $completed++
        } else {
            $gaps.Add("The $($dimensionNames[$id]) check did not finish.")
            $unfinished.Add($id)
        }
    }
    if ($state.candidate_dispositions -isnot [array] -or
        $state.candidate_dispositions.Count -ne $candidates.Keys.Count) {
        throw 'Every independent worker candidate requires a persisted disposition.'
    }
    $accounted = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($disposition in $state.candidate_dispositions) {
        if ($disposition -isnot [Collections.IDictionary] -or
            ($disposition.dimension -isnot [int] -and $disposition.dimension -isnot [long]) -or
            ($disposition.index -isnot [int] -and $disposition.index -isnot [long]) -or
            $disposition.decision -cnotin @('retain', 'reject') -or
            $disposition.reason -isnot [string] -or [string]::IsNullOrWhiteSpace($disposition.reason) -or
            $disposition.reason.Length -gt 2000) {
            throw 'A candidate disposition has an invalid identity, decision, or reason.'
        }
        $key = "$($disposition.dimension):$($disposition.index)"
        if (-not $candidates.ContainsKey($key) -or -not $accounted.Add($key)) {
            throw 'A worker candidate disposition is missing, duplicated, or invented.'
        }
        if ($disposition.decision -ceq 'retain') {
            $index = $disposition.finding_index
            if (($index -isnot [int] -and $index -isnot [long]) -or $index -lt 0 -or
                $index -ge $findings.Count -or $findings[$index].path -cne $candidates[$key].path -or
                $findings[$index].line -ne $candidates[$key].line) {
                throw 'A retained worker candidate must identify its persisted canonical finding.'
            }
        }
    }
    if (-not $state.validation_complete) { $gaps.Add('The final check of potential findings did not finish.') }
    $exceptionKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($exception in $state.input_path_exceptions) {
        if ($exception.kind -notin @('committed-credential', 'archive-path-escape') -or
            -not $exceptionKeys.Add($exception.kind) -or
            -not @($findings | Where-Object {
                $_.path -ceq $exception.path -and $_.line -eq $exception.line -and
                $_.body -cmatch '^\*\*\[major\]\s+Input and Path Correctness\*\*'
            }).Count) {
            throw 'The reviewer finding-limit exception is not a retained dimension-31 finding.'
        }
    }
    if ($findings.Count -gt 15 + $exceptionKeys.Count) { throw 'The canonical expert finding limit was exceeded.' }
    $unplaced = [Collections.Generic.List[string]]::new()
    foreach ($body in $state.unplaced_findings) {
        if ($body -isnot [string] -or [string]::IsNullOrWhiteSpace($body) -or $body.Length -gt 4000) {
            throw 'Unplaceable expert feedback must be a bounded nonempty string.'
        }
        $unplaced.Add($body)
    }
    if ($findings.Count + $unplaced.Count -gt 15 + $exceptionKeys.Count) {
        throw 'Placed and unplaceable findings together exceed the canonical expert finding limit.'
    }

    $runUrl = Get-ExpertRunUrl
    $current = Invoke-ExpertGh -Arguments @("repos/$Repository/pulls/$PRNumber")
    $status = if ($gaps.Count) { 'incomplete' } else { 'complete' }
    $receipt = [ordered]@{
        schema_version = 1; repository = $Repository; pr_number = $PRNumber
        run_id = $env:GITHUB_RUN_ID; run_url = $runUrl; head_sha = $context.head_sha
        base_sha = $context.base_sha
        status = $status; inline_comments = @(); withheld_findings = @(); review_body = ''
    }
    if ($current.state -cne 'open') { throw 'The target PR closed before expert-review publication.' }
    if ($current.head.sha -cne $context.head_sha -or $current.base.sha -cne $context.base_sha) {
        $receipt.status = 'stale'
        Write-Warning 'The code snapshot changed; no stale inline findings will be posted.'
        $output.items = @(@{ type = 'noop'; message = 'The PR snapshot changed; no comments were published.' })
    } else {
        $feedback = Get-ExpertFeedback
        $frozenFeedback = Read-ExpertJson (Join-Path $ContextDirectory 'prior-feedback.json')
        if (-not (Test-ExpertJsonEqual (Get-ExpertDiscussionContent $frozenFeedback) (Get-ExpertDiscussionContent $feedback))) {
            $limitations.Add('Discussion changed during the review; findings assess the frozen code and discussion available at review start.')
        }
        $files = Read-ExpertJson (Join-Path $ContextDirectory 'files.json')
        $lineMap = [Collections.Generic.Dictionary[string,Collections.Generic.HashSet[int]]]::new([StringComparer]::Ordinal)
        foreach ($file in $files) {
            $lines = [Collections.Generic.HashSet[int]]::new()
            $line = 0
            foreach ($patchLine in ([string]$file.patch -split "`n")) {
                if ($patchLine -match '^@@ -\d+(?:,\d+)? \+(\d+)(?:,\d+)? @@') {
                    $line = [int]$Matches[1]
                } elseif ($patchLine.StartsWith('+') -or $patchLine.StartsWith(' ')) {
                    [void]$lines.Add($line)
                    $line++
                }
            }
            $lineMap[$file.filename] = $lines
        }
        $findingCount = $findings.Count + $unplaced.Count
        # Findings that start with (or, when grouped, contain a line starting with) the Behavioral
        # Change Disclosure label are counted as breaking changes and located in the receipt.
        $breakingPattern = '(?m)^\*\*\[(?:critical|major|moderate|minor)\]\s+Behavioral Change Disclosure\*\*'
        $breakingLocations = [Collections.Generic.List[object]]::new()
        $breakingWithheld = @($unplaced | Where-Object { $_ -cmatch $breakingPattern }).Count
        $inline = [Collections.Generic.List[object]]::new()
        $repeated = [Collections.Generic.List[object]]::new()
        $declinedThreads = Get-ExpertDeclinedThreads @($feedback.inline)
        $skipped = [Collections.Generic.List[object]]::new()
        $criticalOnly = $context.Contains('final_review') -and $context.final_review -eq $true
        $blockingCount = @($unplaced | Where-Object { Test-ExpertBlocking ([string]$_) $criticalOnly }).Count
        foreach ($finding in $findings) {
            $declined = Find-ExpertDeclinedMatch $finding $declinedThreads
            if ($declined) {
                $skipped.Add($declined)
                continue
            }
            # MAUI Autopilot skips threads that carry the suggestion line.
            $publishBody = if (Test-ExpertBlocking ([string]$finding.body) $criticalOnly) { $blockingCount++; $finding.body }
                else { "$($finding.body)`n`n_Suggestion; doesn't block MAUI Autopilot._" }
            $expectedBody = Get-ExpertPublicationBody $publishBody
            $isBreaking = $finding.body -cmatch $breakingPattern
            $alreadyPosted = @($feedback.inline | Where-Object {
                $_.path -ceq $finding.path -and $_.line -eq $finding.line -and
                $_.commit_id -ceq $context.head_sha -and
                $_.side -ceq 'RIGHT' -and $_.body -ceq $expectedBody
            })
            if ($alreadyPosted.Count) {
                if ($isBreaking) { $breakingLocations.Add($finding) }
                $repeated.Add(@{ path = $finding.path; line = $finding.line; id = ($alreadyPosted | Select-Object -First 1).id })
                continue
            }
            if ($lineMap.ContainsKey($finding.path) -and $lineMap[$finding.path].Contains($finding.line)) {
                $inline.Add(@{
                    path = $finding.path; line = $finding.line
                    body = $expectedBody; canonical_body = $finding.body
                })
                if ($isBreaking) { $breakingLocations.Add($finding) }
            } else {
                $unplaced.Add("``$($finding.path):$($finding.line)`` - $($finding.body)")
                if ($isBreaking) { $breakingWithheld++ }
            }
        }
        $findingCount -= $skipped.Count
        $breakingCount = $breakingLocations.Count + $breakingWithheld
        $receipt.inline_comments = $inline.ToArray()
        $receipt.withheld_findings = $unplaced.ToArray()
        $receipt.coverage = "$completed/$($dimensions.Count)"
        $receipt.gaps = $gaps.ToArray()
        $receipt.limitations = $limitations.ToArray()
        if ($unplaced.Count) {
            Write-Warning "$($unplaced.Count) findings have no valid inline anchor; retained in the publication artifact, not posted elsewhere."
        }
        foreach ($gap in $gaps) { Write-Warning $gap }
        $items = [Collections.Generic.List[object]]::new()
        foreach ($finding in $inline) {
            $items.Add(@{
                type = 'create_pull_request_review_comment'
                path = $finding.path; line = $finding.line; body = $finding.body; side = 'RIGHT'
            })
        }
        $noun = if ($findingCount -eq 1) { 'finding' } else { 'findings' }
        $body = "## Expert Review $([char]0x2014) $findingCount $noun"
        if ($findingCount -eq 0) {
            # A clean re-review (for example in a maui-expert-autopilot loop) says so in words.
            $earlier = @($feedback.reviews | Where-Object {
                $_.user.login -ceq 'github-actions[bot]' -and ([string]$_.body).StartsWith('## Expert Review')
            })
            $body = if ($earlier.Count) { "## Expert Review $([char]0x2014) No more findings" } else { "## Expert Review $([char]0x2014) No findings" }
        }
        if ($findingCount) {
            $blockingNoun = if ($blockingCount -eq 0) { 'none blocking' } else { "$blockingCount blocking" }
            $body += " ($blockingNoun)"
        }
        if ($breakingCount) {
            $breakingNoun = if ($breakingCount -eq 1) { 'breaking change' } else { 'breaking changes' }
            $body += " $([char]0x00B7) $([char]0x26A0)$([char]0xFE0F) $breakingCount $breakingNoun"
        }
        $body += "`n`nReviewed commit [``$($context.head_sha.Substring(0, 7))``]($env:GITHUB_SERVER_URL/$Repository/commit/$($context.head_sha))."
        if ($breakingCount) {
            # Locations only: finding text stays in the inline comments and run artifacts.
            $body += "`n`n> [!WARNING]`n> Existing apps would look or behave differently without opting in. See the ``Behavioral Change Disclosure`` findings at:"
            foreach ($location in $breakingLocations) {
                $target = @($location.path -split '/' | ForEach-Object { [Uri]::EscapeDataString($_) }) -join '/'
                $label = if ($location.path -cmatch '^[A-Za-z0-9._/+-]+$') { "``$($location.path)``" } else { 'changed file' }
                $body += "`n> - [$label line $($location.line)]($env:GITHUB_SERVER_URL/$Repository/blob/$($context.head_sha)/$($target)?plain=1#L$($location.line))"
            }
            if ($breakingWithheld) {
                $more = if ($breakingLocations.Count) { 'more ' } else { '' }
                $body += "`n> - $breakingWithheld $($more)could not be attached inline; retained in [run artifacts]($runUrl)."
            }
        }
        if ($incremental) {
            $body += "`n`nRe-checked $($routed.Count) of $($routed.Count + @($context.review_scope.carried_dimensions).Count) dimensions: those with findings in the previous review and those the changes since ``$(([string]$context.review_scope.previous_head).Substring(0, 7))`` touch. The others found nothing there, on unchanged code."
        }
        if ($gaps.Count) {
            $body += "`n`nSource assessment incomplete ($completed/$($dimensions.Count) dimensions); finding count is partial."
            # An Autopilot re-review runs these again instead of falling back to a full review (Get-ExpertIncrementalScope).
            if ($completed -and $unfinished.Count) {
                $body += "`n`nDimensions that didn't finish (the next Autopilot review runs them again): " +
                    (@($unfinished | ForEach-Object { "$_ $($dimensionNames[$_])" }) -join '; ') + '.'
            }
        }
        if ($inline.Count) { $body += "`n`nSee inline comments for details." }
        if ($findingCount -gt $blockingCount) {
            $blockingRule = if ($criticalOnly) { 'critical findings' } else { 'critical and major findings' }
            $body += "`n`nOnly $blockingRule block MAUI Autopilot; the others are suggestions for the author."
        }
        if ($skipped.Count) {
            # Reworded repeats of findings a fix round already declined with a reason; a maintainer decides those.
            $body += "`n`nNot raised again, already answered in:"
            foreach ($d in @($skipped | Sort-Object id -Unique)) {
                $body += "`n- [``$($d.path):$($d.line)``]($env:GITHUB_SERVER_URL/$Repository/pull/$PRNumber#discussion_r$($d.id))"
            }
        }
        if ($findingCount -gt $inline.Count + $unplaced.Count) {
            # Name them, so a fix round (or a reader) knows which threads this count includes.
            $body += "`n`nStill reported, in earlier threads (not duplicated):"
            foreach ($r in $repeated) {
                $body += "`n- [``$($r.path):$($r.line)``]($env:GITHUB_SERVER_URL/$Repository/pull/$PRNumber#discussion_r$($r.id))"
            }
        }
        if ($unplaced.Count) {
            # Listed here so the author and MAUI Autopilot's fix round can act on them; the body is sanitized below.
            $body += "`n`n<details><summary>$($unplaced.Count) $(if ($unplaced.Count -eq 1) { 'finding' } else { 'findings' }) without an inline anchor</summary>`n"
            foreach ($text in $unplaced) {
                $item = ([string]$text).Trim() -replace '(\r?\n)+', ' '
                if ($item.Length -gt 3000) { $item = $item.Substring(0, 3000) + '...' }
                $body += "`n- $item"
            }
            $body += "`n`n</details>"
        }
        $receipt.review_body = Get-ExpertPublicationBody $body
        $receipt.finding_count = $findingCount
        $receipt.breaking_change_count = $breakingCount
        $receipt.blocking_count = $blockingCount
        $items.Add(@{ type = 'submit_pull_request_review'; event = 'COMMENT'; body = $receipt.review_body })
        $output.items = $items.ToArray()
    }
    Assert-ExpertPermission -Login $context.actor
    $latest = Invoke-ExpertGh -Arguments @("repos/$Repository/pulls/$PRNumber")
    if ($latest.state -cne 'open' -or $latest.head.sha -cne $current.head.sha -or
        $latest.base.sha -cne $current.base.sha) {
        throw 'The PR changed again during publication validation; request a fresh expert review.'
    }
    Write-ExpertJson (Join-Path $OutputDirectory 'publication.json') $receipt
    Write-ExpertJson $AgentOutputPath $output
    Write-Host "Validated inline-only publication: $($receipt.status); $($receipt.inline_comments.Count) new comments."
}

function Invoke-ExpertPublish {
    $context = Get-ExpertContext
    $path = Join-Path $ResultDirectory 'publication.json'
    $receipt = Read-ExpertJson $path 4MB
    if ($receipt.status -eq 'stale') { return }
    if ($receipt.repository -cne $Repository -or $receipt.pr_number -ne $PRNumber -or
        [string]$receipt.run_id -cne $env:GITHUB_RUN_ID -or $receipt.head_sha -cne $context.head_sha -or
        $receipt.base_sha -cne $context.base_sha -or $receipt.status -cnotin @('complete', 'incomplete') -or
        $receipt.inline_comments -isnot [array] -or $receipt.inline_comments.Count -gt 17 -or
        [string]::IsNullOrWhiteSpace($receipt.review_body) -or $receipt.Contains('posted_review_id')) {
        throw 'The atomic publication plan is invalid or has already been submitted.'
    }
    $comments = @(
        foreach ($finding in $receipt.inline_comments) {
            @{ path = $finding.path; line = $finding.line; side = 'RIGHT'; body = $finding.body }
        }
    )
    Assert-ExpertPermission -Login $context.actor
    $current = Invoke-ExpertGh -Arguments @("repos/$Repository/pulls/$PRNumber")
    if ($current.state -cne 'open' -or $current.head.sha -cne $context.head_sha -or
        $current.base.sha -cne $context.base_sha -or $current.locked) {
        throw 'The PR changed or became locked immediately before atomic expert publication.'
    }
    # One non-retried submission: GitHub rejects invalid anchors instead of falling back to prose.
    $posted = Invoke-ExpertGh -Arguments @("repos/$Repository/pulls/$PRNumber/reviews") -Body @{
        commit_id = $context.head_sha; event = 'COMMENT'
        body = $receipt.review_body; comments = $comments
    }
    if ($posted.id -isnot [long] -and $posted.id -isnot [int]) {
        throw 'GitHub did not return a publication identity; reconcile the mutation before any retry.'
    }
    $receipt.posted_review_id = $posted.id
    Write-ExpertJson $path $receipt
    $output = Read-ExpertJson $AgentOutputPath 4MB
    $output.items = @(@{ type = 'noop'; message = 'The trusted atomic expert review was submitted.' })
    Write-ExpertJson $AgentOutputPath $output
}

function Invoke-ExpertComplete {
    $request = Get-ExpertRequest
    $context = Get-ExpertContext
    $receipt = Read-ExpertJson (Join-Path $ResultDirectory 'publication.json') 4MB
    $runUrl = Get-ExpertRunUrl
    if ($receipt.repository -cne $Repository -or $receipt.pr_number -ne $PRNumber -or
        [string]$receipt.run_id -cne $env:GITHUB_RUN_ID -or $receipt.run_url -cne $runUrl -or
        $receipt.head_sha -cne $context.head_sha -or $receipt.status -cnotin @('complete', 'incomplete')) {
        Write-Host 'No publication receipt; leaving the command visible.'
        return
    }
    if ($receipt.inline_comments -isnot [array] -or $receipt.inline_comments.Count -gt 17) {
        throw 'The inline publication receipt is invalid.'
    }
    if ([string]::IsNullOrWhiteSpace($receipt.review_body)) { throw 'The review receipt body is missing.' }
    if ([string]$receipt.posted_review_id -notmatch '^[1-9][0-9]*$') {
        throw 'This run has no independently returned publication identity.'
    }
    $postedReview = Invoke-ExpertGh -Arguments @("repos/$Repository/pulls/$PRNumber/reviews/$($receipt.posted_review_id)")
    if ($postedReview.user.login -cne 'github-actions[bot]' -or
        $postedReview.commit_id -cne $context.head_sha -or $postedReview.state -cne 'COMMENTED' -or
        $postedReview.body -cne $receipt.review_body -or $postedReview.id -ne $receipt.posted_review_id) {
        throw 'GitHub has no matching completed expert-review receipt.'
    }
    # The review-scoped endpoint omits modern line/side fields.
    $comments = Get-ExpertPages "repos/$Repository/pulls/$PRNumber/comments"
    $comments = @($comments | Where-Object { $_.pull_request_review_id -eq $receipt.posted_review_id })
    if ($comments.Count -ne $receipt.inline_comments.Count) { throw 'The actual inline count differs from this run''s publication plan.' }
    foreach ($expected in $receipt.inline_comments) {
        $published = @($comments | Where-Object {
            $_.user.login -ceq 'github-actions[bot]' -and
            $_.commit_id -ceq $context.head_sha -and $_.path -ceq $expected.path -and
            $_.line -eq $expected.line -and $_.side -ceq 'RIGHT' -and $_.body -ceq $expected.body -and
            $_.pull_request_review_id -eq $receipt.posted_review_id
        })
        if (-not $published.Count) { throw 'GitHub has no matching published inline finding.' }
    }
    $pr = Invoke-ExpertGh -Arguments @("repos/$Repository/pulls/$PRNumber")
    if ($pr.state -cne 'open' -or $pr.head.sha -cne $context.head_sha -or $pr.base.sha -cne $context.base_sha) {
        Write-Host 'The PR advanced after publication; leaving the request visible.'
        return
    }
    if ($env:GITHUB_EVENT_NAME -ne 'issue_comment' -or $receipt.status -cne 'complete') { return }
    if ($request.event.comment.body -match '^\s*/review\s+expert-review(?:er)?-with-gate\s*$') {
        Write-Host 'Verified expert publication; the Gate trigger owns combined-command acknowledgement.'
        return
    }
    $comment = Invoke-ExpertGh -Arguments @("repos/$Repository/issues/comments/$($request.event.comment.id)")
    $apiUrl = if ($env:GITHUB_API_URL) { $env:GITHUB_API_URL } else { 'https://api.github.com' }
    if ($comment.issue_url -cne "$apiUrl/repos/$Repository/issues/$PRNumber" -or
        $comment.node_id -cne $request.event.comment.node_id -or
        $comment.user.login -cne $request.actor -or $comment.body -notmatch '^\s*/review\s+expert-review(?:er)?\s*$') {
        throw 'The command identity changed before completion.'
    }
    Assert-ExpertPermission -Login $request.actor
    $minimized = Invoke-ExpertGh -Arguments @('graphql') -Body @{
        query = 'mutation($id:ID!){minimizeComment(input:{subjectId:$id,classifier:RESOLVED}){minimizedComment{isMinimized}}}'
        variables = @{ id = $comment.node_id }
    }
    if ($minimized.errors -or $minimized.data.minimizeComment.minimizedComment.isMinimized -ne $true) {
        throw 'GitHub did not confirm command minimization.'
    }
    Write-Host 'Verified the expert-review receipt and inline publication, then minimized its command.'
}

switch ($Stage) {
    'Gather' { Invoke-ExpertGather }
    'Snapshot' { Invoke-ExpertSnapshot }
    'Prepare' { Invoke-ExpertPrepare }
    'Publish' { Invoke-ExpertPublish }
    'Complete' { Invoke-ExpertComplete }
}
