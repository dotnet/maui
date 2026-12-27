using Android.App;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform
{
	internal static partial class ActivityExtensions
	{
		internal static Rect GetWindowFrame(this Activity activity)
		{
			var bounds = new int[4];
			PlatformInterop.GetCurrentWindowBounds(activity, bounds);
			return new Rect(
				activity.FromPixels(bounds[0]),
				activity.FromPixels(bounds[1]),
				activity.FromPixels(bounds[2] - bounds[0]),
				activity.FromPixels(bounds[3] - bounds[1]));
		}

		internal static void UpdateX(this Activity activity, IWindow window) =>
			activity.UpdateUnsupportedCoordinate(window);

		internal static void UpdateY(this Activity activity, IWindow window) =>
			activity.UpdateUnsupportedCoordinate(window);

		internal static void UpdateWidth(this Activity activity, IWindow window) =>
			activity.UpdateUnsupportedCoordinate(window);

		internal static void UpdateHeight(this Activity activity, IWindow window) =>
			activity.UpdateUnsupportedCoordinate(window);

		internal static void UpdateUnsupportedCoordinate(this Activity activity, IWindow window) =>
			window.FrameChanged(activity.GetWindowFrame());
	}
}
