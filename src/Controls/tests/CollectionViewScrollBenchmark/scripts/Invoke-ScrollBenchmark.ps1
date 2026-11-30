<#
.SYNOPSIS
Runs the CollectionView scroll benchmark for one or more variants, interleaved.

.DESCRIPTION
Every round launches each variant once, in a fresh process. The order alternates between rounds (A B, B A, ...), so
that drift in the device's or the host's load affects all variants alike. Each launch runs one cold pass and the
warm passes the app is configured for, and its result lines (JSON) are appended to -Output.
Compare-ScrollBenchmark.ps1 summarizes them.

The variants must have been built with Build-ScrollBenchmark.ps1 into -ArtifactsDirectory.

Android runs need an unlocked device or emulator with the screen on; the script asks it to stay awake. Mac Catalyst
runs open the app's window on this Mac; leave it in front while the run lasts.

.EXAMPLE
pwsh Invoke-ScrollBenchmark.ps1 -Variants main,pr -Rounds 20 -Serial emulator-5554

.EXAMPLE
pwsh Invoke-ScrollBenchmark.ps1 -Variants main -Platform maccatalyst -Rounds 10 -Arguments 'passes=8'
#>
[CmdletBinding()]
param(
	[Parameter(Mandatory)]
	[string[]] $Variants,

	[ValidateSet('android', 'maccatalyst')]
	[string] $Platform = 'android',

	[int] $Rounds = 10,

	# Unrecorded launches of every variant before the first round, which warm up the file system caches.
	[int] $WarmupLaunches = 1,

	# Settings for the app, as key=value pairs separated by commas: items, passes, frames, step, settle.
	[string] $Arguments = '',

	[string] $ArtifactsDirectory,

	# The JSON lines file to append to. Defaults to <ArtifactsDirectory>/results-<platform>-<time>.jsonl.
	[string] $Output,

	# Android: the device to run on.
	[string] $Serial = $env:ANDROID_SERIAL,

	# Android: the adb executable. Defaults to the one of $env:ANDROID_HOME, then to adb on the PATH.
	[string] $Adb,

	# Android: don't install the APKs (they are already installed).
	[switch] $SkipInstall,

	[int] $TimeoutSeconds = 900
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# pwsh -File passes "a,b" as one string.
$Variants = @($Variants | ForEach-Object { $_ -split ',' } | Where-Object { $_ })

$thisRoot = (Resolve-Path (Join-Path $PSScriptRoot '../../../../..')).Path
if (-not $ArtifactsDirectory) { $ArtifactsDirectory = Join-Path $thisRoot 'artifacts/cvscroll' }
$ArtifactsDirectory = (Resolve-Path $ArtifactsDirectory).Path
if (-not $Output) { $Output = Join-Path $ArtifactsDirectory "results-$Platform-$((Get-Date).ToString('yyyyMMdd-HHmmss')).jsonl" }

$activity = 'com.microsoft.maui.cvscrollbenchmark.MainActivity'

function Get-ApplicationId([string] $variant) { "com.microsoft.maui.cvscrollbenchmark.$($variant.ToLowerInvariant())" }

function Join-Arguments([string[]] $parts) { ($parts | Where-Object { $_ }) -join ',' }

function Invoke-Adb {
	$result = & $Adb -s $Serial @args 2>&1
	if ($LASTEXITCODE -ne 0) { throw "adb $($args -join ' ') failed: $result" }
	$result
}

function Invoke-AndroidLaunch([string] $variant, [string] $launch) {
	$package = Get-ApplicationId $variant
	Invoke-Adb shell am force-stop $package | Out-Null
	Start-Sleep -Milliseconds 1500
	Invoke-Adb logcat -c | Out-Null
	$appArguments = Join-Arguments @($Arguments, "variant=$variant", "launch=$launch")
	Invoke-Adb shell am start -W -n "$package/$activity" --es args $appArguments | Out-Null

	$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
	$lines = @()
	$finished = $false
	while (-not $finished) {
		Start-Sleep -Seconds 2
		$lines = @(& $Adb -s $Serial logcat -d -v raw -s CVSCROLL:I | Where-Object { $_.StartsWith('{') })
		$finished = [bool]($lines | Where-Object { $_ -match '"type":"(done|error)"' })
		if (-not $finished) {
			$running = & $Adb -s $Serial shell pidof $package
			if (-not $running) {
				$crash = & $Adb -s $Serial logcat -d -b crash
				Write-Warning "$variant exited before finishing:`n$($crash -join "`n")"
				break
			}
			if ((Get-Date) -gt $deadline) {
				Write-Warning "$variant timed out after $TimeoutSeconds s."
				break
			}
		}
	}

	Invoke-Adb shell am force-stop $package | Out-Null
	$errors = @($lines | Where-Object { $_ -match '"type":"error"' })
	if ($errors) {
		Write-Warning "$variant failed: $($errors -join "`n")"
		return @()
	}
	if ($finished) { $lines } else { @() }
}

function Invoke-MacCatalystLaunch([string] $variant, [string] $launch) {
	$app = Join-Path $ArtifactsDirectory "$variant/CollectionViewScrollBenchmark.app"
	$startInfo = [System.Diagnostics.ProcessStartInfo]::new((Join-Path $app 'Contents/MacOS/CollectionViewScrollBenchmark'))
	$startInfo.UseShellExecute = $false
	$startInfo.RedirectStandardOutput = $true
	$startInfo.RedirectStandardError = $true
	$startInfo.Environment['CVSCROLL_ARGS'] = Join-Arguments @($Arguments, "variant=$variant", "launch=$launch", 'exit=1')

	$process = [System.Diagnostics.Process]::Start($startInfo)
	$standardOutput = $process.StandardOutput.ReadToEndAsync()
	$standardError = $process.StandardError.ReadToEndAsync()
	if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
		$process.Kill($true)
		Write-Warning "$variant timed out after $TimeoutSeconds s."
		return @()
	}

	# .NET for Mac Catalyst writes the console to NSLog, which prefixes every line, on stderr.
	$output = $standardOutput.Result + "`n" + $standardError.Result
	$lines = @($output -split "`r?`n" | ForEach-Object { if ($_ -match 'CVSCROLL (\{.*\})\s*$') { $Matches[1] } })
	if (-not ($lines | Where-Object { $_ -match '"type":"done"' })) {
		Write-Warning "$variant exited with $($process.ExitCode) before finishing:`n$($standardError.Result)"
		return @()
	}
	$lines
}

function Invoke-Launch([string] $variant, [string] $launch) {
	switch ($Platform) {
		'android' { Invoke-AndroidLaunch $variant $launch }
		'maccatalyst' { Invoke-MacCatalystLaunch $variant $launch }
	}
}

if ($Platform -eq 'android') {
	if (-not $Adb) {
		$sdkAdb = if ($env:ANDROID_HOME) { Join-Path $env:ANDROID_HOME 'platform-tools/adb' }
		$Adb = if ($sdkAdb -and (Test-Path $sdkAdb)) { $sdkAdb } else { 'adb' }
	}
	if (-not $Serial) { throw 'Pass -Serial or set ANDROID_SERIAL, so that the run goes to the intended device.' }

	Invoke-Adb shell svc power stayon true | Out-Null
	Invoke-Adb shell input keyevent KEYCODE_WAKEUP | Out-Null
	Invoke-Adb shell wm dismiss-keyguard | Out-Null
	# A larger log buffer keeps the result lines of long launches from being pushed out.
	& $Adb -s $Serial logcat -G 4M 2>&1 | Out-Null
	if (-not $SkipInstall) {
		foreach ($variant in $Variants) {
			$apk = Join-Path $ArtifactsDirectory "$variant.apk"
			Write-Host "Installing $apk"
			Invoke-Adb install -r $apk | Out-Null
		}
	}
}

foreach ($variant in $Variants) {
	$build = Join-Path $ArtifactsDirectory "$variant.$Platform.json"
	if (Test-Path $build) {
		$metadata = Get-Content $build -Raw | ConvertFrom-Json
		[ordered]@{ type = 'build'; variant = $variant; commit = $metadata.commit; subject = $metadata.subject; modifiedSources = $metadata.modifiedSources } |
			ConvertTo-Json -Compress | Add-Content $Output
	}
}

for ($i = 1; $i -le $WarmupLaunches; $i++) {
	foreach ($variant in $Variants) {
		Write-Host "Warm-up launch $i of $variant"
		Invoke-Launch $variant 'warmup' | Out-Null
	}
}

for ($round = 1; $round -le $Rounds; $round++) {
	$order = @($Variants)
	if ($round % 2 -eq 0) { [array]::Reverse($order) }
	foreach ($variant in $order) {
		$lines = @(Invoke-Launch $variant "$round")
		if ($lines.Count -eq 0) { continue }
		$lines | Add-Content $Output
		$summary = $lines | ForEach-Object { $_ | ConvertFrom-Json } | Where-Object { $_.type -eq 'summary' } | Select-Object -First 1
		if ($summary) {
			Write-Host ([string]::Format([System.Globalization.CultureInfo]::InvariantCulture,
				'round {0,3} {1,-12} rebind {2,8:N1} us/row  ui cpu {3,8:N1} us/row  alloc {4,8:N0} B/row  cold jit {5,5} methods',
				$round, $variant, $summary.rebind_us, $summary.cpu_us_per_row, $summary.bytes_per_row, $summary.cold_jit_methods))
		}
	}
}

Write-Host "Results: $Output"
