[CmdletBinding()]
param(
    # Correlation: the shared, pruned repository tree. WorkItem: one built app and its arguments.
    [Parameter(Mandatory)]
    [ValidateSet('Correlation', 'WorkItem')]
    [string] $Mode,
    [Parameter(Mandatory)]
    [ValidateSet('ios', 'catalyst')]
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
    [string] $PwshVersion = '7.5.4',
    [string] $RepoRoot = ''
)

# Stages the Helix payload for the opt-in `dotnet test` on Helix device-test lane.
# `dotnet test --no-build --device` evaluates the test project, so the shared payload is a pruned
# repository tree: tracked MSBuild/script files, the repository SDK with only this platform's
# workload pack and the MSBuild SDKs from global.json. Each work item carries one built app.
# tar archives keep the executable bits that Helix's zip payloads would lose.
# See eng/helix/devicetests/README.md.

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

if (!$RepoRoot) { $RepoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')) }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)

function Get-OutputPath([string] $ProjectPath) {
    $tfm = if ($Platform -eq 'ios') { "$TargetFramework-ios" } else { "$TargetFramework-maccatalyst" }
    return "artifacts/bin/$([IO.Path]::GetFileNameWithoutExtension($ProjectPath))/$Configuration/$tfm/$RuntimeIdentifier"
}

if ($Mode -eq 'WorkItem') {
    foreach ($required in @('Name', 'Project', 'ApplicationId', 'RuntimeIdentifier')) {
        if (!(Get-Variable $required -ValueOnly)) { throw "-$required is required for a work item." }
    }
    if ($Name -notmatch '^[A-Za-z0-9._-]+$') { throw "Invalid work item name '$Name'." }
    $outputPath = Get-OutputPath $Project
    $apps = @(Get-ChildItem -LiteralPath (Join-Path $RepoRoot $outputPath) -Filter '*.app' -Directory -ErrorAction SilentlyContinue)
    if ($apps.Count -ne 1) { throw "Expected one built app in $outputPath, found $($apps.Count)." }

    $item = Join-Path $OutputDirectory "workitems/$Name"
    if (Test-Path -LiteralPath $item) { Remove-Item -LiteralPath $item -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $item | Out-Null
    & tar -czf (Join-Path $item 'app.tar.gz') -C $RepoRoot "$outputPath/$($apps[0].Name)"
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'run.sh') -Destination $item
    $arguments = @(
        '-Platform', $Platform,
        '-Project', $Project,
        '-ApplicationId', $ApplicationId,
        '-RuntimeIdentifier', $RuntimeIdentifier,
        '-OutputPath', $outputPath,
        '-ApiVersion', $ApiVersion,
        '-Configuration', $Configuration,
        '-TargetFramework', $TargetFramework
    )
    if ($XcodeVersion) { $arguments += @('-XcodeVersion', $XcodeVersion) }
    if ($arguments | Where-Object { $_ -match '\s' }) { throw "Work item arguments cannot contain whitespace: $($arguments -join ' ')" }
    Set-Content -LiteralPath (Join-Path $item 'workitem.args') -Value ($arguments -join ' ')
    Write-Host "Work item ${Name}: $([math]::Round((Get-Item (Join-Path $item 'app.tar.gz')).Length / 1MB)) MB"
    return
}

$correlation = Join-Path $OutputDirectory 'correlation'
if (Test-Path -LiteralPath $correlation) { Remove-Item -LiteralPath $correlation -Recurse -Force }
New-Item -ItemType Directory -Force -Path $correlation | Out-Null
$files = [Collections.Generic.List[string]]::new()

# Tracked files that project evaluation and the device scripts read.
Push-Location $RepoRoot
try {
    $pattern = '(\.(props|targets|csproj|proj|projitems|shproj|json|config|ps1|psm1|sh|xml|plist|entitlements)$|(^|/)global\.json$|(^|/)NuGet\.config$)'
    & git ls-files | Where-Object { $_ -match $pattern } | ForEach-Object { $files.Add($_) }
}
finally { Pop-Location }

# The repository SDK without other platforms' workload packs.
$dotnet = Join-Path $RepoRoot '.dotnet'
foreach ($entry in Get-ChildItem -LiteralPath $dotnet -Force) {
    if ($entry.Name -in @('packs', 'templates', 'library-packs')) { continue }
    $files.Add(".dotnet/$($entry.Name)")
}
$packPrefix = if ($Platform -eq 'ios') { 'Microsoft.iOS.Sdk.' } else { 'Microsoft.MacCatalyst.Sdk.' }
$packs = @(Get-ChildItem -LiteralPath (Join-Path $dotnet 'packs') -Directory |
    Where-Object { $_.Name.StartsWith("$packPrefix$TargetFramework", [StringComparison]::OrdinalIgnoreCase) })
if (!$packs.Count) { throw "No $packPrefix$TargetFramework* workload pack in $dotnet/packs." }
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
    Copy-Item -LiteralPath $source -Destination (Join-Path $staging ".packages/$relative") -Recurse
}

$list = Join-Path $OutputDirectory 'files.txt'
[IO.File]::WriteAllLines($list, $files)
$archive = Join-Path $correlation 'maui.tar'
& tar -cf $archive -C $RepoRoot -T $list
if (Test-Path -LiteralPath (Join-Path $staging '.packages')) {
    & tar -rf $archive -C $staging '.packages'
}
& gzip -f $archive
Write-Host "Shared payload: $([math]::Round((Get-Item "$archive.gz").Length / 1MB)) MB ($($files.Count) entries)"

if ($PwshVersion) {
    $architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
    $url = "https://github.com/PowerShell/PowerShell/releases/download/v$PwshVersion/powershell-$PwshVersion-osx-$architecture.tar.gz"
    Invoke-WebRequest -Uri $url -OutFile (Join-Path $correlation 'pwsh.tar.gz') -MaximumRetryCount 3 -RetryIntervalSec 5
}
