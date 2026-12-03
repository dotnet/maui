using System.Linq;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;

//https://github.com/dotnet/maui/issues/19075
[Collection("XamlHotReloadTests")]
public class Maui19075Tests
{
	const string SkipMarker = "skipped (not yet supported)";

	const string PageSource = """
		namespace Test19075;

		public partial class MainPage : global::Microsoft.Maui.Controls.ContentPage
		{
			public MainPage() => InitializeComponent();
		}

		public class DrawingBox : global::Microsoft.Maui.Controls.GraphicsView
		{
			public int ContainerBackgroundChanges;

			public static readonly global::Microsoft.Maui.Controls.BindableProperty ContainerBackgroundProperty =
				global::Microsoft.Maui.Controls.BindableProperty.Create(nameof(ContainerBackground), typeof(global::Microsoft.Maui.Controls.Brush), typeof(DrawingBox), null,
					propertyChanged: (b, o, n) => ((DrawingBox)b).ContainerBackgroundChanges++);

			public global::Microsoft.Maui.Controls.Brush ContainerBackground
			{
				get => (global::Microsoft.Maui.Controls.Brush)GetValue(ContainerBackgroundProperty);
				set => SetValue(ContainerBackgroundProperty, value);
			}
		}
		""";

	static string Page(string body) => $"""
		<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
		             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
		             xmlns:local="clr-namespace:Test19075"
		             x:Class="Test19075.MainPage">
			<VerticalStackLayout>
		{body}
			</VerticalStackLayout>
		</ContentPage>
		""";

	static string CustomBrush(string color) => Page($"""
				<local:DrawingBox>
					<local:DrawingBox.ContainerBackground>
						<SolidColorBrush Color="{color}" />
					</local:DrawingBox.ContainerBackground>
				</local:DrawingBox>
		""");

	static string BackgroundBrush(string color, string otherColor = "Blue") => Page($"""
				<BoxView>
					<BoxView.Background>
						<LinearGradientBrush>
							<GradientStop Color="{color}" Offset="0" />
							<GradientStop Color="{otherColor}" Offset="1" />
						</LinearGradientBrush>
					</BoxView.Background>
				</BoxView>
		""");

	static string NamedBrush(string color, bool hasName = true) => Page($"""
				<BoxView>
					<BoxView.Background>
						<SolidColorBrush{(hasName ? " x:Name=\"brush\"" : "")} Color="{color}" />
					</BoxView.Background>
				</BoxView>
		""");

	[MetadataUpdateFact]
	public void NestedBrushOnCustomBindablePropertyIsReassigned()
	{
		using var harness = new XamlHotReloadTestHarness(nameof(NestedBrushOnCustomBindablePropertyIsReassigned), "Test19075.MainPage", PageSource);
		var generation = harness.Generate(CustomBrush("Green"), CustomBrush("Red"));
		Assert.DoesNotContain(SkipMarker, generation[1].UpdateComponentSource, System.StringComparison.Ordinal);

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var box = (GraphicsView)((VerticalStackLayout)page.Content).Children[0];
			var property = (BindableProperty)box.GetType().GetField("ContainerBackgroundProperty")!.GetValue(null)!;
			var changes = box.GetType().GetField("ContainerBackgroundChanges")!;
			var before = (SolidColorBrush)box.GetValue(property);
			Assert.Equal(Colors.Green, before.Color);
			var changesBefore = (int)changes.GetValue(box)!;

			live.ApplyUpdate<ContentPage>(1);

			var after = Assert.IsType<SolidColorBrush>(box.GetValue(property));
			Assert.NotSame(before, after);
			Assert.Equal(Colors.Red, after.Color);
			Assert.Equal(changesBefore + 1, (int)changes.GetValue(box)!);
		});
	}

	[MetadataUpdateFact]
	public void NestedBrushOnBackgroundIsReassigned()
	{
		using var harness = new XamlHotReloadTestHarness(nameof(NestedBrushOnBackgroundIsReassigned), "Test19075.MainPage", PageSource);
		var generation = harness.Generate(BackgroundBrush("Green"), BackgroundBrush("Red"));
		Assert.DoesNotContain(SkipMarker, generation[1].UpdateComponentSource, System.StringComparison.Ordinal);

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var boxView = (BoxView)((VerticalStackLayout)page.Content).Children[0];
			var before = Assert.IsType<LinearGradientBrush>(boxView.Background);
			Assert.Equal(Colors.Green, before.GradientStops[0].Color);
			var backgroundChanges = 0;
			boxView.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == VisualElement.BackgroundProperty.PropertyName)
					backgroundChanges++;
			};

			live.ApplyUpdate<ContentPage>(1);

			var after = Assert.IsType<LinearGradientBrush>(boxView.Background);
			Assert.NotSame(before, after);
			Assert.Equal(new[] { Colors.Red, Colors.Blue }, after.GradientStops.Select(s => s.Color));
			Assert.Equal(1, backgroundChanges);
		});
	}

	[MetadataUpdateFact]
	public void NestedBrushWithXNameStaysSkipped()
	{
		using var harness = new XamlHotReloadTestHarness(nameof(NestedBrushWithXNameStaysSkipped), "Test19075.MainPage", PageSource);
		var generation = harness.Generate(NamedBrush("Green"), NamedBrush("Red"));
		Assert.Contains(SkipMarker, generation[1].UpdateComponentSource, System.StringComparison.Ordinal);
	}

	[MetadataUpdateFact]
	public void NestedBrushWithDynamicResourceStaysSkipped()
	{
		const string dynamicResource = "{DynamicResource Accent}";
		using var harness = new XamlHotReloadTestHarness(nameof(NestedBrushWithDynamicResourceStaysSkipped), "Test19075.MainPage", PageSource);
		var generation = harness.Generate(BackgroundBrush("Green", dynamicResource), BackgroundBrush("Red", dynamicResource));

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var box = (BoxView)((VerticalStackLayout)page.Content).Children[0];
			var brush = Assert.IsType<LinearGradientBrush>(box.Background);

			live.ApplyUpdate<ContentPage>(1);

			Assert.Same(brush, box.Background);
			Assert.Equal(Colors.Green, brush.GradientStops[0].Color);
		});
		Assert.Contains(SkipMarker, generation[1].UpdateComponentSource, System.StringComparison.Ordinal);
	}

	[MetadataUpdateFact]
	public void NestedBrushWithBindingStaysSkipped()
	{
		static string Brush(string path) => Page($$"""
			<BoxView>
				<BoxView.Background>
					<SolidColorBrush Color="{Binding {{path}}}" />
				</BoxView.Background>
			</BoxView>
			""");

		using var harness = new XamlHotReloadTestHarness(nameof(NestedBrushWithBindingStaysSkipped), "Test19075.MainPage", PageSource);
		var generation = harness.Generate(Brush("Accent"), Brush("SecondaryAccent"));

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var box = (BoxView)((VerticalStackLayout)page.Content).Children[0];
			var brush = Assert.IsType<SolidColorBrush>(box.Background);
			page.BindingContext = new { Accent = Colors.Green };
			Assert.Equal(Colors.Green, brush.Color);

			live.ApplyUpdate<ContentPage>(1);

			Assert.Same(brush, box.Background);
			page.BindingContext = new { Accent = Colors.Blue };
			Assert.Equal(Colors.Blue, brush.Color);
		});
		Assert.Contains(SkipMarker, generation[1].UpdateComponentSource, System.StringComparison.Ordinal);
	}

	[MetadataUpdateFact]
	public void NestedBrushThatLosesXNameStaysSkipped()
	{
		using var harness = new XamlHotReloadTestHarness(nameof(NestedBrushThatLosesXNameStaysSkipped), "Test19075.MainPage", PageSource);
		var generation = harness.Generate(NamedBrush("Green"), NamedBrush("Red", hasName: false));
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var box = (BoxView)((VerticalStackLayout)page.Content).Children[0];
			var brush = Assert.IsType<SolidColorBrush>(box.Background);
			Assert.Same(brush, page.FindByName("brush"));

			live.ApplyUpdate<ContentPage>(1);

			Assert.Same(brush, box.Background);
			Assert.Same(brush, page.FindByName("brush"));
			Assert.Equal(Colors.Green, brush.Color);
		});
		Assert.Contains(SkipMarker, generation[1].UpdateComponentSource, System.StringComparison.Ordinal);
	}

	[MetadataUpdateFact]
	public void ElementReferenceToNamedSiblingStaysSkipped()
	{
		static string WithReference(string text) => Page($"""
			<Label x:Name="source" />
			<ContentView>
				<ContentView.Content>
					<Label Text="{text}">
						<Label.BindingContext><x:Reference Name="source" /></Label.BindingContext>
					</Label>
				</ContentView.Content>
			</ContentView>
			""");

		using var harness = new XamlHotReloadTestHarness(nameof(ElementReferenceToNamedSiblingStaysSkipped), "Test19075.MainPage", PageSource);
		var generation = harness.Generate(WithReference("Before"), WithReference("After"));
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var layout = Assert.IsType<VerticalStackLayout>(page.Content);
			var owner = Assert.IsType<ContentView>(layout.Children[1]);
			var label = Assert.IsType<Label>(owner.Content);
			Assert.Same(layout.Children[0], label.BindingContext);

			live.ApplyUpdate<ContentPage>(1);

			Assert.Same(label, owner.Content);
			Assert.Same(layout.Children[0], label.BindingContext);
			Assert.Equal("Before", label.Text);
		});
		Assert.Contains(SkipMarker, generation[1].UpdateComponentSource, System.StringComparison.Ordinal);
	}

	[MetadataUpdateFact]
	public void AddedTemplateBrushStaysSkippedAcrossSuccessiveUpdates()
	{
		static string WithTemplate(string brush) => Page($"""
			<CollectionView>
				<CollectionView.ItemTemplate>
					<DataTemplate>
						<BoxView WidthRequest="10">
							{brush}
						</BoxView>
					</DataTemplate>
				</CollectionView.ItemTemplate>
			</CollectionView>
			""");
		static string Brush(string color) => $"""<BoxView.Background><SolidColorBrush Color="{color}" /></BoxView.Background>""";

		using var harness = new XamlHotReloadTestHarness(nameof(AddedTemplateBrushStaysSkippedAcrossSuccessiveUpdates), "Test19075.MainPage", PageSource);
		var generation = harness.Generate(WithTemplate(""), WithTemplate(Brush("Red")), WithTemplate(Brush("Blue")));
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var collection = Assert.IsType<CollectionView>(Assert.IsType<VerticalStackLayout>(page.Content).Children[0]);
			var box = Assert.IsType<BoxView>(collection.ItemTemplate.CreateContent());
			var originalBackground = box.Background;
			Assert.True(BrushIsEmpty(originalBackground));

			live.ApplyUpdate<ContentPage>(1);
			Assert.Same(originalBackground, box.Background);

			live.ApplyUpdate<ContentPage>(2);
			Assert.Same(originalBackground, box.Background);
			var currentLayout = Assert.IsType<VerticalStackLayout>(live.CreateInstance<ContentPage>().Content);
			var currentCollection = Assert.IsType<CollectionView>(currentLayout.Children[0]);
			var current = Assert.IsType<BoxView>(currentCollection.ItemTemplate.CreateContent());
			Assert.Equal(Colors.Blue, Assert.IsType<SolidColorBrush>(current.Background).Color);
		});
		Assert.Contains(SkipMarker, generation[1].UpdateComponentSource, System.StringComparison.Ordinal);

		static bool BrushIsEmpty(Brush brush) => brush is null || brush.IsEmpty;
	}

	[MetadataUpdateFact]
	public void RebuiltImageIgnoresDesignSourceAndEscapesFileSource()
	{
		const string file = """images\actual"photo.png""";
		static string WithImage(string width, string source) => $"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:d="http://schemas.microsoft.com/dotnet/2021/maui/design"
			             xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
			             mc:Ignorable="d" x:Class="Test19075.MainPage">
				<ContentPage.Content>
					<Image d:Source="C:\images\preview.png" WidthRequest="{width}" {source} />
				</ContentPage.Content>
			</ContentPage>
			""";

		using var harness = new XamlHotReloadTestHarness(nameof(RebuiltImageIgnoresDesignSourceAndEscapesFileSource), "Test19075.MainPage", PageSource);
		var generation = harness.Generate(WithImage("20", ""), WithImage("30", ""), WithImage("40", "Source=\"images\\actual&quot;photo.png\""));
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var before = Assert.IsType<Image>(page.Content);
			Assert.Null(before.Source);
			Assert.Equal(20, before.WidthRequest);

			live.ApplyUpdate<ContentPage>(1);

			var after = Assert.IsType<Image>(page.Content);
			Assert.NotSame(before, after);
			Assert.Null(after.Source);
			Assert.Equal(30, after.WidthRequest);

			live.ApplyUpdate<ContentPage>(2);
			var withFile = Assert.IsType<Image>(page.Content);
			Assert.Equal(file, Assert.IsType<FileImageSource>(withFile.Source).File);
			Assert.Equal(40, withFile.WidthRequest);
		});
	}
}
