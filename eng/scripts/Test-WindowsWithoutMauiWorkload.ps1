param(
    [Parameter(Mandatory)] [string] $DotNet,
    [Parameter(Mandatory)] [string] $TemplatePackage,
    [Parameter(Mandatory)] [string] $PackageDirectory,
    [Parameter(Mandatory)] [string] $PackageVersion,
    [Parameter(Mandatory)] [string] $NuGetConfig,
    [Parameter(Mandatory)] [string] $WorkingDirectory
)

$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $WorkingDirectory) {
    throw "The test directory already exists: $WorkingDirectory"
}
New-Item -ItemType Directory -Path $WorkingDirectory | Out-Null
$WorkingDirectory = (Resolve-Path -LiteralPath $WorkingDirectory).Path
$DotNet = (Resolve-Path -LiteralPath $DotNet).Path
$TemplatePackage = (Resolve-Path -LiteralPath $TemplatePackage).Path
$PackageDirectory = (Resolve-Path -LiteralPath $PackageDirectory).Path
$NuGetConfig = (Resolve-Path -LiteralPath $NuGetConfig).Path
$env:DOTNET_ROOT = Split-Path -Parent $DotNet
$env:DOTNET_HOST_PATH = $DotNet
$env:DOTNET_MSBUILD_SDK_RESOLVER_CLI_DIR = $env:DOTNET_ROOT
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$env:DOTNET_CLI_HOME = Join-Path $WorkingDirectory 'home'
$env:NUGET_PACKAGES = Join-Path $WorkingDirectory 'packages'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $WorkingDirectory 'http-cache'
$env:NUGET_SCRATCH = Join-Path $WorkingDirectory 'scratch'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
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
    throw "A MAUI workload is installed for SDK feature band $($Matches[0])."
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

Set-Content -LiteralPath (Join-Path $WorkingDirectory 'Directory.Build.props') -Value @'
<Project>
  <ItemGroup Condition="'$(WorkloadFreeExplicitXamlTest)' == 'true'">
    <MauiXaml Include="Platforms\Windows\NativePage.xaml" />
    <Page Include="Platforms\Windows\NativePage.xaml" />
  </ItemGroup>
</Project>
'@
Set-Content -LiteralPath (Join-Path $WorkingDirectory 'Directory.Build.targets') -Value '<Project />'
Set-Content -LiteralPath (Join-Path $WorkingDirectory 'global.json') -Value (
    @{ sdk = @{ version = $sdkVersion; rollForward = 'disable'; paths = @('$host$') } } | ConvertTo-Json -Depth 3
)

Push-Location $WorkingDirectory
try {
    Invoke-DotNet new install $TemplatePackage
    Invoke-DotNet new maui --framework net12.0 --no-restore -o App
    $project = Join-Path $WorkingDirectory 'App\App.csproj'
    $windowsFolder = Join-Path $WorkingDirectory 'App\Platforms\Windows'
    Set-Content -LiteralPath (Join-Path $windowsFolder 'NativePage.xaml') -Value @'
<Page
    x:Class="App.WinUI.NativePage"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <Grid x:Name="NativeGrid" />
</Page>
'@
    Set-Content -LiteralPath (Join-Path $windowsFolder 'NativePage.xaml.cs') -Value @'
namespace App.WinUI;

public sealed partial class NativePage : Microsoft.UI.Xaml.Controls.Page
{
    public NativePage()
    {
        InitializeComponent();
        _ = NativeGrid;
    }
}
'@
    $properties = @('-p:TargetFrameworks=net12.0-windows10.0.19041.0')
    $evaluated = & $DotNet msbuild $project @properties '-p:TargetFramework=net12.0-windows10.0.19041.0' '-getProperty:MauiVersion,MauiWorkloadVersion,UsingMicrosoftMauiSdk'
    if ($LASTEXITCODE -ne 0) { throw 'Could not inspect the generated project.' }
    $evaluated = ($evaluated | Out-String) | ConvertFrom-Json
    if ($evaluated.Properties.MauiWorkloadVersion -or $evaluated.Properties.UsingMicrosoftMauiSdk) {
        throw 'The generated project imported the MAUI workload SDK.'
    }
    if ($evaluated.Properties.MauiVersion -ne $PackageVersion) {
        throw "The generated project did not select the template package's MAUI version: $($evaluated.Properties.MauiVersion)"
    }
    $override = & $DotNet msbuild $project @properties '-p:TargetFramework=net12.0-windows10.0.19041.0' '-p:MauiVersion=1.2.3' '-getProperty:MauiVersion'
    if ($LASTEXITCODE -ne 0 -or ($override -join '').Trim() -ne '1.2.3') {
        throw 'An explicit MauiVersion did not override the template default.'
    }
    Invoke-DotNet build $project @properties --configfile $configPath '-v:quiet'
    $evaluated = & $DotNet msbuild $project @properties '-p:TargetFramework=net12.0-windows10.0.19041.0' '-getProperty:RuntimeIdentifier,DefaultAppHostRuntimeIdentifier,WindowsAppSDKSelfContained'
    if ($LASTEXITCODE -ne 0) { throw 'Could not inspect the built project.' }
    $evaluated = ($evaluated | Out-String) | ConvertFrom-Json
    if ($evaluated.Properties.RuntimeIdentifier -or -not $evaluated.Properties.DefaultAppHostRuntimeIdentifier -or $evaluated.Properties.WindowsAppSDKSelfContained -ne 'true') {
        throw 'The test did not build the default self-contained app without a RID.'
    }

    $explicitXaml = & $DotNet msbuild $project @properties `
        '-p:TargetFramework=net12.0-windows10.0.19041.0' `
        '-p:EnableDefaultItems=false' '-p:WorkloadFreeExplicitXamlTest=true' `
        '-getItem:Page,MauiXaml'
    if ($LASTEXITCODE -ne 0) { throw 'Could not inspect explicit XAML items.' }
    $explicitXaml = ($explicitXaml | Out-String) | ConvertFrom-Json
    if (@($explicitXaml.Items.Page).Count -ne 0 -or @($explicitXaml.Items.MauiXaml).Count -ne 1) {
        throw 'Explicit MAUI XAML was not removed from Windows Page items.'
    }

    $architectureCases = @(
        @{ Arguments = @('-p:Platform=AnyCPU', '-p:RuntimeIdentifier=win-arm64'); Expected = 'arm64' }
        @{ Arguments = @('-p:Platform=AnyCPU', '-p:RuntimeIdentifier=win-x86'); Expected = 'x86' }
        @{ Arguments = @('-p:Platform=AnyCPU', '-p:PlatformTarget=x86'); Expected = 'x86' }
        @{ Arguments = @('-p:Platform=x86', '-p:RuntimeIdentifier=win-x64'); Expected = 'x86' }
    )
    foreach ($case in $architectureCases) {
        $nativePlatform = & $DotNet msbuild $project @properties $case.Arguments `
            '-p:TargetFramework=net12.0-windows10.0.19041.0' `
            '-target:GetWindowsAppSDKNativePlatform' '-getProperty:NativePlatform'
        if ($LASTEXITCODE -ne 0 -or ($nativePlatform -join '').Trim() -ne $case.Expected) {
            throw "Wrong native architecture for $($case.Arguments -join ' '): $nativePlatform"
        }
    }

    $templates = @(
        @{ Name = 'maui-blazor'; Arguments = @() }
        @{ Name = 'maui-blazor-web'; Arguments = @() }
        @{ Name = 'mauilib'; Arguments = @() }
        @{ Name = 'maui-multiproject'; Arguments = @('--android', '--ios', '--macos', '--windows', '--avalonia') }
        @{ Name = 'maui-aspire-servicedefaults'; Arguments = @('--skipRestore') }
    )
    foreach ($template in $templates) {
        $templateDir = Join-Path $WorkingDirectory $template.Name
        $templateArgs = $template.Arguments
        Invoke-DotNet new $template.Name -o $templateDir @templateArgs
        $projects = @(Get-ChildItem $templateDir -Filter '*.csproj' -Recurse | Where-Object {
            ([xml] (Get-Content -LiteralPath $_.FullName -Raw)).SelectSingleNode("//PackageReference[@Include='Microsoft.Maui.Controls' or @Include='Microsoft.Maui.Core']")
        })
        if ($projects.Count -eq 0) {
            throw "No MAUI project was generated for $($template.Name)."
        }
        foreach ($templateProject in $projects) {
            $projectXml = [xml] (Get-Content -LiteralPath $templateProject.FullName -Raw)
            $version = $projectXml.SelectSingleNode('/Project/PropertyGroup/MauiVersion')
            if (-not $version -or $version.InnerText -ne $PackageVersion) {
                throw "The generated project $($templateProject.FullName) did not select MAUI version $PackageVersion."
            }
        }
    }
}
finally {
    Pop-Location
}
