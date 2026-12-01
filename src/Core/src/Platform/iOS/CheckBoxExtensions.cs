using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform
{
	public static class CheckBoxExtensions
	{
		public static void UpdateIsChecked(this MauiCheckBox platformCheckBox, ICheckBox check)
		{
			platformCheckBox.IsChecked = check.IsChecked;
		}

		public static void UpdateForeground(this MauiCheckBox platformCheckBox, ICheckBox check) =>
			platformCheckBox.UpdateCheckBoxForeground(check.Foreground);

		internal static void UpdateCheckBoxForeground(this MauiCheckBox platformCheckBox, Paint? foreground)
		{
			// For the moment, we're only supporting solid color Paint for the iOS Checkbox
			if (foreground is SolidPaint solid)
			{
				platformCheckBox.CheckBoxTintColor = solid.Color;
			}
			else if (foreground is null)
			{
				// Color was cleared; reset to null so the view inherits the default tint color
				platformCheckBox.CheckBoxTintColor = null;
			}
		}
	}
}