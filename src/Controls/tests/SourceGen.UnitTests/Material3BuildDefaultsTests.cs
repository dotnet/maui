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
public class Material3BuildDefaultsTests
{
	[Theory]
	[InlineData("android", "", "", "", null)]
	[InlineData("android", "false", "partial", "", null)]
	[InlineData("android", "true", "", "", "false")]
	[InlineData("android", "", "full", "", "false")]
	[InlineData("android", "true", "full", "true", "true")]
	[InlineData("android", "true", "full", "false", "false")]
	[InlineData("android", "", "", "true", "true")]
	[InlineData("android", "", "", "false", "false")]
	[InlineData("ios", "true", "", "", "false")]
	[InlineData("windows", "", "full", "", "false")]
	public async Task Material3SwitchRespectsBuildDefaults(string platform, string publishAot, string trimMode, string useMaterial3, string? expected)
	{
		var directory = Path.Combine(Path.GetTempPath(), $"maui-material3-{Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);
		try
		{
			var controls = Path.Combine(AppContext.BaseDirectory, "BuildTargets", "Controls", "Microsoft.Maui.Controls.targets");
			var project = Path.Combine(directory, "Test.proj");
			await File.WriteAllTextAsync(project, $"""
				<Project>
				  <Import Project="{SecurityElement.Escape(controls)}" />
				  <PropertyGroup>
				    <TargetPlatformIdentifier>{platform}</TargetPlatformIdentifier>
				    <PublishAot>{publishAot}</PublishAot>
				    <TrimMode>{trimMode}</TrimMode>
				    <UseMaterial3>{useMaterial3}</UseMaterial3>
				  </PropertyGroup>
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
			var options = json.RootElement.GetProperty("Items").GetProperty("RuntimeHostConfigurationOption").EnumerateArray()
				.Where(option => option.GetProperty("Identity").GetString() == "Microsoft.Maui.RuntimeFeature.IsMaterial3Enabled").ToArray();
			if (expected is null)
				Assert.Empty(options);
			else
			{
				var option = Assert.Single(options);
				Assert.Equal(expected, option.GetProperty("Value").GetString());
				Assert.Equal("true", option.GetProperty("Trim").GetString());
			}
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
