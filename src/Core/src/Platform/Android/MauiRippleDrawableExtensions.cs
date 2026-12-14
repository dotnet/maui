using System;
using System.Diagnostics.CodeAnalysis;
using Android.Content;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Google.Android.Material.ImageView;
using Microsoft.Maui.Graphics;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform;

static class MauiRippleDrawableExtensions
{
	const int MauiBackgroundDrawableId = 1001;
	const int MauiStrokeDrawableId = 1002;

	// Default corner radius for Material Design 2
	const int DefaultCornerRadiusMaterial2 = 4;

	// Default corner radius for Material Design 3
	const int DefaultCornerRadiusMaterial3 = 20;
	const int DefaultStrokeThicknessWithColor = 1;
	const int DefaultStrokeThicknessNoColor = 0;
	static readonly Color DefaultStrokeColor = Colors.Black;

	// Default obtained from Material source for 28+:
	// https://github.com/material-components/material-components-android/blob/778a9f2a490394906e97881bb29ac491a64c23d7/lib/java/com/google/android/material/resources/res/values-v28/dimens.xml#L29-L34
	// There is a different default for Android 22-27, but we are not using that one:
	// https://github.com/material-components/material-components-android/blob/778a9f2a490394906e97881bb29ac491a64c23d7/lib/java/com/google/android/material/resources/res/values-v21/dimens.xml#L36-L48
	const float DefaultRippleAlpha = 0.24f;
	static readonly Color DefaultRippleColor = Colors.White.WithAlpha(DefaultRippleAlpha);

	internal static bool UpdateMauiRippleDrawableStroke(this AView platformView, IButtonStroke button)
	{
		var (width, radius) = button.GetStrokeMetrics(platformView, false);
		var color = (button.StrokeColor ?? DefaultStrokeColor).ToPlatform();
		if (radius.IsUniform)
		{
			// Update in a single call without exposing drawables or the image view's shape to .NET.
			return PlatformInterop.UpdateMauiRippleStroke(platformView, MauiBackgroundDrawableId, MauiStrokeDrawableId, width, color, radius.TopLeft);
		}

		if (!platformView.TryGetMauiBackground(out _, out _, out var gradientDrawable, out var strokeDrawable, out var maskDrawable))
		{
			return false;
		}

		strokeDrawable.SetStroke(width, button.GetStrokeColor());
		radius.ApplyTo(strokeDrawable);

		// Set the background stroke as well in order to ensure the behavior
		// is the same where the background is inset half the stroke width.
		gradientDrawable.SetStroke(width, AColor.Transparent);

		// The other drawables need to be updated as the stroke is just a layer
		// and the background/mask are separate drawables.
		radius.ApplyTo(gradientDrawable);
		radius.ApplyTo(maskDrawable);

		if (platformView is ShapeableImageView shapeableImageView)
		{
			var maxRadius = Math.Min(platformView.Width, platformView.Height) / 2;

			// Update the ShapeAppearanceModel to match the stroke radius
			// so that the corners are rounded correctly.
			shapeableImageView.ShapeAppearanceModel =
				radius.ClampTo(maxRadius).ApplyTo(shapeableImageView.ShapeAppearanceModel);
		}

		return true;
	}

	internal static void UpdateMauiRippleDrawableBackground<TView>(this TView platformView,
		Paint? background,
		IButtonStroke stroke,
		Func<TView, int?>? getEmptyBackgroundColor = null,
		Func<TView, ColorStateList?>? getDefaultRippleColor = null,
		Action<TView>? beforeSet = null) where TView : AView
	{
		// Solid colors are the common case, so update an existing MAUI background with a single call
		// that does not expose any drawables to .NET and skips the update if nothing changed.
		if (background is SolidPaint { Color: { } solidColor })
		{
			// The native fast path only knows a single radius, so per-corner shapes take the managed path.
			var (solidStrokeWidth, solidRadius) = stroke.GetStrokeMetrics(platformView, false);
			if (solidRadius.IsUniform)
			{
				var argb = solidColor.ToPlatform().ToArgb();
				if (PlatformInterop.UpdateMauiRippleSolidBackground(platformView, MauiBackgroundDrawableId, MauiStrokeDrawableId, argb, solidRadius.TopLeft, solidStrokeWidth))
				{
					return;
				}

				// The view has no MAUI background yet: build the whole ripple in one call
				// instead of creating and configuring each drawable through JNI.
				var rippleColor = getDefaultRippleColor?.Invoke(platformView);
				beforeSet?.Invoke(platformView);
				PlatformInterop.SetMauiRippleSolidBackground(platformView, MauiBackgroundDrawableId, MauiStrokeDrawableId, argb, solidRadius.TopLeft, solidStrokeWidth,
					(stroke.StrokeColor ?? Colors.Black).ToPlatform().ToArgb(), rippleColor, DefaultRippleColor.ToPlatform().ToArgb());
				return;
			}
		}

		// Pass two stops as primitives so recycling a button does not marshal arrays or drawable peers.
		// A stop without a color makes the paint empty, which the general path below handles.
		if (background is LinearGradientPaint { GradientStops: [{ Color: { } firstColor } first, { Color: { } secondColor } second] } gradient)
		{
			var (strokeWidth, cornerRadius) = stroke.GetStrokeMetrics(platformView, false);
			if (first.Offset > second.Offset)
			{
				(first, second) = (second, first);
				(firstColor, secondColor) = (secondColor, firstColor);
			}

			var angle = gradient.GetNearestOrientationAngle();
			if (cornerRadius.IsUniform &&
				PlatformInterop.UpdateMauiRippleLinearBackground(platformView, MauiBackgroundDrawableId, MauiStrokeDrawableId,
				firstColor.ToPlatform().ToArgb(), first.Offset,
				secondColor.ToPlatform().ToArgb(), second.Offset, angle, cornerRadius.TopLeft, strokeWidth))
			{
				return;
			}
		}

		// An empty background leaves a native/default background alone; don't bring its drawables into .NET.
		var isEmpty = background.IsNullOrEmpty();
		if (isEmpty && !PlatformInterop.HasMauiRippleBackground(platformView, MauiBackgroundDrawableId, MauiStrokeDrawableId))
		{
			return;
		}

		// Get the current background
		var recreateRipple = false;
		if (!platformView.TryGetMauiBackground(out var rippleDrawable, out var layerDrawable, out _, out var strokeDrawable, out _))
		{
			// The current background is the default one.

			if (isEmpty)
			{
				// The new background is empty/default, so no need to do anything.
				return;
			}

			// We are going to set a new background, so make a brand new drawable.
			recreateRipple = true;
		}

		var (width, radius) = stroke.GetStrokeMetrics(platformView.Context!, false);

		// The previous background may have had transparency or a gradient which cannot
		// be un-set, so we need an entirely new drawable.
		var backgroundDrawable = new GradientDrawable();
		radius.ApplyTo(backgroundDrawable);
		backgroundDrawable.SetStroke(width, AColor.Transparent);

		if (background is null)
		{
			// The new background is null/empty.

			var defaultColor = getEmptyBackgroundColor?.Invoke(platformView);
			if (defaultColor is null)
			{
				// There does not need to be any background so do nothing.
			}
			else
			{
				// We need to revert back to the "default background".

				// This might be expensive, but only occurs when the background is changed from a non-null
				// value to null while the app is running.

				backgroundDrawable.SetColor(defaultColor.Value);
			}
		}
		else
		{
			// Apply the background to the drawable
			background.ApplyTo(backgroundDrawable, platformView.Width, platformView.Height);
		}

		if (!recreateRipple)
		{
			// The current background is already a "MAUI" background, so we just need
			// to replace the background drawable in the layer drawable.
			//
			// The drawables cannot be null here as we checked in TryGetMauiBackground.
			// If it is null, then recreateRipple is true - meaning this code will not
			// be executing now.

			layerDrawable!.SetDrawableByLayerId(MauiBackgroundDrawableId, backgroundDrawable);
			rippleDrawable!.InvalidateSelf();
		}
		else
		{
			// This is the first time the background was set, so we are creating the
			// whole background from scratch.

			// Create the ripple mask.
			var maskDrawable = new GradientDrawable();
			maskDrawable.SetTint(AColor.White);
			radius.ApplyTo(maskDrawable);

			// Create the stroke layer.
			strokeDrawable = new GradientDrawable();
			radius.ApplyTo(strokeDrawable);
			strokeDrawable.SetStroke(width, stroke.GetStrokeColor());

			// Create the entire drawable structure
			var rippleColor = getDefaultRippleColor?.Invoke(platformView) ?? ColorStateList.ValueOf(DefaultRippleColor.ToPlatform());
			Drawable[] layers;
			rippleDrawable =
				new RippleDrawable(
					rippleColor,
					new InsetDrawable(
						layerDrawable = new LayerDrawable(
							layers = [backgroundDrawable, strokeDrawable]),
						0, 0, 0, 0),
					maskDrawable);

			// Assign IDs so we can find them later
			var idx = Array.IndexOf(layers, backgroundDrawable);
			layerDrawable.SetId(idx, MauiBackgroundDrawableId);
			idx = Array.IndexOf(layers, strokeDrawable);
			layerDrawable.SetId(idx, MauiStrokeDrawableId);

			beforeSet?.Invoke(platformView);

			// Finally, we replace the background and Android will tell us that we are now
			// responsible for everything - which we want.
			platformView.Background = rippleDrawable;
		}
	}

	internal static (int Thickness, ColorStateList Color, PixelCornerRadii Radius) GetStrokeProperties(this IButtonStroke button, Context context, bool defaultButtonLogic)
	{
		var strokeColor = button.StrokeColor ?? DefaultStrokeColor;
		var strokeColorList = ColorStateListExtensions.CreateButton(strokeColor.ToPlatform());
		var (strokeWidthPixels, cornerRadiusPixels) = button.GetStrokeMetrics(context, defaultButtonLogic);

		return (strokeWidthPixels, strokeColorList, cornerRadiusPixels);
	}

	// The stroke color for every state, like the ColorStateList of GetStrokeProperties.
	static AColor GetStrokeColor(this IButtonStroke button) =>
		(button.StrokeColor ?? DefaultStrokeColor).ToPlatform();

	// Avoids allocating a ColorStateList when only the stroke geometry is needed.
	internal static (int Thickness, PixelCornerRadii Radius) GetStrokeMetrics(this IButtonStroke button, Context context, bool defaultButtonLogic)
	{
		var (strokeWidth, cornerRadius) = button.GetStrokeMetricsInDp();
		var radii = new PixelCornerRadii(
			(int)context.ToPixels(cornerRadius.TopLeft),
			(int)context.ToPixels(cornerRadius.TopRight),
			(int)context.ToPixels(cornerRadius.BottomLeft),
			(int)context.ToPixels(cornerRadius.BottomRight));
		return GetStrokeMetricsInPixels((int)context.ToPixels(strokeWidth), radii, defaultButtonLogic);
	}

	// Converts using the view to avoid looking up its Context.
	internal static (int Thickness, PixelCornerRadii Radius) GetStrokeMetrics(this IButtonStroke button, AView view, bool defaultButtonLogic)
	{
		var (strokeWidth, cornerRadius) = button.GetStrokeMetricsInDp();
		var radii = new PixelCornerRadii(
			(int)view.ToPixels(cornerRadius.TopLeft),
			(int)view.ToPixels(cornerRadius.TopRight),
			(int)view.ToPixels(cornerRadius.BottomLeft),
			(int)view.ToPixels(cornerRadius.BottomRight));
		return GetStrokeMetricsInPixels((int)view.ToPixels(strokeWidth), radii, defaultButtonLogic);
	}

	static (double StrokeWidth, CornerRadius CornerRadius) GetStrokeMetricsInDp(this IButtonStroke button)
	{
		var strokeWidth = button.StrokeThickness >= 0 && button.StrokeColor is not null
			? button.StrokeThickness
			: button.StrokeColor is not null
				? DefaultStrokeThicknessWithColor
				: DefaultStrokeThicknessNoColor;

		// Get default corner radius based on Material Design version
		var defaultCornerRadius = RuntimeFeature.IsMaterial3Enabled
					? DefaultCornerRadiusMaterial3
					: DefaultCornerRadiusMaterial2;

		// Each corner that is unset (negative) falls back to the Material default.
		var cornerRadius = button.CornerRadius.WithPlatformDefault(defaultCornerRadius);

		return (strokeWidth, cornerRadius);
	}

	static (int Thickness, PixelCornerRadii Radius) GetStrokeMetricsInPixels(int strokeWidthPixels, PixelCornerRadii cornerRadiusPixels, bool defaultButtonLogic)
	{
		if (!defaultButtonLogic)
		{
			// Perform some "advanced" mathematics to match the default button formatting
			// where the corner radius and stroke width are all intertwined.
			// The GradientDrawable calculates the corners differently. Both ways are wrong
			// since we set the corner radius so it should just start filling the inside of
			// the shape. But, for some reason, if the stroke width gets too thick, then it 
			// all falls apart and forgets how to make corners round. Android is a wonder.

			cornerRadiusPixels = cornerRadiusPixels.Inset(strokeWidthPixels / 2);
		}

		return (strokeWidthPixels, cornerRadiusPixels);
	}

	internal static bool TryGetMauiBackground(
		this AView platformView,
		[NotNullWhen(true)] out RippleDrawable? ripple,
		[NotNullWhen(true)] out LayerDrawable? buttonLayer,
		[NotNullWhen(true)] out GradientDrawable? buttonBackground,
		[NotNullWhen(true)] out GradientDrawable? buttonStroke,
		[NotNullWhen(true)] out GradientDrawable? maskDrawable) =>
		platformView.Background.TryGetMauiBackground(out ripple, out buttonLayer, out buttonBackground, out buttonStroke, out maskDrawable);

	internal static bool TryGetMauiBackground(
		this Drawable? drawable,
		[NotNullWhen(true)] out RippleDrawable? ripple,
		[NotNullWhen(true)] out LayerDrawable? buttonLayer,
		[NotNullWhen(true)] out GradientDrawable? buttonBackground,
		[NotNullWhen(true)] out GradientDrawable? buttonStroke,
		[NotNullWhen(true)] out GradientDrawable? maskDrawable)
	{
		if (drawable is RippleDrawable rippleDrawable &&
			rippleDrawable.NumberOfLayers >= 2 &&
			rippleDrawable.GetDrawable(0) is InsetDrawable insetDrawable &&
			insetDrawable.Drawable is LayerDrawable layerDrawable &&
			layerDrawable.FindDrawableByLayerId(MauiBackgroundDrawableId) is GradientDrawable backgroundGradientDrawable &&
			layerDrawable.FindDrawableByLayerId(MauiStrokeDrawableId) is GradientDrawable strokeGradientDrawable &&
			rippleDrawable.GetDrawable(1) is GradientDrawable materialShapeDrawable)
		{
			ripple = rippleDrawable;
			buttonLayer = layerDrawable;
			buttonBackground = backgroundGradientDrawable;
			buttonStroke = strokeGradientDrawable;
			maskDrawable = materialShapeDrawable;

			return true;
		}

		ripple = null;
		buttonLayer = null;
		buttonBackground = null;
		buttonStroke = null;
		maskDrawable = null;

		return false;
	}
}
