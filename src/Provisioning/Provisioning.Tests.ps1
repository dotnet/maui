BeforeAll {
    $script:dotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
    $script:originalPath = $env:PATH
    $script:architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
    [xml] $script:project = Get-Content (Join-Path $PSScriptRoot 'Provisioning.csproj') -Raw
    $target = $project.SelectSingleNode("/Project/Target[@Name='ProvisionAppiumNode']")
    $download = $target.SelectSingleNode('DownloadFile')
    $unexpectedDownload = $project.CreateElement('Error')
    $unexpectedDownload.SetAttribute('Condition', $download.GetAttribute('Condition'))
    $unexpectedDownload.SetAttribute('Text', 'The Node archive was not found at the expected location.')
    $null = $target.ReplaceChild($unexpectedDownload, $download)
    $script:nodeTarget = $target.OuterXml

    function Invoke-NodeProvisioning {
        param(
            [string] $NodeVersion = '20.3.1',
            [string] $NpmVersion = '9.6.7',
            [int] $ToolExitCode = 0,
            [bool] $Windows = $true,
            [switch] $NoTrailingSeparator,
            [switch] $CorruptArchive,
            [switch] $MissingNpm
        )

        $root = Join-Path $TestDrive ([Guid]::NewGuid().ToString('N'))
        $tools = Join-Path $root 'old tools'
        $artifacts = Join-Path $root 'artifacts with spaces'
        $nodeRoot = Join-Path $artifacts 'tools/node'
        $name = "node-v24.0.0-win-$script:architecture"
        $payload = Join-Path $root "payload/$name"
        New-Item -ItemType Directory -Path $tools, $nodeRoot, $payload -Force | Out-Null

        foreach ($tool in @{ node = $NodeVersion; npm = $NpmVersion }.GetEnumerator()) {
            $extension = if ($IsWindows) { '.cmd' } else { '' }
            $file = Join-Path $tools "$($tool.Key)$extension"
            $prefix = if ($tool.Key -eq 'node') { 'v' } else { '' }
            $contents = if ($IsWindows) {
                "@echo off`r`necho $prefix$($tool.Value)`r`nexit /b $ToolExitCode`r`n"
            } else {
                "#!/bin/sh`nprintf '%s\n' '$prefix$($tool.Value)'`nexit $ToolExitCode`n"
            }
            Set-Content -LiteralPath $file -Value $contents -NoNewline
            if (!$IsWindows) {
                [IO.File]::SetUnixFileMode($file, [IO.UnixFileMode]'UserRead,UserWrite,UserExecute')
            }
        }

        Set-Content -LiteralPath (Join-Path $payload 'node.exe') -Value 'test Node payload'
        if (!$MissingNpm) {
            Set-Content -LiteralPath (Join-Path $payload 'npm.cmd') -Value 'test npm payload'
        }
        $archive = Join-Path $nodeRoot "$name.zip"
        [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $root 'payload'), $archive)
        $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
        if ($CorruptArchive) {
            Add-Content -LiteralPath $archive -Value 'corrupted after hashing'
        }

        $pathResult = Join-Path $root 'path.txt'
        $probeCommand = if ($IsWindows) {
            "echo %PATH%> `"$pathResult`""
        } else {
            "printf '%s' `"`$PATH`" > `"$pathResult`""
        }
        $escape = { param($value) [Security.SecurityElement]::Escape([string] $value) }
        $testProject = Join-Path $root 'provision.proj'
        $artifactsDir = if ($NoTrailingSeparator) { $artifacts } else { "$artifacts/" }
        @"
<Project>
  <PropertyGroup>
    <IsWindows>$Windows</IsWindows>
    <ArtifactsDir>$(& $escape $artifactsDir)</ArtifactsDir>
    <AppiumWindowsNodeVersion>24.0.0</AppiumWindowsNodeVersion>
    <AppiumWindowsNodeX64Sha256>$hash</AppiumWindowsNodeX64Sha256>
    <AppiumWindowsNodeArm64Sha256>$hash</AppiumWindowsNodeArm64Sha256>
    <TF_BUILD>True</TF_BUILD>
  </PropertyGroup>
  $script:nodeTarget
  <Target Name="Probe" DependsOnTargets="ProvisionAppiumNode">
    <Exec Command="$(& $escape $probeCommand)"
          EnvironmentVariables="`$(_AppiumEnvironment)" />
  </Target>
</Project>
"@ | Set-Content -LiteralPath $testProject

        try {
            $env:PATH = "$tools$([IO.Path]::PathSeparator)$script:originalPath"
            $output = & $script:dotnet msbuild $testProject -nologo -t:Probe -verbosity:minimal 2>&1
            $exitCode = $LASTEXITCODE
            @{
                ExitCode = $exitCode
                Output = $output -join "`n"
                ExpectedPath = "$(Join-Path $nodeRoot $name);$env:PATH"
                OriginalPath = $env:PATH
                Path = if (Test-Path -LiteralPath $pathResult) { [IO.File]::ReadAllText($pathResult).TrimEnd("`r", "`n") } else { '' }
                ArchiveExists = Test-Path -LiteralPath $archive
                NodeExists = Test-Path -LiteralPath (Join-Path $nodeRoot "$name/node.exe")
            }
        }
        finally {
            $env:PATH = $script:originalPath
        }
    }
}

Describe 'Windows Appium Node provisioning' {
    It 'bootstraps the old CI runtime and preserves PATH (no trailing separator: <WithoutSeparator>)' -TestCases @(
        @{ WithoutSeparator = $false }
        @{ WithoutSeparator = $true }
    ) {
        param($WithoutSeparator)
        $result = Invoke-NodeProvisioning -NoTrailingSeparator:$WithoutSeparator
        $result.ExitCode | Should -Be 0 -Because $result.Output
        $result.NodeExists | Should -BeTrue
        $result.Path | Should -BeExactly $result.ExpectedPath
        $result.Output | Should -Match '##vso\[task.prependpath\]'
    }

    It 'also bootstraps when Node is supported but npm is too old' {
        $result = Invoke-NodeProvisioning -NodeVersion '24.0.0' -NpmVersion '9.6.7'
        $result.ExitCode | Should -Be 0 -Because $result.Output
        $result.Path | Should -BeExactly $result.ExpectedPath
    }

    It 'bootstraps when the installed version probes fail' {
        $result = Invoke-NodeProvisioning -ToolExitCode 1
        $result.ExitCode | Should -Be 0 -Because $result.Output
        $result.Path | Should -BeExactly $result.ExpectedPath
    }

    It 'reuses supported Node and npm without downloading or changing PATH' {
        $result = Invoke-NodeProvisioning -NodeVersion '24.0.0' -NpmVersion '11.0.0' -CorruptArchive
        $result.ExitCode | Should -Be 0 -Because $result.Output
        $result.NodeExists | Should -BeFalse
        $result.Path | Should -BeExactly $result.OriginalPath
        $result.Output | Should -Not -Match '##vso\[task.prependpath\]'
    }

    It 'does not bootstrap or change PATH for other platforms' {
        $result = Invoke-NodeProvisioning -Windows $false -CorruptArchive
        $result.ExitCode | Should -Be 0 -Because $result.Output
        $result.NodeExists | Should -BeFalse
        $result.Path | Should -BeExactly $result.OriginalPath
    }

    It 'rejects and removes a corrupt download before extraction' {
        $result = Invoke-NodeProvisioning -CorruptArchive
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'failed SHA256 verification'
        $result.NodeExists | Should -BeFalse
        $result.ArchiveExists | Should -BeFalse
    }

    It 'fails if the archive is missing npm instead of reporting success' {
        $result = Invoke-NodeProvisioning -MissingNpm
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'did not provide node.exe and npm.cmd'
    }
}
