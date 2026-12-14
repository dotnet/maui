using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;

[Collection("XamlHotReloadTests")]
public class SetterAccessibilityHotReloadTests
{
	[MetadataUpdateFact]
	public void InaccessibleHidingProperty_UsesInheritedSetterAndConversion()
	{
		const string source = """
			using Microsoft.Maui.Controls;
			namespace TestSetterAccessibility;
			public partial class MainPage : ContentPage
			{
				public MainPage() => InitializeComponent();
			}
			public class CustomLabel : Label
			{
				private new int Text => 42;
			}
			""";
		static string Xaml(string text, int opacity) => $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:TestSetterAccessibility"
			             x:Class="TestSetterAccessibility.MainPage">
			    <local:CustomLabel Text="{{text}}" Opacity="{{opacity}}" />
			</ContentPage>
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(InaccessibleHidingProperty_UsesInheritedSetterAndConversion),
			"TestSetterAccessibility.MainPage", source);
		var generation = harness.Generate(Xaml("before", 1), Xaml("after", 0));
		harness.RunLive(generation, live =>
		{
			var label = Assert.IsAssignableFrom<Label>(live.GetInstance<ContentPage>().Content);
			Assert.Equal("before", label.Text);
			Assert.Same(label, live.ApplyUpdate<ContentPage>(1).Content);
			Assert.Equal("after", label.Text);
			Assert.Equal(0d, label.Opacity);
		});
	}

	[MetadataUpdateFact]
	public void GetterOnlyCollection_AddsMarkupValueAlongsideAnotherProperty()
	{
		const string source = """
			using Microsoft.Maui.Controls;
			namespace TestSetterAccessibility;
			public partial class MainPage : ContentPage
			{
				public MainPage() => InitializeComponent();
			}
			public static class Factory
			{
				public static Label Child => new Label { Text = "Added" };
			}
			""";
		static string Xaml(string children, int opacity) => $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:TestSetterAccessibility"
			             x:Class="TestSetterAccessibility.MainPage">
			    <VerticalStackLayout Opacity="{{opacity}}" {{children}} />
			</ContentPage>
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(GetterOnlyCollection_AddsMarkupValueAlongsideAnotherProperty),
			"TestSetterAccessibility.MainPage", source);
		var generation = harness.Generate(Xaml("", 1), Xaml("""Children="{x:Static local:Factory.Child}" """, 0));
		harness.RunLive(generation, live =>
		{
			var layout = Assert.IsType<VerticalStackLayout>(live.GetInstance<ContentPage>().Content);
			Assert.Empty(layout.Children);
			Assert.Same(layout, live.ApplyUpdate<ContentPage>(1).Content);
			Assert.Equal("Added", Assert.IsType<Label>(Assert.Single(layout.Children)).Text);
			Assert.Equal(0d, layout.Opacity);
		});
	}

	[MetadataUpdateFact]
	public void ChildWithInternalSetter_UpdatesAlongsideAnotherProperty()
	{
		const string source = """
			using Microsoft.Maui.Controls;

			namespace TestSetterAccessibility;

			public partial class MainPage : ContentPage
			{
				public MainPage() => InitializeComponent();
			}

			public class CustomLabel : Label
			{
				public static readonly BindableProperty CaptionProperty =
					BindableProperty.Create(nameof(Caption), typeof(string), typeof(CustomLabel),
						propertyChanged: (bindable, _, value) => ((CustomLabel)bindable).Text = (string)value);

				public string Caption
				{
					get => (string)GetValue(CaptionProperty);
					internal set => SetValue(CaptionProperty, value);
				}
			}
			""";
		static string Xaml(string caption, double opacity) => $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:TestSetterAccessibility"
			             x:Class="TestSetterAccessibility.MainPage">
			    <local:CustomLabel Caption="{{caption}}" Opacity="{{opacity}}" />
			</ContentPage>
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(ChildWithInternalSetter_UpdatesAlongsideAnotherProperty),
			"TestSetterAccessibility.MainPage", source);
		var generation = harness.Generate(Xaml("before", 1), Xaml("after", 0));

		harness.RunLive(generation, live =>
		{
			var label = Assert.IsAssignableFrom<Label>(live.GetInstance<ContentPage>().Content);
			Assert.Equal("before", label.Text);
			Assert.Equal(1d, label.Opacity);

			Assert.Same(label, live.ApplyUpdate<ContentPage>(1).Content);
			Assert.Equal("after", label.Text);
			Assert.Equal(0d, label.Opacity);
		});
	}
}
