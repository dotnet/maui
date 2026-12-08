using System.Diagnostics;

namespace Microsoft.Maui.IntegrationTests;

[Trait("Category", Categories.Build)]
public class Issue25512Tests : IDisposable
{
	readonly string _directory = Directory.CreateTempSubdirectory("maui-issue25512-").FullName;

	[Fact]
	public void RemovedRazorContentIsNotCompiled()
	{
		var targetsPath = Path.Combine(TestEnvironment.GetMauiDirectory(),
			"src", "BlazorWebView", "src", "Maui", "build",
			"Microsoft.AspNetCore.Components.WebView.Maui.targets");

		File.WriteAllText(Path.Combine(_directory, "Index.razor"), "<h1>Excluded</h1>");
		File.WriteAllText(Path.Combine(_directory, "Issue25512.proj"), """
			<Project>
			  <PropertyGroup>
			    <TargetFramework>netstandard2.0</TargetFramework>
			    <EnableDefaultRazorComponentItems>true</EnableDefaultRazorComponentItems>
			  </PropertyGroup>
			  <ItemGroup>
			    <Content Include="**\*.razor" />
			    <Content Remove="Index.razor" />
			    <None Include="Index.razor" />
			  </ItemGroup>
			  <Import Project="$(MauiBlazorTargetsPath)" />
			  <Target Name="ResolveRazorComponentInputs">
			    <Error Condition="'@(RazorComponent)' != ''"
			           Text="Excluded Index.razor was included as a Razor component." />
			  </Target>
			</Project>
			""");

		var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
		{
			WorkingDirectory = _directory
		};
		info.ArgumentList.Add("msbuild");
		info.ArgumentList.Add("Issue25512.proj");
		info.ArgumentList.Add("-nologo");
		info.ArgumentList.Add("-verbosity:quiet");
		info.ArgumentList.Add("-nodeReuse:false");
		info.ArgumentList.Add($"-p:MauiBlazorTargetsPath={targetsPath}");
		info.ArgumentList.Add("-target:ResolveRazorComponentInputs");

		var output = ToolRunner.Run(info, out var exitCode, timeoutInSeconds: 60);
		Assert.True(exitCode == 0, $"Razor exclusion failed:{Environment.NewLine}{output}");
	}

	public void Dispose() => Directory.Delete(_directory, recursive: true);
}
