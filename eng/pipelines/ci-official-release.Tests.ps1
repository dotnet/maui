#Requires -Modules Pester

Describe 'ci-official-release.yml' {
  BeforeAll {
    $pipelinePath = Join-Path $PSScriptRoot 'ci-official-release.yml'
    $pipeline = Get-Content -LiteralPath $pipelinePath -Raw
    $nonWorkloadTemplate = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot 'common/non-workload-publish.yml') -Raw
    $esrpTemplate = Get-Content -LiteralPath (
      Join-Path $PSScriptRoot 'common/esrp-nuget-publish.yml') -Raw
  }

  It 'gathers NuGet package assets without downloading symbol blobs' {
    $assignmentPattern = '(?m)^\s*' +
      [regex]::Escape('$packageAssetFilter') +
      " = '([^']+)'\s*`$"
    $filterMatch = [regex]::Match(
      $pipeline,
      $assignmentPattern)

    $filterMatch.Success | Should -BeTrue
    $packageAssetFilter = $filterMatch.Groups[1].Value
    'Microsoft.Maui.Controls.Foldable' | Should -Match $packageAssetFilter
    'SkiaSharp.Views.Maui.Controls' | Should -Match $packageAssetFilter
    'assets/symbols/dotnet-maui/Microsoft.Maui.Controls.Foldable.symbols.nupkg' |
      Should -Not -Match $packageAssetFilter
    'assets/symbols/mono-SkiaSharp/SkiaSharp.symbols.nupkg' |
      Should -Not -Match $packageAssetFilter
    $pipeline | Should -Match '!\$_.nonShipping -and \$_.name -match \$packageAssetFilter'
  }

  It 'keeps workload gathering fail-fast and validates non-workload misses' {
    $gatherCommands = [regex]::Matches($pipeline, '(?m)^\s*& \$darc @gatherArguments.*$')

    $gatherCommands.Count | Should -Be 1
    $pipeline | Should -Match ([regex]::Escape("'--asset-filter', `$packageAssetFilter"))
    $pipeline | Should -Match '(?s)if \(!\$releaseWorkload\) \{\s*\$gatherArguments \+= ''--continue-on-error'''
    $pipeline | Should -Match '(?s)& \$darc @gatherArguments.*?if \(\$gatherFailed -and \$releaseWorkload\) \{\s*throw'
    $pipeline | Should -Match 'missing selected packages must already exist on NuGet\.org'
    $pipeline | Should -Match '(?s)if \(\$gatherFailed\) \{.*?Write-Warning.*?\$LASTEXITCODE = 0'
  }

  It 'rejects duplicate package file names before copying release artifacts' {
    $duplicateCheck = [regex]::Match(
      $pipeline,
      '(?s)\$fileNameDuplicates = @\(\$identities \| Group-Object fileName.*?' +
      'throw "[^"]*duplicate package file names.*?' +
      '\$packageSet\.Packages \| Copy-Item')

    $duplicateCheck.Success | Should -BeTrue
  }

  It 'infers workload releases from the workload repositories' {
    $pipeline | Should -Not -Match '(?m)^- name: releaseWorkload$'
    @([regex]::Matches($pipeline, "in\(parameters\.ghRepo, 'android', 'macios', 'maui'\)")).Count |
      Should -Be 1
    $pipeline | Should -Match '(?s)- name: isWorkload.*?value: \$\{\{ and'
    $pipeline | Should -Match '\$releaseWorkload = \[bool\]::Parse\(\$env:IS_WORKLOAD\)'
    $pipeline | Should -Match '--skip-assets-publishing'
    $nonWorkloadTemplate | Should -Not -Match 'skip-assets-publishing|add-build-to-channel'
  }

  It 'selects the requested BAR build when several builds share a commit' {
    $lookup = [regex]::Match($pipeline, '(?ms)^ +\$darc = Get-Darc\r?\n(.+?^ +\$barId = \$build\.id)\r?$')
    $lookup.Success | Should -BeTrue
    $resolveBuild = [scriptblock]::Create(
      $lookup.Groups[1].Value.Replace('$(System.AccessToken)', 'test-token') + "`n" + '$barId'
    )
    $sourceRepository = 'https://github.com/dotnet/android-libraries'
    $commitHash = 'a' * 40
    $availableBuilds = foreach ($id in 102, 101) {
      @{ id = $id; commit = $commitHash; gitHubRepository = $sourceRepository }
    }
    $darc = {
      $idOption = [array]::IndexOf($args, '--id')
      if ($idOption -ge 0) {
        if ($args -contains '--repo' -or $args -contains '--commit') {
          throw 'Darc does not allow --id with --repo or --commit.'
        }
        $availableBuilds | Where-Object id -eq $args[$idOption + 1] | ConvertTo-Json
      }
      else {
        $availableBuilds | ConvertTo-Json
      }
    }
    $LASTEXITCODE = 0
    $barBuildId = 'skip'
    (& $resolveBuild) | Should -Be 102
    $barBuildId = '101'
    (& $resolveBuild) | Should -Be 101
    $commitHash = 'skip'
    (& $resolveBuild) | Should -Be 101
    $commitHash = 'b' * 40
    { & $resolveBuild } | Should -Throw '*commit*does not match*'
  }

  It 'publishes a generic audit before approval and supports dry runs' {
    $pipeline | Should -Match 'artifactName: NuGetReleaseAudit'
    $nonWorkloadTemplate | Should -Match '(?s)dependsOn: prepare_release.*ManualValidation@0'
    $pipeline | Should -Match ("eq\(parameters\.pushPackages, true\), eq\(variables\.hasReleaseSource, 'true'\)" +
      '\) \}\}:\r?\n      - template: /eng/pipelines/common/non-workload-publish\.yml@self')
    $nonWorkloadTemplate | Should -Match '(?s)-Action FilterExisting.*?esrp-nuget-publish\.yml@self'
    $esrpTemplate | Should -Match "(?s)task: EsrpRelease@14.*?eq\(variables\['NuGetPackagesToPublish'\], 'true'\)"
    $pipeline | Should -Match 'barBuildId = \[int\] \$barId'
    $pipeline | Should -Not -Match '(?m)^- name: nugetPublishServiceConnection$'
    $pipeline | Should -Not -Match '(?m)^- name: nugetAlreadyAttemptedNonWorkloadFilters$'
    $pipeline | Should -Not -Match 'HasPackages'
    $nonWorkloadTemplate | Should -Not -Match 'HasPackages'
  }

  It 'uses the original repository text inputs and rejects workload manifests on the inferred non-workload path' {
    $pipeline | Should -Match '(?s)- name: ghRepo.*?default: maui'
    $pipeline | Should -Match '(?s)- name: ghOwner.*?default: dotnet'
    $pipeline | Should -Not -Match '(?s)- name: ghRepo.*?values:'
    $pipeline | Should -Match 'Repository.*is not enabled for this release pipeline'
    $pipeline | Should -Match "(?m)^\s*'https://github\.com/dotnet/maui',\r?$"
    $pipeline | Should -Match "(?m)^\s*'https://github\.com/dotnet/maui-labs',\r?$"
    $pipeline | Should -Match "(?m)^\s*'https://github\.com/dotnet/android',\r?$"
    $pipeline | Should -Match "(?m)^\s*'https://github\.com/dotnet/macios',\r?$"
    $pipeline | Should -Match "(?m)^\s*'https://github\.com/dotnet/android-libraries',\r?$"
    $pipeline | Should -Match "(?m)^\s*'https://github\.com/mono/skiasharp',\r?$"
    $pipeline | Should -Match "(?m)^\s*'https://github\.com/mono/skiasharp\.extended'\r?$"
    $pipeline | Should -Match 'non-workload release cannot contain workload manifest'
    $pipeline | Should -Match '(?s)Name = ''NuGet packages''.*?Packages = \$selectedPackages.*?Identities = \$selectedIdentities'
    $pipeline | Should -Match '(?s)-Action FilterExisting.*?selectedPackages.*?stagedPackages'
    $pipeline | Should -Match 'belongs to ''\$repository'', not ''\$sourceRepository'''
    $pipeline | Should -Match '(?s)\$barPackageAssets = @\(\$build\.assets.*?\$selectedBarAssets = @\(\$barPackageAssets'
    $pipeline | Should -Match 'Gathered packages are absent from the selected BAR assets'
  }

  It 'supports package selection and rejects workload recovery filters for non-workload releases' {
    $pipeline | Should -Match '(?s)\$selectedPackages = @\(\$allPackages \| Where-Object \{.*?' +
      'Test-AnyFilter \$_.Name \$includeFilters.*?' +
      'Test-AnyFilter \$_.Name \$excludeFilters.*?' +
      'Package filtering selected no non-workload NuGet packages'
    $pipeline | Should -Match '(?s)else \{.*?\$unsupportedFilters = @\(@\(.*?' +
      'nugetAlreadyAttemptedPackFilters.*?nugetAlreadyAttemptedManifestFilters.*?' +
      '\) \| Where-Object \{ \$_.Values.Count -gt 0 \}\).*?' +
      'Non-workload releases do not support workload recovery filters'
    $pipeline | Should -Match 'NUGET_ALREADY_ATTEMPTED_PACK_FILTERS: \$\{\{ parameters\.nugetAlreadyAttemptedPackFilters \}\}'
    $pipeline | Should -Match 'NUGET_ALREADY_ATTEMPTED_MANIFEST_FILTERS: \$\{\{ parameters\.nugetAlreadyAttemptedManifestFilters \}\}'
  }
}
