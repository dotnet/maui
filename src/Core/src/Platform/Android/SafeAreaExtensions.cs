using System;
using Android.Content;
using Android.Views;
using AndroidX.Core.View;
using Google.Android.Material.AppBar;

namespace Microsoft.Maui.Platform;

internal static class SafeAreaExtensions
{
	internal static ISafeAreaView2? GetSafeAreaView2(object? layout) =>
		layout switch
		{
			ISafeAreaView2 sav2 => sav2,
			IElementHandler { VirtualView: ISafeAreaView2 virtualSav2 } => virtualSav2,
			_ => null
		};

	internal static ISafeAreaElement? GetSafeAreaElement(object? layout) =>
		layout switch
		{
			ISafeAreaElement safeAreaElement => safeAreaElement,
			IElementHandler { VirtualView: ISafeAreaElement virtualSafeAreaElement } => virtualSafeAreaElement,
			_ => null
		};

	internal static ISafeAreaView? GetSafeAreaView(object? layout) =>
		layout switch
		{
			ISafeAreaView sav => sav,
			IElementHandler { VirtualView: ISafeAreaView virtualSav } => virtualSav,
			_ => null
		};


	internal static SafeAreaRegions GetSafeAreaRegionForEdge(int edge, ICrossPlatformLayout crossPlatformLayout)
	{
		var layout = crossPlatformLayout;
		var safeAreaView2 = GetSafeAreaView2(layout);

		if (safeAreaView2 is not null)
		{
			return safeAreaView2.GetSafeAreaRegionsForEdge(edge);
		}

		var safeAreaElement = GetSafeAreaElement(layout);
		if (safeAreaElement is not null)
		{
			return safeAreaElement.SafeAreaEdges.GetEdge(edge);
		}

		var safeAreaView = GetSafeAreaView(layout);
		return safeAreaView?.IgnoreSafeArea == false ? SafeAreaRegions.Container : SafeAreaRegions.None;
	}

	// Only explicitly opted-in or already padded views need inset reapplication on resize.
	internal static bool ShouldReapplyInsetsForResize(ICrossPlatformLayout? crossPlatformLayout, View view)
	{
		if (crossPlatformLayout is not null &&
			GetSafeAreaView2(crossPlatformLayout) is { HasExplicitSafeAreaEdges: true } safeAreaView2)
		{
			for (var edge = 0; edge < 4; edge++)
			{
				var region = safeAreaView2.GetSafeAreaRegionsForEdge(edge);

				// SoftInput-only views are tracked once the keyboard applies padding.
				if (region != SafeAreaRegions.None && !SafeAreaEdges.IsOnlySoftInput(region))
				{
					return true;
				}
			}
		}

		return MauiWindowInsetListener.FindListenerForView(view)?.IsViewTracked(view) == true;
	}

	internal static WindowInsetsCompat? ApplyAdjustedSafeAreaInsetsPx(
		WindowInsetsCompat windowInsets,
		ICrossPlatformLayout crossPlatformLayout,
		Context context,
		View view)
	{
		WindowInsetsCompat? newWindowInsets;
		var baseSafeArea = windowInsets.ToSafeAreaInsetsPx(context);
		var keyboardInsets = windowInsets.GetKeyboardInsetsPx(context);
		var isKeyboardShowing = !keyboardInsets.IsEmpty;

		var layout = crossPlatformLayout;
		var safeAreaView2 = GetSafeAreaView2(layout);
		var safeAreaElement = GetSafeAreaElement(layout);
		var margins = (safeAreaView2 as IView)?.Margin ?? (safeAreaElement as IView)?.Margin ?? Thickness.Zero;

		if (safeAreaView2 is not null || safeAreaElement is not null)
		{
			// Apply safe area selectively per edge based on SafeAreaRegions
			var left = GetSafeAreaForEdge(GetSafeAreaRegionForEdge(0, layout), baseSafeArea.Left, 0, isKeyboardShowing, keyboardInsets);
			var top = GetSafeAreaForEdge(GetSafeAreaRegionForEdge(1, layout), baseSafeArea.Top, 1, isKeyboardShowing, keyboardInsets);
			var right = GetSafeAreaForEdge(GetSafeAreaRegionForEdge(2, layout), baseSafeArea.Right, 2, isKeyboardShowing, keyboardInsets);
			var bottom = GetSafeAreaForEdge(GetSafeAreaRegionForEdge(3, layout), baseSafeArea.Bottom, 3, isKeyboardShowing, keyboardInsets);

			var globalWindowInsetsListener = MauiWindowInsetListener.FindListenerForView(view);
			bool hasTrackedViews = globalWindowInsetsListener?.HasTrackedView == true;

			// If this view has no safe area padding to apply, pass insets through to children
			// instead of consuming them. This allows child views with SafeAreaEdges set
			// to properly handle the insets even when the parent has SafeAreaEdges.None
			// However, if this view was previously tracked (had padding before), we need to
			// continue processing to reset the padding to 0
			if (left == 0 && right == 0 && top == 0 && bottom == 0)
			{
				// Only pass through if this view hasn't been tracked yet
				// If it was tracked, we need to reset its padding
				bool isViewTracked = globalWindowInsetsListener?.IsViewTracked(view) == true;
				if (!isViewTracked)
				{
					// Don't consume insets - pass them through for potential child views to handle
					return windowInsets;
				}
			}


			// The root view's layout params are the attributes of the window hosting the view,
			// which for a modal is its dialog window rather than the activity's
			if (isKeyboardShowing &&
				(view.RootView?.LayoutParameters as WindowManagerLayoutParams ?? context.GetActivity()?.Window?.Attributes) is WindowManagerLayoutParams attr)
			{
				// When AdjustPan is set, the window pans instead of resizing
				// so we should not modify any padding - just consume the insets and return
				// Use MaskAdjust to properly distinguish AdjustPan from AdjustNothing
				var softInputMode = attr.SoftInputMode;
				var adjustMode = softInputMode & SoftInput.MaskAdjust;
				if (adjustMode == SoftInput.AdjustPan)
				{
					return WindowInsetsCompat.Consumed;
				}
			}

			// Check intersection with view bounds to determine which edges actually need padding
			// If we don't have any tracked views yet we will find the first view to pad
			// in order to limit duplicate measures
			var viewWidth = view.Width > 0 ? view.Width : view.MeasuredWidth;
			var viewHeight = view.Height > 0 ? view.Height : view.MeasuredHeight;

			if ((viewHeight > 0 && viewWidth > 0) || !hasTrackedViews)
			{
				if (left == 0 && right == 0 && top == 0 && bottom == 0)
				{
					view.SetPadding(0, 0, 0, 0);
					return windowInsets;
				}

				// Window insets are relative to the window that hosts the view, and that window doesn't
				// always cover the whole screen: on Android 14 and earlier a landscape window doesn't extend
				// into the display cutout, and dialog or multi-window windows can sit anywhere on screen.
				// Measure the view against its window's frame when it has one, so that an inset on the
				// side the window is offset from isn't mistaken for one the view already clears.
				var rootView = view.RootView;
				var hasWindowFrame = rootView is not null && rootView != view && rootView.Width > 0 && rootView.Height > 0;

				// Get view's position in its window, or on screen if it has no window frame
				var viewLocation = new int[2];
				if (hasWindowFrame)
				{
					view.GetLocationInWindow(viewLocation);
				}
				else
				{
					view.GetLocationOnScreen(viewLocation);
				}

				var viewLeft = viewLocation[0];
				var viewTop = viewLocation[1];
				var viewRight = viewLeft + viewWidth;
				var viewBottom = viewTop + viewHeight;

				// Get actual screen dimensions (including system UI)
				// This must be done BEFORE margin adjustment so we can detect
				// off-screen animation state from raw position values.
				var windowManager = context.GetSystemService(Context.WindowService) as IWindowManager;
				if (windowManager?.DefaultDisplay is not null)
				{
					var realMetrics = new global::Android.Util.DisplayMetrics();
					windowManager.DefaultDisplay.GetRealMetrics(realMetrics);
					var screenWidth = hasWindowFrame ? rootView!.Width : realMetrics.WidthPixels;
					var screenHeight = hasWindowFrame ? rootView!.Height : realMetrics.HeightPixels;

					// Detect if view is off-screen BEFORE margin adjustment clamps negative positions
					// to zero via Math.Max, destroying the animation signal.
					// Horizontal: during Shell tab animation, viewLeft=-1 gets clamped to 0,
					// making it impossible to detect animation for the RIGHT edge afterward.
					var viewIsAnimatingHorizontally = viewLeft < 0 || viewRight > screenWidth;

					// A full-height page still needs its final inset while moving through
					// the status-bar area toward Y=0. Exclude translated child controls.
					var viewIsAnimatingVertically = viewTop > 0 &&
						viewBottom > screenHeight &&
						viewHeight >= screenHeight - top - bottom;

					// Adjust for view's position relative to parent (including margins) to calculate
					// safe area insets relative to the parent's position, not the view's visual position.
					// This ensures margins and safe area insets are additive rather than overlapping.
					// For example: 20px margin + 30px safe area = 50px total offset
					// We only take the margins into account if the Width and Height are set
					// If the Width and Height aren't set it means the layout pass hasn't happened yet
					if (view.Width > 0 && view.Height > 0)
					{
						viewTop = Math.Max(0, viewTop - (int)context.ToPixels(margins.Top));
						viewLeft = Math.Max(0, viewLeft - (int)context.ToPixels(margins.Left));
						viewRight += (int)context.ToPixels(margins.Right);
						viewBottom += (int)context.ToPixels(margins.Bottom);
					}

					// Calculate actual overlap for each edge
					// Top: how much the view extends into the top safe area
					// If the viewTop is < 0 that means that it's most likely
					// panned off the top of the screen so we don't want to apply any top inset

					if (top > 0 && viewIsAnimatingVertically)
					{
						// Check animation first so a transient overlap cannot reduce the inset.
					}
					else if (top > 0 && viewTop < top && viewTop >= 0)
					{
						// Calculate the actual overlap amount
						top = Math.Min(top - viewTop, top);
					}
					else
					{
						if (viewHeight > 0 || hasTrackedViews)
						{
							top = 0;
						}
					}

					// Bottom: how much the view extends into the bottom safe area
					if (bottom > 0 && viewBottom > (screenHeight - bottom))
					{
						// Calculate the actual overlap amount
						var bottomEdge = screenHeight - bottom;
						bottom = Math.Min(viewBottom - bottomEdge, bottom);
					}
					else
					{
						// if the view height is zero because it hasn't done the first pass
						// and we don't have any tracked views yet then we will apply the bottom inset
						if (viewHeight > 0 || hasTrackedViews)
						{
							bottom = 0;
						}
					}

					// Left: how much the view extends into the left safe area
					// During Shell navigation animations, the view slides in from off-screen.
					// We must check animation FIRST because near the end of animation
					// (e.g., viewLeft=1), the overlap check would incorrectly reduce the inset.
					if (left > 0 && viewIsAnimatingHorizontally && viewLeft > 0)
					{
						// View is animating - keep full inset since view will settle at X=0
					}
					else if (left > 0 && viewLeft < left)
					{
						// Calculate the actual overlap amount
						left = Math.Min(left - viewLeft, left);
					}
					else
					{
						if (viewWidth > 0 || hasTrackedViews)
						{
							left = 0;
						}
					}

					// Right: how much the view extends into the right safe area
					// During animation, viewRight may be near screenWidth (e.g., 2991 vs 2992)
					// causing incorrect partial overlap. Check animation before overlap.
					if (right > 0 && viewIsAnimatingHorizontally)
					{
						// View is animating - keep full inset
					}
					else if (right > 0 && viewRight > (screenWidth - right))
					{
						// Calculate the actual overlap amount
						var rightEdge = screenWidth - right;
						right = Math.Min(viewRight - rightEdge, right);
					}
					else
					{
						if (viewWidth > 0 || hasTrackedViews)
						{
							right = 0;
						}
					}
				}

				// Build new window insets with unconsumed values
				var builder = new WindowInsetsCompat.Builder(windowInsets);

				// Get original insets for each type
				var systemBars = windowInsets.GetInsets(WindowInsetsCompat.Type.SystemBars());
				var displayCutout = windowInsets.GetInsets(WindowInsetsCompat.Type.DisplayCutout());
				var ime = windowInsets.GetInsets(WindowInsetsCompat.Type.Ime());

				// Calculate what's left after consumption
				// For system bars and display cutout, only consume what we're using
				if (systemBars is not null)
				{
					var newSystemBarsLeft = left > 0 ? 0 : systemBars.Left;
					var newSystemBarsTop = top > 0 ? 0 : systemBars.Top;
					var newSystemBarsRight = right > 0 ? 0 : systemBars.Right;
					var newSystemBarsBottom = (bottom > 0 || isKeyboardShowing) ? 0 : systemBars.Bottom;

					builder.SetInsets(WindowInsetsCompat.Type.SystemBars(),
						AndroidX.Core.Graphics.Insets.Of(newSystemBarsLeft, newSystemBarsTop, newSystemBarsRight, newSystemBarsBottom));
				}

				if (displayCutout is not null)
				{
					var newCutoutLeft = left > 0 ? 0 : displayCutout.Left;
					var newCutoutTop = top > 0 ? 0 : displayCutout.Top;
					var newCutoutRight = right > 0 ? 0 : displayCutout.Right;
					var newCutoutBottom = (bottom > 0 || isKeyboardShowing) ? 0 : displayCutout.Bottom;

					builder.SetInsets(WindowInsetsCompat.Type.DisplayCutout(),
						AndroidX.Core.Graphics.Insets.Of(newCutoutLeft, newCutoutTop, newCutoutRight, newCutoutBottom));
				}

				// For keyboard (IME), only consume if we're handling it
				if (ime is not null && isKeyboardShowing)
				{
					var newImeBottom = (bottom > 0 && bottom >= keyboardInsets.Bottom) ? 0 : ime.Bottom;
					builder.SetInsets(WindowInsetsCompat.Type.Ime(),
						AndroidX.Core.Graphics.Insets.Of(0, 0, 0, newImeBottom));
				}

				newWindowInsets = builder.Build();

				// Apply all insets to content view group
				view.SetPadding((int)left, (int)top, (int)right, (int)bottom);
				if (left > 0 || right > 0 || top > 0 || bottom > 0)
				{
					globalWindowInsetsListener?.TrackView(view);
				}
			}
			else
			{
				newWindowInsets = windowInsets;
			}
		}
		else
		{
			newWindowInsets = windowInsets;
		}

		// Fallback: return the base safe area for legacy views
		return newWindowInsets;
	}

	internal static bool ApplyAnimatedSoftInputInsetsPx(WindowInsetsCompat windowInsets, ICrossPlatformLayout crossPlatformLayout, Context context, View view, bool isImeOpening)
	{
		var bottomRegion = GetSafeAreaRegionForEdge(3, crossPlatformLayout);
		if (!SafeAreaEdges.IsSoftInput(bottomRegion))
		{
			return false;
		}

		var keyboardBottom = windowInsets.GetKeyboardInsetsPx(context).Bottom;
		var containerBottom = windowInsets.ToSafeAreaInsetsPx(context).Bottom;

		// While the keyboard is opening, track it directly so the container's bottom padding
		// (and the viewport it controls) shrinks in step with every animation frame. Clamping
		// to containerBottom here would hold the padding flat until keyboardBottom exceeds it,
		// compressing the real shrink into the last few frames and clipping a focused editor.
		// While closing, keep the containerBottom floor so padding doesn't dip below the
		// resting container inset and pop back up once the animation ends.
		var bottom = SafeAreaEdges.IsOnlySoftInput(bottomRegion) || isImeOpening
			? keyboardBottom
			: Math.Max(containerBottom, keyboardBottom);

		// Like the settled path, pad only by how far the view reaches into the inset, so a view
		// that ends above the screen bottom (e.g. above bottom tabs) doesn't rise past the keyboard.
		if (bottom > 0 && view.Height > 0 &&
			context.GetSystemService(Context.WindowService) is IWindowManager { DefaultDisplay: { } display })
		{
			using var realMetrics = new global::Android.Util.DisplayMetrics();
			display.GetRealMetrics(realMetrics);
			var viewLocation = new int[2];
			view.GetLocationOnScreen(viewLocation);
			var margins = (GetSafeAreaView2(crossPlatformLayout) as IView)?.Margin ?? (GetSafeAreaElement(crossPlatformLayout) as IView)?.Margin ?? Thickness.Zero;
			var viewBottom = viewLocation[1] + view.Height + (int)context.ToPixels(margins.Bottom);
			var gap = realMetrics.HeightPixels - viewBottom;
			if (gap > 0)
			{
				bottom = Math.Max(0, bottom - gap);
			}
		}

		view.SetPadding(view.PaddingLeft, view.PaddingTop, view.PaddingRight, (int)bottom);
		return bottom > 0;
	}

	internal static double GetSafeAreaForEdge(SafeAreaRegions safeAreaRegion, double originalSafeArea, int edge, bool isKeyboardShowing, SafeAreaPadding keyBoardInsets)
	{
		// Edge-to-edge content - no safe area padding
		if (safeAreaRegion == SafeAreaRegions.None)
		{
			return 0;
		}

		// Handle SoftInput specifically - only apply keyboard insets for bottom edge when keyboard is showing
		if (edge == 3)
		{
			if (SafeAreaEdges.IsOnlySoftInput(safeAreaRegion))
			{
				// SoftInput only applies padding when keyboard is showing
				return isKeyboardShowing ? keyBoardInsets.Bottom : 0;
			}

			if (isKeyboardShowing)
			{
				// Return keyboard insets for any region that includes SoftInput
				if (SafeAreaEdges.IsSoftInput(safeAreaRegion))
					return keyBoardInsets.Bottom;
			}
		}

		// All other regions respect safe area in some form
		// This includes:
		// - Default: Platform default behavior
		// - All: Obey all safe area insets  
		// - Container: Content flows under keyboard but stays out of bars/notch
		// - Any combination of the above flags
		return originalSafeArea;
	}
}
