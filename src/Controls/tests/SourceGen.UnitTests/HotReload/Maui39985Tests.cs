using System;
using System.Collections.Generic;
using Microsoft.Maui.Graphics;
using Xunit;
using MauiResourceDictionary = Microsoft.Maui.Controls.ResourceDictionary;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;

[Collection("XamlHotReloadTests")]
public class Maui39985Tests
{
	const string DictionarySource = """
		namespace Test39985;

		public partial class Styles : global::Microsoft.Maui.Controls.ResourceDictionary
		{
			public Styles() => InitializeComponent();
		}
		""";

	static string DictionaryXaml(string color, bool shared = true) => $$"""
		<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
		                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
		                    x:Class="Test39985.Styles">
		    <SolidColorBrush x:Key="Accent" Color="{{color}}" x:Shared="{{shared}}" />
		</ResourceDictionary>
		""";

	static XamlHotReloadGeneration Generate(XamlHotReloadTestHarness harness, bool lazy, bool shared, params string[] colors)
		=> harness.GenerateDocuments(Array.ConvertAll(colors, color => (IReadOnlyDictionary<string, XamlHotReloadDocument>)
			new Dictionary<string, XamlHotReloadDocument>(StringComparer.Ordinal)
			{
				["MainPage.xaml"] = new(DictionaryXaml(color, shared), LazyRD: lazy),
			}));

	[MetadataUpdateTheory]
	[InlineData(true)]
	[InlineData(false)]
	public void BrushColorEdit_UpdatesExistingStaticAndDynamicConsumers(bool lazy)
	{
		using var harness = new XamlHotReloadTestHarness(nameof(BrushColorEdit_UpdatesExistingStaticAndDynamicConsumers),
			"Test39985.Styles", DictionarySource);
		var generation = Generate(harness, lazy, shared: true, "Red", "Blue", "Green");

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var staticBorder = new Border { Stroke = (Brush)dictionary["Accent"] };
			var dynamicBorder = new Border();
			dynamicBorder.SetDynamicResource(Border.StrokeProperty, "Accent");
			var page = new ContentPage { Content = new VerticalStackLayout { Children = { staticBorder, dynamicBorder } } };
			page.Resources.MergedDictionaries.Add(dictionary);
			var brush = Assert.IsType<SolidColorBrush>(staticBorder.Stroke);
			Assert.Same(brush, dynamicBorder.Stroke);
			Assert.Equal(Colors.Red, brush.Color);

			live.ApplyUpdate<MauiResourceDictionary>(1);
			Assert.Equal(Colors.Blue, ((SolidColorBrush)staticBorder.Stroke!).Color);
			Assert.Equal(Colors.Blue, ((SolidColorBrush)dynamicBorder.Stroke!).Color);
			Assert.Equal(Colors.Blue, ((SolidColorBrush)dictionary["Accent"]!).Color);

			live.ApplyUpdate<MauiResourceDictionary>(2);
			Assert.Equal(Colors.Green, ((SolidColorBrush)staticBorder.Stroke!).Color);
			Assert.Equal(Colors.Green, ((SolidColorBrush)dynamicBorder.Stroke!).Color);
		});
	}

	[MetadataUpdateFact]
	public void UnsharedLazyBrushColorEdit_UpdatesEveryRealizedInstance()
	{
		using var harness = new XamlHotReloadTestHarness(nameof(UnsharedLazyBrushColorEdit_UpdatesEveryRealizedInstance),
			"Test39985.Styles", DictionarySource);
		var generation = Generate(harness, lazy: true, shared: false, "Red", "Blue");

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var first = (SolidColorBrush)dictionary["Accent"];
			var second = (SolidColorBrush)dictionary["Accent"];
			Assert.NotSame(first, second);

			live.ApplyUpdate<MauiResourceDictionary>(1);
			Assert.Equal(Colors.Blue, first.Color);
			Assert.Equal(Colors.Blue, second.Color);
		});
	}

	[MetadataUpdateFact]
	public void LazyStaticExtensionEdit_DoesNotPatchItsProvidedColorAsAnExtension()
	{
		using var harness = new XamlHotReloadTestHarness(nameof(LazyStaticExtensionEdit_DoesNotPatchItsProvidedColorAsAnExtension),
			"Test39985.Styles", DictionarySource);
		var generation = harness.GenerateDocuments(Array.ConvertAll(new[] { "Red", "Blue" }, color =>
			(IReadOnlyDictionary<string, XamlHotReloadDocument>)new Dictionary<string, XamlHotReloadDocument>
			{
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    xmlns:graphics="clr-namespace:Microsoft.Maui.Graphics;assembly=Microsoft.Maui.Graphics"
					                    x:Class="Test39985.Styles">
					    <x:Static x:Key="Color" Member="graphics:Colors.{{color}}" />
					    <SolidColorBrush x:Key="Accent" Color="{{color}}" />
					</ResourceDictionary>
					""", LazyRD: true),
			}));

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			Assert.Equal(Colors.Red, Assert.IsType<Color>(dictionary["Color"]));
			var brush = Assert.IsType<SolidColorBrush>(dictionary["Accent"]);

			live.ApplyUpdate<MauiResourceDictionary>(1);

			Assert.Equal(Colors.Blue, brush.Color);
		});
	}

}
