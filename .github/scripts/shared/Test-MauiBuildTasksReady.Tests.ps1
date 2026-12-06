BeforeAll {
    . (Join-Path $PSScriptRoot 'Test-MauiBuildTasksReady.ps1')
}

Describe 'Candidate build-task readiness' {
    BeforeEach {
        $repoRoot = Join-Path $TestDrive ([Guid]::NewGuid().ToString('N'))
        $buildTasksPath = Join-Path $repoRoot '.buildtasks'
        $sourcePath = Join-Path $repoRoot 'src'
        New-Item -ItemType Directory -Path $buildTasksPath, $sourcePath -Force | Out-Null
        $targetsPath = Join-Path $sourcePath 'Maui.InTree.targets'
        Set-Content -LiteralPath $targetsPath -Value '<Project />'
        @(
            'Microsoft.Maui.Core.props',
            'Microsoft.Maui.Core.targets',
            'Microsoft.Maui.Core.After.targets',
            'Microsoft.Maui.Controls.Build.Tasks.props',
            'Microsoft.Maui.Controls.Build.Tasks.targets',
            'Microsoft.Maui.Resizetizer.props',
            'Microsoft.Maui.Resizetizer.targets',
            'Microsoft.Maui.Controls.SourceGen.dll',
            'Microsoft.Maui.Controls.BindingSourceGen.dll',
            'Microsoft.Maui.Core.HybridWebViewSourceGen.dll',
            'Microsoft.Maui.Resizetizer.dll'
        ) | ForEach-Object {
            New-Item -ItemType File -Path (Join-Path $buildTasksPath $_) -Force | Out-Null
        }
    }

    It 'accepts generator-based tasks without the older build-task assembly' {
        Test-MauiBuildTasksReady -BuildTasksPath $buildTasksPath -RepoRoot $repoRoot | Should -BeTrue
    }

    It 'rejects a missing required file: <file>' -TestCases @(
        @{ file = 'Microsoft.Maui.Controls.SourceGen.dll' }
        @{ file = 'Microsoft.Maui.Controls.BindingSourceGen.dll' }
        @{ file = 'Microsoft.Maui.Core.HybridWebViewSourceGen.dll' }
        @{ file = 'Microsoft.Maui.Resizetizer.dll' }
        @{ file = 'Microsoft.Maui.Controls.Build.Tasks.props' }
        @{ file = 'Microsoft.Maui.Controls.Build.Tasks.targets' }
    ) {
        param($file)
        Remove-Item -LiteralPath (Join-Path $buildTasksPath $file)
        Test-MauiBuildTasksReady -BuildTasksPath $buildTasksPath -RepoRoot $repoRoot | Should -BeFalse
    }

    It 'requires the build-task assembly for older targets that use it' {
        Set-Content -LiteralPath $targetsPath -Value 'Microsoft.Maui.Controls.Build.Tasks.dll'
        Test-MauiBuildTasksReady -BuildTasksPath $buildTasksPath -RepoRoot $repoRoot | Should -BeFalse
        New-Item -ItemType File -Path (Join-Path $buildTasksPath 'Microsoft.Maui.Controls.Build.Tasks.dll') | Out-Null
        Test-MauiBuildTasksReady -BuildTasksPath $buildTasksPath -RepoRoot $repoRoot | Should -BeTrue
    }

    It 'rejects a checkout without in-tree targets' {
        Remove-Item -LiteralPath $targetsPath
        Test-MauiBuildTasksReady -BuildTasksPath $buildTasksPath -RepoRoot $repoRoot | Should -BeFalse
    }
}
