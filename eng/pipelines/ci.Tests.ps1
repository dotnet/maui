#Requires -Modules Pester

Describe 'CI provisioning' {
  BeforeAll {
    $provision = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot 'common/provision.yml') -Raw
    $unitStage = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot 'arcade/stage-unit-tests.yml') -Raw
  }

  Describe 'SDK alignment' {
    BeforeAll {
      [xml]$buildProps = Get-Content -LiteralPath (
        Join-Path $PSScriptRoot '../../Directory.Build.props') -Raw
      [xml]$versions = Get-Content -LiteralPath (
        Join-Path $PSScriptRoot '../Versions.props') -Raw
      [xml]$versionDetails = Get-Content -LiteralPath (
        Join-Path $PSScriptRoot '../Version.Details.xml') -Raw
      $globalJson = Get-Content -LiteralPath (
        Join-Path $PSScriptRoot '../../global.json') -Raw | ConvertFrom-Json
    }

    It 'keeps the bootstrap, workload provisioning, and provenance SDK pins aligned' {
      $sdkVersion = $versions.SelectSingleNode(
        '/Project/PropertyGroup/MicrosoftNETSdkPackageVersion').InnerText
      $globalJson.tools.dotnet | Should -Be $sdkVersion
      $versionDetails.SelectSingleNode(
        "/Dependencies/ProductDependencies/Dependency[@Name='Microsoft.NET.Sdk']").Version |
        Should -Be $sdkVersion
    }

    It 'aligns <Platform> target frameworks with the selected Apple SDK' -TestCases @(
      @{ Platform = 'Ios'; SdkAlias = 'MicrosoftiOSSdkPackageVersion' }
      @{ Platform = 'Tvos'; SdkAlias = 'MicrosofttvOSSdkPackageVersion' }
      @{ Platform = 'MacCatalyst'; SdkAlias = 'MicrosoftMacCatalystSdkPackageVersion' }
      @{ Platform = 'Macos'; SdkAlias = 'MicrosoftmacOSSdkPackageVersion' }
    ) {
      param($Platform, $SdkAlias)

      $reference = $versions.SelectSingleNode("/Project/PropertyGroup/$SdkAlias").InnerText
      $referenceMatch = [regex]::Match($reference, '^\$\((?<property>[A-Za-z0-9_]+)\)$')
      $referenceMatch.Success | Should -BeTrue
      $sdkProperty = $referenceMatch.Groups['property'].Value
      $sdkVersion = $versions.SelectSingleNode("/Project/PropertyGroup/$sdkProperty").InnerText
      [version]$version = ($sdkVersion -split '-')[0]
      $platformVersion = "$($version.Major).$($version.Minor)"

      $buildProps.SelectSingleNode(
        "/Project/PropertyGroup/${Platform}TargetFrameworkVersionSdkDefault").InnerText |
        Should -Be $platformVersion
      $buildProps.SelectSingleNode(
        "/Project/PropertyGroup/${Platform}TargetFrameworkVersion").InnerText |
        Should -Be $platformVersion
    }
  }

  It 'fails before simulator setup when the required Xcode is missing' {
    $missingXcodeMatch = [regex]::Match(
      $provision,
      '(?s)if \[\[ -z "\$XCODE_PATH" \]\]; then.*?\r?\n      fi')

    $missingXcodeMatch.Success | Should -BeTrue
    $missingXcodeMatch.Value | Should -Match 'task\.logissue type=error'
    $missingXcodeMatch.Value | Should -Match 'Update the macOS agent image'
    $missingXcodeMatch.Value | Should -Match '(?m)^\s*exit 1\r?$'
    $missingXcodeMatch.Value | Should -Not -Match 'LATEST_XCODE'
  }

  It 'executes all previously submitted unit projects directly with Hot Reload enabled' {
    $projects = [regex]::Match($unitStage, '(?s)  projects:\r?\n(.*?)\r?\n  windowsProjects:').Groups[1].Value
    @([regex]::Matches($projects, '(?m)^  - src/.*\.csproj\r?$')).Count | Should -Be 14
    $windowsProjects = [regex]::Match($unitStage, '(?s)  windowsProjects:\r?\n(.*?)\r?\nstages:').Groups[1].Value
    @([regex]::Matches($windowsProjects, '(?m)^  - src/.*\.csproj\r?$')).Count | Should -Be 2
    $unitStage | Should -Match 'VisualTestUtils.MagickNet.Tests.csproj'
    $unitStage | Should -Match 'BlazorWebView.Windows.UnitTests.csproj'
    $windowsProjects | Should -Match 'Controls.Windows.UnitTests.csproj'
    $unitStage | Should -Match 'src/TestUtils/tests/UITest.NUnit.Tests/UITest.NUnit.Tests.csproj'
    $unitStage | Should -Match 'src/TestUtils/tests/TestUtils.UnitTests/TestUtils.UnitTests.csproj'
    $unitStage | Should -Match 'buildConfigurations: \[ Debug, Release \]'
    $unitStage | Should -Match 'DOTNET_MODIFIABLE_ASSEMBLIES: debug'
    $unitStage | Should -Match 'command: test'
    $unitStage | Should -Match 'failTaskOnMissingResultsFile: true'
    $unitStage | Should -Not -Match 'Helix|XHarness|--logger'
  }

  It 'bounds each unit-test invocation and collects hang diagnostics in its published results directory' {
    $testSteps = [regex]::Matches($unitStage,
      '(?ms)^\s+- template: /eng/pipelines/common/run-dotnet-preview.yml@self\r?\n.*?(?=^\s+- (?:pwsh|template):|\z)')
    $testSteps.Count | Should -Be 2
    foreach ($step in $testSteps) {
      $step.Value | Should -Match '--hangdump --hangdump-timeout 10m --hangdump-type Mini'
      $step.Value | Should -Match '-p:EnableUnitTestHangDump=true'
      $step.Value | Should -Match 'timeoutInMinutes: 30'
      $step.Value | Should -Match 'condition: succeededOrFailed\(\)'
      $step.Value | Should -Match '--results-directory "\$\(Build.ArtifactStagingDirectory\)/tests/\$\(System.JobId\)/\$\(System.JobAttempt\)/'
    }
    $unitStage | Should -Match '(?s)condition: always\(\).*?displayName: Publish results and hang dumps.*?targetPath: \$\(Build.ArtifactStagingDirectory\)/tests/\$\(System.JobId\)/\$\(System.JobAttempt\)'

    $dotnetStep = Get-Content -Raw -LiteralPath (
      Join-Path $PSScriptRoot 'common/run-dotnet-preview.yml')
    $dotnetStep | Should -Match '(?m)^    timeoutInMinutes: 0$'
    $dotnetStep | Should -Match ([regex]::Escape('timeoutInMinutes: ${{ parameters.timeoutInMinutes }}'))
  }

  It 'makes HangDump opt-in for MTP projects and aligns its version with the platform' {
    [xml]$targets = Get-Content -Raw -LiteralPath (
      Join-Path $PSScriptRoot '../../Directory.Build.targets')
    $reference = $targets.SelectSingleNode(
      "/Project/ItemGroup/PackageReference[@Include='Microsoft.Testing.Extensions.HangDump']")
    $reference | Should -Not -BeNullOrEmpty
    $reference.Version | Should -Be '$(MicrosoftTestingPlatformVersion)'
    $reference.ParentNode.Condition | Should -Be "'`$(UseMicrosoftTestingPlatformRunner)' == 'true'"
    $reference.Condition | Should -Match ([regex]::Escape("'`$(EnableUnitTestHangDump)' == 'true'"))
    $reference.Condition | Should -Match "WithMetadataValue\('Identity', 'Microsoft.Testing.Extensions.HangDump'\)"
  }

  It 'uses the emulator-capable Android execution pool rather than a build-only image' {
    $devicePipeline = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot 'ci-device-tests.yml') -Raw
    $uiPipeline = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot 'ci-uitests.yml') -Raw

    foreach ($scope in @('Public', 'Internal')) {
      $devicePool = [regex]::Match($devicePipeline,
        "(?s)- name: androidPool$scope\r?\n.*?default:\r?\n(?<pool>.*?)(?=\r?\n- name:)")
      $devicePool.Success | Should -BeTrue
      $devicePool.Groups['pool'].Value | Should -Match 'name: MAUI-DNCENG'
      $devicePool.Groups['pool'].Value | Should -Match 'ImageOverride -equals 1ESPT-Ubuntu24\.04'
      $uiPipeline | Should -Match "(?s)name: androidPoolLinux$scope.*?name: MAUI-DNCENG.*?ImageOverride -equals 1ESPT-Ubuntu24\.04"
    }
  }

  It 'labels the current Apple execution image honestly and retains strict OS checks' {
    $devicePipeline = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot 'ci-device-tests.yml') -Raw
    $deviceStage = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot 'arcade/stage-device-tests.yml') -Raw
    $startDevice = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot '../../.github/skills/run-device-tests/scripts/Start-TestDevice.ps1') -Raw

    @([regex]::Matches($devicePipeline, 'name: macos27\r?\n\s+osMajor: 27')).Count |
      Should -Be 2
    $devicePipeline | Should -Not -Match 'name: macos(15|26)'
    $deviceStage | Should -Match 'expectedOSMajor: \$\{\{ apple.osMajor \}\}'
    $startDevice | Should -Match '\$version.Major -ne \$ExpectedOSMajor'
  }

  It 'allows focused mobile reruns without disabling Windows coverage by default' {
    $devicePipeline = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot 'ci-device-tests.yml') -Raw
    $devicePipeline | Should -Match '(?s)name: runWindowsTests\s+type: boolean\s+default: true'
    $devicePipeline | Should -Match ([regex]::Escape('runWindowsTests: ${{ parameters.runWindowsTests }}'))
  }

  It 'includes executable GitHub infrastructure below the excluded metadata directory' {
    foreach ($pipeline in @('ci.yml', 'ci-device-tests.yml')) {
      $source = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot $pipeline)
      $triggerSections = $source -split '(?m)^variables:' | Select-Object -First 1
      @([regex]::Matches($triggerSections, '\.github/skills/run-device-tests/scripts/\*\*')).Count |
        Should -Be 2
      @([regex]::Matches($triggerSections, '\.github/scripts/shared/\*\*')).Count |
        Should -Be 2
      $triggerSections | Should -Not -Match '\.github/\*\*'
      @([regex]::Matches($triggerSections, '\.github(?=\s|,)')).Count | Should -Be 2
    }
  }

  It 'discovers Cake and integration argument regression checks on their implementation changes' {
    $workflow = Get-Content -Raw -LiteralPath (
      Join-Path $PSScriptRoot '../../.github/workflows/powershell-script-tests.yml')
    $workflow | Should -Match "'eng/devices/\*\.cake'"
    $workflow | Should -Match "'eng/cake/\*\*'"
    $workflow | Should -Match "'eng/devices/Cake-Mtp\.Tests\.ps1'"
    $workflow | Should -Match "'\.github/skills/run-integration-tests/scripts/\*\*'"
    $workflow | Should -Match "'\.github/scripts'"
  }

  It 'includes shared executable UI helpers in both UI pipeline trigger paths' {
    $source = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'ci-uitests.yml')
    $triggerSections = $source -split '(?m)^variables:' | Select-Object -First 1
    @([regex]::Matches($triggerSections, '\.github/scripts/shared/\*\*')).Count | Should -Be 2
    $triggerSections | Should -Not -Match '\.github/\*\*'
    @([regex]::Matches($triggerSections, '\.github(?=\s|,)')).Count | Should -Be 2
  }

  It 'schedules pipeline regressions when their protected implementation files change' {
    $workflow = Get-Content -Raw -LiteralPath (
      Join-Path $PSScriptRoot '../../.github/workflows/powershell-script-tests.yml')
    $workflow | Should -Match "'eng/pipelines/ci-uitests\.yml'"
    $workflow | Should -Match "'eng/pipelines/arcade/stage-integration-tests\.yml'"
  }

  It 'fails the Pester gate on discovery failures even when every discovered test passed' {
    $workflow = Get-Content -Raw -LiteralPath (
      Join-Path $PSScriptRoot '../../.github/workflows/powershell-script-tests.yml')
    $failureCheck = [regex]::Match($workflow,
      '(?s)if \(\$result.Result -ne ''Passed''\) \{.*?(?=\r?\n\s+if \(\$result.TotalCount)').Value
    $failureCheck | Should -Not -BeNullOrEmpty
    $result = [pscustomobject]@{
      Result = 'Failed'; FailedCount = 0; FailedContainersCount = 1; Failed = @()
    }

    { & ([scriptblock]::Create($failureCheck)) } | Should -Throw '*1 failed container*'
  }

  It 'allows focused Windows packaging reruns while retaining both modes by default' {
    $devicePipeline = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot 'ci-device-tests.yml') -Raw
    $devicePipeline | Should -Match '(?s)name: windowsPackaging\s+type: string\s+default: both\s+values: \[ both, packaged, unpackaged \]'
    $devicePipeline | Should -Match ([regex]::Escape('windowsPackaging: ${{ parameters.windowsPackaging }}'))
  }

  It 'runs integration matrix selectors through the shared MTP translator and real TRX validation' {
    $integrationStage = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot 'arcade/stage-integration-tests.yml') -Raw
    $integrationStage | Should -Match 'Get-XunitMtpFilterArguments'
    $integrationStage | Should -Match 'project: --project'
    $integrationStage | Should -Match '--report-trx'
    $integrationStage | Should -Match 'continueOnError: false'
    $integrationStage | Should -Match 'Assert-TestResults.ps1'
    $integrationStage | Should -Match 'failTaskOnFailedTests: true'
    $integrationStage | Should -Not -Match '--logger|--filter '
  }

  It 'does not inject native xUnit assembly attributes into the Appium HostApp' {
    $hostProject = Join-Path $PSScriptRoot '../../src/Controls/tests/TestCases.HostApp/Controls.TestCases.HostApp.csproj'
    $output = & dotnet msbuild $hostProject -nologo -p:TargetFramework=net11.0-ios `
      -p:RuntimeIdentifier=iossimulator-arm64 -getProperty:UseMicrosoftTestingPlatformRunner -getItem:Compile
    if ($LASTEXITCODE -ne 0) { throw "HostApp evaluation failed: $output" }
    $evaluation = $output | Out-String | ConvertFrom-Json
    $evaluation.Properties.UseMicrosoftTestingPlatformRunner | Should -Not -Be 'true'
    @($evaluation.Items.Compile | Where-Object { $_.Identity -match 'DeviceTests.Runners[/\\]TestAssemblyInfo.cs$' }).Count |
      Should -Be 0
  }
}
