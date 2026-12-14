[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('android', 'ios', 'catalyst', 'windows')]
    [string] $Platform,
    [Parameter(Mandatory)]
    [string] $Project,
    [Parameter(Mandatory)]
    [string] $ApplicationId,
    [Parameter(Mandatory)]
    [string] $RuntimeIdentifier,
    # Repository-relative app output directory that AppArchive restores into the shared tree.
    # Empty when the payload already contains the build output (Android).
    [string] $OutputPath = '',
    [string] $AppArchive = '',
    # ';'-separated `Name=Value` MSBuild properties the apps were built with, and extra MTP
    # arguments with '+' instead of '--' (`pwsh -File` would bind a leading '-' as a parameter).
    [string] $BuildProperties = '',
    [string] $TestArguments = '',
    [string] $ApiVersion = 'latest',
    [string] $Configuration = 'Release',
    [string] $TargetFramework = 'net12.0',
    [string] $XcodeVersion = '',
    [int] $TestTimeoutMinutes = 75,
    [int] $DeviceTimeoutMinutes = 15,
    [string] $RepoRoot = '',
    [string] $ResultsDirectory = $env:HELIX_WORKITEM_UPLOAD_ROOT
)

# Runs one device-test project inside a Helix work item with the same device scripts and
# `dotnet test` command as the direct Azure DevOps lanes, but with `--no-build` against a payload
# built on the Azure DevOps agent. See eng/helix/devicetests/README.md.

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

if (!$RepoRoot) { $RepoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')) }
if (!$ResultsDirectory) { throw 'ResultsDirectory or HELIX_WORKITEM_UPLOAD_ROOT is required.' }
New-Item -ItemType Directory -Force -Path $ResultsDirectory | Out-Null
$ResultsDirectory = [IO.Path]::GetFullPath($ResultsDirectory)
$scripts = Join-Path $RepoRoot '.github/skills/run-device-tests/scripts'
$catalystResults = '/tmp/maui-helix-results'
$timings = [ordered]@{ started = [DateTime]::UtcNow.ToString('O') }

function Write-Section([string] $Title) {
    Write-Host ''
    Write-Host "===== $Title ====="
}

function Write-MachineInventory {
    Write-Section 'Machine inventory'
    $inventory = [ordered]@{
        machine = [Environment]::MachineName
        queue = $env:HELIX_QUEUE_NAME
        os = [Runtime.InteropServices.RuntimeInformation]::OSDescription
        architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
        processors = [Environment]::ProcessorCount
        pwsh = $PSVersionTable.PSVersion.ToString()
        androidSdkRoot = $env:ANDROID_SDK_ROOT
        androidHome = $env:ANDROID_HOME
        javaHome = $env:JAVA_HOME
    }
    try {
        $drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($ResultsDirectory))
        $inventory.freeDiskGB = [math]::Round($drive.AvailableFreeSpace / 1GB, 1)
    }
    catch { }
    if ($IsMacOS) {
        $inventory.macOS = "$(& sw_vers -productVersion)".Trim()
        $inventory.xcodeSelect = "$(& xcode-select -p 2>$null)".Trim()
        $inventory.xcodes = @(Get-ChildItem -Path '/Applications' -Filter 'Xcode*.app' -Directory -ErrorAction SilentlyContinue | ForEach-Object Name)
        $inventory.simulatorRuntimes = @((& xcrun simctl list runtimes 2>$null) | Where-Object { $_ -match 'iOS' })
    }
    if ($Platform -eq 'android') {
        $inventory.kvm = Test-Path '/dev/kvm'
        $inventory.adbDevices = @((& (Get-Adb) devices 2>$null) | Select-Object -Skip 1 | Where-Object { $_ })
        $inventory.java = "$(& java -version 2>&1 | Select-Object -First 1)"
    }
    if ($IsWindows) {
        $inventory.userInteractive = [Environment]::UserInteractive
        $inventory.windows = "$((Get-CimInstance Win32_OperatingSystem).Caption) $([Environment]::OSVersion.Version)"
    }
    $inventory | ConvertTo-Json -Depth 4 | Tee-Object -FilePath (Join-Path $ResultsDirectory 'machine.json') | Write-Host
}

function Select-Xcode {
    # Returns extra `dotnet test` arguments. The app is already built; launching it only needs
    # simctl/mlaunch, so when the build's Xcode is missing (Helix images lag the Azure DevOps
    # Apple pool) use the installed one and skip the SDK's exact-version check.
    if (!$IsMacOS -or !$XcodeVersion) { return @() }
    $match = @(
        "/Applications/Xcode_$XcodeVersion.app",
        "/Applications/Xcode_$XcodeVersion.0.app",
        "/Applications/Xcode-$XcodeVersion.app",
        "/Applications/Xcode-$XcodeVersion.0.app"
    ) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (!$match) {
        $match = Get-ChildItem -Path '/Applications' -Filter "Xcode*$XcodeVersion*.app" -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -notmatch 'beta' } | Select-Object -First 1 -ExpandProperty FullName
    }
    if ($match) {
        $env:DEVELOPER_DIR = Join-Path $match 'Contents/Developer'
        Write-Host "DEVELOPER_DIR=$env:DEVELOPER_DIR"
        return @()
    }
    Write-Host "WARNING: the apps were built with Xcode $XcodeVersion, which this machine does not have; launching with $(& xcode-select -p) and -p:ValidateXcodeVersion=false."
    return @('-p:ValidateXcodeVersion=false')
}

function Get-Adb {
    $shipped = Join-Path $RepoRoot 'android-sdk/platform-tools/adb'
    if (Test-Path -LiteralPath $shipped) { return $shipped }
    return 'adb'
}

function Restore-App {
    if (!$OutputPath) { return }
    if (!$AppArchive -or !(Test-Path -LiteralPath $AppArchive)) {
        # Apps shared by several work items (Windows category shards) live in the correlation payload.
        $AppArchive = Join-Path $env:HELIX_CORRELATION_PAYLOAD "apps/$([IO.Path]::GetFileNameWithoutExtension($Project)).tar.gz"
    }
    if (!(Test-Path -LiteralPath $AppArchive)) { throw "No app archive for $Project." }
    # Work items of one job share the extracted tree; replace whatever app a previous item left.
    $destination = [IO.Path]::GetFullPath((Join-Path $RepoRoot $OutputPath))
    if (!$destination.StartsWith([IO.Path]::GetFullPath((Join-Path $RepoRoot 'artifacts/bin')), [StringComparison]::OrdinalIgnoreCase)) {
        throw "The app output path '$OutputPath' must be inside artifacts/bin."
    }
    if (Test-Path -LiteralPath $destination) { Remove-Item -LiteralPath $destination -Recurse -Force }
    & tar -xzf $AppArchive -C $RepoRoot
    if ($LASTEXITCODE -ne 0) { throw "Could not extract $AppArchive (exit $LASTEXITCODE)." }
    $apps = if ($Platform -eq 'windows') {
        @(Get-ChildItem -LiteralPath $destination -Filter '*.exe' -File -ErrorAction SilentlyContinue)
    } else {
        @(Get-ChildItem -LiteralPath $destination -Filter '*.app' -Directory -ErrorAction SilentlyContinue)
    }
    if ($apps.Count -lt 1) { throw "Expected the built app in $OutputPath after extraction." }
}

function Invoke-WithTimeout([string] $File, [string[]] $Arguments, [int] $Minutes, [string] $Name) {
    # Bounded below the Helix work item timeout, so a hang still uploads diagnostics.
    $start = [Diagnostics.ProcessStartInfo]::new($File)
    $Arguments | ForEach-Object { $start.ArgumentList.Add($_) }
    $start.UseShellExecute = $false
    # Push-Location does not change the process working directory, and global.json (MTP runner) is found from it.
    $start.WorkingDirectory = (Get-Location).ProviderPath
    $process = [Diagnostics.Process]::Start($start)
    if ($process.WaitForExit([int]([TimeSpan]::FromMinutes($Minutes).TotalMilliseconds))) {
        $process.WaitForExit()
        return $process.ExitCode
    }
    Write-Host "ERROR: $Name did not finish within $Minutes minutes; collecting diagnostics."
    $diagnostics = Join-Path $ResultsDirectory "hang-$Name"
    New-Item -ItemType Directory -Force -Path $diagnostics | Out-Null
    if ($IsWindows) {
        Get-CimInstance Win32_Process | Select-Object ProcessId, ParentProcessId, CreationDate, CommandLine |
            Format-Table -AutoSize | Out-String -Width 400 | Set-Content -LiteralPath (Join-Path $diagnostics 'processes.txt')
    }
    else {
        & ps -axo pid,ppid,etime,stat,command *> (Join-Path $diagnostics 'processes.txt')
    }
    if ($Platform -eq 'android') {
        & (Get-Adb) logcat -d *> (Join-Path $diagnostics 'logcat.txt')
    }
    if ($IsMacOS) {
        & log show --last 15m --style compact --predicate 'process CONTAINS "Tests" OR process CONTAINS "DeviceTests" OR process CONTAINS "simctl" OR process CONTAINS "CoreSimulator" OR subsystem CONTAINS "com.microsoft.maui"' *> (Join-Path $diagnostics 'unified.log')
        & xcrun simctl list devices *> (Join-Path $diagnostics 'simulators.txt')
        & screencapture -x (Join-Path $diagnostics 'screen.png') 2>$null
    }
    Get-Content -LiteralPath (Join-Path $diagnostics 'processes.txt') | Where-Object { $_ -match 'Tests|dotnet|mlaunch|simctl|CoreSimulator' } | Write-Host
    $process.Kill($true)
    return 124
}

function Initialize-DotNet {
    $dotnetRoot = Join-Path $RepoRoot '.dotnet'
    $dotnet = Join-Path $dotnetRoot ($IsWindows ? 'dotnet.exe' : 'dotnet')
    if (!(Test-Path -LiteralPath $dotnet)) { throw "The payload SDK is missing: $dotnet" }
    $env:DOTNET_ROOT = $dotnetRoot
    $env:DOTNET_MSBUILD_SDK_RESOLVER_CLI_DIR = $dotnetRoot
    $env:MSBuildEnableWorkloadResolver = 'true'
    $env:DOTNET_MULTILEVEL_LOOKUP = '0'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
    $env:DOTNET_NOLOGO = '1'
    # The payload SDK only carries this platform's packs; without this every `dotnet test`
    # re-downloads the rest of the installed workloads before running.
    $env:DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK = 'true'
    $env:MSBUILDDISABLENODEREUSE = '1'
    $env:DOTNET_PATH = $dotnet
    $env:DOTNET_HOST_PATH = $dotnet
    $env:NUGET_PACKAGES = Join-Path $RepoRoot '.packages'
    $env:PATH = "$dotnetRoot$([IO.Path]::PathSeparator)$env:PATH"
    if ($Platform -eq 'android' -and (Test-Path -LiteralPath (Join-Path $RepoRoot 'android-sdk'))) {
        # The same SDK/JDK paths the tree was built with; anything rebuilt must not see other locations.
        $env:ANDROID_HOME = $env:ANDROID_SDK_ROOT = Join-Path $RepoRoot 'android-sdk'
        $env:JAVA_HOME = Join-Path $RepoRoot 'jdk'
    }
    foreach ($name in @('GITHUB_TOKEN', 'GH_TOKEN', 'SYSTEM_ACCESSTOKEN', 'HELIX_ACCESSTOKEN')) {
        [Environment]::SetEnvironmentVariable($name, $null, 'Process')
    }
    return $dotnet
}

function Get-BootedAndroidDevice {
    # Helix Android queues boot one emulator per machine before the work item starts.
    $adb = Get-Adb
    # The emulator can still be reconnecting (listed as offline) when the work item starts.
    $deadline = [DateTime]::UtcNow.AddMinutes(5)
    do {
        $listed = @((& $adb devices 2>$null) | Where-Object { $_ -match '^emulator-\d+\s' })
        $devices = @($listed | Where-Object { $_ -match '\sdevice$' } | ForEach-Object { ($_ -split '\s+')[0] })
        if ($devices.Count -or !$listed.Count) { break }
        Start-Sleep -Seconds 5
    } while ([DateTime]::UtcNow -lt $deadline)
    if ($devices.Count -ne 1) {
        Write-Host "No single online emulator: $($listed -join '; ')"
        return $null
    }
    while ([DateTime]::UtcNow -lt $deadline -and "$(& $adb -s $devices[0] shell getprop sys.boot_completed 2>$null)".Trim() -ne '1') {
        Start-Sleep -Seconds 5
    }
    & $adb -s $devices[0] shell input keyevent 82 2>$null
    Write-Host "Using the machine's booted Android device $($devices[0]) (API $("$(& $adb -s $devices[0] shell getprop ro.build.version.sdk)".Trim()), $("$(& $adb -s $devices[0] shell getprop ro.product.cpu.abi)".Trim()))."
    return $devices[0]
}

function Start-Device {
    Write-Section "Provision $Platform device"
    if ($Platform -eq 'android' -and $env:HELIX_WORKITEM_ROOT) {
        $booted = Get-BootedAndroidDevice
        if ($booted) { return $booted }
    }
    if ($IsWindows) {
        $null = & (Join-Path $scripts 'Start-TestDevice.ps1') -Platform $Platform -ApiVersion $ApiVersion -ResultsDirectory $ResultsDirectory `
            -DeviceDirectory (Join-Path ([IO.Path]::GetTempPath()) "maui-helix-devices-$([guid]::NewGuid().ToString('N'))")
        return $null
    }
    $arguments = @{
        Platform = $Platform
        ApiVersion = $ApiVersion
        ResultsDirectory = $ResultsDirectory
        DeviceDirectory = Join-Path ([IO.Path]::GetTempPath()) "maui-helix-devices-$([guid]::NewGuid().ToString('N'))"
    }
    # Simulator provisioning can hang (simctl boot); run it in a bounded child process and keep its output.
    $log = Join-Path $ResultsDirectory 'start-device.log'
    $childArguments = @('-c', '"$@" 2>&1 | tee "$0"; exit ${PIPESTATUS[0]}', $log,
        [Environment]::ProcessPath, '-NoProfile', '-NonInteractive', '-File', (Join-Path $scripts 'Start-TestDevice.ps1'))
    foreach ($entry in $arguments.GetEnumerator()) { $childArguments += @("-$($entry.Key)", "$($entry.Value)") }
    $code = Invoke-WithTimeout -File '/bin/bash' -Arguments $childArguments -Minutes $DeviceTimeoutMinutes -Name 'start-device'
    if ($code -ne 0) { throw "Start-TestDevice.ps1 failed with exit code $code." }
    $output = @(Get-Content -LiteralPath $log)
    $variables = @{}
    foreach ($line in $output) {
        if ($line -match '##vso\[task\.setvariable variable=([^;\]]+)[^\]]*\](.*)$') {
            $variables[$Matches[1]] = $Matches[2].Trim()
        }
    }
    if ($variables.TestRuntimeIdentifier -and $variables.TestRuntimeIdentifier -ne $RuntimeIdentifier) {
        throw "The payload was built for $RuntimeIdentifier but this machine needs $($variables.TestRuntimeIdentifier)."
    }
    return $variables.TestDevice
}

$exitCode = 0
$pushed = $false
try {
    Write-MachineInventory
    $xcodeArguments = @(Select-Xcode)
    Restore-App
    $dotnet = Initialize-DotNet
    # global.json selects the Microsoft.Testing.Platform runner for `dotnet test`; it is only
    # found from the working directory, so run from the payload's repository root.
    Push-Location $RepoRoot
    $pushed = $true
    & $dotnet --version

    $timings.deviceStart = [DateTime]::UtcNow.ToString('O')
    $device = Start-Device
    $timings.deviceReady = [DateTime]::UtcNow.ToString('O')

    $arguments = @(
        'test', '--project', (Join-Path $RepoRoot $Project), '--no-build',
        '--configuration', $Configuration,
        "-p:RuntimeIdentifier=$RuntimeIdentifier"
    ) + $xcodeArguments + @($BuildProperties.Split(';', [StringSplitOptions]::RemoveEmptyEntries) | ForEach-Object { "-p:$_" })
    switch ($Platform) {
        'android' {
            $arguments += @('--framework', "$TargetFramework-android", '--device', $device,
                '--report-trx', '--results-directory', $ResultsDirectory)
        }
        'ios' {
            $arguments += @('--framework', "$TargetFramework-ios", '--device', $device,
                '-p:CodesignRequireProvisioningProfile=false')
        }
        'catalyst' {
            # The app writes its TRX to the absolute MauiTestResultsDirectory baked in at build time.
            if (Test-Path -LiteralPath $catalystResults) { Remove-Item -LiteralPath $catalystResults -Recurse -Force }
            $arguments += @('--framework', "$TargetFramework-maccatalyst", '-p:CodesignRequireProvisioningProfile=false',
                # A Helix work item runs outside the logged-in GUI session; launched directly, UIKit cannot
                # reach it (FBSWorkspaceErrorDomain "could not connect to endpoint") and no window ever opens.
                # LaunchServices (`open -n -W`) starts the app in that session; MTP arguments pass via --args.
                '-p:RunWithOpen=true', '-p:OpenNewInstance=true', '-p:OpenWaitForExit=true')
        }
        'windows' {
            $arguments += @('--framework', "$TargetFramework-windows10.0.19041.0",
                '--report-trx', '--results-directory', $ResultsDirectory)
        }
    }
    $arguments += @($TestArguments.Split(';', [StringSplitOptions]::RemoveEmptyEntries) | ForEach-Object { $_ -replace '^\+', '--' })

    Write-Section 'dotnet test'
    Write-Host "> dotnet $($arguments -join ' ')"
    $timings.testStart = [DateTime]::UtcNow.ToString('O')
    $exitCode = Invoke-WithTimeout -File $dotnet -Arguments $arguments -Minutes $TestTimeoutMinutes -Name 'dotnet-test'
    $timings.testEnd = [DateTime]::UtcNow.ToString('O')
    Write-Host "dotnet test exit code: $exitCode"
    $noMatchingTests = $exitCode -eq 8 -and $TestArguments
    if ($noMatchingTests) {
        # MTP exit code 8: the category filter selected no tests on this platform.
        Write-Host 'No tests matched the filter on this platform.'
        Get-ChildItem -LiteralPath $ResultsDirectory -Filter '*.trx' -Recurse -File | Remove-Item -Force
        $exitCode = 0
    }

    if ($Platform -eq 'ios') {
        $container = "$(& xcrun simctl get_app_container $device $ApplicationId data 2>$null)".Trim()
        $source = if ($container) { Join-Path $container 'Documents/TestResults' } else { '' }
        if ($source -and (Test-Path -LiteralPath (Join-Path $source 'testResults.trx') -PathType Leaf)) {
            Copy-Item -LiteralPath $source -Destination (Join-Path $ResultsDirectory 'native') -Recurse
        }
        else {
            throw 'The iOS app did not produce Documents/TestResults/testResults.trx.'
        }
    }
    elseif ($Platform -eq 'catalyst' -and (Test-Path -LiteralPath $catalystResults)) {
        Copy-Item -LiteralPath $catalystResults -Destination (Join-Path $ResultsDirectory 'native') -Recurse
    }

    if (!$noMatchingTests) {
        Write-Section 'Verify results'
        # A filtered category shard may be entirely skipped on this platform
        # (for example WebView on unpackaged Windows); unfiltered items must execute tests.
        & (Join-Path $RepoRoot 'eng/scripts/Assert-TestResults.ps1') -ResultsDirectory $ResultsDirectory -AllowAllSkipped:([bool]$TestArguments)
    }
}
catch {
    Write-Host "ERROR: $($_.Exception.Message)"
    Write-Host $_.ScriptStackTrace
    if ($exitCode -eq 0) { $exitCode = 1 }
}
finally {
    if ($pushed) { Pop-Location }
    try {
        Write-Section 'Release device'
        & (Join-Path $scripts 'Stop-TestDevice.ps1') -ResultsDirectory $ResultsDirectory
    }
    catch {
        Write-Host "WARNING: device cleanup failed: $($_.Exception.Message)"
    }
    $timings.finished = [DateTime]::UtcNow.ToString('O')
    $timings.exitCode = $exitCode
    $timings | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $ResultsDirectory 'timings.json')
}

exit $exitCode
