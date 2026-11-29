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

	[Theory]
	[InlineData("net12.0", "", true)]
	[InlineData("net12.0-android", "", true)]
	[InlineData("net12.0", "UseRuntimeAsync=false", false)]
	[InlineData("net11.0", "", false)]
	[InlineData("netstandard2.0", "", false)]
	public void RuntimeAsyncIsEnabledOnlyForNet12MauiProjects(string targetFramework, string additionalProperty, bool expected)
	{
		var projectFile = Path.Combine(
			TestEnvironment.GetMauiDirectory(),
			"src",
			"Core",
			"src",
			"Core.csproj");
		var features = GetProjectProperty(
			projectFile,
			"Features",
			$"-p:TargetFramework=\"{targetFramework}\" " +
			$"{(string.IsNullOrEmpty(additionalProperty) ? string.Empty : $"-p:{additionalProperty}")}");
		var runtimeAsyncEnabled = features
			.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Contains("runtime-async=on", StringComparer.Ordinal);

		Assert.Equal(expected, runtimeAsyncEnabled);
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
		var resultFile = Path.Combine(
			Path.GetTempPath(),
			$"maui-msbuild-properties-{Guid.NewGuid():N}.json");

		try
		{
			var arguments =
				$"\"{projectFile}\" -nologo -verbosity:quiet " +
				$"-getProperty:_NormalizedMSBuildExtensionsPath,_WorkloadManifestInstallDirectory,_WorkloadInstallDotNetPath,DotNetSdkManifestsFolder " +
				$"-getResultOutputFile:\"{resultFile}\" " +
				$"-p:MSBuildExtensionsPath=\"{extensionsPath}\"";
			var output = DotnetInternal.RunForOutput(
				"msbuild",
				arguments,
				out var exitCode,
				timeoutInSeconds: 60,
				output: _output);

			Assert.True(exitCode == 0, $"MSBuild property evaluation failed:{Environment.NewLine}{output}");
			Assert.True(File.Exists(resultFile), $"MSBuild result file does not exist: {resultFile}");

			using var result = JsonDocument.Parse(File.ReadAllText(resultFile));
			var properties = result.RootElement.GetProperty("Properties");

			return (
				GetProperty(properties, "_NormalizedMSBuildExtensionsPath"),
				GetProperty(properties, "_WorkloadManifestInstallDirectory"),
				GetProperty(properties, "_WorkloadInstallDotNetPath"),
				GetProperty(properties, "DotNetSdkManifestsFolder"));
		}
		finally
		{
			if (File.Exists(resultFile))
				File.Delete(resultFile);
		}
	}

	string GetProjectProperty(string projectFile, string propertyName, string additionalArguments = "")
	{
		var resultFile = Path.Combine(
			Path.GetTempPath(),
			$"maui-msbuild-property-{Guid.NewGuid():N}.txt");

		try
		{
			var arguments =
				$"\"{projectFile}\" -nologo -verbosity:quiet " +
				$"-getProperty:{propertyName} " +
				$"-getResultOutputFile:\"{resultFile}\" " +
				additionalArguments;
			var output = DotnetInternal.RunForOutput(
				"msbuild",
				arguments,
				out var exitCode,
				timeoutInSeconds: 60,
				output: _output);

			Assert.True(exitCode == 0, $"MSBuild property evaluation failed:{Environment.NewLine}{output}");
			Assert.True(File.Exists(resultFile), $"MSBuild result file does not exist: {resultFile}");

			return File.ReadAllText(resultFile).Trim();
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
