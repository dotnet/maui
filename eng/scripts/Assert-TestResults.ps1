[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $ResultsDirectory,

    # Accept a run whose tests were all skipped. Use for a category shard whose
    # emptiness is enforced across the whole job rather than per shard.
    [switch] $AllowAllSkipped
)

$ErrorActionPreference = 'Stop'
$files = @(Get-ChildItem -LiteralPath $ResultsDirectory -Filter '*.trx' -Recurse -File)
if ($files.Count -eq 0) {
    throw "No real TRX results were produced in '$ResultsDirectory'."
}

$executedTotal = 0
foreach ($file in $files) {
    $settings = [System.Xml.XmlReaderSettings]::new()
    $settings.DtdProcessing = [System.Xml.DtdProcessing]::Prohibit
    $settings.XmlResolver = $null
    $reader = [System.Xml.XmlReader]::Create($file.FullName, $settings)
    try {
        $document = [System.Xml.XmlDocument]::new()
        $document.XmlResolver = $null
        $document.Load($reader)
    }
    finally {
        $reader.Dispose()
    }

    $summary = $document.SelectSingleNode("/*[local-name()='TestRun']/*[local-name()='ResultSummary']")
    $counters = $document.SelectSingleNode("/*[local-name()='TestRun']/*[local-name()='ResultSummary']/*[local-name()='Counters']")
    $results = $document.SelectNodes("/*[local-name()='TestRun']/*[local-name()='Results']/*[local-name()='UnitTestResult']")
    # A category whose tests are all skipped on this platform is still a real run;
    # emptiness is enforced across the whole job below.
    $allSkipped = $counters -and $results.Count -gt 0 -and
        [int]$counters.total -gt 0 -and [int]$counters.notExecuted -eq [int]$counters.total
    if (!$counters -or $results.Count -eq 0 -or ([int]$counters.executed -le 0 -and !$allSkipped)) {
        throw "TRX '$($file.FullName)' contains no executed tests."
    }
    $executedTotal += [int]$counters.executed
    if ([int]$counters.failed -gt 0 -or [int]$counters.error -gt 0 -or
        [int]$counters.aborted -gt 0 -or [int]$counters.timeout -gt 0 -or
        $summary.outcome -notin @('Completed', 'Passed')) {
        throw "TRX '$($file.FullName)' reports failed or incomplete tests."
    }
}

if ($executedTotal -le 0 -and !$AllowAllSkipped) {
    throw "No TRX in '$ResultsDirectory' executed any tests."
}
