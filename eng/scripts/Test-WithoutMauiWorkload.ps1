param(
    [Parameter(Mandatory)] [string] $DotNet,
    [Parameter(Mandatory)] [string] $TemplatePackage,
    [Parameter(Mandatory)] [string] $PackageDirectory,
    [Parameter(Mandatory)] [string] $PackageVersion,
    [Parameter(Mandatory)] [string] $NuGetConfig,
    [Parameter(Mandatory)] [string] $WorkingDirectory,
    [string] $LogDirectory,
    [ValidatePattern('\Anet12\.0(?:-(?:android|ios|maccatalyst|windows)(?:[0-9]+(?:\.[0-9]+)*)?)?\z')]
    [string[]] $TargetFramework,
    [ValidateSet('mauilib', 'maui', 'maui-blazor')] [string[]] $Templates = @('mauilib', 'maui', 'maui-blazor'),
    [ValidateSet('Debug', 'Release')] [string[]] $Configuration = @('Debug', 'Release')
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'MauiTemplateAssertions.ps1')
if (Test-Path -LiteralPath $WorkingDirectory) {
    throw "The test directory already exists: $WorkingDirectory"
}
$DotNet = (Resolve-Path -LiteralPath $DotNet).Path
$TemplatePackage = (Resolve-Path -LiteralPath $TemplatePackage).Path
$PackageDirectory = (Resolve-Path -LiteralPath $PackageDirectory).Path
$NuGetConfig = (Resolve-Path -LiteralPath $NuGetConfig).Path
New-Item -ItemType Directory -Path $WorkingDirectory | Out-Null
$WorkingDirectory = (Resolve-Path -LiteralPath $WorkingDirectory).Path
if (-not $LogDirectory) { $LogDirectory = $WorkingDirectory }
New-Item -ItemType Directory -Path $LogDirectory -Force | Out-Null
$LogDirectory = (Resolve-Path -LiteralPath $LogDirectory).Path
$env:DOTNET_ROOT = Split-Path -Parent $DotNet
$env:DOTNET_HOST_PATH = $DotNet
$env:DOTNET_MSBUILD_SDK_RESOLVER_CLI_DIR = $env:DOTNET_ROOT
$env:PATH = "$env:DOTNET_ROOT$([IO.Path]::PathSeparator)$env:PATH"
$env:DOTNET_CLI_HOME = Join-Path $WorkingDirectory 'home'
$env:NUGET_PACKAGES = Join-Path $WorkingDirectory 'packages'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $WorkingDirectory 'http-cache'
$env:NUGET_SCRATCH = Join-Path $WorkingDirectory 'scratch'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:MSBuildEnableWorkloadResolver = 'true'

function Invoke-DotNet {
    & $DotNet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE."
    }
}

$sdkVersion = (& $DotNet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $sdkVersion -notmatch '^(\d+\.\d+\.\d+)') {
    throw "Could not determine the SDK feature band: $sdkVersion"
}
$featureBand = [regex]::Escape($Matches[1])
$workloads = & $DotNet workload list
if ($LASTEXITCODE -ne 0) { throw 'Could not list installed workloads.' }
$workloads | Write-Host
if (($workloads -join "`n") -match "(?im)^\s*maui(?:-\S+)?\s+\S+/$featureBand(?:[-\s]|$)") {
    throw 'A MAUI workload is installed for the selected SDK feature band.'
}
if (-not $TargetFramework) {
    if ($IsWindows) {
        $TargetFramework = @('net12.0-android', 'net12.0-windows10.0.19041.0', 'net12.0-windows10.0.20348.0')
    }
    elseif ($IsMacOS) {
        $TargetFramework = @('net12.0-android', 'net12.0-ios', 'net12.0-maccatalyst')
    }
    else {
        $TargetFramework = @('net12.0-android')
    }
}

[xml] $config = Get-Content -LiteralPath $NuGetConfig -Raw
$sources = $config.configuration.packageSources
foreach ($entry in $sources.add) {
    $value = [Environment]::ExpandEnvironmentVariables($entry.GetAttribute('value'))
    if ($value -and -not [uri]::IsWellFormedUriString($value, [UriKind]::Absolute) -and -not [IO.Path]::IsPathRooted($value)) {
        $entry.SetAttribute('value', [IO.Path]::GetFullPath((Join-Path (Split-Path $NuGetConfig) $value)))
    }
}
$source = $config.CreateElement('add')
$source.SetAttribute('key', 'maui-test-artifacts')
$source.SetAttribute('value', $PackageDirectory)
[void] $sources.AppendChild($source)
$configPath = Join-Path $WorkingDirectory 'NuGet.config'
$config.Save($configPath)
Set-Content -LiteralPath (Join-Path $WorkingDirectory 'Directory.Build.props') -Value '<Project />'
Set-Content -LiteralPath (Join-Path $WorkingDirectory 'Directory.Build.targets') -Value '<Project />'
Set-Content -LiteralPath (Join-Path $WorkingDirectory 'global.json') -Value (
    @{ sdk = @{ version = $sdkVersion; rollForward = 'disable'; paths = @('$host$') } } | ConvertTo-Json -Depth 3
)

Push-Location $WorkingDirectory
try {
    Invoke-DotNet new install $TemplatePackage
    $results = @()
    foreach ($template in $Templates) {
        $packageIds = @('Microsoft.Maui.Controls')
        if ($template -eq 'maui-blazor') {
            $packageIds += 'Microsoft.AspNetCore.Components.WebView.Maui'
        }
        $frameworks = @($TargetFramework)
        if ($template -eq 'mauilib') { $frameworks = @('net12.0') + $frameworks }
        foreach ($framework in $frameworks) {
            $name = "$template-$framework"
            $directory = Join-Path $WorkingDirectory $name
            $newArguments = @('new', $template, '-n', 'WorkloadFreeApp', '-o', $directory)
            if ($template -eq 'maui') { $newArguments += '--no-restore' }
            Invoke-DotNet @newArguments
            $projects = @(Get-ChildItem -LiteralPath $directory -Filter '*.csproj')
            if ($projects.Count -ne 1) { throw "Expected one project for $name." }
            $project = $projects[0].FullName
            Assert-MauiTemplatePackageVersions -Project $project -PackageVersion $PackageVersion -PackageIds $packageIds
            foreach ($buildConfiguration in $Configuration) {
                $properties = @("-p:TargetFrameworks=$framework", "-p:Configuration=$buildConfiguration")
                if ($template -ne 'mauilib') {
                    if ($framework -like 'net12.0-ios*') {
                        $properties += '-p:RuntimeIdentifier=iossimulator-arm64'
                    }
                    elseif ($framework -like 'net12.0-maccatalyst*') {
                        $properties += '-p:RuntimeIdentifier=maccatalyst-arm64'
                    }
                }
                $log = Join-Path $LogDirectory "$name-$buildConfiguration.binlog"
                Write-Host "Building $template $framework $buildConfiguration without the MAUI workload."
                Invoke-DotNet build $project @properties --configfile $configPath --disable-build-servers "-bl:$log" '-v:minimal'
                $evaluated = & $DotNet msbuild $project @properties "-p:TargetFramework=$framework" `
                    '-getProperty:MauiWorkloadVersion,UsingMicrosoftMauiSdk,TargetPath' '-getItem:MissingWorkloadPack'
                if ($LASTEXITCODE -ne 0) { throw "Could not inspect $name $buildConfiguration." }
                $evaluated = ($evaluated | Out-String) | ConvertFrom-Json
                if ($evaluated.Properties.MauiWorkloadVersion -or $evaluated.Properties.UsingMicrosoftMauiSdk) {
                    throw "$name $buildConfiguration imported the MAUI workload SDK."
                }
                if (@($evaluated.Items.MissingWorkloadPack).Count -ne 0) {
                    throw "$name $buildConfiguration has missing workload packs."
                }
                if (-not (Test-Path -LiteralPath $evaluated.Properties.TargetPath)) {
                    throw "$name $buildConfiguration did not produce its assembly."
                }
                $results += [pscustomobject]@{
                    Template = $template
                    TargetFramework = $framework
                    Configuration = $buildConfiguration
                    Result = 'Passed'
                }
                $results | ConvertTo-Json -AsArray | Set-Content -LiteralPath (Join-Path $LogDirectory 'results.json')
            }
        }
    }
    $results | Format-Table | Out-Host
}
finally {
    Pop-Location
}
