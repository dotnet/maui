using System;
using Microsoft.Maui.Graphics;
using Xunit;
using MauiResourceDictionary = Microsoft.Maui.Controls.ResourceDictionary;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;

[Collection("XamlHotReloadTests")]
public class Maui39983Tests
{
	const string DictionarySource = """
		namespace Test39983;

		public partial class Styles : global::Microsoft.Maui.Controls.ResourceDictionary
		{
			public Styles() => InitializeComponent();
		}
		""";

	static string DictionaryXaml(string targetType, bool shared = true) => $$"""
		<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
		                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
		                    x:Class="Test39983.Styles">
		    <Style TargetType="{{targetType}}" x:Shared="{{shared}}">
		        <Setter Property="TextColor" Value="Red" />
		    </Style>
		</ResourceDictionary>
		""";

	[Fact]
	public void ImplicitStyleTargetTypeChange_DoesNotAssignReadOnlyTargetType()
	{
		using var harness = new XamlHotReloadTestHarness(nameof(ImplicitStyleTargetTypeChange_DoesNotAssignReadOnlyTargetType),
			"Test39983.Styles", DictionarySource);
		var generation = harness.Generate(DictionaryXaml("Label"), DictionaryXaml("Button"));

		Assert.DoesNotContain(").TargetType =", generation[1].UpdateComponentSource, StringComparison.Ordinal);
		harness.Compile(generation[1]);
	}

	[Fact]
	public void KeyedStyleTargetTypeChange_DoesNotAssignReadOnlyTargetType()
	{
		static string Xaml(string targetType) => $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    x:Class="Test39983.Styles">
			    <Style x:Key="Accent" TargetType="{{targetType}}">
			        <Setter Property="TextColor" Value="Red" />
			    </Style>
			</ResourceDictionary>
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(KeyedStyleTargetTypeChange_DoesNotAssignReadOnlyTargetType),
			"Test39983.Styles", DictionarySource);
		var generation = harness.Generate(Xaml("Label"), Xaml("Button"));

		Assert.DoesNotContain(").TargetType =", generation[1].UpdateComponentSource, StringComparison.Ordinal);
		harness.Compile(generation[1]);
	}

	[MetadataUpdateTheory]
	[InlineData("Button", true)]
	[InlineData("Button", false)]
	[InlineData("{x:Type Button}", true)]
	public void ImplicitStyleTargetTypeChange_MovesStyleToNewTargetType(string newTargetType, bool shared)
	{
		using var harness = new XamlHotReloadTestHarness(nameof(ImplicitStyleTargetTypeChange_MovesStyleToNewTargetType),
			"Test39983.Styles", DictionarySource);
		var generation = harness.Generate(DictionaryXaml("Label", shared), DictionaryXaml(newTargetType, shared),
			DictionaryXaml("Label", shared));

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var label = new Label();
			var button = new Button();
			var page = new ContentPage { Content = new VerticalStackLayout { Children = { label, button } } };
			page.Resources.MergedDictionaries.Add(dictionary);
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.NotEqual(Colors.Red, button.TextColor);

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.False(dictionary.ContainsKey(typeof(Label).FullName!));
			Assert.Equal(typeof(Button), Assert.IsType<Style>(dictionary[typeof(Button).FullName!]).TargetType);
			Assert.NotEqual(Colors.Red, label.TextColor);
			Assert.Equal(Colors.Red, button.TextColor);

			live.ApplyUpdate<MauiResourceDictionary>(2);
			Assert.False(dictionary.ContainsKey(typeof(Button).FullName!));
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.NotEqual(Colors.Red, button.TextColor);
		});
	}
}
