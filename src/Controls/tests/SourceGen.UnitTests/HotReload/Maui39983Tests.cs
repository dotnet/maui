using System;
using System.Collections.Generic;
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

	[MetadataUpdateFact]
	public void ImplicitStyles_SwapTargetsWithoutLosingEitherStyle()
	{
		static string Xaml(string firstTarget, string secondTarget) => $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    x:Class="Test39983.Styles">
			    <Style TargetType="{{firstTarget}}">
			        <Setter Property="TextColor" Value="Red" />
			        <Setter Property="FontSize" Value="20" />
			    </Style>
			    <Style TargetType="{{secondTarget}}">
			        <Setter Property="TextColor" Value="Blue" />
			        <Setter Property="FontSize" Value="24" />
			    </Style>
			</ResourceDictionary>
			""";
		// Two distinct setters make the diff match each style to its own replacement,
		// rather than pairing styles by their unchanged dictionary keys.
		using var harness = new XamlHotReloadTestHarness(nameof(ImplicitStyles_SwapTargetsWithoutLosingEitherStyle),
			"Test39983.Styles", DictionarySource);
		var generation = harness.Generate(Xaml("Label", "Button"), Xaml("Button", "Label"));

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var label = new Label();
			var button = new Button();
			var page = new ContentPage { Content = new VerticalStackLayout { Children = { label, button } } };
			page.Resources.MergedDictionaries.Add(dictionary);
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(Colors.Blue, button.TextColor);

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			var labelStyle = Assert.IsType<Style>(dictionary[typeof(Label).FullName!]);
			var buttonStyle = Assert.IsType<Style>(dictionary[typeof(Button).FullName!]);
			Assert.Equal(typeof(Label), labelStyle.TargetType);
			Assert.Equal(typeof(Button), buttonStyle.TargetType);
			Assert.Equal(Colors.Blue, label.TextColor);
			Assert.Equal(Colors.Red, button.TextColor);
		});
	}

	[Fact]
	public void DeletedOldStyleTarget_DoesNotBreakUpdatedInitializeComponent()
	{
		const string oldSource = DictionarySource + """

			public class OldLabel : global::Microsoft.Maui.Controls.Label { }
			""";
		static string Xaml(string target) => $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    xmlns:local="clr-namespace:Test39983"
			                    x:Class="Test39983.Styles">
			    <Style TargetType="{{target}}">
			        <Setter Property="TextColor" Value="Red" />
			    </Style>
			</ResourceDictionary>
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(DeletedOldStyleTarget_DoesNotBreakUpdatedInitializeComponent),
			"Test39983.Styles", oldSource);
		var generation = harness.GenerateWithPageSources(new(Xaml("local:OldLabel"), oldSource), new(Xaml("Label"), DictionarySource));
		harness.Compile(generation[0]);
		harness.Compile(generation[1]);
	}

	[MetadataUpdateTheory]
	[InlineData("{x:Static local:StyleTypes.ButtonType}")]
	[InlineData("{local:Type Label}")]
	public void RuntimeValuedOldStyleTarget_LeavesLiveDictionaryUnpatched(string target)
	{
		static IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string target) =>
			new Dictionary<string, XamlHotReloadDocument>(StringComparer.Ordinal)
			{
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    xmlns:local="clr-namespace:Test39983"
					                    x:Class="Test39983.Styles">
					    <Style TargetType="{{target}}">
					        <Setter Property="VisualElement.BackgroundColor" Value="Red" />
					    </Style>
					    <Style TargetType="Label">
					        <Setter Property="TextColor" Value="Blue" />
					    </Style>
					</ResourceDictionary>
					""", LazyRD: false),
			};
		const string styleTypes = """
			namespace Test39983;
			public static class StyleTypes
			{
				public static global::System.Type ButtonType => typeof(global::Microsoft.Maui.Controls.Button);
			}
			[global::Microsoft.Maui.Controls.ContentProperty(nameof(TypeName))]
			public class TypeExtension : global::Microsoft.Maui.Controls.Xaml.IMarkupExtension<global::System.Type>
			{
				public string TypeName { get; set; } = "";
				public global::System.Type ProvideValue(global::System.IServiceProvider provider) => StyleTypes.ButtonType;
				object global::Microsoft.Maui.Controls.Xaml.IMarkupExtension.ProvideValue(global::System.IServiceProvider provider) =>
					ProvideValue(provider);
			}
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(RuntimeValuedOldStyleTarget_LeavesLiveDictionaryUnpatched),
			"Test39983.Styles", DictionarySource, styleTypes);
		var generation = harness.GenerateDocuments(Snapshot(target), Snapshot("Entry"));

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var labelKey = typeof(Label).FullName!;
			var buttonKey = typeof(Button).FullName!;
			var entryKey = typeof(Entry).FullName!;
			var labelStyle = Assert.IsType<Style>(dictionary[labelKey]);
			var buttonStyle = Assert.IsType<Style>(dictionary[buttonKey]);

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Same(labelStyle, dictionary[labelKey]);
			Assert.Same(buttonStyle, dictionary[buttonKey]);
			Assert.False(dictionary.ContainsKey(entryKey));

			var fresh = live.CreateInstance<MauiResourceDictionary>();
			Assert.True(fresh.ContainsKey(labelKey));
			Assert.False(fresh.ContainsKey(buttonKey));
			Assert.Equal(typeof(Entry), Assert.IsType<Style>(fresh[entryKey]).TargetType);
		});
	}
}
