using System.Runtime.CompilerServices;
using Android.Content.Res;
using AndroidX.AppCompat.Widget;
using Microsoft.Maui.Graphics;
using AColor = Android.Graphics.Color;

namespace Microsoft.Maui.Platform
{
	public static class CheckBoxExtensions
	{
		static readonly ConditionalWeakTable<AppCompatCheckBox, DefaultButtonTint> _defaultButtonTints = new();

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
			var defaultTint = RuntimeFeature.IsMaterial3Enabled
				? _defaultButtonTints.GetValue(platformCheckBox, static view => new DefaultButtonTint(view.ButtonTintList)).Tint
				: null;

			if (color is not null)
			{
				PlatformInterop.SetCheckBoxColor(platformCheckBox, color.ToPlatform());
			}
			else if (defaultTint is not null)
			{
				PlatformInterop.ApplyCheckBoxTint(platformCheckBox, defaultTint);
			}
			else
			{
				Graphics.Color accent = platformCheckBox.Context?.GetAccentColor() ?? Graphics.Color.FromArgb("#ff33b5e5");
				PlatformInterop.SetCheckBoxColor(platformCheckBox, accent.ToPlatform());
			}
		}

		sealed class DefaultButtonTint(ColorStateList? tint)
		{
			public ColorStateList? Tint { get; } = tint;
		}
	}
}
