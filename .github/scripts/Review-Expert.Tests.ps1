#!/usr/bin/env pwsh
#Requires -Modules Pester
<#
.SYNOPSIS
    Pester tests for the expert-review dimension routing in Review-Expert.ps1.

    Get-ExpertExpectedDimensions mirrors the Dimension Routing section of
    .github/agents/maui-expert-reviewer.md and refuses to run when that section's
    pinned hash changes. These tests keep the mirrored rules, the hash, and the
    rulebook headings in sync.

.EXAMPLE
    Invoke-Pester ./Review-Expert.Tests.ps1 -Output Detailed
#>

BeforeAll {
    # Review-Expert.ps1 runs a stage at top level, so load only the routing functions from its AST.
    $scriptPath = Join-Path $PSScriptRoot 'Review-Expert.ps1'
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref]$null, [ref]$null)
    foreach ($name in 'Get-ExpertExpectedDimensions', 'Get-ExpertDimensionNames', 'Get-ExpertSeverity', 'Test-ExpertBlocking',
        'Get-ExpertDeclinedThreads', 'Find-ExpertDeclinedMatch', 'Get-ExpertFindings', 'Assert-ExpertPath', 'Get-ExpertUnfinishedDimensions',
        'Test-ExpertRunTestsResult') {
        $function = $ast.Find({
                param($node)
                $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name
            }, $true)
        $definition = $function.Extent.Text.Replace('$PSScriptRoot', "'$PSScriptRoot'")
        . ([scriptblock]::Create($definition))
    }

    function Get-RoutedDimensions([string]$Path) {
        # The function returns its ids as a single array object; unroll it so Should sees the ids.
        $ids = Get-ExpertExpectedDimensions -Paths @($Path) -Diff ''
        $ids | ForEach-Object { [int]$_ }
    }

    function Get-DiffDimensions([string[]]$Paths, [string]$Diff) {
        $ids = Get-ExpertExpectedDimensions -Paths $Paths -Diff $Diff
        $ids | ForEach-Object { [int]$_ }
    }
}

Describe 'Get-ExpertDimensionNames' {
    It 'reads all 32 dimension headings from the rulebook' {
        (Get-ExpertDimensionNames).Count | Should -Be 32
    }
}

Describe 'Get-ExpertExpectedDimensions' {
    It 'matches the pinned routing hash of the rulebook' {
        { Get-RoutedDimensions 'README.md' } | Should -Not -Throw
    }

    It 'routes <Path> to Handler Mapper and Property Patterns' -ForEach @(
        @{ Path = 'src/Controls/src/Core/Button/Button.Mapper.cs' }
        @{ Path = 'src/Core/src/PropertyMapperExtensions.cs' }
        @{ Path = 'src/Core/src/CommandMapper.cs' }
        @{ Path = 'src/Core/src/MappingCustomizationSequence.cs' }
        @{ Path = 'src/Controls/tests/Core.UnitTests/VisualElementMapperTests.cs' }
        @{ Path = 'src/Controls/tests/DeviceTests/MapperTests.cs' }
    ) {
        Get-RoutedDimensions $Path | Should -Contain 3
    }

    It 'does not route <Path> to Handler Mapper and Property Patterns' -ForEach @(
        @{ Path = 'src/Controls/src/Core/Button/Button.cs' }
        @{ Path = 'docs/design/HandlerResolution.md' }
        @{ Path = 'src/Controls/tests/Core.UnitTests/ButtonUnitTest.cs' }
    ) {
        Get-RoutedDimensions $Path | Should -Not -Contain 3
    }

    It 'routes any C# change to Backward Compatibility, and to Trimming/AOT only for trimming-relevant code' {
        $dimensions = Get-RoutedDimensions 'src/Controls/src/Core/Button/Button.cs'
        $dimensions | Should -Contain 12
        $dimensions | Should -Not -Contain 18
        $diff = "diff --git a/src/Controls/src/Core/Button/Button.cs b/src/Controls/src/Core/Button/Button.cs`n+[ElementHandler(typeof(ButtonHandler))]"
        Get-DiffDimensions @('src/Controls/src/Core/Button/Button.cs') $diff | Should -Contain 18
    }

    It 'always routes Logic and Correctness and Regression Prevention, but not the conditional dimensions' {
        $dimensions = Get-RoutedDimensions 'src/Controls/src/Core/Button/Button.cs'
        $dimensions | Should -Contain 5
        $dimensions | Should -Contain 6
        foreach ($id in 7, 16, 31) { $dimensions | Should -Not -Contain $id }
    }

    It 'routes Complexity Reduction only when 300 or more lines of shipped source are added' {
        $header = "diff --git a/src/Core/src/Foo.cs b/src/Core/src/Foo.cs`n--- a/src/Core/src/Foo.cs`n+++ b/src/Core/src/Foo.cs`n"
        $paths = @('src/Core/src/Foo.cs')
        Get-DiffDimensions $paths ($header + ("+x`n" * 299)) | Should -Not -Contain 16
        Get-DiffDimensions $paths ($header + ("+x`n" * 300)) | Should -Contain 16
        $tests = "diff --git a/src/Core/tests/Foo.cs b/src/Core/tests/Foo.cs`n" + ("+x`n" * 400)
        Get-DiffDimensions @('src/Core/tests/Foo.cs') $tests | Should -Not -Contain 16
    }

    It 'routes Public API Surface for <Path>' -ForEach @(
        @{ Path = 'src/Controls/src/Core/PublicAPI/net/PublicAPI.Unshipped.txt' }
        @{ Path = 'src/Core/src/PublicAPI/net/PublicAPI.Shipped.txt' }
    ) {
        Get-RoutedDimensions $Path | Should -Contain 7
    }

    It 'does not route a docs-only change to Backward Compatibility or Trimming/AOT' {
        $dimensions = Get-RoutedDimensions 'docs/design/HandlerResolution.md'
        $dimensions | Should -Not -Contain 12
        $dimensions | Should -Not -Contain 18
    }
}

Describe 'Test-ExpertRunTestsResult' {
    It 'drops a bot /review run-tests result comment: <Body>' -ForEach @(
        @{ Body = "<!-- review-run-tests-all -->`n| Suite | Result |" }
        @{ Body = "`n<!-- review-run-tests -->`n### UI tests" }
    ) {
        Test-ExpertRunTestsResult @{ user = @{ type = 'Bot' }; body = $Body } | Should -BeTrue
    }

    It 'keeps <Name>' -ForEach @(
        @{ Name = 'a maintainer comment quoting the marker'; Type = 'User'; Body = '<!-- review-run-tests-all --> please look' }
        @{ Name = 'an Autopilot status comment'; Type = 'Bot'; Body = '## MAUI Autopilot — Started' }
        @{ Name = 'a readiness comment'; Type = 'Bot'; Body = '## MAUI Autopilot readiness — Not ready' }
    ) {
        Test-ExpertRunTestsResult @{ user = @{ type = $Type }; body = $Body } | Should -BeFalse
    }
}

Describe 'Test-ExpertBlocking' {
    It 'blocks on <Severity> when critical-only is <CriticalOnly>: <Expected>' -ForEach @(
        @{ Severity = 'critical'; CriticalOnly = $false; Expected = $true }
        @{ Severity = 'major'; CriticalOnly = $false; Expected = $true }
        @{ Severity = 'moderate'; CriticalOnly = $false; Expected = $false }
        @{ Severity = 'minor'; CriticalOnly = $false; Expected = $false }
        @{ Severity = 'critical'; CriticalOnly = $true; Expected = $true }
        @{ Severity = 'major'; CriticalOnly = $true; Expected = $false }
    ) {
        Test-ExpertBlocking "**[$Severity] Logic and Correctness Verification** - text" $CriticalOnly | Should -Be $Expected
    }
}

Describe 'unfinished dimensions of an earlier review' {
    It 'keeps a complete review scoped with nothing to re-run' {
        $unfinished = Get-ExpertUnfinishedDimensions "## Expert Review - 2 findings (1 blocking)"
        $null -eq $unfinished | Should -BeFalse
        @($unfinished).Count | Should -Be 0
    }
    It 'keeps a review scoped when only the final check did not finish' {
        $unfinished = Get-ExpertUnfinishedDimensions "Source assessment incomplete (8/8 dimensions); finding count is partial."
        $null -eq $unfinished | Should -BeFalse
        @($unfinished).Count | Should -Be 0
    }
    It 're-runs the dimensions a partly incomplete review names' {
        $body = "Source assessment incomplete (9/11 dimensions); finding count is partial.`n`n" +
            "Dimensions that didn't finish (the next Autopilot review runs them again): 9 Regression Prevention and Test Coverage; 24 XAML & Bindings."
        $unfinished = Get-ExpertUnfinishedDimensions $body
        $unfinished | Should -Be @(9, 24)
    }
    It 'falls back to a full review for <Name>' -ForEach @(
        @{ Name = 'a review that assessed nothing'; Body = 'Source assessment incomplete (0/11 dimensions); finding count is partial.' }
        @{ Name = 'an incomplete review without the list'; Body = 'Source assessment incomplete (10/12 dimensions); finding count is partial.' }
    ) {
        $null -eq (Get-ExpertUnfinishedDimensions $Body) | Should -BeTrue
    }
}

Describe 'finding severity caps' {
    BeforeAll {
        $paths = [Collections.Generic.HashSet[string]]::new([string[]]@('src/A.cs'))
        $finding = { param($Body) ,@(@{ path = 'src/A.cs'; line = 3; body = $Body }) }
    }
    It 'accepts a <Severity> Behavioral Change Disclosure finding' -ForEach @(
        @{ Severity = 'major' }, @{ Severity = 'moderate' }, @{ Severity = 'minor' }
    ) {
        @(Get-ExpertFindings (& $finding "**[$Severity] Behavioral Change Disclosure** - x") $paths).Count | Should -Be 1
    }
    It 'rejects a critical Behavioral Change Disclosure finding' {
        { Get-ExpertFindings (& $finding '**[critical] Behavioral Change Disclosure** - x') $paths } | Should -Throw '*major severity cap*'
    }
}

Describe 'declined findings' {
    BeforeAll {
        $bot = @{ login = 'github-actions[bot]' }
        $notChanged = "**MAUI Autopilot** $([char]0x00B7) round 2`n`n$([char]0x274C) Not changed. A plain UIView does not report it."
        $inline = @(
            @{ id = 1; user = $bot; path = 'src/A.cs'; line = 367; body = '**[moderate] Handler Mapper and Property Patterns** - x' }
            @{ id = 2; user = $bot; in_reply_to_id = 1; body = $notChanged }
            @{ id = 3; user = $bot; path = 'src/B.cs'; line = 10; body = '**[major] Logic and Correctness Verification** - y' }
            @{ id = 4; user = $bot; in_reply_to_id = 3; body = "**MAUI Autopilot** $([char]0x00B7) round 2`n`n$([char]0x2705) Fixed in abc." }
            @{ id = 5; user = $bot; path = 'src/D.cs'; line = 40; body = '**[major] Behavioral Change Disclosure** - z' }
            @{ id = 6; user = $bot; in_reply_to_id = 5; body = "**MAUI Autopilot** $([char]0x00B7) round 2`n`n$([char]0x274C) Needs a maintainer decision. Opt-in on net11?" }
        )
        $declined = Get-ExpertDeclinedThreads $inline
    }
    It 'finds only threads a fix round answered Not changed or left for a maintainer decision' {
        @($declined).Count | Should -Be 2
        @($declined.path) | Should -Be @('src/A.cs', 'src/D.cs')
    }
    It 'matches a reworded <Severity> finding at <Path>:<Line>: <Expected>' -ForEach @(
        @{ Severity = 'moderate'; Path = 'src/A.cs'; Line = 370; Expected = $true }
        @{ Severity = 'major'; Path = 'src/A.cs'; Line = 357; Expected = $true }
        @{ Severity = 'moderate'; Path = 'src/A.cs'; Line = 378; Expected = $false }
        @{ Severity = 'moderate'; Path = 'src/C.cs'; Line = 367; Expected = $false }
        @{ Severity = 'critical'; Path = 'src/A.cs'; Line = 367; Expected = $false }
    ) {
        $finding = @{ path = $Path; line = $Line; body = "**[$Severity] Accessibility** - reworded" }
        [bool](Find-ExpertDeclinedMatch $finding $declined) | Should -Be $Expected
    }
}
