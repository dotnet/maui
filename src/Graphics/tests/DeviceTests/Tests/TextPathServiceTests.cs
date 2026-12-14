#nullable enable
using System;
using System.Linq;
#if WINDOWS
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
#endif
using Microsoft.Maui.Graphics.Platform;
using Xunit;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class TextPathServiceTests
{
	[Theory]
	[InlineData(float.NaN)]
	[InlineData(float.PositiveInfinity)]
	[InlineData(float.NegativeInfinity)]
	[InlineData(0f)]
	[InlineData(-5f)]
	public void RejectsInvalidFontSize(float fontSize)
	{
		var exception = Assert.Throws<ArgumentOutOfRangeException>(() => new PlatformTextPathService().GetTextPath("Text", null, fontSize));
		Assert.Equal("fontSize", exception.ParamName);
	}

	[Fact]
	public void RejectsUndefinedOrigin()
	{
		var exception = Assert.Throws<ArgumentOutOfRangeException>(() => new PlatformTextPathService().GetTextPath("Text", null, 24, (TextPathOrigin)42));
		Assert.Equal("origin", exception.ParamName);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData(" \t\r\n\u2028 ")]
	public void EmptyOrWhitespaceTextProducesEmptyPath(string? text)
	{
		var path = new PlatformTextPathService().GetTextPath(text, null, 24);

		Assert.Equal(0, path.Count);
	}

	[Fact]
	public void GlyphWithCounterProducesClosedContours()
	{
		var path = new PlatformTextPathService().GetTextPath("O", null, 40);
		var bounds = path.GetBoundsByFlattening();

		Assert.Equal(2, path.SubPathCount);
		Assert.Equal(path.SubPathCount, path.SegmentTypes.Count(segment => segment == PathOperation.Close));
		Assert.True(bounds.Width > 0 && bounds.Height > 0, $"Unexpected bounds {bounds}.");
	}

	[Theory]
	[InlineData("\n")]
	[InlineData("\r\n")]
	[InlineData("\r")]
	[InlineData("\u2028")]
	public void LineTerminatorsAreTreatedAsSpaces(string lineTerminator)
	{
		var service = new PlatformTextPathService();
		var expected = service.GetTextPath("A B", null, 30);
		var actual = service.GetTextPath($"A{lineTerminator}B", null, 30);

		Assert.Equal(expected.SubPathCount, actual.SubPathCount);
		AssertRectEqual(expected.GetBoundsByFlattening(), actual.GetBoundsByFlattening());
	}

	[Fact]
	public void BaselineOriginShiftsTopLeftPathUp()
	{
		var service = new PlatformTextPathService();
		var topLeft = service.GetTextPath("Hx", null, 40).GetBoundsByFlattening();
		var baseline = service.GetTextPath("Hx", null, 40, TextPathOrigin.Baseline).GetBoundsByFlattening();

		// "H" and "x" sit on the baseline, so their outlines end close to y = 0 with a baseline origin.
		Assert.True(baseline.Top < 0, $"Baseline bounds {baseline}.");
		Assert.InRange(baseline.Bottom, -1f, 1f);
		Assert.True(topLeft.Top >= 0, $"Top-left bounds {topLeft}.");

		Assert.Equal(baseline.Left, topLeft.Left, 3);
		Assert.Equal(baseline.Width, topLeft.Width, 3);
		Assert.Equal(baseline.Height, topLeft.Height, 3);
	}

	[Fact]
	public void OutlineScalesWithFontSize()
	{
		var service = new PlatformTextPathService();

		var small = service.GetTextPath("Hello", null, 20).GetBoundsByFlattening();
		var large = service.GetTextPath("Hello", null, 40).GetBoundsByFlattening();

		Assert.InRange(large.Width / small.Width, 1.7f, 2.3f);
		Assert.InRange(large.Height / small.Height, 1.7f, 2.3f);
	}

	[Fact]
	public void BoldWeightProducesDifferentOutline()
	{
		var service = new PlatformTextPathService();

		var regular = service.GetTextPath("Hello", new Font(null, FontWeights.Regular), 40).GetBoundsByFlattening();
		var bold = service.GetTextPath("Hello", new Font(null, FontWeights.Bold), 40).GetBoundsByFlattening();

		Assert.True(bold.Width > regular.Width, $"Regular {regular}, bold {bold}.");
	}

	[Fact]
	public void ReturnsNewPathForEachCall()
	{
		var service = new PlatformTextPathService();

		var first = service.GetTextPath("A", null, 30);
		var second = service.GetTextPath("A", null, 30);
		var expected = second.GetBoundsByFlattening();

		first.Move(100, 100);

		Assert.NotSame(first, second);
		AssertRectEqual(expected, second.GetBoundsByFlattening());
	}

#if WINDOWS
	[Fact]
	public void CounterIsNotFilledWithNonZeroWinding()
	{
		var path = new PlatformTextPathService().GetTextPath("O", null, 40);
		var device = CanvasDevice.GetSharedDevice();
		using var geometry = GraphicsExtensions.AsCanvasGeometry(path, device, CanvasFilledRegionDetermination.Winding);
		var bounds = path.GetBoundsByFlattening();
		var center = new Vector2(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);

		Assert.True(geometry.ComputeArea() > 0);
		Assert.False(geometry.FillContainsPoint(center));
	}
#endif

	static void AssertRectEqual(RectF expected, RectF actual)
	{
		Assert.Equal(expected.X, actual.X, 3);
		Assert.Equal(expected.Y, actual.Y, 3);
		Assert.Equal(expected.Width, actual.Width, 3);
		Assert.Equal(expected.Height, actual.Height, 3);
	}
}
