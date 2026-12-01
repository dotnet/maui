using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

[Trait("Category", "LongRunning")]
public class RuntimeFeatureBuildDefaultsTests
{
	[Theory]
	[InlineData("false", "partial", true, "", "", null, null)]
	[InlineData("false", "partial", true, "", "true", null, null)]
	[InlineData("true", "", false, "", "", "false", "false")]
	[InlineData("true", "", true, "", "", "true", "false")]
	[InlineData("", "full", false, "", "", "false", "false")]
	[InlineData("", "full", true, "", "", "true", "false")]
	[InlineData("", "full", false, "true", "true", "true", "true")]
	[InlineData("true", "", true, "false", "true", "false", "true")]
	public async Task CssAndDiagnosticsRespectBuildDefaults(string publishAot, string trimMode, bool hasCss, string css, string diagnostics, string? expectedCss, string? expectedDiagnostics)
	{
		var directory = Path.Combine(Path.GetTempPath(), $"maui-feature-defaults-{Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);
		try
		{
			var controls = Path.Combine(AppContext.BaseDirectory, "BuildTargets", "Controls", "Microsoft.Maui.Controls.targets");
			var project = Path.Combine(directory, "Test.proj");
			await File.WriteAllTextAsync(project, $"""
				<Project>
				  <Import Project="{SecurityElement.Escape(controls)}" />
				  <PropertyGroup>
				    <PublishAot>{publishAot}</PublishAot>
				    <TrimMode>{trimMode}</TrimMode>
				    <MauiCssEnabled>{css}</MauiCssEnabled>
				    <EnableDiagnostics>{diagnostics}</EnableDiagnostics>
				  </PropertyGroup>
				  <ItemGroup>
				    <MauiCss Include="styles.css" Condition="'{hasCss}' == 'True'" />
				  </ItemGroup>
				</Project>
				""", TestContext.Current.CancellationToken);

			var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
			{
				WorkingDirectory = AppContext.BaseDirectory,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			};
			foreach (var argument in new[] { "msbuild", project, "-nologo", "-target:_MauiPrepareForILLink", "-getItem:RuntimeHostConfigurationOption" })
				start.ArgumentList.Add(argument);
			using var process = Process.Start(start)!;
			var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
			var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
			try
			{
				await process.WaitForExitAsync(TestContext.Current.CancellationToken);
			}
			finally
			{
				if (!process.HasExited)
					process.Kill(entireProcessTree: true);
			}
			var text = await output;
			Assert.True(process.ExitCode == 0, text + await error);
			using var json = JsonDocument.Parse(text);
			var options = json.RootElement.GetProperty("Items").GetProperty("RuntimeHostConfigurationOption").EnumerateArray().ToArray();
			AssertOption("IsCssEnabled", expectedCss);
			AssertOption("EnableMauiDiagnostics", expectedDiagnostics);

			void AssertOption(string name, string? expected)
			{
				var matches = options.Where(option => option.GetProperty("Identity").GetString() == $"Microsoft.Maui.RuntimeFeature.{name}").ToArray();
				if (expected is null)
					Assert.Empty(matches);
				else
				{
					var option = Assert.Single(matches);
					Assert.Equal(expected, option.GetProperty("Value").GetString());
					Assert.Equal("true", option.GetProperty("Trim").GetString());
				}
			}
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
