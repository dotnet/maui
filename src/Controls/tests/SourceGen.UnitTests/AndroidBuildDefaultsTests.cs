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
	public async Task TypemapR8TrimmingHonorsRuntimeAndLateOverrides(string platform, string publishAot, string overrides, string expected)
		=> await AssertDefault(platform, publishAot, overrides, "_AndroidEnableTypemapR8Trimming", expected);

	[Theory]
	[InlineData("android", "true", "", "runtime-remapping")]
	[InlineData("android", "false", "", "")]
	[InlineData("android", "", "", "")]
	[InlineData("ios", "true", "", "")]
	[InlineData("", "true", "", "")]
	[InlineData("android", "true", "<AndroidR8ObfuscationMode>private-members</AndroidR8ObfuscationMode>", "private-members")]
	[InlineData("android", "true", "<AndroidR8ObfuscationMode>disabled</AndroidR8ObfuscationMode>", "disabled")]
	[InlineData("android", "true", "<AndroidR8ObfuscationMode>runtime-remapping</AndroidR8ObfuscationMode>", "runtime-remapping")]
	[InlineData("android", "", "<PublishAot>true</PublishAot>", "runtime-remapping")]
	[InlineData("android", "true", "<PublishAot>false</PublishAot>", "")]
	[InlineData("android", "true", "<AndroidApplication>false</AndroidApplication>", "")]
	[InlineData("android", "true", "<PublishTrimmed>false</PublishTrimmed>", "")]
	[InlineData("android", "true", "<AndroidLinkTool>d8</AndroidLinkTool>", "")]
	[InlineData("android", "true", "<AndroidLinkTool>r8</AndroidLinkTool>", "runtime-remapping")]
	public async Task R8RuntimeRemappingHonorsEligibilityAndLateOverrides(string platform, string publishAot, string overrides, string expected)
		=> await AssertDefault(platform, publishAot, overrides, "AndroidR8ObfuscationMode", expected);

	static async Task AssertDefault(string platform, string publishAot, string overrides, string property, string expected)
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
				    <AndroidApplication>true</AndroidApplication>
				    <AfterMicrosoftNETSdkTargets>{SecurityElement.Escape(Path.Combine(directory, "AndroidSdk.targets"))}</AfterMicrosoftNETSdkTargets>
				  </PropertyGroup>
				  <Import Project="{SecurityElement.Escape(core)}" />
				  <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk" />
				</Project>
				""", TestContext.Current.CancellationToken);
			await File.WriteAllTextAsync(Path.Combine(directory, "Directory.Build.targets"),
				$"<Project><PropertyGroup>{overrides}</PropertyGroup></Project>", TestContext.Current.CancellationToken);
			await File.WriteAllTextAsync(Path.Combine(directory, "AndroidSdk.targets"),
				$"<Project><PropertyGroup><ValueAtSdkImport>$({property})</ValueAtSdkImport></PropertyGroup></Project>",
				TestContext.Current.CancellationToken);

			var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
			{
				WorkingDirectory = AppContext.BaseDirectory,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			};
			foreach (var argument in new[] { "msbuild", project, "-nologo", "-getProperty:ValueAtSdkImport" })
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
