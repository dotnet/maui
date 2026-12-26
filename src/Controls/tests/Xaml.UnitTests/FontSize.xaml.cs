using System;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.MockSourceGenerator;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class FontSize : ContentPage
{
	public FontSize() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests
	{
		[Theory]
		[InlineData(XamlInflator.SourceGen)]
		internal void FontSizeExtensionsAreReplaced(XamlInflator inflator)
		{
			if (inflator == XamlInflator.SourceGen)
			{
				var result = CreateMauiCompilation()
					.WithAdditionalSource(
"""
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

[XamlProcessing(XamlInflator.Runtime, true)]
public partial class FontSize : ContentPage
{
	public FontSize() => InitializeComponent();
}
""")
					.RunMauiSourceGenerator(typeof(FontSize));
				Assert.DoesNotContain("new global::Microsoft.Maui.Controls.FontSizeConverter()", result.GeneratedInitializeComponent(), StringComparison.Ordinal);
			}
		}

		[Theory]
		[XamlInflatorData]
		internal void CorrectFontSizes(XamlInflator inflator)
		{
			var page = new FontSize(inflator);
			Assert.Equal(42, page.l42.FontSize);

			Assert.Equal(18.5, page.fractionalLabel.FontSize);
			Assert.Equal(16, page.numericButton.FontSize);
		}
	}
}
