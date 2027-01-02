# Provision before Arcade's SDK projects cache the workload manifests being replaced.
MSBuild (Join-Path $EngRoot 'Tools.props') /t:InitInternalTooling /p:RepoRoot=$RepoRoot @properties
$script:properties = @($properties) + '/p:SkipInitInternalTooling=true'
