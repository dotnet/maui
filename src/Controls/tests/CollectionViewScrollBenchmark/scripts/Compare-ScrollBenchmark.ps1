<#
.SYNOPSIS
Summarizes CollectionView scroll benchmark results.

.DESCRIPTION
Reads the JSON lines written by Invoke-ScrollBenchmark.ps1. Every launch contributes one value per metric: the
median of its warm passes, its cold pass for the cold metrics, or its env line for the startup metrics.

With one variant (or -Baseline only), it prints the median over launches with a confidence interval, the range, and
the relative spread (median absolute deviation / median).

With -Baseline and -Candidate, it pairs the launches of the same round and prints, per metric, the medians of both
and the median of the paired differences (candidate - baseline) with its confidence interval. The intervals are the
distribution-free ones of the sign test (order statistics of the values), so no distribution is assumed; a
difference whose interval excludes zero is marked with '*'.

.EXAMPLE
pwsh Compare-ScrollBenchmark.ps1 results.jsonl -Baseline main -Candidate pr

.EXAMPLE
pwsh Compare-ScrollBenchmark.ps1 results.jsonl -Markdown
#>
[CmdletBinding()]
param(
	[Parameter(Mandatory, Position = 0, ValueFromRemainingArguments)]
	[string[]] $Results,

	[string] $Baseline,

	[string] $Candidate,

	[double] $Confidence = 0.95,

	[switch] $Markdown
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# pwsh -File passes "a,b" as one string.
$Results = @($Results | ForEach-Object { $_ -split ',' } | Where-Object { $_ })

$metrics = @(
	@{ Name = 'Rebind (us/row)'; Kind = 'warm'; Field = 'rebind_us'; Format = 'N2' }
	@{ Name = 'Rebind, UI thread CPU (us/row)'; Kind = 'warm'; Field = 'rebind_cpu_us'; Format = 'N2' }
	@{ Name = 'UI thread CPU (us/row)'; Kind = 'warm'; Field = 'cpu_us_per_row'; Format = 'N1' }
	@{ Name = 'Allocated (B/row)'; Kind = 'warm'; Field = 'bytes_per_row'; Format = 'N0' }
	@{ Name = 'UI thread CPU (ms/pass)'; Kind = 'warm'; Field = 'cpu_ms'; Format = 'N1' }
	@{ Name = 'Rebind total (ms/pass)'; Kind = 'warm'; Field = 'rebind_ms'; Format = 'N1' }
	@{ Name = 'Wall (ms/pass)'; Kind = 'warm'; Field = 'wall_ms'; Format = 'N0' }
	@{ Name = 'Frame interval p50 (ms)'; Kind = 'warm'; Field = 'frame_p50_ms'; Format = 'N1' }
	@{ Name = 'Frame interval p95 (ms)'; Kind = 'warm'; Field = 'frame_p95_ms'; Format = 'N1' }
	@{ Name = 'Slow frames (/pass)'; Kind = 'warm'; Field = 'slow_frames'; Format = 'N0' }
	@{ Name = 'Gen0 GCs (/pass)'; Kind = 'warm'; Field = 'gen0'; Format = 'N1' }
	@{ Name = 'GC pause (ms/pass)'; Kind = 'warm'; Field = 'gc_pause_ms'; Format = 'N1' }
	@{ Name = 'Rows bound (/pass)'; Kind = 'warm'; Field = 'binds'; Format = 'N0' }
	@{ Name = 'JIT methods, UI thread (/pass)'; Kind = 'warm'; Field = 'jit_methods'; Format = 'N0' }
	@{ Name = 'Cold: UI thread CPU (ms)'; Kind = 'cold'; Field = 'cpu_ms'; Format = 'N1' }
	@{ Name = 'Cold: rebind (us/row)'; Kind = 'cold'; Field = 'rebind_us'; Format = 'N2' }
	@{ Name = 'Cold: allocated (B/row)'; Kind = 'cold'; Field = 'bytes_per_row'; Format = 'N0' }
	@{ Name = 'Cold: JIT methods, UI thread'; Kind = 'cold'; Field = 'jit_methods'; Format = 'N0' }
	@{ Name = 'Cold: JIT time, UI thread (ms)'; Kind = 'cold'; Field = 'jit_ms'; Format = 'N1' }
	@{ Name = 'Cold: JIT methods, all threads'; Kind = 'cold'; Field = 'jit_methods_all_threads'; Format = 'N0' }
	@{ Name = 'Cold: row views created'; Kind = 'cold'; Field = 'rows_created'; Format = 'N0' }
	@{ Name = 'Startup: JIT methods, UI thread'; Kind = 'env'; Field = 'startup_jit_methods'; Format = 'N0' }
	@{ Name = 'Startup: JIT time, UI thread (ms)'; Kind = 'env'; Field = 'startup_jit_ms'; Format = 'N1' }
	@{ Name = 'Startup: JIT methods, all threads'; Kind = 'env'; Field = 'startup_jit_methods_all_threads'; Format = 'N0' }
	@{ Name = 'Startup: first binds of the first rows (ms)'; Kind = 'env'; Field = 'startup_first_bind_ms'; Format = 'N1' }
	@{ Name = 'Startup: allocated by the UI thread (B)'; Kind = 'env'; Field = 'startup_alloc_bytes'; Format = 'N0' }
)

function Get-Median([double[]] $values) {
	$sorted = [double[]]($values | Sort-Object)
	$n = $sorted.Length
	if ($n -eq 0) { return [double]::NaN }
	if ($n % 2 -eq 1) { $sorted[($n - 1) / 2] } else { ($sorted[$n / 2 - 1] + $sorted[$n / 2]) / 2 }
}

# The sign-test interval of the median: the k-th smallest and k-th largest value, for the largest k whose binomial
# tail probability stays within (1 - confidence) / 2. With too few values for that (fewer than 6 at 95%), it is the
# full range, and the third element is $false.
function Get-MedianInterval([double[]] $values) {
	$sorted = [double[]]($values | Sort-Object)
	$n = $sorted.Length
	if ($n -eq 0) { return @([double]::NaN, [double]::NaN, $false) }
	$alpha = (1 - $Confidence) / 2
	$k = 0
	$coefficient = 1.0
	$cumulative = 0.0
	for ($i = 0; $i -lt $n; $i++) {
		$cumulative += $coefficient * [Math]::Pow(0.5, $n)
		if ($cumulative -gt $alpha) { break }
		$k = $i + 1
		$coefficient = $coefficient * ($n - $i) / ($i + 1)
	}
	if ($k -eq 0) { return @($sorted[0], $sorted[$n - 1], $false) }
	@($sorted[$k - 1], $sorted[$n - $k], $true)
}

function Get-RelativeSpread([double[]] $values) {
	$median = Get-Median $values
	if ($median -eq 0) { return 0 }
	(Get-Median ([double[]]($values | ForEach-Object { [Math]::Abs($_ - $median) }))) / [Math]::Abs($median)
}

function Format-Value($value, [string] $format) {
	if ([double]::IsNaN($value)) { 'n/a' } else { $value.ToString($format, [System.Globalization.CultureInfo]::InvariantCulture) }
}

$records = foreach ($file in $Results) {
	$index = [array]::IndexOf($Results, $file)
	Get-Content $file | Where-Object { $_.Trim().StartsWith('{') } | ForEach-Object {
		$record = $_ | ConvertFrom-Json
		# Launches are paired by round; rounds of different files are different rounds.
		$launch = $record.PSObject.Properties['launch']
		$record | Add-Member -NotePropertyName round -NotePropertyValue "$index/$(if ($launch) { $launch.Value })" -Force
		$record
	}
}

$passes = @($records | Where-Object { $_.type -eq 'pass' })
if ($passes.Count -eq 0) { throw 'No pass results.' }
# Launches that didn't finish leave no pass lines; their env lines are ignored with them.
$launchRecords = @($records | Where-Object { $_.type -in 'pass', 'env' })
$variants = @($passes | ForEach-Object variant | Select-Object -Unique)
if (-not $Baseline) { $Baseline = $variants[0] }
if ($Baseline -notin $variants) { throw "No results of '$Baseline'; there are: $($variants -join ', ')." }
if ($Candidate -and $Candidate -notin $variants) { throw "No results of '$Candidate'; there are: $($variants -join ', ')." }

# One value per launch and metric: the median of the launch's warm passes, its cold pass, or its env line. Metrics
# that results of older versions of the app don't have are missing.
function Get-LaunchValues([string] $variant) {
	$values = @{}
	foreach ($group in ($launchRecords | Where-Object variant -eq $variant | Group-Object round)) {
		if (-not ($group.Group | Where-Object type -eq 'pass')) { continue }
		$launch = @{}
		foreach ($metric in $metrics) {
			$selected = @($group.Group |
				Where-Object { if ($metric.Kind -eq 'env') { $_.type -eq 'env' } else { $_.type -eq 'pass' -and $_.kind -eq $metric.Kind } } |
				Where-Object { $_.PSObject.Properties[$metric.Field] } |
				ForEach-Object { [double]$_.($metric.Field) })
			$launch[$metric.Field + '|' + $metric.Kind] = if ($selected.Count) { Get-Median $selected } else { [double]::NaN }
		}
		$values[$group.Name] = $launch
	}
	$values
}

foreach ($build in @($records | Where-Object { $_.type -eq 'build' } | Sort-Object variant -Unique)) {
	Write-Host ("{0}: {1} {2}{3}" -f $build.variant, $build.commit, $build.subject, $(if ($build.modifiedSources) { ' (modified sources)' }))
}
$environment = $records | Where-Object { $_.type -eq 'env' } | Select-Object -First 1
if ($environment) {
	Write-Host ("{0} {1}, {2} ({3}), {4} cores, {5} {6}, {7} Hz, {8} items, {9} frames x {10} per pass, {11} warm passes" -f
		$environment.platform, $environment.os, $environment.model, $environment.device_type, $environment.cores,
		$environment.runtime, $environment.framework, $environment.refresh_hz, $environment.items, $environment.frames,
		$environment.step, $environment.passes)
}

$baselineValues = Get-LaunchValues $Baseline
$rows = [System.Collections.Generic.List[object]]::new()

if (-not $Candidate) {
	Write-Host "$Baseline, $($baselineValues.Count) launches; median of the launches [$($Confidence * 100)% CI], range, relative spread (MAD/median)"
	foreach ($metric in $metrics) {
		$key = $metric.Field + '|' + $metric.Kind
		$values = [double[]]@($baselineValues.Values | ForEach-Object { $_[$key] } | Where-Object { -not [double]::IsNaN($_) })
		if ($values.Length -eq 0) { continue }
		$interval = Get-MedianInterval $values
		$rows.Add([pscustomobject][ordered]@{
				Metric = $metric.Name
				Median = Format-Value (Get-Median $values) $metric.Format
				CI = "$(Format-Value $interval[0] $metric.Format) .. $(Format-Value $interval[1] $metric.Format)$(if (-not $interval[2]) { ' (range)' })"
				Range = "$(Format-Value ($values | Measure-Object -Minimum).Minimum $metric.Format) .. $(Format-Value ($values | Measure-Object -Maximum).Maximum $metric.Format)"
				Spread = (Get-RelativeSpread $values).ToString('P1', [System.Globalization.CultureInfo]::InvariantCulture)
			})
	}
}
else {
	$candidateValues = Get-LaunchValues $Candidate
	$rounds = @($baselineValues.Keys | Where-Object { $candidateValues.ContainsKey($_) })
	Write-Host "$Candidate vs $Baseline, $($rounds.Count) paired launches; medians of the launches, median paired difference [$($Confidence * 100)% CI]"
	foreach ($metric in $metrics) {
		$key = $metric.Field + '|' + $metric.Kind
		$a = [System.Collections.Generic.List[double]]::new()
		$b = [System.Collections.Generic.List[double]]::new()
		foreach ($round in $rounds) {
			$x = $baselineValues[$round][$key]
			$y = $candidateValues[$round][$key]
			if (-not [double]::IsNaN($x) -and -not [double]::IsNaN($y)) { $a.Add($x); $b.Add($y) }
		}
		if ($a.Count -eq 0) { continue }
		$differences = [double[]]@(for ($i = 0; $i -lt $a.Count; $i++) { $b[$i] - $a[$i] })
		$difference = Get-Median $differences
		$interval = Get-MedianInterval $differences
		$baselineMedian = Get-Median $a.ToArray()
		$significant = $interval[2] -and ($interval[0] -gt 0 -or $interval[1] -lt 0)
		$rows.Add([pscustomobject][ordered]@{
				Metric = $metric.Name
				$Baseline = Format-Value $baselineMedian $metric.Format
				$Candidate = Format-Value (Get-Median $b.ToArray()) $metric.Format
				Difference = "$(Format-Value $difference $metric.Format) [$(Format-Value $interval[0] $metric.Format) .. $(Format-Value $interval[1] $metric.Format)$(if (-not $interval[2]) { ', range' })]$(if ($significant) { ' *' })"
				Relative = if ($baselineMedian -ne 0) { ($difference / $baselineMedian).ToString('+0.0%;-0.0%;0.0%', [System.Globalization.CultureInfo]::InvariantCulture) } else { 'n/a' }
			})
	}
}

if ($Markdown) {
	$columns = $rows[0].PSObject.Properties.Name
	'| ' + ($columns -join ' | ') + ' |'
	'|' + (($columns | ForEach-Object { '---' }) -join '|') + '|'
	foreach ($row in $rows) { '| ' + (($columns | ForEach-Object { $row.$_ }) -join ' | ') + ' |' }
}
else {
	$rows | Format-Table -AutoSize | Out-String -Width 200
}
