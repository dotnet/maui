using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui37605 : ContentPage
{
	public Maui37605() => InitializeComponent();

	[Collection("Issue")]
	public class Tests
	{
		[Theory]
		[XamlInflatorData]
		internal void SpaceSeparatedThicknessUsesCssOrder(XamlInflator inflator)
		{
			var page = new Maui37605(inflator);
			Assert.Equal(new Thickness(2, 1), page.two.Margin);
			Assert.Equal(new Thickness(2, 1, 2, 3), page.three.Margin);
			Assert.Equal(new Thickness(4, 1, 2, 3), page.four.Margin);
			Assert.Equal(new Thickness(1, 2, 3, 4), page.comma.Margin);
		}
	}
}
