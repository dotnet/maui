using System;
using System.Globalization;
using Microsoft.Maui.Converters;
using Xunit;

namespace Microsoft.Maui.UnitTests.Converters
{
	[Category(TestCategory.Core)]
	public class CoreTypeConverterTests
	{
		[Theory]
		[InlineData(" 1 , 2 ", 1, 2, 1, 2)]
		[InlineData("1,2,3,4", 1, 2, 3, 4)]
		[InlineData("1 2", 2, 1, 2, 1)]
		[InlineData("1 2 3", 2, 1, 2, 3)]
		[InlineData("1 2 3 4", 4, 1, 2, 3)]
		[InlineData("-1.5", -1.5, -1.5, -1.5, -1.5)]
		public void ThicknessConvertsFromString(string value, double left, double top, double right, double bottom)
		{
			var result = new ThicknessTypeConverter().ConvertFromInvariantString(value);

			Assert.Equal(new Thickness(left, top, right, bottom), result);
		}

		[Theory]
		[InlineData("1,2,3")]
		[InlineData("1,2,3,4,5")]
		[InlineData("1,2,3,4,")]
		[InlineData("1  2")]
		[InlineData("1 2 3 4 5")]
		[InlineData("1,x")]
		public void ThicknessThrowsForInvalidString(string value)
		{
			var ex = Assert.Throws<InvalidOperationException>(() => new ThicknessTypeConverter().ConvertFromInvariantString(value));

			Assert.Contains($"\"{value.Trim()}\"", ex.Message, StringComparison.Ordinal);
		}

		[Fact]
		public void ThicknessConvertsToInvariantString()
		{
			var result = new ThicknessTypeConverter().ConvertTo(null, new CultureInfo("de-DE"), new Thickness(1.5, -2, 3.25, 1e20), typeof(string));

			Assert.Equal("1.5, -2, 3.25, 1E+20", result);
		}

		[Theory]
		[InlineData("1,2,3,4", 1, 2, 3, 4)]
		[InlineData("5,x", 5, 5, 5, 5)]
		[InlineData("5,6,7", 5, 5, 5, 5)]
		[InlineData("1 2", 1, 2, 2, 1)]
		[InlineData("1 2 3", 1, 2, 2, 3)]
		[InlineData("1 2 3 4", 1, 2, 3, 4)]
		[InlineData(" 7 ", 7, 7, 7, 7)]
		public void CornerRadiusConvertsFromString(string value, double topLeft, double topRight, double bottomLeft, double bottomRight)
		{
			var result = new CornerRadiusTypeConverter().ConvertFromInvariantString(value);

			Assert.Equal(new CornerRadius(topLeft, topRight, bottomLeft, bottomRight), result);
		}

		[Theory]
		[InlineData("1,2,3,4,5")]
		[InlineData("1 2 3 4 5")]
		[InlineData("x,1")]
		[InlineData("1  2")]
		public void CornerRadiusThrowsForInvalidString(string value)
		{
			Assert.Throws<InvalidOperationException>(() => new CornerRadiusTypeConverter().ConvertFromInvariantString(value));
		}

		[Fact]
		public void CornerRadiusConvertsToInvariantString()
		{
			var result = new CornerRadiusTypeConverter().ConvertTo(null, new CultureInfo("de-DE"), new CornerRadius(1.5, 2, 3, 4.75), typeof(string));

			Assert.Equal("1.5, 2, 3, 4.75", result);
		}

		[Fact]
		public void SafeAreaEdgesConvertsFourTrimmedValues()
		{
			var result = new SafeAreaEdgesTypeConverter().ConvertFromInvariantString(" all , NONE,Container ,softinput ");

			Assert.Equal(new SafeAreaEdges(SafeAreaRegions.All, SafeAreaRegions.None, SafeAreaRegions.Container, SafeAreaRegions.SoftInput), result);
		}

		[Theory]
		[InlineData("All,None,All", "but got 3")]
		[InlineData("All,None,All,None,All", "but got 5")]
		[InlineData("All,None,All,None,Bogus", "\"Bogus\"")]
		[InlineData("All, ,None", "\"\"")]
		public void SafeAreaEdgesThrowsForInvalidString(string value, string expectedMessagePart)
		{
			var ex = Assert.Throws<FormatException>(() => new SafeAreaEdgesTypeConverter().ConvertFromInvariantString(value));

			Assert.Contains(expectedMessagePart, ex.Message, StringComparison.Ordinal);
		}

		[Theory]
		[InlineData("Text")]
		[InlineData("Keyboard.Plain")]
		[InlineData("Numeric")]
		public void KeyboardConvertsFromString(string value)
		{
			var name = value.Substring(value.IndexOf('.', StringComparison.Ordinal) + 1);
			var expected = typeof(Keyboard).GetProperty(name)!.GetValue(null);

			Assert.Same(expected, new KeyboardTypeConverter().ConvertFromInvariantString(value));
		}

		[Theory]
		[InlineData("text")]
		[InlineData("keyboard.Text")]
		[InlineData("Foo.Text")]
		[InlineData("Keyboard.Text.Foo")]
		[InlineData("Keyboard.")]
		[InlineData("Keyboard")]
		[InlineData("Create")]
		public void KeyboardThrowsForInvalidString(string value)
		{
			Assert.Throws<InvalidOperationException>(() => new KeyboardTypeConverter().ConvertFromInvariantString(value));
		}

		[Theory]
		[InlineData("easing.cubicinout")]
		[InlineData("CubicInOut")]
		[InlineData("  Easing.CubicInOut  ")]
		public void EasingConvertsFromString(string value)
		{
			Assert.Same(Easing.CubicInOut, new EasingTypeConverter().ConvertFromInvariantString(value));
		}

		[Fact]
		public void EasingSupportsFunctionSyntax()
		{
			var easing = (Easing)new EasingTypeConverter().ConvertFromInvariantString("Easing.Steps(4, jump-start)")!;

			Assert.Equal(Easing.Steps(4, true).Ease(0.3), easing.Ease(0.3));
		}

		[Theory]
		[InlineData("Easing.Linear.Foo", "\"Easing.Linear.Foo\"")]
		[InlineData("Foo.Linear", "\"Foo.Linear\"")]
		[InlineData("Easing.Foo", "\"Easing.Foo\"")]
		public void EasingThrowsForInvalidString(string value, string expectedMessagePart)
		{
			var ex = Assert.Throws<InvalidOperationException>(() => new EasingTypeConverter().ConvertFromInvariantString(value));

			Assert.Contains(expectedMessagePart, ex.Message, StringComparison.Ordinal);
		}
	}
}
