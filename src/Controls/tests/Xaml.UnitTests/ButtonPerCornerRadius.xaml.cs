using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class ButtonPerCornerRadius : ContentPage
{
	public ButtonPerCornerRadius() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests
	{
		[Theory]
		[XamlInflatorData]
		internal void UniformValueRoundsEveryCorner(XamlInflator inflator)
		{
			var page = new ButtonPerCornerRadius(inflator);

			Assert.Equal(new CornerRadius(8), page.uniform.CornerRadius);
		}

		[Theory]
		[XamlInflatorData]
		internal void FourValuesSetEachCorner(XamlInflator inflator)
		{
			var page = new ButtonPerCornerRadius(inflator);

			Assert.Equal(new CornerRadius(10, 0, 0, 10), page.perCorner.CornerRadius);
			Assert.Equal(new CornerRadius(1, 2, 3, 4), page.imageButton.CornerRadius);
			Assert.Equal(new CornerRadius(5, 6, 7, 8), page.radioButton.CornerRadius);
			Assert.Equal(new CornerRadius(0, 20, 20, 0), page.contentButton.CornerRadius);
		}

		[Theory]
		[XamlInflatorData]
		internal void StyleSetterSetsEachCorner(XamlInflator inflator)
		{
			var page = new ButtonPerCornerRadius(inflator);

			Assert.Equal(new CornerRadius(12, 12, 0, 0), page.styled.CornerRadius);
		}

		[Theory]
		[XamlInflatorData]
		internal void UnsetKeepsPlatformDefault(XamlInflator inflator)
		{
			var page = new ButtonPerCornerRadius(inflator);

			Assert.Equal(new CornerRadius(-1), page.unset.CornerRadius);
		}
	}
}
