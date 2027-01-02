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
	[InlineData("$(MSBuildProjectDirectory)/Index.razor")]
	[InlineData("./Index.razor")]
	public void RetainedContentWithEquivalentPathRemainsAComponent(string contentPath)
	{
		RunProject($$"""
			<ItemGroup>
			  <Content Remove="Index.razor" />
			  <Content Include="{{contentPath}}" />
			</ItemGroup>
			<Import Project="$(MauiBlazorTargetsPath)" />
			<Target Name="ResolveRazorComponentInputs">
			  <Error Condition="'@(RazorComponent)' != 'Index.razor'"
			         Text="Retained content must preserve its component regardless of path spelling." />
			</Target>
			""");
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

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ContentOutputDoesNotExportRazorSources(bool removeContent)
	{
		RunProject($$"""
			<PropertyGroup>
			  <TargetFrameworkIdentifier>.NETCoreApp</TargetFrameworkIdentifier>
			</PropertyGroup>
			<Import Project="$(MSBuildToolsPath)/Microsoft.Common.CurrentVersion.targets" />
			<ItemGroup>
			  <Content Remove="Index.razor" Condition="'{{removeContent}}' == 'true'" />
			</ItemGroup>
			<Import Project="$(MauiBlazorTargetsPath)" />
			<!-- Exercise the SDK's real content output targets without preparing a compiled application. -->
			<Target Name="PrepareForBuild" />
			<Target Name="CheckContentOutput" DependsOnTargets="ContentFilesProjectOutputGroup">
			  <Error Condition="'@(ContentWithTargetPath)' != '' or '@(ContentFilesProjectOutputGroupOutput)' != ''"
			         Text="Razor sources must not be exported as project content." />
			  <Error Condition="'{{removeContent}}' == 'true' and '@(RazorComponent)' != ''"
			         Text="The content exclusion must still remove the default component." />
			  <Error Condition="'{{removeContent}}' != 'true' and '@(RazorComponent)' != 'Index.razor'"
			         Text="The retained Razor component must still be compiled." />
			</Target>
			""", targetName: "CheckContentOutput");
	}

	[Fact]
	public void ExplicitContentAlongsideImplicitContentPassesDuplicateCheck()
	{
		RunProject("""
			<ItemGroup>
			  <Content Include="Index.razor" />
			</ItemGroup>
			<Import Project="$(MauiBlazorTargetsPath)" />
			<Target Name="CheckDuplicateRazorContent" DependsOnTargets="CheckForDuplicateItems;ResolveRazorComponentInputs">
			  <Error Condition="'@(RazorComponent)' != 'Index.razor'"
			         Text="Implicit and explicit content must resolve to exactly one Razor component." />
			  <Error Condition="'@(Content->WithMetadataValue('Extension', '.razor'))' != ''"
			         Text="Razor content must be removed before the SDK duplicate-item check." />
			</Target>
			""", targetName: "CheckDuplicateRazorContent", useRazorSdk: true);
	}

	void RunProject(string projectContents, bool enableDefaultContentItems = true, string? directoryBuildTargets = null,
		string defaultWebContentItemExcludes = "", string targetName = "ResolveRazorComponentInputs", bool useRazorSdk = false)
	{
		var targetsPath = Path.Combine(TestEnvironment.GetMauiDirectory(),
			"src", "BlazorWebView", "src", "Maui", "build",
			"Microsoft.AspNetCore.Components.WebView.Maui.targets");

		File.WriteAllText(Path.Combine(_directory, "Index.razor"), "<h1>Excluded</h1>");
		if (directoryBuildTargets is not null)
			File.WriteAllText(Path.Combine(_directory, "Directory.Build.targets"), directoryBuildTargets);

		File.WriteAllText(Path.Combine(_directory, "Issue25512.proj"), $$"""
			<Project {{(useRazorSdk ? "Sdk=\"Microsoft.NET.Sdk.Razor\"" : "")}}>
			  <PropertyGroup>
			    <TargetFramework>netstandard2.0</TargetFramework>
			    <EnableDefaultItems>true</EnableDefaultItems>
			    <EnableDefaultContentItems>{{enableDefaultContentItems}}</EnableDefaultContentItems>
			    <EnableDefaultRazorComponentItems>true</EnableDefaultRazorComponentItems>
			    <DefaultWebContentItemExcludes>{{defaultWebContentItemExcludes}}</DefaultWebContentItemExcludes>
			  </PropertyGroup>
			  <ItemGroup Condition="'$(EnableDefaultContentItems)' == 'true' and '{{useRazorSdk}}' != 'true'">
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
		info.ArgumentList.Add($"-target:{targetName}");

		var output = ToolRunner.Run(info, out var exitCode, timeoutInSeconds: 60);
		Assert.True(exitCode == 0, $"Razor exclusion failed:{Environment.NewLine}{output}");
	}

	public void Dispose() => Directory.Delete(_directory, recursive: true);
}
