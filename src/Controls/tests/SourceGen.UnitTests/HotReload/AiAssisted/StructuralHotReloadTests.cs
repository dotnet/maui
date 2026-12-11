#nullable enable

using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload.AiAssisted;

[Collection("XamlHotReloadTests")]
public class StructuralHotReloadTests
{
	const string PageClass = "TestAiAssisted.MainPage";

	const string PageStub = """
		namespace TestAiAssisted;

		public partial class MainPage : global::Microsoft.Maui.Controls.ContentPage
		{
			private partial void InitializeComponent();

			public void InitializeComponentRuntime() { }

			public MainPage()
			{
				InitializeComponent();
			}
		}
		""";

	const string ConverterStub = """
		namespace TestAiAssisted;

		public sealed class TestConverter : global::Microsoft.Maui.Controls.IValueConverter
		{
			public object? Convert(object? value, global::System.Type targetType, object? parameter, global::System.Globalization.CultureInfo culture) => value;

			public object? ConvertBack(object? value, global::System.Type targetType, object? parameter, global::System.Globalization.CultureInfo culture) => value;
		}
		""";

	static XamlHotReloadTestHarness CreateHarness([CallerMemberName] string scenarioName = "") =>
		new(scenarioName, PageClass, PageStub);

	static (string Before, string After) GetMoveBetweenContainersXaml() =>
		(
			"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
				<Grid>
					<VerticalStackLayout x:Name="EarlierContainer" />
					<VerticalStackLayout x:Name="LaterContainer">
						<Label x:Name="MovedLabel" Text="Moved" />
					</VerticalStackLayout>
				</Grid>
			</ContentPage>
			""",
			"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
				<Grid>
					<VerticalStackLayout x:Name="EarlierContainer">
						<Label x:Name="MovedLabel" Text="Moved" />
					</VerticalStackLayout>
					<VerticalStackLayout x:Name="LaterContainer" />
				</Grid>
			</ContentPage>
			"""
		);

	[MetadataUpdateFact]
	public void AncestorLayoutTypeReplacement_ReconcilesNamedFieldWithVisibleElement()
	{
		const string pageStub = """
			namespace TestAiAssisted;

			public partial class MainPage : global::Microsoft.Maui.Controls.ContentPage
			{
				private partial void InitializeComponent();

				private global::Microsoft.Maui.Controls.Label StructureCounterLabel = default!;
				private int _structureCount;

				public void InitializeComponentRuntime() { }

				public MainPage()
				{
					InitializeComponent();
				}

				public void IncrementStructureCounter()
				{
					_structureCount++;
					StructureCounterLabel.Text = $"Structure count {_structureCount}";
				}

				public global::Microsoft.Maui.Controls.Label GetStructureCounterLabel() => StructureCounterLabel;
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <HorizontalStackLayout>
			    <Label x:Name="StructureCounterLabel" Text="Structure count 0" />
			  </HorizontalStackLayout>
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <VerticalStackLayout>
			    <Label x:Name="StructureCounterLabel" Text="Structure count 0" />
			  </VerticalStackLayout>
			</ContentPage>
			""";

		using var harness = new XamlHotReloadTestHarness(
			nameof(AncestorLayoutTypeReplacement_ReconcilesNamedFieldWithVisibleElement),
			PageClass,
			pageStub);
		var generation = harness.Generate(xamlV1, xamlV2);

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var originalLabel = Assert.IsType<Label>(Assert.IsType<HorizontalStackLayout>(page.Content)[0]);

			Invoke(page, "IncrementStructureCounter");
			Assert.Equal("Structure count 1", originalLabel.Text);

			Assert.Same(page, live.ApplyUpdate<ContentPage>(1));
			var visibleLabel = Assert.IsType<Label>(Assert.IsType<VerticalStackLayout>(page.Content)[0]);
			Assert.NotSame(originalLabel, visibleLabel);

			Invoke(page, "IncrementStructureCounter");

			Assert.Equal("Structure count 2", visibleLabel.Text);
			Assert.Equal("Structure count 1", originalLabel.Text);
			Assert.Same(visibleLabel, Invoke<Label>(page, "GetStructureCounterLabel"));
			Assert.Same(visibleLabel, page.FindByName<Label>("StructureCounterLabel"));
		});
	}

	static object? Invoke(object instance, string methodName) =>
		instance.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public)!.Invoke(instance, null);

	static T Invoke<T>(object instance, string methodName) where T : class =>
		Assert.IsType<T>(Invoke(instance, methodName));

	[MetadataUpdateFact]
	public void RemovedThenReaddedName_ReconcilesOriginalGeneratedField()
	{
		const string pageStub = """
			namespace TestAiAssisted;

			public partial class MainPage : global::Microsoft.Maui.Controls.ContentPage
			{
				private partial void InitializeComponent();
				private global::Microsoft.Maui.Controls.Label StructureCounterLabel = default!;

				public void InitializeComponentRuntime() { }
				public MainPage() => InitializeComponent();
				public void SetCounterText(string text) => StructureCounterLabel.Text = text;
				public global::Microsoft.Maui.Controls.Label GetStructureCounterLabel() => StructureCounterLabel;
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <HorizontalStackLayout>
			    <Label x:Name="StructureCounterLabel" Text="Original" />
			  </HorizontalStackLayout>
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <HorizontalStackLayout />
			</ContentPage>
			""";
		const string xamlV3 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <VerticalStackLayout>
			    <Label x:Name="StructureCounterLabel" Text="Readded" />
			  </VerticalStackLayout>
			</ContentPage>
			""";

		using var harness = new XamlHotReloadTestHarness(
			nameof(RemovedThenReaddedName_ReconcilesOriginalGeneratedField),
			PageClass,
			pageStub);
		var generation = harness.Generate(xamlV1, xamlV2, xamlV3);

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var originalLabel = Assert.IsType<Label>(Assert.IsType<HorizontalStackLayout>(page.Content)[0]);

			live.ApplyUpdate<ContentPage>(1);
			Assert.Empty(Assert.IsType<HorizontalStackLayout>(page.Content));
			Assert.Null(page.FindByName<Label>("StructureCounterLabel"));

			live.ApplyUpdate<ContentPage>(2);
			var visibleLabel = Assert.IsType<Label>(Assert.IsType<VerticalStackLayout>(page.Content)[0]);
			Assert.NotSame(originalLabel, visibleLabel);

			page.GetType().GetMethod("SetCounterText")!.Invoke(page, ["Updated"]);

			Assert.Equal("Updated", visibleLabel.Text);
			Assert.Equal("Original", originalLabel.Text);
			Assert.Same(visibleLabel, Invoke<Label>(page, "GetStructureCounterLabel"));
			Assert.Same(visibleLabel, page.FindByName<Label>("StructureCounterLabel"));
		});
	}

	// The current XAML's type wins when an x:Name is reused with an incompatible type (#41442),
	// so the field is retyped to Button and the update assigns it.
	[Fact]
	public void IncompatibleNamedElementReplacement_AssignsRetypedGeneratedField()
	{
		const string currentPageStub = """
			namespace TestAiAssisted;

			public partial class MainPage : global::Microsoft.Maui.Controls.ContentPage
			{
				private partial void InitializeComponent();
				private global::Microsoft.Maui.Controls.Button NamedElement = default!;

				public void InitializeComponentRuntime() { }
				public MainPage() => InitializeComponent();
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
				<HorizontalStackLayout>
					<Label x:Name="NamedElement" />
				</HorizontalStackLayout>
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
				<VerticalStackLayout>
					<Button x:Name="NamedElement" />
				</VerticalStackLayout>
			</ContentPage>
			""";

		using var harness = new XamlHotReloadTestHarness(
			nameof(IncompatibleNamedElementReplacement_AssignsRetypedGeneratedField),
			PageClass,
			currentPageStub);
		var generation = harness.Generate(xamlV1, xamlV2);
		var updateComponentSource = generation[1].UpdateComponentSource;

		Assert.NotNull(updateComponentSource);
		Assert.Contains("this.NamedElement =", updateComponentSource!, StringComparison.Ordinal);
		Assert.True(harness.Compile(generation[1]).PeImage.Length > 0);
	}

	[MetadataUpdateFact]
	public void MovingNameFromLaterToEarlierContainer_KeepsNewRegistration()
	{
		var (xamlV1, xamlV2) = GetMoveBetweenContainersXaml();

		using var harness = CreateMoveBetweenContainersHarness();
		var generation = harness.Generate(xamlV1, xamlV2);

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();

			live.ApplyUpdate<ContentPage>(1);

			var grid = Assert.IsType<Grid>(page.Content);
			var earlier = Assert.IsType<VerticalStackLayout>(grid[0]);
			var movedLabel = Assert.IsType<Label>(Assert.Single(earlier));
			Assert.Same(movedLabel, page.FindByName<Label>("MovedLabel"));
		});
	}

	[Fact]
	public void MovingNameFromLaterToEarlierContainer_EmitsIdentitySafeUnregister()
	{
		var (xamlV1, xamlV2) = GetMoveBetweenContainersXaml();

		using var harness = CreateMoveBetweenContainersHarness();
		var generation = harness.Generate(xamlV1, xamlV2);
		var updateComponentSource = generation[1].UpdateComponentSource;

		Assert.NotNull(updateComponentSource);
		Assert.Contains("XamlComponentRegistry.TryGet(this", updateComponentSource!, StringComparison.Ordinal);
		Assert.Contains("ReferenceEquals(__removedNameScope_", updateComponentSource!, StringComparison.Ordinal);
		Assert.Contains("__removedNamedElement_", updateComponentSource!, StringComparison.Ordinal);
		Assert.True(harness.Compile(generation[1]).PeImage.Length > 0);
	}

	static XamlHotReloadTestHarness CreateMoveBetweenContainersHarness([CallerMemberName] string scenarioName = "") =>
		new(
			scenarioName,
			PageClass,
			"""
			namespace TestAiAssisted;

			public partial class MainPage : global::Microsoft.Maui.Controls.ContentPage
			{
				private partial void InitializeComponent();
				private global::Microsoft.Maui.Controls.VerticalStackLayout EarlierContainer = default!;
				private global::Microsoft.Maui.Controls.VerticalStackLayout LaterContainer = default!;
				private global::Microsoft.Maui.Controls.Label MovedLabel = default!;

				public void InitializeComponentRuntime() { }
				public MainPage() => InitializeComponent();
			}
			""");

	[Fact]
	public void RootComplexElementProperty_IsNotSilentlyDropped()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <Label Text="Before" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <CollectionView>
			    <CollectionView.ItemTemplate>
			      <DataTemplate>
			        <Label Text="After" />
			      </DataTemplate>
			    </CollectionView.ItemTemplate>
			  </CollectionView>
			</ContentPage>
			""";

		// https://github.com/dotnet/maui/issues/36256 originally emitted an invalid root-content cast;
		// its replacement-root path also skipped the complex ItemTemplate property, so assert its generated shape.
		using var harness = CreateHarness();
		var generation = harness.Generate(xamlV1, xamlV2);
		var updateComponentSource = generation[1].UpdateComponentSource;

		Assert.NotNull(updateComponentSource);
		Assert.DoesNotContain("skipped (not yet supported)", updateComponentSource!, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.DataTemplate", updateComponentSource!, StringComparison.Ordinal);
		Assert.Contains(".ItemTemplateProperty", updateComponentSource!, StringComparison.Ordinal);

		var compilation = harness.Compile(generation[1]);
		Assert.True(compilation.PeImage.Length > 0, "Generated V2 UpdateComponent should compile.");
	}

	[MetadataUpdateFact]
	public void RootComplexElementProperty_AppliesToExistingPage()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <Label Text="Before" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <CollectionView>
			    <CollectionView.ItemTemplate>
			      <DataTemplate>
			        <Label Text="After" />
			      </DataTemplate>
			    </CollectionView.ItemTemplate>
			  </CollectionView>
			</ContentPage>
			""";

		using var harness = CreateHarness();
		var generation = harness.Generate(xamlV1, xamlV2);

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			Assert.Equal("Before", Assert.IsType<Label>(page.Content).Text);

			Assert.Same(page, live.ApplyUpdate<ContentPage>(1));
			var collectionView = Assert.IsType<CollectionView>(page.Content);
			Assert.NotNull(collectionView.ItemTemplate);
			Assert.Equal("After", Assert.IsType<Label>(collectionView.ItemTemplate!.CreateContent()).Text);
		});
	}

	const string NestedContentContainersV1 = """
		<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
		             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
		             x:Class="TestAiAssisted.MainPage">
		  <Label Text="Before" />
		</ContentPage>
		""";

	const string NestedContentContainersV2 = """
		<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
		             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
		             x:Class="TestAiAssisted.MainPage">
		  <RefreshView>
		    <Border>
		      <ScrollView>
		        <Label Text="After" />
		      </ScrollView>
		    </Border>
		  </RefreshView>
		</ContentPage>
		""";

	[Fact]
	public void NewContentContainersWithNewContent_CompileWithoutIViewCast()
	{
		// https://github.com/dotnet/maui/issues/36256: content assigned inside newly created content
		// containers (RefreshView/Border/ScrollView.Content, typed View) must not be cast to IView (CS0266).
		using var harness = CreateHarness();
		var generation = harness.Generate(NestedContentContainersV1, NestedContentContainersV2);
		var updateComponentSource = generation[1].UpdateComponentSource;

		Assert.NotNull(updateComponentSource);
		Assert.DoesNotContain(".Content = (global::Microsoft.Maui.IView)", updateComponentSource!, StringComparison.Ordinal);

		var compilation = harness.Compile(generation[1]);
		Assert.True(compilation.PeImage.Length > 0, "Generated V2 UpdateComponent should compile.");
	}

	[MetadataUpdateFact]
	public void NewContentContainersWithNewContent_AppliesToExistingPage()
	{
		using var harness = CreateHarness();
		var generation = harness.Generate(NestedContentContainersV1, NestedContentContainersV2);

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			Assert.Equal("Before", Assert.IsType<Label>(page.Content).Text);

			Assert.Same(page, live.ApplyUpdate<ContentPage>(1));
			var refreshView = Assert.IsType<RefreshView>(page.Content);
			var border = Assert.IsType<Border>(refreshView.Content);
			var scrollView = Assert.IsType<ScrollView>(border.Content);
			Assert.Equal("After", Assert.IsType<Label>(scrollView.Content).Text);
		});
	}

	[Fact]
	public void ComplexPropertyWithNestedResources_IsExplicitlySkipped()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <Label Text="Before" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <CollectionView>
			    <CollectionView.ItemTemplate>
			      <DataTemplate>
			        <VerticalStackLayout>
			          <VerticalStackLayout.Resources>
			            <ResourceDictionary>
			              <Style x:Key="AfterStyle" TargetType="Label">
			                <Setter Property="Text" Value="After" />
			              </Style>
			            </ResourceDictionary>
			          </VerticalStackLayout.Resources>
			          <Label Style="{StaticResource AfterStyle}" />
			        </VerticalStackLayout>
			      </DataTemplate>
			    </CollectionView.ItemTemplate>
			  </CollectionView>
			</ContentPage>
			""";

		using var harness = CreateHarness();
		var generation = harness.Generate(xamlV1, xamlV2);
		var updateComponentSource = generation[1].UpdateComponentSource;

		Assert.NotNull(updateComponentSource);
		Assert.Contains(
			"Complex property 'ItemTemplate' (ElementNode) — skipped (not yet supported)",
			updateComponentSource!,
			StringComparison.Ordinal);

		var compilation = harness.Compile(generation[1]);
		Assert.True(compilation.PeImage.Length > 0, "Generated fallback UpdateComponent should compile.");
	}

	[Fact]
	public void ComplexPropertyWithAncestorStaticResource_IsExplicitlySkipped()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <ContentPage.Resources>
			    <Style x:Key="PageLabelStyle" TargetType="Label">
			      <Setter Property="Text" Value="After" />
			    </Style>
			  </ContentPage.Resources>
			  <Label Text="Before" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <ContentPage.Resources>
			    <Style x:Key="PageLabelStyle" TargetType="Label">
			      <Setter Property="Text" Value="After" />
			    </Style>
			  </ContentPage.Resources>
			  <CollectionView>
			    <CollectionView.ItemTemplate>
			      <DataTemplate>
			        <Label Style="{StaticResource PageLabelStyle}" />
			      </DataTemplate>
			    </CollectionView.ItemTemplate>
			  </CollectionView>
			</ContentPage>
			""";

		using var harness = CreateHarness();
		var generation = harness.Generate(xamlV1, xamlV2);
		var updateComponentSource = generation[1].UpdateComponentSource;

		Assert.NotNull(updateComponentSource);
		Assert.Contains("new global::Microsoft.Maui.Controls.CollectionView", updateComponentSource!, StringComparison.Ordinal);
		Assert.Contains(
			"Complex property 'ItemTemplate' (ElementNode) — skipped (not yet supported)",
			updateComponentSource!,
			StringComparison.Ordinal);
		Assert.DoesNotContain(".ItemTemplateProperty", updateComponentSource!, StringComparison.Ordinal);

		var compilation = harness.Compile(generation[1]);
		Assert.True(compilation.PeImage.Length > 0, "Root replacement with skipped ItemTemplate should compile.");
	}

	[Theory]
	[InlineData("""<Label Text="{Binding Converter={StaticResource TestResource}}" />""")]
	[InlineData("""
		<Label>
		  <Label.BindingContext>
		    <StaticResource Key="TestResource" />
		  </Label.BindingContext>
		</Label>
		""")]
	public void ComplexPropertyWithNestedStaticResourceShape_IsExplicitlySkipped(string templateContent)
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:TestAiAssisted"
			             x:Class="TestAiAssisted.MainPage">
			  <ContentPage.Resources>
			    <local:TestConverter x:Key="TestResource" />
			  </ContentPage.Resources>
			  <Label Text="Before" />
			</ContentPage>
			""";
		var xamlV2 = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:TestAiAssisted"
			             x:Class="TestAiAssisted.MainPage">
			  <ContentPage.Resources>
			    <local:TestConverter x:Key="TestResource" />
			  </ContentPage.Resources>
			  <CollectionView>
			    <CollectionView.ItemTemplate>
			      <DataTemplate>
			        {{templateContent}}
			      </DataTemplate>
			    </CollectionView.ItemTemplate>
			  </CollectionView>
			</ContentPage>
			""";

		using var harness = new XamlHotReloadTestHarness(
			nameof(ComplexPropertyWithNestedStaticResourceShape_IsExplicitlySkipped),
			PageClass,
			PageStub,
			ConverterStub);
		var generation = harness.Generate(xamlV1, xamlV2);
		var updateComponentSource = generation[1].UpdateComponentSource;

		Assert.NotNull(updateComponentSource);
		Assert.Contains("new global::Microsoft.Maui.Controls.CollectionView", updateComponentSource!, StringComparison.Ordinal);
		Assert.Contains(
			"Complex property 'ItemTemplate' (ElementNode) — skipped (not yet supported)",
			updateComponentSource!,
			StringComparison.Ordinal);
		Assert.DoesNotContain(".ItemTemplateProperty", updateComponentSource!, StringComparison.Ordinal);

		var compilation = harness.Compile(generation[1]);
		Assert.True(compilation.PeImage.Length > 0, "Root replacement with skipped ItemTemplate should compile.");
	}

	[Fact]
	public void StaticResourcePreflight_DiscardsParserDiagnostics()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <ContentPage.Resources>
			    <Style x:Key="PageLabelStyle" TargetType="Label" />
			  </ContentPage.Resources>
			  <Label Text="Before" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <ContentPage.Resources>
			    <Style x:Key="PageLabelStyle" TargetType="Label" />
			  </ContentPage.Resources>
			  <CollectionView>
			    <CollectionView.ItemTemplate>
			      <DataTemplate>
			        <VerticalStackLayout>
			          <Label Text="{Binding Converter={StaticResource Key=}}" />
			          <Label Style="{StaticResource PageLabelStyle}" />
			        </VerticalStackLayout>
			      </DataTemplate>
			    </CollectionView.ItemTemplate>
			  </CollectionView>
			</ContentPage>
			""";

		using var harness = CreateHarness();
		var generation = harness.GenerateAllowingDiagnostics(xamlV1, xamlV2);
		var updateComponentSource = generation[1].UpdateComponentSource;

		// InitializeComponent reports the malformed markup once. The discarded preflight must
		// not add a duplicate before the later StaticResource causes ItemTemplate to be skipped.
		Assert.Single(generation[1].GeneratorResult.Diagnostics.Where(static diagnostic => diagnostic.Id == "MAUIG1001"));
		Assert.NotNull(updateComponentSource);
		Assert.Contains(
			"Complex property 'ItemTemplate' (ElementNode) — skipped (not yet supported)",
			updateComponentSource!,
			StringComparison.Ordinal);
		Assert.DoesNotContain(".ItemTemplateProperty", updateComponentSource!, StringComparison.Ordinal);

		var compilation = harness.Compile(generation[1]);
		Assert.True(compilation.PeImage.Length > 0, "Skipped malformed ItemTemplate should compile.");
	}

	[MetadataUpdateFact]
	public void XNameRenamed_SamePositionSameType_UnregistersOldNameAndResolvesNewOne()
	{
		// The existing element is renamed in place: namescope registrations and generated fields
		// change, but the retained element identity must not.
		const string pageStub = """
			namespace TestAiAssisted;

			public partial class MainPage : global::Microsoft.Maui.Controls.ContentPage
			{
				public MainPage() => InitializeComponent();
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <VerticalStackLayout>
			    <Label x:Name="oldLabel" Text="Hello" />
			  </VerticalStackLayout>
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <VerticalStackLayout>
			    <Label x:Name="RenamedLabel" Text="Hello" />
			  </VerticalStackLayout>
			</ContentPage>
			""";

		using var harness = new XamlHotReloadTestHarness(
			nameof(XNameRenamed_SamePositionSameType_UnregistersOldNameAndResolvesNewOne),
			PageClass,
			pageStub);
		var generation = harness.Generate(xamlV1, xamlV2);

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var originalLabel = Assert.IsType<Label>(Assert.Single(Assert.IsType<VerticalStackLayout>(page.Content)));
			Assert.Same(originalLabel, page.FindByName<Label>("oldLabel"));

			Assert.Same(page, live.ApplyUpdate<ContentPage>(1));

			Assert.Null(page.FindByName<Label>("oldLabel"));

			var renamedLabel = Assert.IsType<Label>(Assert.Single(Assert.IsType<VerticalStackLayout>(page.Content)));
			Assert.Same(originalLabel, renamedLabel);
			Assert.Same(renamedLabel, page.FindByName<Label>("RenamedLabel"));
		});
	}

	[Fact]
	public void XNameRenamed_SamePositionSameType_EmitsInPlaceRegistrationAndOldNameUnregister()
	{
		const string pageStub = """
			namespace TestAiAssisted;

			public partial class MainPage : global::Microsoft.Maui.Controls.ContentPage
			{
				private partial void InitializeComponent();
				private global::Microsoft.Maui.Controls.Label RenamedLabel = default!;

				public void InitializeComponentRuntime() { }
				public MainPage() => InitializeComponent();
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <VerticalStackLayout>
			    <Label x:Name="oldLabel" Text="Hello" />
			  </VerticalStackLayout>
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <VerticalStackLayout>
			    <Label x:Name="RenamedLabel" Text="Hello" />
			  </VerticalStackLayout>
			</ContentPage>
			""";

		using var harness = new XamlHotReloadTestHarness(
			nameof(XNameRenamed_SamePositionSameType_EmitsInPlaceRegistrationAndOldNameUnregister),
			PageClass,
			pageStub);
		var generation = harness.Generate(xamlV1, xamlV2);
		var updateComponentSource = generation[1].UpdateComponentSource;

		Assert.NotNull(updateComponentSource);
		// The existing same-id element is renamed in place.
		Assert.Contains("XamlComponentRegistry.TryGet(this", updateComponentSource!, StringComparison.Ordinal);
		Assert.Contains("UnregisterName(\"oldLabel\")", updateComponentSource!, StringComparison.Ordinal);
		Assert.Contains("RegisterName(\"RenamedLabel\"", updateComponentSource!, StringComparison.Ordinal);

		Assert.True(harness.Compile(generation[1]).PeImage.Length > 0);
	}

	[MetadataUpdateFact]
	public void StructuralResetMidReorder_PreservesLiveRegistrationAndIdentityThroughFinalEdit()
	{
		// Runtime companion to XamlNodeDiffTests.StructuralResetMidReorder_NoLongerDesyncsIdsFromLiveApp:
		// that test only compares generator-side id dictionaries across the edit chain. This
		// exercises the SAME edit chain (reorder + transient x:Name loss/restore + a final
		// ordinary property edit) through real generated UpdateComponent code, applied against a
		// live instance, and asserts on actual XamlComponentRegistry/namescope behavior — the
		// live Entry must stay the SAME instance and resolvable by name throughout, and the final
		// FontSize edit must land on it (not silently retarget the Label), which is exactly what
		// would fail if ids ever desynced from what the live app registered.
		const string pageStub = """
			namespace TestAiAssisted;

			public partial class MainPage : global::Microsoft.Maui.Controls.ContentPage
			{
				private partial void InitializeComponent();
				private global::Microsoft.Maui.Controls.Entry entry1 = default!;

				public void InitializeComponentRuntime() { }
				public MainPage() => InitializeComponent();
			}
			""";
		const string seed = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <VerticalStackLayout>
			    <Entry x:Name="entry1" Text="hello" />
			    <Label Text="Static" />
			  </VerticalStackLayout>
			</ContentPage>
			""";
		// Transient: reordered AND x:Name momentarily missing (mid-keystroke state).
		const string transientNoName = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <VerticalStackLayout>
			    <Label Text="Static" />
			    <Entry Text="hello" />
			  </VerticalStackLayout>
			</ContentPage>
			""";
		// Settled: same reordered shape, x:Name restored.
		const string settled = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <VerticalStackLayout>
			    <Label Text="Static" />
			    <Entry x:Name="entry1" Text="hello" />
			  </VerticalStackLayout>
			</ContentPage>
			""";
		// Final: an ordinary property edit.
		const string finalEdit = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestAiAssisted.MainPage">
			  <VerticalStackLayout>
			    <Label Text="Static" />
			    <Entry x:Name="entry1" Text="hello" FontSize="20" />
			  </VerticalStackLayout>
			</ContentPage>
			""";

		using var harness = new XamlHotReloadTestHarness(
			nameof(StructuralResetMidReorder_PreservesLiveRegistrationAndIdentityThroughFinalEdit),
			PageClass,
			pageStub);
		var generation = harness.Generate(seed, transientNoName, settled, finalEdit);

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var layout = Assert.IsType<VerticalStackLayout>(page.Content);
			Assert.IsType<Entry>(layout[0]);
			Assert.Same(page.FindByName<Entry>("entry1"), layout[0]);

			// Transient: x:Name removed, elements reordered. This is itself a codegen-sensitive,
			// same-id local rebuild (see XamlNodeDiffTests), so the live Entry MAY be replaced by
			// a fresh instance here — that's fine; what matters is id continuity, not object
			// identity at this intermediate step.
			Assert.Same(page, live.ApplyUpdate<ContentPage>(1));
			Assert.Null(page.FindByName<Entry>("entry1"));

			// Settled: x:Name restored — again a local rebuild, not a cascade.
			Assert.Same(page, live.ApplyUpdate<ContentPage>(2));
			var entryBeforeFinalEdit = page.FindByName<Entry>("entry1");
			Assert.NotNull(entryBeforeFinalEdit);

			// Final: an ordinary property edit. THE FIX, VERIFIED: this must be a plain patch on
			// the SAME instance just resolved above (not another rebuild, and not silently
			// misapplied to the Label) — exactly what an id desync would have broken.
			Assert.Same(page, live.ApplyUpdate<ContentPage>(3));
			var entryAfterFinalEdit = page.FindByName<Entry>("entry1");
			Assert.Same(entryBeforeFinalEdit, entryAfterFinalEdit);
			Assert.Equal(20d, entryAfterFinalEdit!.FontSize);
		});
	}
}
