using System.Drawing;
using System.Runtime.InteropServices;
using ImageMagick;
using OpenQA.Selenium.Appium;

namespace UITest.Appium;

internal static class WindowsScreenshot
{
	internal static byte[] Capture(AppiumDriver driver) => Capture(driver, GetVisibleBounds);

	internal static byte[] Capture(AppiumDriver driver, Func<nint, Rectangle> getVisibleBounds)
	{
		var handle = checked((nint)Convert.ToInt64(driver.CurrentWindowHandle, 16));
		var captureBounds = GetCaptureBounds(driver);
		var visibleBounds = getVisibleBounds(handle);
		var screenshot = driver.GetScreenshot().AsByteArray;

		if (captureBounds != GetCaptureBounds(driver) || visibleBounds != getVisibleBounds(handle))
			throw new InvalidOperationException("The WinCore window bounds changed while capturing the screenshot. Wait for the window to settle before retrying.");

		return Crop(screenshot, captureBounds, visibleBounds);
	}

	internal static byte[] Crop(byte[] screenshot, Rectangle captureBounds, Rectangle visibleBounds)
	{
		if (visibleBounds.Width <= 0 || visibleBounds.Height <= 0 || !captureBounds.Contains(visibleBounds))
			throw new InvalidOperationException($"DWM visible bounds {visibleBounds} are outside the WinCore capture bounds {captureBounds}.");

		using var image = new MagickImage(screenshot);
		if (image.Width != captureBounds.Width || image.Height != captureBounds.Height)
			throw new InvalidOperationException($"WinCore screenshot size {image.Width}x{image.Height} does not match capture bounds {captureBounds}. Both bounds and screenshot must use physical pixels.");

		if (captureBounds == visibleBounds)
			return screenshot;

		image.Crop(new MagickGeometry(visibleBounds.X - captureBounds.X, visibleBounds.Y - captureBounds.Y,
			(uint)visibleBounds.Width, (uint)visibleBounds.Height));
		image.ResetPage();
		return image.ToByteArray(MagickFormat.Png);
	}

	static Rectangle GetCaptureBounds(AppiumDriver driver)
	{
		// WinCore's GET /window/rect and screenshot use the root UIA bounding rectangle,
		// in physical screen pixels, just like DWM. Do not use DPI-virtualized GetWindowRect.
		var window = driver.Manage().Window;
		return new Rectangle(window.Position, window.Size);
	}

	static Rectangle GetVisibleBounds(nint handle)
	{
		if (!OperatingSystem.IsWindows())
			throw new PlatformNotSupportedException("WinCore screenshots must be captured on the same Windows desktop as the Appium server.");

		const uint DWMWA_EXTENDED_FRAME_BOUNDS = 9;
		Marshal.ThrowExceptionForHR(DwmGetWindowAttribute(handle, DWMWA_EXTENDED_FRAME_BOUNDS,
			out var bounds, (uint)Marshal.SizeOf<NativeRect>()));
		return Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
	}

	[DllImport("dwmapi.dll", ExactSpelling = true)]
	static extern int DwmGetWindowAttribute(nint hwnd, uint attribute, out NativeRect value, uint size);

	[StructLayout(LayoutKind.Sequential)]
	struct NativeRect
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}
}
