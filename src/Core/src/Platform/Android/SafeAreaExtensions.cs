using System;
using Android.Content;
using Android.Runtime;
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
		var layout = crossPlatformLayout;
		var safeAreaView2 = GetSafeAreaView2(layout);
		var safeAreaElement = GetSafeAreaElement(layout);
		var margins = (safeAreaView2 as IView)?.Margin ?? (safeAreaElement as IView)?.Margin ?? Thickness.Zero;

		if (safeAreaView2 is not null || safeAreaElement is not null)
		{
			var systemBarsType = WindowInsetsCompat.Type.SystemBars();
			var displayCutoutType = WindowInsetsCompat.Type.DisplayCutout();
			var imeType = WindowInsetsCompat.Type.Ime();
			// Returned wrappers may be shared (e.g. Insets.NONE), so they are not disposed here.
			var systemBarsInsets = windowInsets.GetInsets(systemBarsType);
			var displayCutoutInsets = windowInsets.GetInsets(displayCutoutType);
			var hasSystemBars = systemBarsInsets is not null;
			var hasDisplayCutout = displayCutoutInsets is not null;
			var systemBars = SafeAreaPadding.FromInsets(systemBarsInsets);
			var displayCutout = SafeAreaPadding.FromInsets(displayCutoutInsets);
			var keyboardBottom = windowInsets.GetInsets(imeType)?.Bottom ?? 0;
			var isKeyboardShowing = keyboardBottom != 0;

			// Apply safe area selectively per edge based on SafeAreaRegions
			var left = GetSafeAreaForEdge(GetSafeAreaRegionForEdge(0, layout), Math.Max(systemBars.Left, displayCutout.Left), 0, keyboardBottom);
			var top = GetSafeAreaForEdge(GetSafeAreaRegionForEdge(1, layout), Math.Max(systemBars.Top, displayCutout.Top), 1, keyboardBottom);
			var right = GetSafeAreaForEdge(GetSafeAreaRegionForEdge(2, layout), Math.Max(systemBars.Right, displayCutout.Right), 2, keyboardBottom);
			var bottom = GetSafeAreaForEdge(GetSafeAreaRegionForEdge(3, layout), Math.Max(systemBars.Bottom, displayCutout.Bottom), 3, keyboardBottom);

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

				// Get view's position on screen
				var viewLocation = globalWindowInsetsListener?.GetDispatchViewLocationBuffer() ?? new int[2];
				view.GetLocationOnScreen(viewLocation);
				var viewLeft = viewLocation[0];
				var viewTop = viewLocation[1];
				var viewRight = viewLeft + viewWidth;
				var viewBottom = viewTop + viewHeight;

				// Get actual screen dimensions (including system UI)
				// This must be done BEFORE margin adjustment so we can detect
				// off-screen animation state from raw position values.
				var screenSize = globalWindowInsetsListener is not null
					? globalWindowInsetsListener.GetDispatchScreenSize(context)
					: GetRealScreenSize(context);
				if (screenSize is { } realScreenSize)
				{
					var (screenWidth, screenHeight) = realScreenSize;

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
				using var builder = new WindowInsetsCompat.Builder(windowInsets);

				// Calculate what's left after consumption
				// For system bars and display cutout, only consume what we're using
				if (hasSystemBars)
				{
					var newSystemBarsLeft = left > 0 ? 0 : systemBars.Left;
					var newSystemBarsTop = top > 0 ? 0 : systemBars.Top;
					var newSystemBarsRight = right > 0 ? 0 : systemBars.Right;
					var newSystemBarsBottom = (bottom > 0 || isKeyboardShowing) ? 0 : systemBars.Bottom;

					SetInsets(builder, systemBarsType, newSystemBarsLeft, newSystemBarsTop, newSystemBarsRight, newSystemBarsBottom);
				}

				if (hasDisplayCutout)
				{
					var newCutoutLeft = left > 0 ? 0 : displayCutout.Left;
					var newCutoutTop = top > 0 ? 0 : displayCutout.Top;
					var newCutoutRight = right > 0 ? 0 : displayCutout.Right;
					var newCutoutBottom = (bottom > 0 || isKeyboardShowing) ? 0 : displayCutout.Bottom;

					SetInsets(builder, displayCutoutType, newCutoutLeft, newCutoutTop, newCutoutRight, newCutoutBottom);
				}

				// For keyboard (IME), only consume if we're handling it
				if (isKeyboardShowing)
				{
					var newImeBottom = (bottom > 0 && bottom >= keyboardBottom) ? 0 : keyboardBottom;
					SetInsets(builder, imeType, 0, 0, 0, newImeBottom);
				}

				newWindowInsets = builder.Build();

				// Apply all insets to content view group
				view.SetPadding(left, top, right, bottom);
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

	// Insets.Of returns the shared Insets.NONE for all-zero values. Keep one peer for it rather
	// than surfacing a wrapper per view, and never dispose it (it may be shared with other code).
	static AndroidX.Core.Graphics.Insets? s_noInsets;

	static void SetInsets(WindowInsetsCompat.Builder builder, int type, int left, int top, int right, int bottom)
	{
		if (left == 0 && top == 0 && right == 0 && bottom == 0)
		{
			if (s_noInsets is null || s_noInsets.Handle == IntPtr.Zero)
			{
				s_noInsets = AndroidX.Core.Graphics.Insets.None;
			}

			builder.SetInsets(type, s_noInsets);
			return;
		}

		using var insets = AndroidX.Core.Graphics.Insets.Of(left, top, right, bottom);
		builder.SetInsets(type, insets);
	}

	internal static (int Width, int Height)? GetRealScreenSize(Context context)
	{
		var size = PlatformInterop.GetContextDisplayRealSize(context);
		if (size == -1L)
			return null;

		// The window service is not a WindowManager: keep the previous JavaCast behaviour (and exception).
		if (size == -2L)
			return GetRealScreenSizeFromWindowService(context);

		return Unpack(size);
	}

	static (int Width, int Height)? GetRealScreenSizeFromWindowService(Context context)
	{
		if (context.GetSystemService(Context.WindowService)?.JavaCast<IWindowManager>()?.DefaultDisplay is not { } display)
			return null;

		return GetRealScreenSize(display);
	}

	internal static (int Width, int Height) GetRealScreenSize(Display display)
	{
		return Unpack(PlatformInterop.GetDisplayRealSize(display));
	}

	static (int Width, int Height) Unpack(long size) => ((int)(size >> 32), (int)(size & 0xffffffffL));

	internal struct AnimatedSoftInputInsets(WindowInsetsCompat insets, int keyboardBottom, bool isImeOpening)
	{
		Context? _metricsContext;
		int? _screenHeight;
		int? _containerBottom;
		int[]? _viewLocation;

		public int GetBottom(SafeAreaRegions region)
		{
			// Only closing animations that include container insets use the resting inset as a floor.
			if (SafeAreaEdges.IsOnlySoftInput(region) || isImeOpening)
				return keyboardBottom;

			_containerBottom ??= insets.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout())?.Bottom ?? 0;
			return Math.Max(_containerBottom.Value, keyboardBottom);
		}

		public int? GetScreenHeight(Context context)
		{
			// Share within this frame, without assuming different contexts use the same display.
			if (!ReferenceEquals(_metricsContext, context))
			{
				_metricsContext = context;
				_screenHeight = GetRealScreenSize(context)?.Height;
			}

			return _screenHeight;
		}

		public int GetViewTop(View view)
		{
			_viewLocation ??= new int[2];
			view.GetLocationOnScreen(_viewLocation);
			return _viewLocation[1];
		}
	}

	internal static bool ApplyAnimatedSoftInputInsetsPx(ref AnimatedSoftInputInsets frame, ICrossPlatformLayout crossPlatformLayout, Context context, View view)
	{
		var bottomRegion = GetSafeAreaRegionForEdge(3, crossPlatformLayout);
		if (!SafeAreaEdges.IsSoftInput(bottomRegion))
		{
			return false;
		}

		var bottom = frame.GetBottom(bottomRegion);

		// Like the settled path, pad only by how far the view reaches into the inset, so a view
		// that ends above the screen bottom (e.g. above bottom tabs) doesn't rise past the keyboard.
		if (bottom > 0 && view.Height is > 0 and var height &&
			frame.GetScreenHeight(context) is { } screenHeight)
		{
			var margins = (GetSafeAreaView2(crossPlatformLayout) as IView)?.Margin ?? (GetSafeAreaElement(crossPlatformLayout) as IView)?.Margin ?? Thickness.Zero;
			var viewBottom = frame.GetViewTop(view) + height + (int)context.ToPixels(margins.Bottom);
			var gap = screenHeight - viewBottom;
			if (gap > 0)
			{
				bottom = Math.Max(0, bottom - gap);
			}
		}

		if (view is MauiContentButton contentButton)
			contentButton.SetAnimatedSafeAreaBottom(bottom);
		else
			view.SetPadding(view.PaddingLeft, view.PaddingTop, view.PaddingRight, bottom);
		return bottom > 0;
	}

	static int GetSafeAreaForEdge(SafeAreaRegions safeAreaRegion, int originalSafeArea, int edge, int keyboardBottom)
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
				return keyboardBottom;
			}

			if (keyboardBottom != 0)
			{
				// Return keyboard insets for any region that includes SoftInput
				if (SafeAreaEdges.IsSoftInput(safeAreaRegion))
					return keyboardBottom;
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
