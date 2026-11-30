using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class HotReloadBuildDefaultsTests
{
	[Theory]
	[InlineData("Debug", "", "true", "true")]
	[InlineData("Release", "", "false", "false")]
	[InlineData("Release", "<Optimize>false</Optimize>", "false", "false")]
	[InlineData("Debug", "<Optimize>true</Optimize>", "false", "false")]
	[InlineData("Debug", "<PublishAot>true</PublishAot>", "false", "false")]
	[InlineData("Debug", "<TrimMode>full</TrimMode>", "false", "false")]
	[InlineData("Debug", "<MauiEnableHotReload>false</MauiEnableHotReload>", "false", "false")]
	[InlineData("Release", "<MauiEnableHotReload>true</MauiEnableHotReload><EnableMauiIncrementalHotReload>true</EnableMauiIncrementalHotReload>", "true", "true")]
	[InlineData("Debug", "<EnableMauiIncrementalHotReload>false</EnableMauiIncrementalHotReload>", "true", "false")]
	public async Task LateOverridesAgreeWithRuntimeSwitch(string configuration, string overrides, string enabled, string incremental)
	{
		var repository = new DirectoryInfo(AppContext.BaseDirectory);
		while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "global.json")))
			repository = repository.Parent;
		Assert.NotNull(repository);

		var directory = Path.Combine(Path.GetTempPath(), $"maui-hot-reload-{Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);
		try
		{
			var coreDirectory = Path.Combine(directory, "core");
			Directory.CreateDirectory(coreDirectory);
			foreach (var file in Directory.GetFiles(Path.Combine(repository.FullName, "src/Core/src/nuget/buildTransitive"), "*.targets"))
				File.Copy(file, Path.Combine(coreDirectory, Path.GetFileName(file)));
			// Bundled versions are generated at pack time and do not affect Hot Reload evaluation.
			await File.WriteAllTextAsync(Path.Combine(coreDirectory, "Microsoft.Maui.Core.BundledVersions.targets"),
				"<Project />", TestContext.Current.CancellationToken);
			var core = Path.Combine(coreDirectory, "Microsoft.Maui.Core.targets");
			var controls = Path.Combine(repository.FullName, "src/Controls/src/Build.Tasks/nuget/buildTransitive/netstandard2.0/Microsoft.Maui.Controls.Build.Tasks.targets");
			var project = Path.Combine(directory, "Test.csproj");
			await File.WriteAllTextAsync(project, $"""
				<Project>
				  <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk" />
				  <PropertyGroup>
				    <TargetFramework>net12.0</TargetFramework>
				    <Configuration>{configuration}</Configuration>
				  </PropertyGroup>
				  <Import Project="{core}" />
				  <Import Project="{controls}" />
				  <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk" />
				</Project>
				""", TestContext.Current.CancellationToken);
			await File.WriteAllTextAsync(Path.Combine(directory, "Directory.Build.targets"),
				$"<Project><PropertyGroup>{overrides}</PropertyGroup></Project>", TestContext.Current.CancellationToken);

			var dotnet = Path.Combine(repository.FullName, ".dotnet", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
			var start = new ProcessStartInfo(File.Exists(dotnet) ? dotnet : "dotnet")
			{
				WorkingDirectory = repository.FullName,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			};
			foreach (var argument in new[] { "msbuild", project, "-nologo", "-getProperty:MauiEnableHotReload,EnableMauiIncrementalHotReload", "-getItem:RuntimeHostConfigurationOption" })
				start.ArgumentList.Add(argument);
			using var process = Process.Start(start)!;
			var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
			var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
			await process.WaitForExitAsync(TestContext.Current.CancellationToken);
			var text = await output;
			Assert.True(process.ExitCode == 0, text + await error);
			using var json = JsonDocument.Parse(text);
			Assert.Equal(enabled, json.RootElement.GetProperty("Properties").GetProperty("MauiEnableHotReload").GetString());
			Assert.Equal(incremental, json.RootElement.GetProperty("Properties").GetProperty("EnableMauiIncrementalHotReload").GetString());
			var found = false;
			foreach (var option in json.RootElement.GetProperty("Items").GetProperty("RuntimeHostConfigurationOption").EnumerateArray())
			{
				if (option.GetProperty("Identity").GetString() != "Microsoft.Maui.RuntimeFeature.IsHotReloadEnabled")
					continue;
				Assert.Equal(enabled, option.GetProperty("Value").GetString());
				Assert.Equal("true", option.GetProperty("Trim").GetString());
				found = true;
			}
			Assert.True(found);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
