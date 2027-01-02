using System;
using System.Globalization;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.UnitTests;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.MockSourceGenerator;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class BindingExtensionValues : ContentPage
{
	public BindingExtensionValues() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : IClassFixture<DispatcherProviderFixture>
	{
		public Tests(DispatcherProviderFixture fixture) { }

		[Theory]
		[XamlInflatorData]
		internal void BindingPropertiesAreApplied(XamlInflator inflator)
		{
			var viewModel = new BindingExtensionValuesViewModel { Name = "name" };
			var page = new BindingExtensionValues(inflator) { BindingContext = viewModel };

			Assert.Equal("name-suffix!", page.converterLabel.Text);
			Assert.Equal("empty", page.nullLabel.Text);
			Assert.Equal("page title", page.referenceLabel.Text);
			Assert.Equal("page title", page.ancestorLabel.Text);
			Assert.Equal("page title", page.stringPathLabel.Text);
			Assert.Equal("name-element", page.elementConverterLabel.Text);
			Assert.Equal("name-markup", page.markupConverterLabel.Text);
			Assert.Equal("[card]", ((Label)page.card.GetTemplateChild("templateLabel")).Text);

			page.staticModeEntry.Text = "edited";
			Assert.Equal("edited", viewModel.Name);

			if (inflator == XamlInflator.SourceGen)
			{
				Assert.IsType<TypedBinding<BindingExtensionValuesViewModel, string>>(page.converterLabel.GetContext(Label.TextProperty).Bindings.GetValue());
				Assert.IsType<Binding>(page.stringPathLabel.GetContext(Label.TextProperty).Bindings.GetValue());
			}
		}

		[Fact]
		public void SourceGenOnlyKeepsExtensionForCustomMarkupValues()
		{
			var result = CreateMauiCompilation()
				.WithAdditionalSource(
"""
using System;
using System.Globalization;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

[XamlProcessing(XamlInflator.Runtime, true)]
public partial class BindingExtensionValues : ContentPage
{
	public BindingExtensionValues() => InitializeComponent();
}

public class BindingExtensionValuesViewModel
{
	public string Name { get; set; }
	public string Missing { get; set; }
}

public class BindingExtensionValuesConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value;
	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value;
}

public class BindingExtensionValuesMarkupConverter : IMarkupExtension<IValueConverter>
{
	public IValueConverter ProvideValue(IServiceProvider serviceProvider) => new BindingExtensionValuesConverter();
	object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
}

public class TemplateBindingCompilerTestCardView : ContentView
{
	public static readonly BindableProperty CardTitleProperty =
		BindableProperty.Create(nameof(CardTitle), typeof(string), typeof(TemplateBindingCompilerTestCardView), string.Empty);

	public string CardTitle
	{
		get => (string)GetValue(CardTitleProperty);
		set => SetValue(CardTitleProperty, value);
	}
}
""")
				.RunMauiSourceGenerator(typeof(BindingExtensionValues));
			Assert.Empty(result.Diagnostics);
			var generated = result.GeneratedInitializeComponent();

			// Only the binding whose converter comes from a custom markup extension needs the instance.
			var count = generated.Split("new global::Microsoft.Maui.Controls.Xaml.BindingExtension()").Length - 1;
			Assert.Equal(1, count);
			Assert.DoesNotContain("TemplateBindingExtension()", generated, StringComparison.Ordinal);
		}
	}
}

public class BindingExtensionValuesViewModel
{
	public string Name { get; set; }
	public string Missing { get; set; }
}

public class BindingExtensionValuesConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => $"{value}-{parameter}";
	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value;
}

public class BindingExtensionValuesMarkupConverter : IMarkupExtension<IValueConverter>
{
	public IValueConverter ProvideValue(IServiceProvider serviceProvider) => new BindingExtensionValuesConverter();
	object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
}
