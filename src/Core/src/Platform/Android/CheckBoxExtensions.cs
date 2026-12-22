using System.Runtime.CompilerServices;
using Android.Content.Res;
using Android.Graphics;
using AndroidX.AppCompat.Widget;
using AndroidX.Core.Widget;
using Microsoft.Maui.Graphics;
using AColor = Android.Graphics.Color;

namespace Microsoft.Maui.Platform
{
	public static class CheckBoxExtensions
	{
		static readonly ConditionalWeakTable<AppCompatCheckBox, ButtonTintCache> _buttonTints = new();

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

		internal static void UpdateCheckBoxForeground(this AppCompatCheckBox platformCheckBox, Graphics.Paint? foreground)
		{
			var mode = PorterDuff.Mode.SrcIn;

			CompoundButtonCompat.SetButtonTintList(platformCheckBox, platformCheckBox.GetColorStateList(foreground));
			CompoundButtonCompat.SetButtonTintMode(platformCheckBox, mode);
		}

		internal static ColorStateList GetColorStateList(this AppCompatCheckBox platformCheckBox, ICheckBox check) =>
			platformCheckBox.GetColorStateList(check.Foreground);

		internal static ColorStateList GetColorStateList(this AppCompatCheckBox platformCheckBox, Graphics.Paint? foreground)
		{
			var tints = _buttonTints.GetValue(platformCheckBox, static _ => new ButtonTintCache());
			// Capture the original theme tint before SetButtonTintList replaces it.
			tints.DefaultTint ??= platformCheckBox.ButtonTintList;

			// For the moment, we're only supporting solid color Paint for the Android Checkbox
			if (foreground is SolidPaint solid)
				return tints.GetSolidTint(solid.Color.ToPlatform().ToArgb());

			if (RuntimeFeature.IsMaterial3Enabled && tints.DefaultTint is { } defaultTint)
				return defaultTint;

			// Material 2: Use accent color
			Graphics.Color accent = platformCheckBox.Context?.GetAccentColor() ?? Graphics.Color.FromArgb("#ff33b5e5");
			return tints.GetSolidTint(accent.ToPlatform().ToArgb());
		}

		sealed class ButtonTintCache
		{
			public ColorStateList? DefaultTint;

			int _solidColor;
			ColorStateList? _solidTint;

			public ColorStateList GetSolidTint(int color)
			{
				if (_solidTint is { } tint && _solidColor == color && tint.PeerReference.IsValid)
					return tint;

				_solidTint = ColorStateListExtensions.CreateCheckBox(color);
				_solidColor = color;
				return _solidTint;
			}
		}
	}
}
