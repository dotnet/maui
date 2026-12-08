using System.Diagnostics;

namespace Microsoft.Maui.IntegrationTests;

[Trait("Category", Categories.Build)]
public class Issue25512Tests : IDisposable
{
	readonly string _directory = Directory.CreateTempSubdirectory("maui-issue25512-").FullName;

	[Fact]
	public void RemovedRazorContentIsNotAComponent()
	{
		RunProject("""
			<ItemGroup>
			  <Content Remove="Index.razor" />
			  <None Include="Index.razor" />
			</ItemGroup>
			<Import Project="$(MauiBlazorTargetsPath)" />
			<Target Name="ResolveRazorComponentInputs">
			  <Error Condition="'@(RazorComponent)' != ''"
			         Text="Excluded Index.razor was included as a Razor component." />
			</Target>
			""");
	}

	[Fact]
	public void DisabledDefaultContentStillDiscoversRazorComponents()
	{
		RunProject("""
			<Import Project="$(MauiBlazorTargetsPath)" />
			<Target Name="ResolveRazorComponentInputs">
			  <Error Condition="'@(RazorComponent)' != 'Index.razor'"
			         Text="Index.razor must remain a component when default content is disabled." />
			</Target>
			""", enableDefaultContentItems: false);
	}

	[Theory]
	[InlineData("Content")]
	[InlineData("RazorComponent")]
	public void DirectoryBuildTargetsCanRemoveRazorComponents(string itemType)
	{
		RunProject("""
			<Import Project="$(MauiBlazorTargetsPath)" />
			<Import Project="Directory.Build.targets" />
			<Target Name="ResolveRazorComponentInputs">
			  <Error Condition="'@(RazorComponent)' != ''"
			         Text="Index.razor removed by Directory.Build.targets was re-added." />
			</Target>
			""", directoryBuildTargets: $$"""
			<Project>
			  <ItemGroup>
			    <{{itemType}} Remove="Index.razor" />
			  </ItemGroup>
			</Project>
			""");
	}

	[Fact]
	public void DirectoryBuildTargetsCanUpdateRazorComponentMetadata()
	{
		RunProject("""
			<Import Project="$(MauiBlazorTargetsPath)" />
			<Import Project="Directory.Build.targets" />
			<Target Name="ResolveRazorComponentInputs">
			  <Error Condition="'@(RazorComponent)' != 'Index.razor'"
			         Text="Index.razor must remain a component." />
			  <Error Condition="'@(RazorComponent->'%(CssScope)')' != 'issue25512'"
			         Text="RazorComponent metadata from Directory.Build.targets was lost." />
			</Target>
			""", directoryBuildTargets: """
			<Project>
			  <ItemGroup>
			    <RazorComponent Update="Index.razor" CssScope="issue25512" />
			  </ItemGroup>
			</Project>
			""");
	}

	[Fact]
	public void WebContentExclusionsDoNotExcludeRazorComponents()
	{
		RunProject("""
			<Import Project="$(MauiBlazorTargetsPath)" />
			<Target Name="ResolveRazorComponentInputs">
			  <Error Condition="'@(RazorComponent)' != 'Index.razor'"
			         Text="Web-content exclusions must not exclude Razor components." />
			</Target>
			""", defaultWebContentItemExcludes: "**/*.razor");
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ExplicitRazorComponentSurvivesContentExclusion(bool removeDefaultComponent)
	{
		RunProject("""
			<ItemGroup>
			  <Content Remove="Index.razor" />
			</ItemGroup>
			<Import Project="$(MauiBlazorTargetsPath)" />
			<Import Project="Directory.Build.targets" />
			<Target Name="ResolveRazorComponentInputs">
			  <Error Condition="'@(RazorComponent)' != 'Index.razor'"
			         Text="Only the explicitly included Index.razor should remain." />
			  <Error Condition="'@(RazorComponent->'%(CssScope)')' != 'explicit'"
			         Text="The explicit component's metadata must be preserved." />
			</Target>
			""", directoryBuildTargets: $$"""
			<Project>
			  <ItemGroup>
			    <RazorComponent Remove="Index.razor" Condition="'{{removeDefaultComponent}}' == 'true'" />
			    <RazorComponent Include="Index.razor" CssScope="explicit" />
			  </ItemGroup>
			</Project>
			""");
	}

	void RunProject(string projectContents, bool enableDefaultContentItems = true, string? directoryBuildTargets = null,
		string defaultWebContentItemExcludes = "")
	{
		var targetsPath = Path.Combine(TestEnvironment.GetMauiDirectory(),
			"src", "BlazorWebView", "src", "Maui", "build",
			"Microsoft.AspNetCore.Components.WebView.Maui.targets");

		File.WriteAllText(Path.Combine(_directory, "Index.razor"), "<h1>Excluded</h1>");
		if (directoryBuildTargets is not null)
			File.WriteAllText(Path.Combine(_directory, "Directory.Build.targets"), directoryBuildTargets);

		File.WriteAllText(Path.Combine(_directory, "Issue25512.proj"), $$"""
			<Project>
			  <PropertyGroup>
			    <TargetFramework>netstandard2.0</TargetFramework>
			    <EnableDefaultItems>true</EnableDefaultItems>
			    <EnableDefaultContentItems>{{enableDefaultContentItems}}</EnableDefaultContentItems>
			    <EnableDefaultRazorComponentItems>true</EnableDefaultRazorComponentItems>
			    <DefaultWebContentItemExcludes>{{defaultWebContentItemExcludes}}</DefaultWebContentItemExcludes>
			  </PropertyGroup>
			  <ItemGroup Condition="'$(EnableDefaultContentItems)' == 'true'">
			    <Content Include="**\*.razor" Exclude="$(DefaultItemExcludes);$(DefaultExcludesInProjectFolder);$(DefaultWebContentItemExcludes)" />
			  </ItemGroup>
			  {{projectContents}}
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
