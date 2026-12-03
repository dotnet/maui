using System.ComponentModel;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class CompiledShapeBrushVisibility : ContentPage
{
	public CompiledShapeBrushVisibility() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests
	{
		static object Convert(TypeConverter converter, string value) => converter.ConvertFromInvariantString(value);

		static void AssertSameShape(string value, object actual)
		{
			var expected = Convert(new StrokeShapeTypeConverter(), value);
			Assert.NotNull(actual);
			Assert.IsType(expected.GetType(), actual);
			if (expected is RoundRectangle expectedRoundRectangle)
				Assert.Equal(expectedRoundRectangle.CornerRadius, ((RoundRectangle)actual).CornerRadius);
			if (expected is Polygon expectedPolygon)
				Assert.Equal(expectedPolygon.Points, ((Polygon)actual).Points);
		}

		static void AssertSameSolidBrush(string value, Brush actual)
		{
			var expected = (SolidColorBrush)Convert(new BrushTypeConverter(), value);
			var actualBrush = Assert.IsAssignableFrom<SolidColorBrush>(actual);
			Assert.Equal(expected.Color, actualBrush.Color);
		}

		[Theory]
		[XamlInflatorData]
		internal void ValuesMatchRuntimeTypeConverters(XamlInflator inflator)
		{
			var page = new CompiledShapeBrushVisibility(inflator);

			AssertSameShape("RoundRectangle 20", page.border0.StrokeShape);
			AssertSameShape("RoundRectangle 1 2 3", page.border2.StrokeShape);
			AssertSameShape("RoundRectangle 10,20,30,40", page.border3.StrokeShape);
			AssertSameShape("12.5", page.border4.StrokeShape);
			AssertSameShape("Ellipse", page.border5.StrokeShape);
			AssertSameShape("Line", page.border6.StrokeShape);
			AssertSameShape("Polygon 0,0 10,0 10,10", page.border7.StrokeShape);
			AssertSameShape("RoundRectangle", page.border8.StrokeShape);
			Assert.True(((RoundRectangle)page.border8.StrokeShape).IsSet(RoundRectangle.CornerRadiusProperty));

			AssertSameSolidBrush("Transparent", page.border0.Background);
			AssertSameSolidBrush("#80FF0000", page.border2.Background);
			AssertSameSolidBrush("rgba(0, 128, 255, 0.5)", page.border3.Background);
			AssertSameSolidBrush("red", page.border4.Background);
			Assert.Same(Colors.Red, ((SolidColorBrush)page.border4.Background).Color);
			AssertSameSolidBrush("#123456", page.hex0.Background);
			Assert.IsType<LinearGradientBrush>(page.border7.Background);

			Assert.True(page.border0.IsVisible);
			Assert.False(page.border1.IsVisible);
		}

		[Theory]
		[XamlInflatorData]
		internal void EachElementGetsItsOwnShapeAndNonNamedBrush(XamlInflator inflator)
		{
			var page = new CompiledShapeBrushVisibility(inflator);

			Assert.NotSame(page.border0.StrokeShape, page.border1.StrokeShape);
			Assert.NotSame(page.hex0.Background, page.hex1.Background);

			// Mutating one element's brush must not affect another element.
			((SolidColorBrush)page.hex0.Background).Color = Colors.Green;
			Assert.Equal(Color.FromArgb("#123456"), ((SolidColorBrush)page.hex1.Background).Color);
		}

		[Theory]
		[XamlInflatorData]
		internal void NamedColorBrushesAreMutableAndNotShared(XamlInflator inflator)
		{
			var page = new CompiledShapeBrushVisibility(inflator);

			var first = Assert.IsType<SolidColorBrush>(page.border0.Background);
			var second = Assert.IsType<SolidColorBrush>(page.border1.Background);
			Assert.NotSame(first, second);

			first.Color = Colors.Green;
			Assert.Equal(Colors.Green, first.Color);
			Assert.Equal(Colors.Transparent, second.Color);
		}

		[Theory]
		[XamlInflatorData]
		internal void NonFiniteBrushAlphaMatchesRuntimeConversion(XamlInflator inflator)
		{
			var page = new CompiledShapeBrushVisibility(inflator);
			var expected = Assert.IsType<SolidColorBrush>(Convert(new BrushTypeConverter(), "rgba(255,0,0,NaN)")).Color;
			var actual = Assert.IsType<SolidColorBrush>(page.border5.Background).Color;

			Assert.Equal(expected.Red, actual.Red);
			Assert.Equal(expected.Green, actual.Green);
			Assert.Equal(expected.Blue, actual.Blue);
			Assert.True(float.IsNaN(expected.Alpha));
			Assert.True(float.IsNaN(actual.Alpha));
		}

		[Theory]
		[XamlInflatorData]
		internal void StyleSetterValuesAreSharedLikeRuntimeConversion(XamlInflator inflator)
		{
			var page = new CompiledShapeBrushVisibility(inflator);

			AssertSameShape("RoundRectangle 8", page.styled0.StrokeShape);
			AssertSameSolidBrush("Blue", page.styled0.Background);
			Assert.False(page.styled0.IsVisible);

			// A Setter value is converted once, so styled elements share it with every inflator.
			Assert.Same(page.styled0.StrokeShape, page.styled1.StrokeShape);
			Assert.Same(page.styled0.Background, page.styled1.Background);
		}
	}
}
