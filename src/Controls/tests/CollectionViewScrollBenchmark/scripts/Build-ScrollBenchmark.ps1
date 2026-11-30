<#
.SYNOPSIS
Builds the CollectionView scroll benchmark against a MAUI checkout.

.DESCRIPTION
Builds the benchmark app in Release against the MAUI sources of -MauiRoot and copies it to -OutputDirectory as
<Variant>.apk (Android) or <Variant>/CollectionViewScrollBenchmark.app (Mac Catalyst), next to
<Variant>.<Platform>.json, which records the commit it was built from.

When -MauiRoot is another checkout (for example a git worktree of the commit to compare against), the benchmark
sources of this checkout are copied into it first, so that every variant runs exactly the same benchmark code.

Every variant gets its own application ID, so that variants can be installed side by side.

The MAUI build tasks must have been built in -MauiRoot once (-BuildTasks does it).

.EXAMPLE
pwsh Build-ScrollBenchmark.ps1 -Variant main -MauiRoot ~/src/maui-main -BuildTasks

.EXAMPLE
pwsh Build-ScrollBenchmark.ps1 -Variant pr -Platform maccatalyst

.EXAMPLE
pwsh Build-ScrollBenchmark.ps1 -Variant trace -Properties 'EnableDiagnostics=true;EventSourceSupport=true;DiagnosticConfiguration=127.0.0.1:9014%2Csuspend%2Cconnect'
#>
[CmdletBinding()]
param(
	# Name of the variant: letters and digits, starting with a letter.
	[Parameter(Mandatory)]
	[ValidatePattern('^[A-Za-z][A-Za-z0-9]*$')]
	[string] $Variant,

	[ValidateSet('android', 'maccatalyst')]
	[string] $Platform = 'android',

	# The MAUI checkout to build against. Defaults to the checkout that contains this script.
	[string] $MauiRoot,

	[string] $OutputDirectory,

	[string] $Configuration = 'Release',

	# The dotnet executable. Defaults to <MauiRoot>/.dotnet/dotnet when it exists.
	[string] $Dotnet,

	# Build Microsoft.Maui.BuildTasks.slnf in -MauiRoot first. Needed once per checkout.
	[switch] $BuildTasks,

	# Extra MSBuild properties, as Name=Value pairs separated by ';'. MSBuild also splits values on ',', so write a comma
	# in a value as %2C.
	[string] $Properties
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# The variant becomes the last segment of the Android package name, which can't be a Java keyword.
$javaKeywords = @('abstract', 'assert', 'boolean', 'break', 'byte', 'case', 'catch', 'char', 'class', 'const', 'continue',
	'default', 'do', 'double', 'else', 'enum', 'extends', 'false', 'final', 'finally', 'float', 'for', 'goto', 'if',
	'implements', 'import', 'instanceof', 'int', 'interface', 'long', 'native', 'new', 'null', 'package', 'private',
	'protected', 'public', 'return', 'short', 'static', 'strictfp', 'super', 'switch', 'synchronized', 'this', 'throw',
	'throws', 'transient', 'true', 'try', 'void', 'volatile', 'while')
if ($Variant.ToLowerInvariant() -in $javaKeywords) {
	throw "'$Variant' is a Java keyword, which an Android package name can't contain; choose another variant name."
}

$benchmarkDirectory = Split-Path -Parent $PSScriptRoot
$thisRoot = (Resolve-Path (Join-Path $benchmarkDirectory '../../../..')).Path
$relativeProjectDirectory = 'src/Controls/tests/CollectionViewScrollBenchmark'

if (-not $MauiRoot) { $MauiRoot = $thisRoot }
$MauiRoot = (Resolve-Path $MauiRoot).Path
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $thisRoot 'artifacts/cvscroll' }
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$OutputDirectory = (Resolve-Path $OutputDirectory).Path

if (-not $Dotnet) {
	$localDotnet = Join-Path $MauiRoot '.dotnet/dotnet'
	$Dotnet = if (Test-Path $localDotnet) { $localDotnet } else { 'dotnet' }
}

$projectDirectory = Join-Path $MauiRoot $relativeProjectDirectory
if ($MauiRoot -ne $thisRoot) {
	Write-Host "Copying the benchmark sources into $projectDirectory"
	if (Test-Path $projectDirectory) {
		Get-ChildItem -Path $projectDirectory -Force | Where-Object { $_.Name -notin 'bin', 'obj' } | Remove-Item -Recurse -Force
	}
	New-Item -ItemType Directory -Force -Path $projectDirectory | Out-Null
	Get-ChildItem -Path $benchmarkDirectory -Force | Where-Object { $_.Name -notin 'bin', 'obj' } |
		Copy-Item -Destination $projectDirectory -Recurse -Force
}

$project = Join-Path $projectDirectory 'CollectionViewScrollBenchmark.csproj'
$commonArguments = @('-nr:false', '-p:UseSharedCompilation=false')

if ($BuildTasks) {
	& $Dotnet build (Join-Path $MauiRoot 'Microsoft.Maui.BuildTasks.slnf') @commonArguments
	if ($LASTEXITCODE -ne 0) { throw "Building the MAUI build tasks failed ($LASTEXITCODE)." }
}

$tfm = & $Dotnet msbuild $project -getProperty:_MauiDotNetTfm -p:IncludeWindowsTargetFrameworks=false |
	Where-Object { $_ -match '^\s*net\d+\.\d+\s*$' } | Select-Object -First 1
if (-not $tfm) { throw "Could not read the target framework of $project." }
$tfm = $tfm.Trim()

$applicationId = "com.microsoft.maui.cvscrollbenchmark.$($Variant.ToLowerInvariant())"
$platformArguments = switch ($Platform) {
	'android' { @("-f:$tfm-android", '-r:android-arm64', '-p:IncludeIosTargetFrameworks=false', '-p:IncludeMacCatalystTargetFrameworks=false') }
	# The SDK's check for its exact Xcode version is skipped, as the repository's own Apple builds do.
	'maccatalyst' { @("-f:$tfm-maccatalyst", '-p:IncludeIosTargetFrameworks=false', '-p:IncludeAndroidTargetFrameworks=false', '-p:ValidateXcodeVersion=false') }
}

& $Dotnet build $project -c $Configuration "-p:ApplicationId=$applicationId" @platformArguments `
	'-p:IncludeMacOSTargetFrameworks=false' '-p:IncludeWindowsTargetFrameworks=false' '-p:IncludeTizenTargetFrameworks=false' `
	@commonArguments @(if ($Properties) { "-p:$Properties" })
if ($LASTEXITCODE -ne 0) { throw "Building the benchmark failed ($LASTEXITCODE)." }

$binDirectory = Join-Path $MauiRoot "artifacts/bin/CollectionViewScrollBenchmark/$Configuration/$tfm-$Platform"
switch ($Platform) {
	'android' {
		$apk = Get-ChildItem -Path $binDirectory -Recurse -Filter "$applicationId-Signed.apk" | Sort-Object LastWriteTime | Select-Object -Last 1
		if (-not $apk) { throw "No $applicationId-Signed.apk under $binDirectory." }
		$artifact = Join-Path $OutputDirectory "$Variant.apk"
		Copy-Item $apk.FullName $artifact -Force
	}
	'maccatalyst' {
		$app = Get-ChildItem -Path $binDirectory -Recurse -Directory -Filter 'CollectionViewScrollBenchmark.app' | Sort-Object LastWriteTime | Select-Object -Last 1
		if (-not $app) { throw "No CollectionViewScrollBenchmark.app under $binDirectory." }
		$artifact = Join-Path $OutputDirectory "$Variant/CollectionViewScrollBenchmark.app"
		if (Test-Path $artifact) { Remove-Item $artifact -Recurse -Force }
		New-Item -ItemType Directory -Force -Path (Split-Path $artifact) | Out-Null
		# ditto keeps the bundle's symbolic links and signature intact.
		& ditto $app.FullName $artifact
		if ($LASTEXITCODE -ne 0) { throw "Copying $($app.FullName) failed." }
	}
}

$commit = (& git -C $MauiRoot rev-parse HEAD).Trim()
$dirty = [bool](& git -C $MauiRoot status --porcelain --untracked-files=no -- src ':!src/Controls/tests/CollectionViewScrollBenchmark')
[ordered]@{
	variant = $Variant
	platform = $Platform
	applicationId = $applicationId
	artifact = $artifact
	mauiRoot = $MauiRoot
	commit = $commit
	subject = (& git -C $MauiRoot log -1 --format=%s).Trim()
	modifiedSources = $dirty
	built = (Get-Date).ToString('o')
} | ConvertTo-Json | Set-Content (Join-Path $OutputDirectory "$Variant.$Platform.json")

Write-Host "Built $Variant ($commit$(if ($dirty) { ', modified' })): $artifact"
