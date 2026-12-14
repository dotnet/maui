#nullable disable
using System;
using Android.Content;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Util;
using AndroidX.AppCompat.Content.Res;
using AndroidX.Core.View;
using Google.Android.Material.BottomNavigation;
using Google.Android.Material.Shape;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Graphics;
using AColor = Android.Graphics.Color;
using R = Android.Resource;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	public class ShellBottomNavViewAppearanceTracker : IShellBottomNavViewAppearanceTracker
	{
		IShellContext _shellContext;
		ShellItem _shellItem;
		static ColorStateList _defaultListLight;
		static ColorStateList _defaultListDark;

		bool _disposed;
		bool _originalAppearanceCaptured;
		ColorStateList _originalItemTextColor;
		ColorStateList _originalItemIconTint;
		Drawable _originalBackground;
		ColorStateList _itemTextColor;
		ColorStateList _itemIconTint;

		public ShellBottomNavViewAppearanceTracker(IShellContext shellContext, ShellItem shellItem)
		{
			_shellItem = shellItem;
			_shellContext = shellContext;
		}

		static ColorStateList GetDefaultTabColorList(Context context) =>
			ShellRenderer.IsDarkTheme ?
			_defaultListDark ??= MakeDefaultColorStateList(context)
			: _defaultListLight ??= MakeDefaultColorStateList(context);

		public virtual void ResetAppearance(BottomNavigationView bottomView)
		{
			// If a custom renderer never called CaptureNativeAppearance, _originalItemIconTint/
			// _originalItemTextColor/_originalBackground stay null - fall back to the M2-style defaults
			// instead of nulling out the bottom nav's icon/text colors and background.
			if (RuntimeFeature.IsMaterial3Enabled && _originalAppearanceCaptured)
			{
				bottomView.ItemIconTintList = _originalItemIconTint;
				bottomView.ItemTextColor = _originalItemTextColor;
				RestoreBackground(bottomView);
			}
			else
			{
				bottomView.ItemIconTintList = GetDefaultTabColorList(_shellContext.AndroidContext);
				bottomView.ItemTextColor = GetDefaultTabColorList(_shellContext.AndroidContext);
				SetBackgroundColor(bottomView, ShellRenderer.DefaultBottomNavigationViewBackgroundColor);
			}

			AndroidSystemChrome.UpdateBottomChrome(
				bottomView,
				RuntimeFeature.IsMaterial3Enabled && _originalAppearanceCaptured
					? null
					: ShellAppearance.GetTabBarColorBrush(ShellRenderer.DefaultBottomNavigationViewBackgroundColor));
		}

		public virtual void SetAppearance(BottomNavigationView bottomView, IShellAppearanceElement appearance)
		{
			IShellAppearanceElement controller = appearance;
			var background = (appearance as ShellAppearance)?.EffectiveTabBarBackground;
			if (background is null && appearance.EffectiveTabBarBackgroundColor is Color backgroundColor)
			{
				background = ShellAppearance.GetTabBarColorBrush(backgroundColor);
			}

			var foregroundColor = controller.EffectiveTabBarForegroundColor;
			var disabledColor = controller.EffectiveTabBarDisabledColor;
			var unselectedColor = controller.EffectiveTabBarUnselectedColor;
			var titleColor = controller.EffectiveTabBarTitleColor;

			_itemTextColor = MakeColorStateList(
				titleColor ?? foregroundColor,
				disabledColor,
				unselectedColor,
				_originalItemTextColor);

			_itemIconTint = MakeColorStateList(
				foregroundColor ?? titleColor,
				disabledColor,
				unselectedColor,
				_originalItemIconTint);

			bottomView.ItemTextColor = _itemTextColor;
			bottomView.ItemIconTintList = _itemIconTint;

			SetBackground(bottomView, background);
			AndroidSystemChrome.UpdateBottomChrome(
				bottomView,
				background is null && RuntimeFeature.IsMaterial3Enabled && _originalAppearanceCaptured
					? null
					: background ?? ShellAppearance.GetTabBarColorBrush(ShellRenderer.DefaultBottomNavigationViewBackgroundColor));
		}

		void SetBackground(BottomNavigationView bottomView, Brush brush)
		{
			if (brush is GradientBrush)
			{
				// Keep gradients free of the Material elevation overlay.
				var oldBackground = bottomView.Background;
				if (oldBackground is GradientStrokeDrawable gradientBackground && !ReferenceEquals(oldBackground, _originalBackground))
				{
					gradientBackground.SetBrush(brush);
					// Rebuild the shader at the existing bounds after brush changes.
					gradientBackground.Shape = gradientBackground.Shape;
					gradientBackground.InvalidateSelf();
					return;
				}
				bottomView.Background = null;
				bottomView.UpdateBackground(brush);
				DisposeBackground(oldBackground);
				return;
			}

			if (brush is null && RuntimeFeature.IsMaterial3Enabled && _originalAppearanceCaptured)
			{
				RestoreBackground(bottomView);
				return;
			}

			// Route solid/null through SetBackgroundColor so existing subclass overrides still run.
			SetBackgroundColor(bottomView, (brush as SolidColorBrush)?.Color);
		}

		internal void CaptureNativeAppearance(BottomNavigationView bottomView)
		{
			if (_originalAppearanceCaptured)
				return;

			_originalItemTextColor = bottomView.ItemTextColor;
			_originalItemIconTint = bottomView.ItemIconTintList;
			_originalBackground = bottomView.Background;
			_originalAppearanceCaptured = true;
		}

		void RestoreBackground(BottomNavigationView bottomView)
		{
			var oldBackground = bottomView.Background;
			bottomView.SetBackground(_originalBackground);
			DisposeBackground(oldBackground);
		}

		void DisposeBackground(Drawable background)
		{
			if (!ReferenceEquals(background, _originalBackground) &&
				background is MaterialShapeDrawable or ColorChangeRevealDrawable or GradientStrokeDrawable or MauiDrawable)
			{
				background.Dispose();
			}
		}

		protected virtual void SetBackgroundColor(BottomNavigationView bottomView, Color color)
		{
			color ??= ShellRenderer.DefaultBottomNavigationViewBackgroundColor;

#pragma warning disable XAOBS001 // Obsolete
			var menuView = bottomView.GetChildAt(0) as BottomNavigationMenuView;
#pragma warning restore XAOBS001 // Obsolete
			var oldBackground = bottomView.Background;
			var colorDrawable = oldBackground as ColorDrawable;
			var colorChangeRevealDrawable = oldBackground as ColorChangeRevealDrawable;
			var materialFillColor = (oldBackground as MaterialShapeDrawable)?.FillColor;
			AColor lastColor = colorChangeRevealDrawable?.EndColor ?? colorDrawable?.Color ??
				(materialFillColor is not null ? new AColor(materialFillColor.DefaultColor) : AColor.Transparent);
			AColor newColor = color.ToPlatform();

			if (materialFillColor is not null && lastColor == newColor)
				return;

			// Coming from a gradient there's no meaningful color to reveal from, so apply the solid color
			// directly (avoids a reveal-from-transparent flash) and dispose the outgoing gradient drawable,
			// which ViewCompat.SetBackground would otherwise replace without disposing.
			if (oldBackground is GradientStrokeDrawable or MauiDrawable)
			{
				var solidBackground = new MaterialShapeDrawable();
				solidBackground.FillColor = ColorStateList.ValueOf(newColor);
				solidBackground.InitializeElevationOverlay(bottomView.Context);

#pragma warning disable CS0618 // Obsolete
				ViewCompat.SetBackground(bottomView, solidBackground);
#pragma warning restore CS0618 // Obsolete
				DisposeBackground(oldBackground);
				return;
			}

			if (menuView == null)
			{
				if (colorDrawable != null && lastColor == newColor)
					return;

				if (lastColor != newColor || colorDrawable == null)
				{
					// taken from android source code
					var backgroundColor = new MaterialShapeDrawable
					{
						FillColor = ColorStateList.ValueOf(newColor)
					};
					backgroundColor.InitializeElevationOverlay(bottomView.Context);
					bottomView.SetBackground(backgroundColor);
					DisposeBackground(oldBackground);
				}
			}
			else
			{
				if (colorChangeRevealDrawable != null && lastColor == newColor)
					return;

				var index = ((IShellItemController)_shellItem).GetItems().IndexOf(_shellItem.CurrentItem);
				var menu = bottomView.Menu;
				index = Math.Min(index, menu.Size() - 1);

				var child = menuView.GetChildAt(index);
				if (child == null)
					return;

				var touchPoint = new Point(child.Left + (child.Right - child.Left) / 2, child.Top + (child.Bottom - child.Top) / 2);
				bottomView.SetBackground(new ColorChangeRevealDrawable(lastColor, newColor, touchPoint));
				DisposeBackground(oldBackground);
			}
		}

		static ColorStateList MakeDefaultColorStateList(Context context)
		{
			TypedValue mTypedValue = new TypedValue();
			if (context.Theme?.ResolveAttribute(R.Attribute.TextColorSecondary, mTypedValue, true) == false)
				return null;

			var baseCSL = AppCompatResources.GetColorStateList(context, mTypedValue.ResourceId);
			var colorPrimary = ShellRenderer.IsDarkTheme ? AColor.White : ShellRenderer.DefaultBackgroundColor.ToPlatform();
			int defaultColor = baseCSL.DefaultColor;
			var disabledcolor = baseCSL.GetColorForState(new[] { -R.Attribute.StateEnabled }, AColor.Gray);

			return MakeColorStateList(colorPrimary, disabledcolor, defaultColor);
		}

		ColorStateList MakeColorStateList(Color titleColor, Color disabledColor, Color unselectedColor, ColorStateList originalList)
		{
			var defaultList = RuntimeFeature.IsMaterial3Enabled
				? originalList
				: GetDefaultTabColorList(_shellContext.AndroidContext);

			defaultList ??= GetDefaultTabColorList(_shellContext.AndroidContext);

			var disabledInt = disabledColor == null ?
				defaultList.GetColorForState(new[] { -R.Attribute.StateEnabled }, AColor.Gray) :
				disabledColor.ToPlatform().ToArgb();

			var checkedInt = titleColor == null ?
				defaultList.GetColorForState(new[] { R.Attribute.StateChecked }, AColor.Black) :
				titleColor.ToPlatform().ToArgb();

			var defaultColor = unselectedColor == null ?
				defaultList.DefaultColor :
				unselectedColor.ToPlatform().ToArgb();

			return MakeColorStateList(checkedInt, disabledInt, defaultColor);
		}

		static ColorStateList MakeColorStateList(int titleColorInt, int disabledColorInt, int defaultColor)
		{
			return ColorStateListExtensions.CreateSwitch(disabledColorInt, titleColorInt, defaultColor);
		}

		#region IDisposable

		public void Dispose()
		{
			Dispose(true);
		}

		protected virtual void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			_disposed = true;

			if (disposing)
			{
				_itemTextColor?.Dispose();
				_itemIconTint?.Dispose();

				_originalBackground = null;
				_originalItemIconTint = null;
				_originalItemTextColor = null;
				_itemIconTint = null;
				_shellItem = null;
				_shellContext = null;
				_itemTextColor = null;
			}
		}

		#endregion IDisposable
	}
}
