using System.Drawing;
using ImageMagick;
using ImageMagick.Drawing;
using NUnit.Framework;
using UITest.Appium;

namespace UITest.NUnit.Tests;

public class WindowsScreenshotTests
{
	[TestCase(200, 100, 1024, 768, 7, 0, 7, 7)]
	[TestCase(-1536, -120, 1536, 1152, 11, 0, 11, 11)]
	[TestCase(-1024, 80, 1024, 768, 8, 8, 8, 8)]
	[TestCase(0, 0, 1024, 768, 0, 0, 0, 0)]
	public void CropRemovesOnlyTheInvisibleFrameAndPreservesEveryVisiblePixel(
		int x, int y, int width, int height, int left, int top, int right, int bottom)
	{
		var captureBounds = new Rectangle(x, y, width, height);
		var visibleBounds = Rectangle.FromLTRB(x + left, y + top, x + width - right, y + height - bottom);
		using var expected = new MagickImage(MagickColors.White, (uint)visibleBounds.Width, (uint)visibleBounds.Height);
		expected.Draw(new DrawableFillColor(MagickColors.Green), new DrawableRectangle(0, 0, visibleBounds.Width - 1, 31),
			new DrawableFillColor(MagickColors.Red), new DrawableRectangle(19, 47, 107, 119));
		using var capture = new MagickImage(MagickColors.Blue, (uint)width, (uint)height);
		capture.Composite(expected, left, top, CompositeOperator.Over);

		var screenshot = WindowsScreenshot.Crop(capture.ToByteArray(MagickFormat.Png), captureBounds, visibleBounds);

		using var actual = new MagickImage(screenshot);
		Assert.That((actual.Width, actual.Height), Is.EqualTo((expected.Width, expected.Height)));
		Assert.That(actual.Compare(expected, ErrorMetric.Absolute), Is.Zero);
	}

	[TestCase(-1, 0, 1010, 761)]
	[TestCase(7, -1, 1010, 761)]
	[TestCase(7, 0, 1018, 761)]
	[TestCase(7, 0, 1010, 769)]
	[TestCase(7, 0, 0, 761)]
	[TestCase(7, 0, 1010, 0)]
	public void InvalidVisibleBoundsFailInsteadOfSilentlyClipping(int x, int y, int width, int height)
	{
		using var capture = new MagickImage(MagickColors.Blue, 1024, 768);
		var bytes = capture.ToByteArray(MagickFormat.Png);

		Assert.Throws<InvalidOperationException>(() => WindowsScreenshot.Crop(
			bytes, new Rectangle(200, 100, 1024, 768), new Rectangle(200 + x, 100 + y, width, height)));
	}

	[TestCase(1024, 767)]
	[TestCase(1536, 1152)]
	public void MismatchedCaptureSizeFailsInsteadOfScaling(int width, int height)
	{
		using var capture = new MagickImage(MagickColors.Blue, (uint)width, (uint)height);
		var bytes = capture.ToByteArray(MagickFormat.Png);

		Assert.Throws<InvalidOperationException>(() => WindowsScreenshot.Crop(
			bytes, new Rectangle(200, 100, 1024, 768), new Rectangle(207, 100, 1010, 761)));
	}
}
