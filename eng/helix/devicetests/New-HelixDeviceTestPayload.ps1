[CmdletBinding()]
param(
    # Correlation: the shared, pruned repository tree. WorkItem: one test project run and its arguments.
    # FullTree: Android's complete build tree (see README).
    [Parameter(Mandatory)]
    [ValidateSet('Correlation', 'WorkItem', 'FullTree')]
    [string] $Mode,
    [Parameter(Mandatory)]
    [ValidateSet('android', 'ios', 'catalyst', 'windows')]
    [string] $Platform,
    [Parameter(Mandatory)]
    [string] $OutputDirectory,
    [string] $Name = '',
    [string] $Project = '',
    [string] $ApplicationId = '',
    [string] $RuntimeIdentifier = '',
    [string] $Configuration = 'Release',
    [string] $TargetFramework = 'net12.0',
    [string] $ApiVersion = 'latest',
    [string] $XcodeVersion = '',
    # Passed through to Invoke-HelixDeviceTest.ps1; see its parameters for the encoding.
    [string] $BuildProperties = '',
    [string] $TestArguments = '',
    # Store the app once in the correlation payload instead of in the work item (several work
    # items running the same app, such as the Windows Controls category shards).
    [switch] $SharedApp,
    [string] $PwshVersion = '7.5.4',
    [string] $RepoRoot = ''
)

# Stages the Helix payload for the opt-in `dotnet test` on Helix device-test lane.
# `dotnet test --no-build --device` evaluates the test project, so the shared payload is a pruned
# repository tree: tracked MSBuild/script files, the repository SDK with only this platform's
# workload packs and the MSBuild SDKs from global.json. Apple and Windows work items carry one
# built app. Android needs its whole build tree (FullTree). tar archives keep the executable bits
# that Helix's zip payloads would lose. See eng/helix/devicetests/README.md.

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

if (!$RepoRoot) { $RepoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')) }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$correlation = Join-Path $OutputDirectory 'correlation'
New-Item -ItemType Directory -Force -Path $correlation | Out-Null

function Get-Tfm {
    switch ($Platform) {
        'ios' { "$TargetFramework-ios" }
        'catalyst' { "$TargetFramework-maccatalyst" }
        'android' { "$TargetFramework-android" }
        'windows' { "$TargetFramework-windows10.0.19041.0" }
    }
}

function Get-OutputPath([string] $ProjectPath) {
    return "artifacts/bin/$([IO.Path]::GetFileNameWithoutExtension($ProjectPath))/$Configuration/$(Get-Tfm)/$RuntimeIdentifier"
}

function Save-Pwsh {
    if (!$PwshVersion) { return }
    $architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
    $file, $asset = switch ($Platform) {
        'windows' { 'pwsh.zip', "PowerShell-$PwshVersion-win-x64.zip" }
        'android' { 'pwsh.tar.gz', "powershell-$PwshVersion-linux-x64.tar.gz" }
        default { 'pwsh.tar.gz', "powershell-$PwshVersion-osx-$architecture.tar.gz" }
    }
    Invoke-WebRequest -Uri "https://github.com/PowerShell/PowerShell/releases/download/v$PwshVersion/$asset" `
        -OutFile (Join-Path $correlation $file) -MaximumRetryCount 3 -RetryIntervalSec 5
}

function Get-PackFilter {
    # Workload packs each platform's `dotnet test --device` needs; other platforms' packs are dropped.
    switch ($Platform) {
        'ios' { '^Microsoft\.iOS\.Sdk\.' + [regex]::Escape($TargetFramework) }
        'catalyst' { '^Microsoft\.MacCatalyst\.Sdk\.' + [regex]::Escape($TargetFramework) }
        'windows' { '^Microsoft\.(NETCore|WindowsDesktop|AspNetCore)\.App\.Ref$' }
        'android' { '^Microsoft\.(Android\.|NETCore\.App\.Ref$|AspNetCore\.App\.Ref$|NET\.Runtime\.Mono(Targets|AOTCompiler))' }
    }
}

if ($Mode -eq 'WorkItem') {
    foreach ($required in @('Name', 'Project', 'ApplicationId', 'RuntimeIdentifier')) {
        if (!(Get-Variable $required -ValueOnly)) { throw "-$required is required for a work item." }
    }
    if ($Name -notmatch '^[A-Za-z0-9._-]+$') { throw "Invalid work item name '$Name'." }
    $item = Join-Path $OutputDirectory "workitems/$Name"
    if (Test-Path -LiteralPath $item) { Remove-Item -LiteralPath $item -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $item | Out-Null
    $arguments = @(
        '-Platform', $Platform,
        '-Project', $Project,
        '-ApplicationId', $ApplicationId,
        '-RuntimeIdentifier', $RuntimeIdentifier,
        '-ApiVersion', $ApiVersion,
        '-Configuration', $Configuration,
        '-TargetFramework', $TargetFramework
    )
    if ($Platform -ne 'android') {
        # Apple and Windows work items restore their built app into the shared tree.
        $outputPath = Get-OutputPath $Project
        $source = Join-Path $RepoRoot $outputPath
        $built = if ($Platform -eq 'windows') {
            @(Get-ChildItem -LiteralPath $source -Filter '*.exe' -File -ErrorAction SilentlyContinue)
        } else {
            @(Get-ChildItem -LiteralPath $source -Filter '*.app' -Directory -ErrorAction SilentlyContinue)
        }
        if ($built.Count -lt 1) { throw "No built app in $outputPath." }
        $archive = if ($SharedApp) {
            New-Item -ItemType Directory -Force -Path (Join-Path $correlation 'apps') | Out-Null
            Join-Path $correlation "apps/$([IO.Path]::GetFileNameWithoutExtension($Project)).tar.gz"
        } else {
            Join-Path $item 'app.tar.gz'
        }
        if (!(Test-Path -LiteralPath $archive)) {
            $content = if ($Platform -eq 'windows') { $outputPath } else { "$outputPath/$($built[0].Name)" }
            & tar -czf $archive -C $RepoRoot $content
        }
        $arguments += @('-OutputPath', $outputPath)
    }
    if ($XcodeVersion) { $arguments += @('-XcodeVersion', $XcodeVersion) }
    if ($BuildProperties) { $arguments += @('-BuildProperties', $BuildProperties) }
    if ($TestArguments) { $arguments += @('-TestArguments', $TestArguments) }
    if ($arguments | Where-Object { $_ -match '\s' }) { throw "Work item arguments cannot contain whitespace: $($arguments -join ' ')" }
    Set-Content -LiteralPath (Join-Path $item 'workitem.args') -Value ($arguments -join ' ')
    $entry = if ($Platform -eq 'windows') { 'run.cmd' } else { 'run.sh' }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $entry) -Destination $item
    Write-Host "Work item ${Name}: $($arguments -join ' ')"
    return
}

$packFilter = Get-PackFilter
$dotnet = Join-Path $RepoRoot '.dotnet'
$packs = @(Get-ChildItem -LiteralPath (Join-Path $dotnet 'packs') -Directory | Where-Object { $_.Name -match $packFilter })
if ($Platform -in @('ios', 'catalyst') -and !$packs.Count) { throw "No workload pack matching '$packFilter' in $dotnet/packs." }
Get-ChildItem -LiteralPath $correlation -Filter 'maui.tar*' -File | Remove-Item -Force
Get-ChildItem -LiteralPath $correlation -Filter 'pwsh.*' -File | Remove-Item -Force
$list = Join-Path $OutputDirectory 'files.txt'
$archive = Join-Path $correlation 'maui.tar'

if ($Mode -eq 'FullTree') {
    # Android: `dotnet test --device` runs the incremental packaging, signing and fast-deployment
    # targets (xUnit v3 needs the test assembly on disk, so the APK cannot embed it). Ship the whole
    # build tree at its build-time absolute path so those targets find everything up to date.
    $exclude = @(
        '.git', '.dotnet/packs', 'artifacts/log', 'artifacts/tmp',
        'src/Controls/tests/TestCases.*', 'src/Controls/samples', 'src/Templates', 'docs', 'Assets'
    )
    foreach ($directory in @('.dotnet', '.packages', 'android-sdk', 'artifacts/bin', 'artifacts/obj', 'src')) {
        $path = Join-Path $RepoRoot $directory
        if (Test-Path -LiteralPath $path) { Write-Host "$directory`t$(& du -sh $path | ForEach-Object { ($_ -split '\s+')[0] })" }
    }
    $tarArguments = @('-cf', $archive, '-C', $RepoRoot)
    foreach ($pattern in $exclude) { $tarArguments += "--exclude=./$pattern" }
    & tar @tarArguments .
    $packList = @($packs | ForEach-Object { ".dotnet/packs/$($_.Name)" })
    if ($packList.Count) {
        [IO.File]::WriteAllLines($list, $packList)
        & tar -rf $archive -C $RepoRoot -T $list
    }
    & gzip -f $archive
    Set-Content -LiteralPath (Join-Path $correlation 'root.txt') -Value $RepoRoot -NoNewline
    Write-Host "Android build tree: $([math]::Round((Get-Item "$archive.gz").Length / 1MB)) MB from $RepoRoot"
    # The Helix SDK zips a payload directory in memory, which fails above 2 GB, and the Helix client
    # refuses to unpack archives that large. Split the tree into store-only zips the SDK streams
    # from disk; run.sh joins the parts.
    Get-ChildItem -LiteralPath $OutputDirectory -Filter 'maui-tree*.zip' -File | Remove-Item -Force
    $parts = Join-Path $OutputDirectory 'parts'
    Remove-Item -LiteralPath $parts -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Path $parts | Out-Null
    & split -b 900m -d -a 2 "$archive.gz" (Join-Path $parts 'maui.tar.gz.part')
    Remove-Item -LiteralPath "$archive.gz" -Force
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    foreach ($part in Get-ChildItem -LiteralPath $parts -File) {
        $partDirectory = Join-Path $parts "dir-$($part.Name)"
        New-Item -ItemType Directory -Path $partDirectory | Out-Null
        Move-Item -LiteralPath $part.FullName -Destination $partDirectory
        $zip = Join-Path $OutputDirectory "maui-tree-$($part.Name.Substring($part.Name.Length - 2)).zip"
        [IO.Compression.ZipFile]::CreateFromDirectory($partDirectory, $zip, [IO.Compression.CompressionLevel]::NoCompression, $false)
        Write-Host "$([IO.Path]::GetFileName($zip)): $([math]::Round((Get-Item $zip).Length / 1MB)) MB"
    }
    Remove-Item -LiteralPath $parts -Recurse -Force
    Save-Pwsh
    return
}

$files = [Collections.Generic.List[string]]::new()
# Tracked files that project evaluation and the device scripts read.
Push-Location $RepoRoot
try {
    $pattern = '(\.(props|targets|csproj|proj|projitems|shproj|json|config|ps1|psm1|sh|cmd|xml|plist|entitlements)$|(^|/)global\.json$|(^|/)NuGet\.config$)'
    & git ls-files | Where-Object { $_ -match $pattern } | ForEach-Object { $files.Add($_) }
}
finally { Pop-Location }

# The repository SDK without other platforms' workload packs.
foreach ($entry in Get-ChildItem -LiteralPath $dotnet -Force) {
    if ($entry.Name -in @('packs', 'templates', 'library-packs')) { continue }
    $files.Add(".dotnet/$($entry.Name)")
}
$packs | ForEach-Object { $files.Add(".dotnet/packs/$($_.Name)") }

# MSBuild SDKs from global.json, in a repository-local NuGet cache.
$nugetRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget/packages' }
$sdks = (Get-Content -LiteralPath (Join-Path $RepoRoot 'global.json') -Raw | ConvertFrom-Json).'msbuild-sdks'
$staging = Join-Path $OutputDirectory 'packages'
foreach ($sdk in $sdks.PSObject.Properties) {
    $relative = "$($sdk.Name.ToLowerInvariant())/$($sdk.Value)"
    $source = Join-Path $nugetRoot $relative
    if (!(Test-Path -LiteralPath $source)) {
        if ($sdk.Name -eq 'Microsoft.DotNet.Arcade.Sdk') { throw "The Arcade SDK that test project evaluation imports is not restored in $nugetRoot." }
        Write-Host "MSBuild SDK $($sdk.Name) $($sdk.Value) is not restored; the tests do not need it."
        continue
    }
    New-Item -ItemType Directory -Force -Path (Join-Path $staging ".packages/$($sdk.Name.ToLowerInvariant())") | Out-Null
    Copy-Item -LiteralPath $source -Destination (Join-Path $staging ".packages/$relative") -Recurse -Force
}

[IO.File]::WriteAllLines($list, $files)
& tar -cf $archive -C $RepoRoot -T $list
if (Test-Path -LiteralPath (Join-Path $staging '.packages')) {
    & tar -rf $archive -C $staging '.packages'
}
& tar -czf "$archive.gz" "@$archive"
Remove-Item -LiteralPath $archive
Write-Host "Shared payload: $([math]::Round((Get-Item "$archive.gz").Length / 1MB)) MB ($($files.Count) entries)"
Save-Pwsh
