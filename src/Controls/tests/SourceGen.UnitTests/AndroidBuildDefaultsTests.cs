using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

[Trait("Category", "LongRunning")]
public class AndroidBuildDefaultsTests
{
	[Theory]
	[InlineData("android", "true", "", "true")]
	[InlineData("android", "false", "", "")]
	[InlineData("android", "", "", "")]
	[InlineData("ios", "true", "", "")]
	[InlineData("", "true", "", "")]
	[InlineData("android", "true", "<_AndroidEnableTypemapR8Trimming>false</_AndroidEnableTypemapR8Trimming>", "false")]
	[InlineData("android", "true", "<_AndroidEnableTypemapR8Trimming>true</_AndroidEnableTypemapR8Trimming>", "true")]
	[InlineData("android", "", "<PublishAot>true</PublishAot>", "true")]
	[InlineData("android", "true", "<PublishAot>false</PublishAot>", "")]
	[InlineData("android", "false", "<PublishTrimmed>true</PublishTrimmed><TrimMode>full</TrimMode>", "true")]
	[InlineData("android", "false", "<PublishTrimmed>true</PublishTrimmed><TrimMode>partial</TrimMode>", "")]
	[InlineData("android", "false", "<PublishTrimmed>false</PublishTrimmed><TrimMode>full</TrimMode>", "")]
	[InlineData("ios", "false", "<PublishTrimmed>true</PublishTrimmed><TrimMode>full</TrimMode>", "")]
	[InlineData("android", "false", "<PublishTrimmed>true</PublishTrimmed><TrimMode>full</TrimMode><_AndroidEnableTypemapR8Trimming>false</_AndroidEnableTypemapR8Trimming>", "false")]
	public async Task TypemapR8TrimmingHonorsRuntimeAndLateOverrides(string platform, string publishAot, string overrides, string expected)
	{
		var directory = Path.Combine(Path.GetTempPath(), $"maui-android-defaults-{Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);
		try
		{
			var coreDirectory = Path.Combine(directory, "core");
			Directory.CreateDirectory(coreDirectory);
			foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "BuildTargets", "Core"), "*.targets"))
				File.Copy(file, Path.Combine(coreDirectory, Path.GetFileName(file)));
			await File.WriteAllTextAsync(Path.Combine(coreDirectory, "Microsoft.Maui.Core.BundledVersions.targets"),
				"<Project />", TestContext.Current.CancellationToken);
			var core = Path.Combine(coreDirectory, "Microsoft.Maui.Core.targets");
			var project = Path.Combine(directory, "Test.csproj");
			await File.WriteAllTextAsync(project, $"""
				<Project>
				  <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk" />
				  <PropertyGroup>
				    <TargetFramework>net{Environment.Version.Major}.0</TargetFramework>
				    <TargetPlatformIdentifier>{platform}</TargetPlatformIdentifier>
				    <PublishAot>{publishAot}</PublishAot>
				  </PropertyGroup>
				  <Import Project="{SecurityElement.Escape(core)}" />
				  <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk" />
				</Project>
				""", TestContext.Current.CancellationToken);
			await File.WriteAllTextAsync(Path.Combine(directory, "Directory.Build.targets"),
				$"<Project><PropertyGroup>{overrides}</PropertyGroup></Project>", TestContext.Current.CancellationToken);

			var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
			{
				WorkingDirectory = AppContext.BaseDirectory,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			};
			foreach (var argument in new[] { "msbuild", project, "-nologo", "-getProperty:_AndroidEnableTypemapR8Trimming" })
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
			Assert.Equal(expected, text.Trim());
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
