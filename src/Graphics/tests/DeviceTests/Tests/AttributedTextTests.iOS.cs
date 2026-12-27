#if IOS || MACCATALYST
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CoreGraphics;
using CoreText;
using Foundation;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Graphics.Text;
using Microsoft.Maui.TestUtils.DeviceTests.Runners;
using UIKit;
using Xunit;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class AttributedTextTests
{
	const int BitmapWidth = 320;
	const int BitmapHeight = 80;
	const int FontSize = 32;

	[Fact]
	public Task DrawTextPaintsStrikethrough() =>
		TestDispatcher.Current.DispatchAsync(() =>
		{
			using var plainContext = Render("MMMMMM");
			using var struckContext = Render("MMMMMM", strikethrough: true);

			var plain = GetPixelData(plainContext);
			var struck = GetPixelData(struckContext);

			Assert.True(IsWhite(plain.Pixels, 0), "The background pixel was not white.");
			Assert.True(CountInk(plain) > 0, "The plain text did not render.");
			Assert.True(CountInk(struck) > CountInk(plain), "The struck text did not add any ink.");

			var ink = GetInkBounds(plain);
			var diff = GetDifference(plain, struck);

			Assert.True(diff.Count > 0, "The strikethrough did not change any pixels.");
			Assert.True(diff.Left >= ink.Left - 4 && diff.Right <= ink.Right + 4, "The strike left the text run.");
			Assert.True(diff.Top > ink.Top && diff.Bottom < ink.Bottom, "The strike was outside the glyph band.");
			Assert.True(diff.Bottom - diff.Top <= 6, $"The strike was not a thin horizontal band ({diff.Bottom - diff.Top}px tall).");
			Assert.True(diff.Right - diff.Left > (ink.Right - ink.Left) * 0.8, "The strike did not cover most of the text run.");
			AssertStrikeIsThroughTheGlyphBand(diff, ink);
		});

	[Fact]
	public Task DrawTextStrikesOnlyTheDecoratedRun() =>
		TestDispatcher.Current.DispatchAsync(() =>
		{
			using var plainContext = Render("AAAABBBBCCCC", strikeStart: 4, strikeLength: 4);
			using var struckContext = Render("AAAABBBBCCCC", strikethrough: true, strikeStart: 4, strikeLength: 4);

			var plain = GetPixelData(plainContext);
			var struck = GetPixelData(struckContext);

			Assert.True(CountInk(plain) > 0, "The plain text did not render.");

			var ink = GetInkBounds(plain);
			var diff = GetDifference(plain, struck);
			var quarter = (ink.Right - ink.Left) / 4;

			Assert.True(diff.Count > 0, "The strikethrough did not change any pixels.");
			Assert.True(diff.Left > ink.Left + quarter, "The strike started before the decorated run.");
			Assert.True(diff.Right < ink.Right - quarter, "The strike ended after the decorated run.");
			Assert.True(diff.Top > ink.Top && diff.Bottom < ink.Bottom, "The strike was outside the glyph band.");
			Assert.True(diff.Bottom - diff.Top <= 6, $"The strike was not a thin horizontal band ({diff.Bottom - diff.Top}px tall).");
			Assert.True(diff.Right - diff.Left > (ink.Right - ink.Left) * 0.2, "The strike did not cover the decorated run.");
			AssertStrikeIsThroughTheGlyphBand(diff, ink);
		});

	[Fact]
	public Task DrawTextStrikesWrappedRun() =>
		TestDispatcher.Current.DispatchAsync(() =>
		{
			using var plainContext = Render("AAAAAAAAAAAAAAAAAAAA", width: 80, height: 200);
			using var struckContext = Render("AAAAAAAAAAAAAAAAAAAA", strikethrough: true, width: 80, height: 200);

			var plain = GetPixelData(plainContext);
			var struck = GetPixelData(struckContext);

			Assert.True(CountInk(plain) > 0, "The plain text did not render.");

			var inkBands = GetInkBands(plain);
			var diffBands = GetDifferenceBands(plain, struck);

			Assert.True(inkBands.Count > 1, "The wrapped text did not produce multiple glyph bands.");
			Assert.True(diffBands.Count > 0, "The strikethrough did not change any pixels.");
			Assert.Equal(inkBands.Count, diffBands.Count);

			for (var i = 0; i < diffBands.Count; i++)
			{
				var band = diffBands[i];
				var inkBand = inkBands[i];

				Assert.True(band.Top > inkBand.Top && band.Bottom < inkBand.Bottom, "A wrapped strike was outside its glyph band.");
				Assert.True(band.Bottom - band.Top <= 6, $"A wrapped strike was not a thin horizontal band ({band.Bottom - band.Top}px tall).");
				Assert.True(band.Right - band.Left > 20, "A wrapped strike did not cover its line.");
			}
		});

	[Fact]
	public Task DrawAttributedTextInheritsContextForegroundColor() =>
		TestDispatcher.Current.DispatchAsync(() =>
		{
			using var plainContext = RenderInherited(strikethrough: false);
			using var struckContext = RenderInherited(strikethrough: true);

			var plain = GetPixelData(plainContext);
			var struck = GetPixelData(struckContext);

			Assert.True(CountInk(plain) > 0, "The plain text did not render.");

			var diffPixels = GetDifferencePixels(plain, struck);
			Assert.True(diffPixels.Count > 0, "The strikethrough did not change any pixels.");

			foreach (var (x, y) in diffPixels)
			{
				var pixel = GetPixel(struck, x, y);
				Assert.True(pixel.Red > 240, $"A strike pixel did not inherit the red context fill: {pixel}.");
			}
		});

	[Fact]
	public Task DrawTextStrikeUsesTranslucentRunColor() =>
		TestDispatcher.Current.DispatchAsync(() =>
		{
			using var plainContext = Render("MMMMMM", foreground: "#80000080");
			using var struckContext = Render("MMMMMM", strikethrough: true, foreground: "#80000080");

			var plain = GetPixelData(plainContext);
			var struck = GetPixelData(struckContext);

			Assert.True(CountInk(plain) > 0, "The plain text did not render.");

			var glyphDarkness = 255 - MinLuminance(plain);
			var strikeLuminance = MinStrikeLuminanceOverWhite(plain, struck);
			var strikeDarkness = 255 - strikeLuminance;

			Assert.True(strikeLuminance < 255, "No strike pixels were found over the white background.");
			Assert.True(
				strikeDarkness <= glyphDarkness + 20,
				$"The strike was darker than the glyphs ({strikeDarkness} vs {glyphDarkness}).");
		});

	[Fact]
	public Task PublicAttributedStringUsesStandardStrikethroughKey() =>
		TestDispatcher.Current.DispatchAsync(() =>
		{
			var attributes = new TextAttributes();
			attributes.SetStrikethrough(true);

			var text = new AttributedText("Strike", new[] { new AttributedTextRun(0, 6, attributes) });
			using var privateKey = new NSString("org.dotnet.maui.graphics.strikethrough");

			foreach (var coreTextCompatible in new[] { false, true })
			{
				using var attributed = text.AsNSAttributedString(null, FontSize, null, coreTextCompatible);

				var value = attributed.GetAttribute(UIStringAttributeKey.StrikethroughStyle, 0, out _) as NSNumber;
				Assert.NotNull(value);
				Assert.Equal((int)NSUnderlineStyle.Single, value.Int32Value);
				Assert.Null(attributed.GetAttribute(privateKey, 0, out _));
			}
		});

	static PlatformBitmapExportContext Render(
		string text,
		bool strikethrough = false,
		int strikeStart = 0,
		int strikeLength = -1,
		int width = BitmapWidth,
		int height = BitmapHeight,
		string foreground = null)
	{
		var context = new PlatformBitmapExportContext(width, height, 1);
		var canvas = context.Canvas;

		canvas.FillColor = Colors.White;
		canvas.FillRectangle(0, 0, width, height);
		canvas.Font = Microsoft.Maui.Graphics.Font.Default;
		canvas.FontSize = FontSize;
		canvas.FontColor = Colors.Black;

		var attributes = new TextAttributes();
		if (strikethrough)
			attributes.SetStrikethrough(true);
		if (foreground is not null)
			attributes.SetForegroundColor(foreground);

		var runs = new[] { new AttributedTextRun(strikeStart, strikeLength < 0 ? text.Length : strikeLength, attributes) };

		canvas.DrawText(new AttributedText(text, runs), 10, 10, width - 20, height - 20);
		return context;
	}

	static PlatformBitmapExportContext RenderInherited(bool strikethrough)
	{
		var context = new PlatformBitmapExportContext(BitmapWidth, BitmapHeight, 1);
		var canvas = (PlatformCanvas)context.Canvas;

		canvas.FillColor = Colors.White;
		canvas.FillRectangle(0, 0, BitmapWidth, BitmapHeight);
		canvas.FillColor = Colors.Red;

		var attributes = new TextAttributes();
		if (strikethrough)
			attributes.SetStrikethrough(true);

		var text = new AttributedText("MMMMMM", new[] { new AttributedTextRun(0, 6, attributes) });

		PlatformCanvas.DrawAttributedText(
			canvas.Context,
			text,
			new CGRect(10, 10, BitmapWidth - 20, BitmapHeight - 20),
			null,
			FontSize,
			null);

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

	static (int Red, int Green, int Blue) GetPixel(Bitmap bitmap, int x, int y)
	{
		var i = (y * bitmap.Width + x) * 4;
		return (bitmap.Pixels[i + 2], bitmap.Pixels[i + 1], bitmap.Pixels[i]);
	}

	static List<(int Top, int Bottom, int Left, int Right)> GetInkBands(Bitmap bitmap) =>
		GetBands(bitmap.Width, bitmap.Height, (x, y) => Luminance(bitmap.Pixels, (y * bitmap.Width + x) * 4) < 200);

	static List<(int Top, int Bottom, int Left, int Right)> GetDifferenceBands(Bitmap left, Bitmap right) =>
		GetBands(left.Width, left.Height, (x, y) =>
		{
			var i = (y * left.Width + x) * 4;
			return Math.Abs(Luminance(left.Pixels, i) - Luminance(right.Pixels, i)) >= 32;
		});

	static List<(int X, int Y)> GetDifferencePixels(Bitmap left, Bitmap right)
	{
		var pixels = new List<(int X, int Y)>();

		for (var y = 0; y < left.Height; y++)
		{
			for (var x = 0; x < left.Width; x++)
			{
				var i = (y * left.Width + x) * 4;
				if (Math.Abs(Luminance(left.Pixels, i) - Luminance(right.Pixels, i)) >= 32)
					pixels.Add((x, y));
			}
		}

		return pixels;
	}

	static int MinLuminance(Bitmap bitmap)
	{
		var min = 255;
		for (var i = 0; i < bitmap.Pixels.Length; i += 4)
			min = Math.Min(min, Luminance(bitmap.Pixels, i));

		return min;
	}

	static int MinStrikeLuminanceOverWhite(Bitmap plain, Bitmap struck)
	{
		var min = 255;

		for (var y = 0; y < plain.Height; y++)
		{
			for (var x = 0; x < plain.Width; x++)
			{
				var i = (y * plain.Width + x) * 4;
				var plainLuminance = Luminance(plain.Pixels, i);

				if (plainLuminance < 250)
					continue;

				var struckLuminance = Luminance(struck.Pixels, i);
				if (Math.Abs(plainLuminance - struckLuminance) < 32)
					continue;

				min = Math.Min(min, struckLuminance);
			}
		}

		return min;
	}

	static List<(int Top, int Bottom, int Left, int Right)> GetBands(int width, int height, Func<int, int, bool> isSet)
	{
		var bands = new List<(int Top, int Bottom, int Left, int Right)>();
		var active = false;
		var top = 0;
		var left = width;
		var right = -1;

		for (var y = 0; y < height; y++)
		{
			var rowLeft = width;
			var rowRight = -1;

			for (var x = 0; x < width; x++)
			{
				if (!isSet(x, y))
					continue;

				rowLeft = Math.Min(rowLeft, x);
				rowRight = Math.Max(rowRight, x);
			}

			if (rowRight >= 0)
			{
				if (!active)
				{
					active = true;
					top = y;
					left = rowLeft;
					right = rowRight;
				}
				else
				{
					left = Math.Min(left, rowLeft);
					right = Math.Max(right, rowRight);
				}
			}
			else if (active)
			{
				bands.Add((top, y - 1, left, right));
				active = false;
			}
		}

		if (active)
			bands.Add((top, height - 1, left, right));

		return bands;
	}

	static void AssertStrikeIsThroughTheGlyphBand(
		(int Count, int Left, int Top, int Right, int Bottom) strike,
		(int Left, int Top, int Right, int Bottom) ink)
	{
		var strikeCenter = (strike.Top + strike.Bottom) / 2;
		var inkCenter = (ink.Top + ink.Bottom) / 2;
		var glyphHeight = ink.Bottom - ink.Top;

		Assert.True(strikeCenter > inkCenter, "The strike was above the glyph center.");
		Assert.True(strikeCenter < ink.Bottom - glyphHeight / 10, "The strike sat on the baseline.");
	}

	static int CountInk(Bitmap bitmap)
	{
		var count = 0;
		for (var i = 0; i < bitmap.Pixels.Length; i += 4)
		{
			if (Luminance(bitmap.Pixels, i) < 200)
				count++;
		}

		return count;
	}

	static (int Left, int Top, int Right, int Bottom) GetInkBounds(Bitmap bitmap)
	{
		var left = bitmap.Width;
		var top = bitmap.Height;
		var right = -1;
		var bottom = -1;

		for (var y = 0; y < bitmap.Height; y++)
		{
			for (var x = 0; x < bitmap.Width; x++)
			{
				if (Luminance(bitmap.Pixels, (y * bitmap.Width + x) * 4) >= 200)
					continue;

				left = Math.Min(left, x);
				top = Math.Min(top, y);
				right = Math.Max(right, x);
				bottom = Math.Max(bottom, y);
			}
		}

		return (left, top, right, bottom);
	}

	static (int Count, int Left, int Top, int Right, int Bottom) GetDifference(Bitmap left, Bitmap right)
	{
		Assert.Equal(left.Width, right.Width);
		Assert.Equal(left.Height, right.Height);

		var count = 0;
		var leftMost = left.Width;
		var topMost = left.Height;
		var rightMost = -1;
		var bottomMost = -1;

		for (var y = 0; y < left.Height; y++)
		{
			for (var x = 0; x < left.Width; x++)
			{
				var i = (y * left.Width + x) * 4;
				var difference = Math.Abs(Luminance(left.Pixels, i) - Luminance(right.Pixels, i));

				if (difference < 32)
					continue;

				count++;
				leftMost = Math.Min(leftMost, x);
				topMost = Math.Min(topMost, y);
				rightMost = Math.Max(rightMost, x);
				bottomMost = Math.Max(bottomMost, y);
			}
		}

		return (count, leftMost, topMost, rightMost, bottomMost);
	}

	static bool IsWhite(byte[] pixels, int pixelIndex) =>
		Luminance(pixels, pixelIndex * 4) > 240;

	static int Luminance(byte[] pixels, int index) =>
		(pixels[index] + pixels[index + 1] + pixels[index + 2]) / 3;

	readonly record struct Bitmap(byte[] Pixels, int Width, int Height);

	[Fact]
	public void UnderlineRunPreservesOverlappingBoldFont()
	{
		var text = new MutableAttributedText("abcde");
		text.AddRun(new AttributedTextRun(0, 5, new TextAttributes { [TextAttribute.Bold] = "True" }));
		text.AddRun(new AttributedTextRun(2, 1, new TextAttributes { [TextAttribute.Underline] = "True" }));

		using var nativeText = text.AsNSAttributedString(coreTextCompatible: true);
		using var defaultFont = FontExtensions.GetDefaultCTFont(12);
		using var boldFont = defaultFont.WithSymbolicTraits(12, CTFontSymbolicTraits.Bold, CTFontSymbolicTraits.Bold);
		Assert.NotNull(boldFont);
		var boldFontName = boldFont.PostScriptName;
		Assert.False(string.IsNullOrEmpty(boldFontName));
		Assert.NotEqual(defaultFont.PostScriptName, boldFontName);

		for (var i = 0; i < text.Text.Length; i++)
		{
			using var dictionary = nativeText.GetAttributes(i, out _);
			var attributes = new CTStringAttributes(dictionary);
			using var font = attributes.Font;
			Assert.NotNull(font);
			Assert.Equal(boldFontName, font.PostScriptName);
			Assert.Equal(i == 2, attributes.UnderlineStyle == CTUnderlineStyle.Single);
		}
	}
}
#endif
