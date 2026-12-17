using System.Text.Json;

namespace Microsoft.Maui.IntegrationTests;

[Trait("Category", "Build")]
public class DotNetProjectTests
{
	readonly ITestOutputHelper _output;

	public DotNetProjectTests(ITestOutputHelper output)
	{
		_output = output;
	}

	[Fact]
	public void ServicingWorkloadManifestVersionsUseSdkPatchWithoutChangingPackageIds()
	{
		var projectFile = Path.Combine(TestEnvironment.GetMauiDirectory(), "src", "DotNet", "Dependencies", "Workloads.csproj");
		using var result = EvaluateProject(
			projectFile,
			"-getItem:PackageDownload " +
			"-p:MicrosoftDotnetSdkInternalPackageVersion=11.0.101-servicing.12345.1 " +
			"-p:MicrosoftNETCoreAppRefPackageVersion=11.0.1");

		var downloads = result.RootElement.GetProperty("Items").GetProperty("PackageDownload").EnumerateArray().ToArray();
		foreach (var packageId in new[]
		{
			"Microsoft.NET.Workload.Mono.ToolChain.Current.Manifest-11.0.100",
			"Microsoft.NET.Workload.Mono.ToolChain.net11.Manifest-11.0.100",
			"Microsoft.NET.Workload.Emscripten.Current.Manifest-11.0.100",
			"Microsoft.NET.Workload.Emscripten.net11.Manifest-11.0.100",
		})
		{
			var download = Assert.Single(downloads, item => item.GetProperty("Identity").GetString() == packageId);
			Assert.Equal("[11.0.101]", download.GetProperty("Version").GetString());
		}
	}

	[Fact]
	public void WorkloadInstallPathsAreIndependentOfTrailingSeparator()
	{
		var projectFile = Path.Combine(
			TestEnvironment.GetMauiDirectory(),
			"src",
			"DotNet",
			"DotNet.csproj");
		var sdkVersion = DotnetInternal.RunForOutput(
			"--version",
			"",
			out var exitCode,
			timeoutInSeconds: 60,
			output: _output).Trim();
		Assert.True(exitCode == 0, $"Unable to determine the installed .NET SDK version: {sdkVersion}");
		Assert.False(string.IsNullOrEmpty(sdkVersion), "The .NET SDK version was empty.");

		var extensionsPathWithoutSeparator = Path.Combine(
			TestEnvironment.GetMauiDirectory(),
			".dotnet",
			"sdk",
			sdkVersion);
		Assert.True(
			Directory.Exists(extensionsPathWithoutSeparator),
			$"The repo-local .NET SDK directory does not exist: {extensionsPathWithoutSeparator}");
		var extensionsPathWithSeparator = extensionsPathWithoutSeparator + Path.DirectorySeparatorChar;

		var withoutSeparator = GetWorkloadPaths(projectFile, extensionsPathWithoutSeparator);
		var withSeparator = GetWorkloadPaths(projectFile, extensionsPathWithSeparator);

		Assert.Equal(withSeparator, withoutSeparator);
		Assert.True(
			withoutSeparator.ExtensionsPath.EndsWith(
				Path.DirectorySeparatorChar.ToString(),
				StringComparison.Ordinal) ||
			withoutSeparator.ExtensionsPath.EndsWith(
				Path.AltDirectorySeparatorChar.ToString(),
				StringComparison.Ordinal));
		Assert.Equal(
			Path.GetFullPath(Path.Combine(
				withoutSeparator.ExtensionsPath,
				"..",
				"..",
				"sdk-manifests",
				withoutSeparator.ManifestBand)),
			Path.GetFullPath(withoutSeparator.ManifestDirectory));
		Assert.Equal(
			Path.GetFullPath(Path.Combine(
				withoutSeparator.ExtensionsPath,
				"..",
				"..",
				"dotnet")),
			Path.GetFullPath(withoutSeparator.DotNetPath));
	}

	(string ExtensionsPath, string ManifestDirectory, string DotNetPath, string ManifestBand) GetWorkloadPaths(
		string projectFile,
		string extensionsPath)
	{
		using var result = EvaluateProject(
			projectFile,
			"-getProperty:_NormalizedMSBuildExtensionsPath,_WorkloadManifestInstallDirectory,_WorkloadInstallDotNetPath,DotNetSdkManifestsFolder " +
			$"-p:MSBuildExtensionsPath=\"{extensionsPath}\"");
		var properties = result.RootElement.GetProperty("Properties");

		return (
			GetProperty(properties, "_NormalizedMSBuildExtensionsPath"),
			GetProperty(properties, "_WorkloadManifestInstallDirectory"),
			GetProperty(properties, "_WorkloadInstallDotNetPath"),
			GetProperty(properties, "DotNetSdkManifestsFolder"));
	}

	JsonDocument EvaluateProject(string projectFile, string evaluationArguments)
	{
		var resultFile = Path.Combine(
			Path.GetTempPath(),
			$"maui-msbuild-evaluation-{Guid.NewGuid():N}.json");

		try
		{
			var arguments =
				$"\"{projectFile}\" -nologo -verbosity:quiet " +
				$"-getResultOutputFile:\"{resultFile}\" " +
				evaluationArguments;
			var output = DotnetInternal.RunForOutput(
				"msbuild",
				arguments,
				out var exitCode,
				timeoutInSeconds: 60,
				output: _output);

			Assert.True(exitCode == 0, $"MSBuild evaluation failed for '{projectFile}':{Environment.NewLine}{output}");
			Assert.True(File.Exists(resultFile), $"MSBuild result file does not exist: {resultFile}");

			return JsonDocument.Parse(File.ReadAllText(resultFile));
		}
		finally
		{
			if (File.Exists(resultFile))
				File.Delete(resultFile);
		}
	}

	static string GetProperty(JsonElement properties, string propertyName)
	{
		var value = properties.TryGetProperty(propertyName, out var property) &&
			property.ValueKind == JsonValueKind.String
				? property.GetString()
				: null;

		if (string.IsNullOrEmpty(value))
			throw new XunitException($"MSBuild property '{propertyName}' was empty.");

		return value;
	}
}
