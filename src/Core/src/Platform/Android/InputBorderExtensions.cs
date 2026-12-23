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
					platformView.RemoveInputBorder(current);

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

				platformView.SetBackgroundKeepingPadding(current);

				if (previous is MauiDrawable or MauiLayerDrawable)
					previous.Dispose();
			}

			var stroke = border.GetStroke() ?? new SolidPaint(GetDefaultStrokeColor(platformView));

			current.SetBackground(view.Background.IsNullOrEmpty() ? new SolidPaint(Colors.Transparent) : view.Background);
			current.SetBorderShape(new InputBorderShape(border.GetEffectiveCornerRadius(0)));
			current.SetBorderBrush(stroke);
			current.SetBorderWidth(border.GetEffectiveStrokeThickness());

			return true;
		}

		static void RemoveInputBorder(this EditText platformView, MauiInputBorderDrawable drawable)
		{
			var padLeft = platformView.PaddingLeft;
			var padTop = platformView.PaddingTop;
			var padRight = platformView.PaddingRight;
			var padBottom = platformView.PaddingBottom;

			// Going through the resource id (rather than a Drawable) lets AppCompat re-apply its
			// internal colorControlNormal/colorControlActivated tint to the restored underline.
			platformView.SetBackgroundResource(Resource.Drawable.abc_edit_text_material);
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

			public override void SetTintList(ColorStateList? tint)
			{
			}

			public override void SetColorFilter(global::Android.Graphics.ColorFilter? colorFilter)
			{
			}
		}
	}
}
