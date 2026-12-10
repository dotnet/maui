#nullable enable
using System;
using System.Runtime.CompilerServices;
using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Views;
using AndroidX.Core.View;
using Google.Android.Material.AppBar;
using Google.Android.Material.Shape;
using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using AGraphics = Android.Graphics;
using AView = Android.Views.View;
using AWindow = Android.Views.Window;

namespace Microsoft.Maui.Controls.Platform
{
	internal static class AndroidSystemChrome
	{
		static readonly ConditionalWeakTable<AppBarLayout, OriginalAppBarBackground> s_originalAppBarBackgrounds = new();
		static readonly ConditionalWeakTable<AView, PendingBottomChromeUpdate> s_pendingBottomChromeUpdates = new();

		internal static void UpdateTopChrome(AView? chromeView, Brush? background)
		{
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds)
			{
				return;
			}

			if (chromeView is null)
			{
				return;
			}

			var appBarLayout = chromeView.GetParentOfType<AppBarLayout>();
			var statusBarColor = GetChromeColor(background, ChromeEdge.Top);
			UpdateAppBarBackground(appBarLayout, background, statusBarColor);
			UpdateTopStatusBar(appBarLayout ?? chromeView, statusBarColor);
		}

		internal static void UpdateTopChromeVisibility(AppBarLayout? appBarLayout)
		{
			if (RuntimeFeature.UseMauiAndroidSystemBarBackgrounds &&
				appBarLayout is not null &&
				s_originalAppBarBackgrounds.TryGetValue(appBarLayout, out var originalBackground))
			{
				UpdateTopStatusBar(appBarLayout, originalBackground.StatusBarColor);
			}
		}

		static void UpdateTopStatusBar(AView chromeView, Color? color)
		{
			UpdateSystemBarAppearance(
				chromeView.Context,
				GetActivityWindowForView(chromeView),
				updateStatusBar: true,
				updateNavigationBar: false,
				statusBarBackgroundColor: HasVisibleTopChrome(chromeView) ? color : null,
				resolveActivityWindow: false);
		}

		static bool HasVisibleTopChrome(AView view)
		{
			// A hidden toolbar has zero layout height, but top tabs can still occupy the app bar.
			if (view.Visibility != ViewStates.Visible || view.LayoutParameters?.Height == 0)
			{
				return false;
			}

			if (view is ViewGroup group && (view is AppBarLayout || view.Id == Resource.Id.navigationlayout_toptabs))
			{
				for (int i = 0; i < group.ChildCount; i++)
				{
					if (group.GetChildAt(i) is { } child && HasVisibleTopChrome(child))
					{
						return true;
					}
				}

				return false;
			}

			return true;
		}

		internal static void UpdateBottomChrome(AView? chromeView, Brush? background)
		{
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds)
			{
				return;
			}

			if (chromeView is null)
			{
				return;
			}

			var window = GetActivityWindowForView(chromeView);
			if (window is null && !chromeView.IsAttachedToWindow)
			{
				s_pendingBottomChromeUpdates
					.GetValue(chromeView, static view => new PendingBottomChromeUpdate(view))
					.Update(background);
				return;
			}

			if (s_pendingBottomChromeUpdates.TryGetValue(chromeView, out var pendingUpdate))
			{
				pendingUpdate.Cancel();
				s_pendingBottomChromeUpdates.Remove(chromeView);
			}

			UpdateSystemBarAppearance(
				chromeView.Context,
				window,
				updateStatusBar: false,
				updateNavigationBar: true,
				navigationBarBackgroundColor: GetChromeColor(background, ChromeEdge.Bottom),
				resolveActivityWindow: false);
		}

		internal static void UpdateWindowChrome(
			Context? context,
			AWindow? window,
			bool updateStatusBar,
			bool updateNavigationBar,
			Paint? background = null)
		{
			UpdateSystemBarAppearance(
				context,
				window,
				updateStatusBar,
				updateNavigationBar,
				statusBarBackgroundColor: GetChromeColor(background, ChromeEdge.Top),
				navigationBarBackgroundColor: GetChromeColor(background, ChromeEdge.Bottom));
		}

		internal static void UpdateWindowChrome(
			Context? context,
			AWindow? window,
			bool updateStatusBar,
			bool updateNavigationBar,
			Brush? statusBarBackground,
			Paint? navigationBarBackground = null)
		{
			UpdateSystemBarAppearance(
				context,
				window,
				updateStatusBar,
				updateNavigationBar,
				statusBarBackgroundColor: GetChromeColor(statusBarBackground, ChromeEdge.Top),
				navigationBarBackgroundColor: GetChromeColor(navigationBarBackground, ChromeEdge.Bottom));
		}

		static void UpdateSystemBarAppearance(
			Context? context,
			AWindow? window,
			bool updateStatusBar,
			bool updateNavigationBar,
			Color? statusBarBackgroundColor = null,
			Color? navigationBarBackgroundColor = null,
			bool resolveActivityWindow = true)
		{
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds)
			{
				return;
			}

			var activity = context?.GetActivity();
			if (window is null && resolveActivityWindow)
			{
				window = activity?.Window;
			}

			window.UpdateSystemBarAppearance(
				activity,
				updateStatusBar,
				updateNavigationBar,
				statusBarBackgroundColor,
				navigationBarBackgroundColor);
		}

		static AWindow? GetActivityWindowForView(AView view)
		{
			var activityWindow = view.Context?.GetActivity()?.Window;
			if (activityWindow?.DecorView?.RootView is not { } activityRootView ||
				view.RootView is not { } viewRootView ||
				!viewRootView.Equals(activityRootView))
			{
				return null;
			}

			return activityWindow;
		}

		sealed class PendingBottomChromeUpdate
		{
			readonly WeakReference<AView> _view;
			Brush? _background;
			IDisposable? _loadedSubscription;
			bool _canceled;

			public PendingBottomChromeUpdate(AView view)
			{
				_view = new(view);
			}

			public void Update(Brush? background)
			{
				_background = background;

				if (_loadedSubscription is not null || !_view.TryGetTarget(out var view))
				{
					return;
				}

				_loadedSubscription = view.OnLoaded(Apply);
			}

			public void Cancel()
			{
				_canceled = true;
				_loadedSubscription?.Dispose();
				_loadedSubscription = null;
			}

			void Apply()
			{
				if (_canceled || !_view.TryGetTarget(out var view))
				{
					return;
				}

				s_pendingBottomChromeUpdates.Remove(view);
				Cancel();
				UpdateBottomChrome(view, _background);
			}
		}

		static void UpdateAppBarBackground(AppBarLayout? appBarLayout, Brush? background, Color? statusBarColor)
		{
			if (appBarLayout is null)
			{
				return;
			}

			var originalBackground = s_originalAppBarBackgrounds.GetValue(
				appBarLayout,
				static appBar => new OriginalAppBarBackground(appBar.Background));
			originalBackground.StatusBarColor = statusBarColor;

			ViewCompat.SetBackgroundTintMode(appBarLayout, null);
			ViewCompat.SetBackgroundTintList(appBarLayout, null);
			if (Brush.IsNullOrEmpty(background))
			{
				appBarLayout.Background = originalBackground.CreateDrawable();
				appBarLayout.SetLiftOnScrollColor(null);
				return;
			}

			if (background is SolidColorBrush { Color: not null } solidColorBrush)
			{
				var materialShapeDrawable = appBarLayout.Background as MaterialShapeDrawable;

				if (RuntimeFeature.IsMaterial3Enabled && materialShapeDrawable is null)
				{
					materialShapeDrawable = originalBackground.CreateDrawable() as MaterialShapeDrawable;

					if (materialShapeDrawable is not null)
					{
						appBarLayout.Background = materialShapeDrawable;
					}
				}

				if (RuntimeFeature.IsMaterial3Enabled && materialShapeDrawable is not null)
				{
					var platformColor = solidColorBrush.Color.ToPlatform();
					materialShapeDrawable.FillColor = ColorStateList.ValueOf(platformColor);
					appBarLayout.SetLiftOnScrollColor(
						ColorStateList.ValueOf(GetLiftOnScrollColor(solidColorBrush.Color).ToPlatform()));
				}
				else
				{
					appBarLayout.Background = originalBackground.CreateDrawable() ?? new ColorDrawable(AGraphics.Color.Transparent);
					ViewCompat.SetBackgroundTintMode(appBarLayout, AGraphics.PorterDuff.Mode.Src);
					ViewCompat.SetBackgroundTintList(appBarLayout, ColorStateList.ValueOf(solidColorBrush.Color.ToPlatform()));
					appBarLayout.SetLiftOnScrollColor(null);
				}

				return;
			}

			// Gradient/image/non-solid background.
			appBarLayout.SetLiftOnScrollColor(null);
			appBarLayout.UpdateBackground(background);
		}

		static Color GetLiftOnScrollColor(Color color)
		{
			float luminance = GetLuminance(color);

			float factor = luminance switch
			{
				> 0.9f => 0.04f,
				> 0.7f => 0.08f,
				_ => 0.30f
			};

			if (luminance > 0.5f)
			{
				// Light color -> darken
				float multiplier = 1f - factor;

				return new Color(
					color.Red * multiplier,
					color.Green * multiplier,
					color.Blue * multiplier,
					color.Alpha);
			}

			// Dark color -> lighten
			return new Color(
				color.Red + ((1f - color.Red) * factor),
				color.Green + ((1f - color.Green) * factor),
				color.Blue + ((1f - color.Blue) * factor),
				color.Alpha);
		}

		static float GetLuminance(Color color)
		{
			return (0.2126f * color.Red) +
				   (0.7152f * color.Green) +
				   (0.0722f * color.Blue);
		}

		static Color? GetChromeColor(Brush? background, ChromeEdge edge)
		{
			return background switch
			{
				SolidColorBrush { Color: { Alpha: > 0 } color } => color,
				LinearGradientBrush linearGradientBrush => GetGradientColorAt(
					linearGradientBrush.GradientStops,
					GetLinearGradientOffset(linearGradientBrush.StartPoint, linearGradientBrush.EndPoint, edge)),
				RadialGradientBrush radialGradientBrush => GetGradientColorAt(
					radialGradientBrush.GradientStops,
					GetRadialGradientOffset(radialGradientBrush.Center, radialGradientBrush.Radius, edge)),
				_ => null
			};
		}

		static Color? GetChromeColor(Paint? background, ChromeEdge edge)
		{
			return background switch
			{
				SolidPaint { Color: { Alpha: > 0 } color } => color,
				LinearGradientPaint linearGradientPaint => GetGradientColorAt(
					linearGradientPaint.GradientStops,
					GetLinearGradientOffset(linearGradientPaint.StartPoint, linearGradientPaint.EndPoint, edge)),
				RadialGradientPaint radialGradientPaint => GetGradientColorAt(
					radialGradientPaint.GradientStops,
					GetRadialGradientOffset(radialGradientPaint.Center, radialGradientPaint.Radius, edge)),
				_ => null
			};
		}

		static Color? GetGradientColorAt(GradientStopCollection? gradientStops, float offset)
		{
			if (gradientStops is null || gradientStops.Count == 0)
			{
				return null;
			}

			GradientStop? before = null;
			GradientStop? after = null;

			foreach (var gradientStop in gradientStops)
			{
				if (gradientStop is null || gradientStop.Color is null)
				{
					continue;
				}

				if (gradientStop.Offset <= offset && (before is null || gradientStop.Offset >= before.Offset))
				{
					before = gradientStop;
				}

				if (gradientStop.Offset >= offset && (after is null || gradientStop.Offset <= after.Offset))
				{
					after = gradientStop;
				}
			}

			return GetGradientColorAt(before?.Offset, before?.Color, after?.Offset, after?.Color, offset);
		}

		static Color? GetGradientColorAt(PaintGradientStop[]? gradientStops, float offset)
		{
			if (gradientStops is null || gradientStops.Length == 0)
			{
				return null;
			}

			PaintGradientStop? before = null;
			PaintGradientStop? after = null;

			foreach (var gradientStop in gradientStops)
			{
				if (gradientStop is null || gradientStop.Color is null)
				{
					continue;
				}

				if (gradientStop.Offset <= offset && (before is null || gradientStop.Offset >= before.Offset))
				{
					before = gradientStop;
				}

				if (gradientStop.Offset >= offset && (after is null || gradientStop.Offset <= after.Offset))
				{
					after = gradientStop;
				}
			}

			return GetGradientColorAt(before?.Offset, before?.Color, after?.Offset, after?.Color, offset);
		}

		static Color? GetGradientColorAt(float? beforeOffset, Color? beforeColor, float? afterOffset, Color? afterColor, float offset)
		{
			Color? color = null;

			if (beforeOffset.HasValue && beforeColor is not null && afterOffset.HasValue && afterColor is not null)
			{
				color = beforeOffset == afterOffset
					? beforeColor
					: BlendColors(beforeColor, afterColor, (offset - beforeOffset.Value) / (afterOffset.Value - beforeOffset.Value));
			}
			else if (beforeColor is not null)
			{
				color = beforeColor;
			}
			else if (afterColor is not null)
			{
				color = afterColor;
			}

			return color is { Alpha: > 0 } ? color : null;
		}

		static Color BlendColors(Color startColor, Color endColor, float factor)
		{
			factor = Math.Clamp(factor, 0f, 1f);

			return new Color(
				startColor.Red + ((endColor.Red - startColor.Red) * factor),
				startColor.Green + ((endColor.Green - startColor.Green) * factor),
				startColor.Blue + ((endColor.Blue - startColor.Blue) * factor),
				startColor.Alpha + ((endColor.Alpha - startColor.Alpha) * factor));
		}

		static float GetLinearGradientOffset(Point startPoint, Point endPoint, ChromeEdge edge)
		{
			var samplePoint = GetEdgeSamplePoint(edge);
			var x = endPoint.X - startPoint.X;
			var y = endPoint.Y - startPoint.Y;
			var lengthSquared = (x * x) + (y * y);

			if (lengthSquared == 0)
			{
				return 0;
			}

			return (float)Math.Clamp(
				(((samplePoint.X - startPoint.X) * x) + ((samplePoint.Y - startPoint.Y) * y)) / lengthSquared,
				0,
				1);
		}

		static float GetRadialGradientOffset(Point center, double radius, ChromeEdge edge)
		{
			if (radius <= 0)
			{
				return 0;
			}

			var samplePoint = GetEdgeSamplePoint(edge);
			var x = samplePoint.X - center.X;
			var y = samplePoint.Y - center.Y;

			return (float)Math.Clamp(Math.Sqrt((x * x) + (y * y)) / radius, 0, 1);
		}

		static Point GetEdgeSamplePoint(ChromeEdge edge)
		{
			return edge == ChromeEdge.Top
				? new Point(0.5, 0)
				: new Point(0.5, 1);
		}

		enum ChromeEdge
		{
			Top,
			Bottom
		}

		sealed class OriginalAppBarBackground
		{
			readonly Drawable? _backgroundTemplate;

			public OriginalAppBarBackground(Drawable? background)
			{
				_backgroundTemplate = CreateDrawable(background);
			}

			public Color? StatusBarColor { get; set; }

			public Drawable? CreateDrawable()
			{
				return CreateDrawable(_backgroundTemplate);
			}

			static Drawable? CreateDrawable(Drawable? background)
			{
				if (!background.IsAlive())
				{
					return null;
				}

				var constantState = background.GetConstantState();
				if (!constantState.IsAlive())
				{
					return null;
				}

				return constantState.NewDrawable()?.Mutate();
			}
		}
	}
}
