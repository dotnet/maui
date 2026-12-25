using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Widget;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Draws the <see cref="IInputBorder"/> border of the EditText based controls
	/// (Entry, Editor, Picker, DatePicker and TimePicker) in place of the AppCompat underline background.
	/// </summary>
	internal static class InputBorderExtensions
	{
		// The underline background only insets the text by a few dp, which puts it against the side of a
		// drawn box, so a custom border adds this much space (plus the stroke) on the left and right.
		const double HorizontalTextSpacing = 8d;

		/// <summary>
		/// Returns <see langword="true"/> when the view currently shows a MAUI drawn input border.
		/// </summary>
		internal static bool HasInputBorder(this EditText platformView) =>
			platformView.Background is MauiInputBorderDrawable;

		/// <summary>
		/// Applies (or removes) the custom border and the view's background.
		/// </summary>
		/// <returns>
		/// <see langword="true"/> when a custom border is active and the background has been applied with it;
		/// <see langword="false"/> when no border member is set, in which case the caller applies the background
		/// the usual way. Any MAUI border drawable has been removed by then.
		/// </returns>
		internal static bool UpdateInputBorder(this EditText platformView, IView view)
		{
			var context = platformView.Context;

			if (context is null)
				return false;

			var current = platformView.Background as MauiInputBorderDrawable;

			if (view is not IInputBorder border || !border.HasCustomBorder())
			{
				if (current is not null)
				{
					platformView.RemoveInputBorder(current);
					view.InvalidateMeasure();
				}

				return false;
			}

			if (current is null)
			{
				current = new MauiInputBorderDrawable(context);

				// The native drawable leaves these unset (a null join crashes Paint.setStrokeJoin when drawing),
				// so give the border the same solid-line defaults Border uses.
				current.SetBorderLineJoin(LineJoin.Round);
				current.SetBorderLineCap(LineCap.Butt);
				current.SetBorderMiterLimit(10);

				var previous = platformView.Background;

				current.OriginalPadding = (platformView.PaddingLeft, platformView.PaddingTop, platformView.PaddingRight, platformView.PaddingBottom);

				// A MAUI background is rebuilt by UpdateBackground once the border is removed, so it is disposed here
				// and the default "line" restored later. Anything else (no background, the theme's drawable or one set
				// in platform code) is kept and put back as it was; the view, not the border, owns it.
				if (previous is MauiDrawable or MauiLayerDrawable)
				{
					current.ReplacedBackground = ReplacedBackground.Maui;
				}
				else
				{
					current.ReplacedBackground = previous is null ? ReplacedBackground.None : ReplacedBackground.Native;
					current.OriginalBackground = previous;
				}

				platformView.SetBackgroundKeepingPadding(current);

				if (current.ReplacedBackground == ReplacedBackground.Maui)
					previous?.Dispose();
			}

			var stroke = border.GetDrawableStroke();
			if (stroke is RadialGradientPaint radial)
			{
				var radius = (float)radial.Radius;
				// A collapsed clamped gradient is its end color; Android requires a positive radius.
				if (!float.IsFinite(radius) || radius <= 0)
					stroke = new SolidPaint(radial.EndColor);
			}

			current.SetBackground(view.Background.IsNullOrEmpty() ? new SolidPaint(Colors.Transparent) : view.Background);
			current.SetBorderShape(new InputBorderShape(border.GetEffectiveCornerRadius(0)));
			current.SetBorderBrush(stroke ?? new SolidPaint(GetDefaultStrokeColor(platformView)));
			var thickness = border.GetEffectiveStrokeThickness();
			current.SetBorderWidth(thickness);

			if (platformView.UpdateInputBorderPadding(current, thickness))
				view.InvalidateMeasure();

			return true;
		}

		// Keeps the text clear of the stroke, measured from the padding the view had before the border.
		// Returns true when the padding changed, so the view needs measuring again.
		static bool UpdateInputBorderPadding(this EditText platformView, MauiInputBorderDrawable drawable, double thickness)
		{
			var (left, top, right, bottom) = drawable.OriginalPadding;
			var horizontal = (int)platformView.ToPixels(thickness + HorizontalTextSpacing);
			var vertical = (int)platformView.ToPixels(thickness);

			left += horizontal;
			top += vertical;
			right += horizontal;
			bottom += vertical;

			var changed = platformView.PaddingLeft != left || platformView.PaddingTop != top
				|| platformView.PaddingRight != right || platformView.PaddingBottom != bottom;

			if (changed)
				platformView.SetPadding(left, top, right, bottom);

			return changed;
		}

		static void RemoveInputBorder(this EditText platformView, MauiInputBorderDrawable drawable)
		{
			var (padLeft, padTop, padRight, padBottom) = drawable.OriginalPadding;

			var original = drawable.OriginalBackground;
			drawable.OriginalBackground = null;

			if (drawable.ReplacedBackground == ReplacedBackground.None)
			{
				platformView.Background = null;
			}
			else if (drawable.ReplacedBackground == ReplacedBackground.Native && original is not null && !original.IsDisposed())
			{
				platformView.Background = original;
			}
			else
			{
				// A MAUI background was replaced: UpdateBackground layers the background over the default "line" again.
				// Going through the resource id (rather than a Drawable) lets AppCompat re-apply its
				// internal colorControlNormal/colorControlActivated tint to the restored underline.
				platformView.SetBackgroundResource(Resource.Drawable.abc_edit_text_material);
			}

			platformView.SetPadding(padLeft, padTop, padRight, padBottom);

			drawable.Dispose();
		}

		static Color GetDefaultStrokeColor(EditText platformView)
		{
			var context = platformView.Context;
			var color = context?.GetThemeAttrColor(Resource.Attribute.colorControlNormal) ?? 0;

			return color == 0
				? Colors.Gray
				: new global::Android.Graphics.Color(color).ToColor();
		}

		/// <summary>
		/// Sets the background and re-applies the current padding, because Android resets the
		/// padding to the drawable's padding whenever the background changes.
		/// </summary>
		internal static void SetBackgroundKeepingPadding(this EditText platformView, Drawable? background)
		{
			var padLeft = platformView.PaddingLeft;
			var padTop = platformView.PaddingTop;
			var padRight = platformView.PaddingRight;
			var padBottom = platformView.PaddingBottom;

			platformView.Background = background;

			platformView.SetPadding(padLeft, padTop, padRight, padBottom);
		}

		internal enum ReplacedBackground
		{
			/// <summary>The view had no background.</summary>
			None,

			/// <summary>The view had a background MAUI did not create: the theme's or one set in platform code.</summary>
			Native,

			/// <summary>The view had a MAUI background, which is rebuilt over the default "line".</summary>
			Maui,
		}

		/// <summary>The drawable used for a MAUI drawn input border.</summary>
		/// <remarks>
		/// AppCompat applies the view's background tint (android:backgroundTint / app:backgroundTint in a theme)
		/// to whatever background drawable is set, which would paint over the stroke and the background.
		/// The border paints its own colors, so tints and color filters are ignored.
		/// The cursor and selection handle tints are not affected: they are not background tints.
		/// </remarks>
		internal sealed class MauiInputBorderDrawable : MauiDrawable
		{
			public MauiInputBorderDrawable(global::Android.Content.Context context) : base(context)
			{
			}

			/// <summary>The view's padding before the border was applied, restored when it is removed.</summary>
			public (int Left, int Top, int Right, int Bottom) OriginalPadding { get; set; }

			/// <summary>What kind of background the border replaced.</summary>
			public ReplacedBackground ReplacedBackground { get; set; }

			/// <summary>The non-MAUI background the border replaced, restored when it is removed.</summary>
			public Drawable? OriginalBackground { get; set; }

			public override void SetTintList(ColorStateList? tint)
			{
			}

			public override void SetColorFilter(global::Android.Graphics.ColorFilter? colorFilter)
			{
			}
		}
	}
}
