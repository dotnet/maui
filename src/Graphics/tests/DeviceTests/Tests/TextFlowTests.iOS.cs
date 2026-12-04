#if IOS || MACCATALYST
using System;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.TestUtils.DeviceTests.Runners;
using Xunit;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class TextFlowTests
{
	const int BitmapWidth = 240;
	const int BitmapHeight = 240;
	const int BoxX = 40;
	const int BoxY = 100;
	const int BoxWidth = 150;
	const int BoxHeight = 50;
	// The last line has descenders so the Bottom-aligned ink reaches the frame's descent.
	const string Text = "AAAA\nBBBB\nCCCC\ngggg";

	[Theory]
	[InlineData(VerticalAlignment.Top)]
	[InlineData(VerticalAlignment.Center)]
	[InlineData(VerticalAlignment.Bottom)]
	public Task ClipBoundsStaysInsideTheBox(VerticalAlignment alignment) =>
		TestDispatcher.Current.DispatchAsync(() =>
		{
			using var clippedContext = Render(TextFlow.ClipBounds, alignment);
			var clipped = GetPixelData(clippedContext);

			Assert.True(HasInk(clipped, BoxX, BoxY, BoxX + BoxWidth, BoxY + BoxHeight), "ClipBounds did not draw inside the box.");
			Assert.False(HasInkOutsideBox(clipped), "ClipBounds drew text outside the box.");

			var band = GetInkBounds(clipped);
			Assert.True(band.Top >= 0, "ClipBounds drew no ink.");

			switch (alignment)
			{
				case VerticalAlignment.Top:
					Assert.True(band.Top <= BoxY + 8, $"Top-aligned text started at {band.Top}, expected near {BoxY}.");
					break;
				case VerticalAlignment.Bottom:
					Assert.True(band.Bottom >= BoxY + BoxHeight - 8, $"Bottom-aligned text ended at {band.Bottom}, expected near {BoxY + BoxHeight}.");
					break;
				case VerticalAlignment.Center:
					var center = (band.Top + band.Bottom) / 2;
					Assert.True(Math.Abs(center - (BoxY + BoxHeight / 2)) <= 12, $"Centered text ended at {center}, expected near {BoxY + BoxHeight / 2}.");
					break;
			}

			// ClipBounds must lay out and align the full text before clipping. A bounded prefix
			// would drop or misalign lines, and the visible pixels inside the box would not match.
			using var overflowContext = Render(TextFlow.OverflowBounds, alignment);
			var overflow = GetPixelData(overflowContext);
			var mismatches = CountInkMismatchesInsideBox(clipped, overflow);
			Assert.True(
				mismatches <= BoxWidth * BoxHeight / 100,
				$"{alignment} ClipBounds did not show the full layout: {mismatches} pixels differ from OverflowBounds.");
		});

	[Theory]
	[InlineData(VerticalAlignment.Top)]
	[InlineData(VerticalAlignment.Center)]
	[InlineData(VerticalAlignment.Bottom)]
	public Task OverflowBoundsDrawsEveryLine(VerticalAlignment alignment) =>
		TestDispatcher.Current.DispatchAsync(() =>
		{
			using var context = Render(TextFlow.OverflowBounds, alignment);
			var bitmap = GetPixelData(context);

			var above = HasInk(bitmap, 0, 0, BitmapWidth, BoxY - 1);
			var below = HasInk(bitmap, 0, BoxY + BoxHeight + 1, BitmapWidth, BitmapHeight - 1);

			switch (alignment)
			{
				case VerticalAlignment.Top:
					Assert.False(above, "Top-aligned overflow drew above the box.");
					Assert.True(below, "Top-aligned overflow did not draw below the box.");
					break;
				case VerticalAlignment.Bottom:
					Assert.True(above, "Bottom-aligned overflow did not draw above the box.");
					Assert.False(below, "Bottom-aligned overflow drew below the box.");
					break;
				case VerticalAlignment.Center:
					Assert.True(above, "Centered overflow did not draw above the box.");
					Assert.True(below, "Centered overflow did not draw below the box.");
					break;
			}

			// A four-line string must produce four separate ink bands. Checking only for ink
			// above and below the box would also pass when one of the middle lines is missing.
			var bands = CountInkBands(bitmap);
			Assert.True(bands == 4, $"OverflowBounds drew {bands} lines, expected 4.");
		});

	[Fact]
	public Task ClipBoundsTopKeepsLineCutByTheBox() =>
		TestDispatcher.Current.DispatchAsync(() =>
		{
			// A box shorter than one line whose bottom edge cuts through the glyphs. A bounded
			// frame would drop the line entirely; ClipBounds must draw it and clip at the edge.
			const int shortHeight = 15;
			const string singleLine = "AAAAAAAA";
			const int cut = BoxY + shortHeight;

			using var overflowContext = Render(TextFlow.OverflowBounds, VerticalAlignment.Top, shortHeight, singleLine);
			var overflow = GetPixelData(overflowContext);
			Assert.True(HasInk(overflow, BoxX, cut - 2, BoxX + BoxWidth, cut - 1), "Overflow line has no ink just above the cut.");
			Assert.True(HasInk(overflow, BoxX, cut, BoxX + BoxWidth, cut + 2), "Overflow line does not continue below the cut, so the box does not cut through it.");

			using var clippedContext = Render(TextFlow.ClipBounds, VerticalAlignment.Top, shortHeight, singleLine);
			var clipped = GetPixelData(clippedContext);
			Assert.True(HasInk(clipped, BoxX, cut - 2, BoxX + BoxWidth, cut - 1), "ClipBounds dropped the partially visible line.");
			Assert.False(HasInk(clipped, 0, cut, BitmapWidth, BitmapHeight - 1), "ClipBounds drew below the box edge.");
		});

	static PlatformBitmapExportContext Render(TextFlow textFlow, VerticalAlignment alignment, int boxHeight = BoxHeight, string text = Text)
	{
		var context = new PlatformBitmapExportContext(BitmapWidth, BitmapHeight, 1);
		var canvas = context.Canvas;

		canvas.FillColor = Colors.White;
		canvas.FillRectangle(0, 0, BitmapWidth, BitmapHeight);
		canvas.FontColor = Colors.Black;
		canvas.FontSize = 18;

		canvas.DrawString(
			text,
			BoxX,
			BoxY,
			BoxWidth,
			boxHeight,
			HorizontalAlignment.Left,
			alignment,
			textFlow);

		return context;
	}

	static Bitmap GetPixelData(PlatformBitmapExportContext context)
	{
		using var image = context.CGImage;
		var width = checked((int)image.Width);
		var height = checked((int)image.Height);
		var bytesPerRow = checked(4 * width);
		var pixels = new byte[checked(bytesPerRow * height)];

		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		using var bitmap = new CGBitmapContext(
			pixels,
			width,
			height,
			8,
			bytesPerRow,
			colorSpace,
			CGBitmapFlags.ByteOrder32Little | CGBitmapFlags.PremultipliedFirst);

		bitmap.DrawImage(new CGRect(0, 0, width, height), image);

		return new Bitmap(pixels, width, height);
	}

	static bool HasInk(Bitmap bitmap, int left, int top, int right, int bottom)
	{
		left = Math.Max(0, left);
		top = Math.Max(0, top);
		right = Math.Min(bitmap.Width - 1, right);
		bottom = Math.Min(bitmap.Height - 1, bottom);

		for (var y = top; y <= bottom; y++)
		{
			for (var x = left; x <= right; x++)
			{
				if (IsInk(bitmap, x, y))
					return true;
			}
		}

		return false;
	}

	static bool HasInkOutsideBox(Bitmap bitmap)
	{
		for (var y = 0; y < bitmap.Height; y++)
		{
			for (var x = 0; x < bitmap.Width; x++)
			{
				if (x >= BoxX && x < BoxX + BoxWidth && y >= BoxY && y < BoxY + BoxHeight)
					continue;

				if (IsInk(bitmap, x, y))
					return true;
			}
		}

		return false;
	}

	static (int Top, int Bottom) GetInkBounds(Bitmap bitmap)
	{
		var top = int.MaxValue;
		var bottom = -1;

		for (var y = BoxY; y < BoxY + BoxHeight; y++)
		{
			for (var x = BoxX; x < BoxX + BoxWidth; x++)
			{
				if (!IsInk(bitmap, x, y))
					continue;

				top = Math.Min(top, y);
				bottom = Math.Max(bottom, y);
			}
		}

		return bottom < 0 ? (-1, -1) : (top, bottom);
	}

	static int CountInkBands(Bitmap bitmap)
	{
		var bands = 0;
		var lastInkRow = int.MinValue;

		for (var y = 0; y < bitmap.Height; y++)
		{
			if (!HasInk(bitmap, 0, y, bitmap.Width - 1, y))
				continue;

			if (lastInkRow == int.MinValue || y - lastInkRow > 2)
				bands++;

			lastInkRow = y;
		}

		return bands;
	}

	static int CountInkMismatchesInsideBox(Bitmap clipped, Bitmap overflow)
	{
		var mismatches = 0;

		for (var y = BoxY; y < BoxY + BoxHeight; y++)
		{
			for (var x = BoxX; x < BoxX + BoxWidth; x++)
			{
				if (IsInk(clipped, x, y) != IsInk(overflow, x, y))
					mismatches++;
			}
		}

		return mismatches;
	}

	static bool IsInk(Bitmap bitmap, int x, int y)
	{
		var i = (y * bitmap.Width + x) * 4;
		var luminance = (bitmap.Pixels[i] + bitmap.Pixels[i + 1] + bitmap.Pixels[i + 2]) / 3;
		return luminance < 200;
	}

	readonly record struct Bitmap(byte[] Pixels, int Width, int Height);
}
#endif
