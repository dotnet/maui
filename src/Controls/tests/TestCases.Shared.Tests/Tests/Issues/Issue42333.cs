using ImageMagick;
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue42333 : _IssuesUITest
{
	public Issue42333(TestDevice device) : base(device) { }

	public override string Issue => "Per-corner button radii";
	protected override bool ResetAfterEachTest => true;

	[TestCase("Button", 0xF010F0)]
	[TestCase("ImageButton", 0x10D0F0)]
	[TestCase("RadioButton", 0x87FF00)]
	[TestCase("ContentButton", 0xF87810)]
	[Category(UITestCategories.Button)]
	public void RendersIndividualCornersAndRestoresSquareCorners(string control, int fill)
	{
		App.WaitForElement("SetSquareCorners");

		Assert.That(() => GetCornerFill(fill), Is.EqualTo((false, true, true, false)).After(3000, 200),
			$"{control} should paint only its top-right and bottom-left corners.");

		App.Tap("SetSquareCorners");

		Assert.That(() => GetCornerFill(fill), Is.EqualTo((true, true, true, true)).After(3000, 200),
			$"{control} should paint all four corners after switching to a uniform radius of zero.");
	}

	(bool TopLeft, bool TopRight, bool BottomLeft, bool BottomRight)? GetCornerFill(int fill)
	{
#if MACCATALYST
		using var screenshot = new MagickImage(TakeScreenshot());
#else
		using var screenshot = new MagickImage(App.Screenshot());
#endif
		screenshot.TransformColorSpace(ColorProfiles.SRGB);
		using var pixels = screenshot.GetPixels();
		var rgb = pixels.ToByteArray(PixelMapping.RGB)
			?? throw new InvalidOperationException("Unable to read screenshot pixels.");
		int width = (int)screenshot.Width;
		int height = (int)screenshot.Height;
		int red = (fill >> 16) & 0xFF;
		int green = (fill >> 8) & 0xFF;
		int blue = fill & 0xFF;

		const int colorTolerance = 32;
		bool HasFill(int offset) =>
			Math.Abs(rgb[offset] - red) <= colorTolerance &&
			Math.Abs(rgb[offset + 1] - green) <= colorTolerance &&
			Math.Abs(rgb[offset + 2] - blue) <= colorTolerance;

		// Find the colored surface itself so native insets and device scale do not affect the probes.
		int left = width, top = height, right = -1, bottom = -1;
		for (int y = 0, offset = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++, offset += 3)
			{
				if (HasFill(offset))
				{
					left = Math.Min(left, x);
					right = Math.Max(right, x);
					top = Math.Min(top, y);
					bottom = Math.Max(bottom, y);
				}
			}
		}

		int size = Math.Min(right - left, bottom - top);
		if (size < 24)
			return null;

		// Stay inside the antialiased edge but outside the 36-DIP corner arc.
		int inset = size / 12;
		bool Sample(int x, int y) => HasFill((y * width + x) * 3);

		return (
			Sample(left + inset, top + inset),
			Sample(right - inset, top + inset),
			Sample(left + inset, bottom - inset),
			Sample(right - inset, bottom - inset));
	}
}
