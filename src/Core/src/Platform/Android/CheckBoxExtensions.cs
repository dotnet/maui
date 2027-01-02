using AndroidX.AppCompat.Widget;
using Microsoft.Maui.Graphics;
using AColor = Android.Graphics.Color;

namespace Microsoft.Maui.Platform
{
	public static class CheckBoxExtensions
	{
		public static void UpdateBackground(this AppCompatCheckBox platformCheckBox, ICheckBox check) =>
			platformCheckBox.UpdateCheckBoxBackground(check);

		internal static void UpdateCheckBoxBackground(this AppCompatCheckBox platformCheckBox, IView view)
		{
			var paint = view.Background;

			if (paint.IsNullOrEmpty())
				platformCheckBox.SetBackgroundColor(AColor.Transparent);
			else
				platformCheckBox.UpdateBackground(view);
		}

		public static void UpdateIsChecked(this AppCompatCheckBox platformCheckBox, ICheckBox check)
		{
			platformCheckBox.Checked = check.IsChecked;
		}

		public static void UpdateForeground(this AppCompatCheckBox platformCheckBox, ICheckBox check) =>
			platformCheckBox.UpdateCheckBoxForeground(check.Foreground);

		// For the moment, we're only supporting solid color Paint for the Android Checkbox
		internal static void UpdateCheckBoxForeground(this AppCompatCheckBox platformCheckBox, Graphics.Paint? foreground) =>
			platformCheckBox.UpdateCheckBoxColor((foreground as SolidPaint)?.Color);

		internal static void UpdateCheckBoxColor(this AppCompatCheckBox platformCheckBox, Graphics.Color? color)
		{
			if (color is not null)
			{
				PlatformInterop.SetCheckBoxButtonTint(platformCheckBox, false, color.ToPlatform().ToArgb());
				return;
			}

			if (RuntimeFeature.IsMaterial3Enabled && PlatformInterop.SetCheckBoxButtonTint(platformCheckBox, true, 0))
			{
				return;
			}

			Graphics.Color accent = platformCheckBox.Context?.GetAccentColor() ?? Graphics.Color.FromArgb("#ff33b5e5");
			PlatformInterop.SetCheckBoxButtonTint(platformCheckBox, false, accent.ToPlatform().ToArgb());
		}
	}
}
