using System.Globalization;
using Microsoft.Maui.Graphics.Text;
using Microsoft.Maui.Graphics.Text.Renderer;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class ParseTests
	{
		[Theory]
		[InlineData("1,2,3")]
		[InlineData("1;2")]
		[InlineData("a,2")]
		[InlineData(null)]
		public void PointTryParseRejectsInvalidInput(string value)
		{
			Assert.False(Point.TryParse(value, out _));
			Assert.False(PointF.TryParse(value, out _));
			Assert.False(Size.TryParse(value, out _));
			Assert.False(SizeF.TryParse(value, out _));
		}

		[Fact]
		public void PointAndSizeTryParseAllowSurroundingWhitespace()
		{
			Assert.True(Point.TryParse(" 1.5 ,\t-2 ", out var point));
			Assert.Equal(new Point(1.5, -2), point);
			Assert.True(PointF.TryParse(" 1.5 ,\t-2 ", out var pointF));
			Assert.Equal(new PointF(1.5f, -2), pointF);
			Assert.True(Size.TryParse(" 3 , 4.25 ", out var size));
			Assert.Equal(new Size(3, 4.25), size);
			Assert.True(SizeF.TryParse(" 3 , 4.25 ", out var sizeF));
			Assert.Equal(new SizeF(3, 4.25f), sizeF);
		}

		[Theory]
		[InlineData("1,2,3")]
		[InlineData("1,2,3,4,5")]
		[InlineData("1,2,3,x")]
		[InlineData("")]
		public void RectTryParseRejectsInvalidInput(string value)
		{
			Assert.False(Rect.TryParse(value, out _));
			Assert.False(RectF.TryParse(value, out _));
		}

		[Fact]
		public void RectTryParseParsesFourValues()
		{
			Assert.True(Rect.TryParse(" 1, 2.5 ,3,-4 ", out var rect));
			Assert.Equal(new Rect(1, 2.5, 3, -4), rect);
			Assert.True(RectF.TryParse(" 1, 2.5 ,3,-4 ", out var rectF));
			Assert.Equal(new RectF(1, 2.5f, 3, -4), rectF);
		}

		[Theory]
		[InlineData("1.5,2,3.25,4", 1.5, 2, 3.25, 4)]
		[InlineData(" 1 , 2 , 3 , 4 ", 1, 2, 3, 4)]
		[InlineData("1,2,3,4,5", 1, 2, 3, 4)]
		[InlineData("1,2,3,4,x", 1, 2, 3, 4)]
		[InlineData("1,2,3", 0, 0, 0, 0)]
		[InlineData("1,2,x,4", 0, 0, 0, 0)]
		[InlineData("", 0, 0, 0, 0)]
		[InlineData(null, 0, 0, 0, 0)]
		public void InsetsParse(string value, double top, double left, double bottom, double right)
		{
			var insets = Insets.Parse(value);
			Assert.Equal(new Insets(top, left, bottom, right), insets);

			var insetsF = InsetsF.Parse(value);
			Assert.Equal(new InsetsF((float)top, (float)left, (float)bottom, (float)right), insetsF);
		}

		[Theory]
		[InlineData("", 1.5, -2.25, 3.125, 4.75, "1.5,-2.25,3.125,4.75")]
		[InlineData("fr-FR", 1.5, -2.25, 3.125, 4.75, "1.5,-2.25,3.125,4.75")]
		[InlineData("", double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, "NaN,Infinity,-Infinity,0")]
		[InlineData("fr-FR", double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, "NaN,Infinity,-Infinity,0")]
		public void InsetsToParsableStringUsesInvariantFormatting(string cultureName, double top, double left, double bottom, double right, string expected)
		{
			var originalCulture = CultureInfo.CurrentCulture;
			try
			{
				CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);

				Assert.Equal(expected, new Insets(top, left, bottom, right).ToParsableString());
				Assert.Equal(expected, new InsetsF((float)top, (float)left, (float)bottom, (float)right).ToParsableString());
			}
			finally
			{
				CultureInfo.CurrentCulture = originalCulture;
			}
		}

		[Theory]
		[InlineData("#FF8800", 255, 136, 0, 255)]
		[InlineData("#ff880080", 255, 136, 0, 128)]
		[InlineData("#F80", 255, 136, 0, 255)]
		[InlineData("#a1B", 170, 17, 187, 255)]
		[InlineData("#12345", 0, 0, 0, 255)]
		[InlineData("RED", 255, 0, 0, 255)]
		public void TextColorsParseAsInts(string value, int r, int g, int b, int a)
		{
			Assert.Equal(new[] { r, g, b, a }, value.ParseAsInts());
			Assert.Equal(new[] { r / 255f, g / 255f, b / 255f, a / 255f }, value.Parse());
		}

		[Theory]
		[InlineData("#GG0000")]
		[InlineData("#G00")]
		public void TextColorsParseThrowsForInvalidHex(string value)
		{
			Assert.Throws<System.FormatException>(() => value.Parse());
			Assert.Throws<System.FormatException>(() => value.ParseAsInts());
		}

		[Fact]
		public void SimpleCssParserParsesDeclarations()
		{
			var values = SimpleCssParser.Parse(" color : #FF0000;background:blue ;; :ignored; noColon ; font: a:b ");

			Assert.Equal(4, values.Count);
			Assert.Equal("#FF0000", values["color"]);
			Assert.Equal("blue", values["background"]);
			Assert.Equal("a:b", values["font"]);
			Assert.Equal("ignored", values[""]);
		}

		[Theory]
		[InlineData(null)]
		[InlineData("")]
		public void SimpleCssParserReturnsNullForEmptyInput(string css)
		{
			Assert.Null(SimpleCssParser.Parse(css));
		}
	}
}
