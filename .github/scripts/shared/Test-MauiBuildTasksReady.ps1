function Test-MauiBuildTasksReady {
    param(
        [Parameter(Mandatory = $true)]
        [string]$BuildTasksPath,
        [Parameter(Mandatory = $true)]
        [string]$RepoRoot
    )

    $targetsPath = Join-Path $RepoRoot 'src/Maui.InTree.targets'
    if (-not (Test-Path -LiteralPath $targetsPath -PathType Leaf)) {
        return $false
    }

    # Controls XAML uses analyzers; Resizetizer still provides MSBuild tasks.
    $requiredFiles = @(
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
    )

    # Older servicing targets may still require this build-task assembly.
    if (Select-String -LiteralPath $targetsPath -SimpleMatch 'Microsoft.Maui.Controls.Build.Tasks.dll' -Quiet) {
        $requiredFiles += 'Microsoft.Maui.Controls.Build.Tasks.dll'
    }

    foreach ($file in $requiredFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $BuildTasksPath $file) -PathType Leaf)) {
            return $false
        }
    }
    return $true
}
