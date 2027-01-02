using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Widget;
using AndroidX.AppCompat.Graphics.Drawable;
using Google.Android.Material.Slider;

namespace Microsoft.Maui.Platform
{
	public static class SliderExtensions
	{
		public const double PlatformMaxValue = int.MaxValue;

		//Material 2 design spec - https://m2.material.io/components/sliders/android#discrete-slider
		//Additional info - https://github.com/material-components/material-components-android/blob/60b0325b39741784fca4d7aba079b65453bc7c66/lib/java/com/google/android/material/slider/res/values/dimens.xml#L27
		// Thumb diameter per Material Design spec: https://m2.material.io/components/sliders
		const int ThumbDiameterDp = 20;

		// Preserve the native state lists, including disabled colors, for each themed control.
		static readonly ConditionalWeakTable<SeekBar, SeekBarTints> s_seekBarTints = new();
		static readonly ConditionalWeakTable<Slider, MaterialTints> s_materialTints = new();

		sealed class SeekBarTints
		{
			public SeekBarTrackTint? MinimumTrack;
			public SeekBarTrackTint? MaximumTrack;
		}

		readonly struct SeekBarTrackTint(ColorStateList? color)
		{
			public ColorStateList? Color { get; } = color;
		}

		sealed class MaterialTints(Slider slider)
		{
			public ColorStateList MinimumTrack { get; } = slider.TrackActiveTintList;
			public ColorStateList MaximumTrack { get; } = slider.TrackInactiveTintList;
			public ColorStateList Thumb { get; } = slider.ThumbTintList;
		}


		public static void UpdateMinimum(this SeekBar seekBar, ISlider slider) => UpdateValue(seekBar, slider);

		public static void UpdateMinimum(this Slider mSlider, ISlider slider)
		{
			UpdateRange(mSlider, slider);
		}

		public static void UpdateMaximum(this SeekBar seekBar, ISlider slider) => UpdateValue(seekBar, slider);

		public static void UpdateMaximum(this Slider mSlider, ISlider slider)
		{
			UpdateRange(mSlider, slider);
		}

		static void UpdateRange(Slider mSlider, ISlider slider)
		{
			// Material validates the bounds during layout and requires a strictly positive range.
			var minimum = (float)slider.Minimum;
			mSlider.ValueFrom = minimum;
			mSlider.ValueTo = MathF.Max((float)slider.Maximum, MathF.BitIncrement(minimum));
			mSlider.UpdateValue(slider);
		}

		public static void UpdateValue(this SeekBar seekBar, ISlider slider)
		{
			var min = slider.Minimum;
			var max = slider.Maximum;
			var value = slider.Value;

			seekBar.Progress = (int)((value - min) / (max - min) * PlatformMaxValue);
		}

		public static void UpdateValue(this Slider mSlider, ISlider slider)
		{
			var value = slider.Maximum <= slider.Minimum ? (float)slider.Minimum : (float)slider.Value;
			if (value != mSlider.Value)
			{
				mSlider.Value = value;
			}
		}

		public static void UpdateMinimumTrackColor(this SeekBar seekBar, ISlider slider)
		{
			if (slider.MinimumTrackColor is { } color)
			{
				var defaults = s_seekBarTints.GetValue(seekBar, static _ => new SeekBarTints());
				defaults.MinimumTrack ??= new SeekBarTrackTint(seekBar.ProgressTintList);
				seekBar.ProgressTintList = ColorStateList.ValueOf(color.ToPlatform());
				seekBar.ProgressTintMode = PorterDuff.Mode.SrcIn;
			}
			else if (s_seekBarTints.TryGetValue(seekBar, out var saved) && saved.MinimumTrack is { } tint)
			{
				// Assigning even a null native tint can change the drawable's appearance.
				seekBar.ProgressTintList = tint.Color;
				saved.MinimumTrack = null;
			}
		}

		public static void UpdateMinimumTrackColor(this Slider mSlider, ISlider slider)
		{
			var defaults = s_materialTints.GetValue(mSlider, static view => new MaterialTints(view));
			if (slider.MinimumTrackColor is not null)
			{
				mSlider.TrackActiveTintList = ColorStateList.ValueOf(slider.MinimumTrackColor.ToPlatform());
			}
			else
				mSlider.TrackActiveTintList = defaults.MinimumTrack;
		}

		public static void UpdateMaximumTrackColor(this SeekBar seekBar, ISlider slider)
		{
			if (slider.MaximumTrackColor is { } color)
			{
				var defaults = s_seekBarTints.GetValue(seekBar, static _ => new SeekBarTints());
				defaults.MaximumTrack ??= new SeekBarTrackTint(seekBar.ProgressBackgroundTintList);
				seekBar.ProgressBackgroundTintList = ColorStateList.ValueOf(color.ToPlatform());
				seekBar.ProgressBackgroundTintMode = PorterDuff.Mode.SrcIn;
			}
			else if (s_seekBarTints.TryGetValue(seekBar, out var saved) && saved.MaximumTrack is { } tint)
			{
				seekBar.ProgressBackgroundTintList = tint.Color;
				saved.MaximumTrack = null;
			}
		}

		public static void UpdateMaximumTrackColor(this Slider mSlider, ISlider slider)
		{
			var defaults = s_materialTints.GetValue(mSlider, static view => new MaterialTints(view));
			if (slider.MaximumTrackColor is not null)
			{
				mSlider.TrackInactiveTintList = ColorStateList.ValueOf(slider.MaximumTrackColor.ToPlatform());
			}
			else
				mSlider.TrackInactiveTintList = defaults.MaximumTrack;
		}

		public static void UpdateThumbColor(this SeekBar seekBar, ISlider slider)
		{
			if (slider.ThumbColor is null)
				seekBar.Thumb?.ClearColorFilter();
			else
				seekBar.Thumb?.SetColorFilter(slider.ThumbColor, FilterMode.SrcIn);
		}

		public static void UpdateThumbColor(this Slider mSlider, ISlider slider)
		{
			var defaults = s_materialTints.GetValue(mSlider, static view => new MaterialTints(view));
			if (slider.ThumbImageSource is not null && slider.Handler is not null)
			{
				var provider = slider.Handler.GetRequiredService<IImageSourceServiceProvider>();
				mSlider.UpdateThumbImageSourceAsync(slider, provider)
					.FireAndForget();
			}
			else if (slider.ThumbColor is not null)
			{
				mSlider.ThumbTintList = ColorStateList.ValueOf(slider.ThumbColor.ToPlatform());
			}
			else
				mSlider.ThumbTintList = defaults.Thumb;
		}

		public static async Task UpdateThumbImageSourceAsync(this SeekBar seekBar, ISlider slider, IImageSourceServiceProvider provider)
		{
			var context = seekBar.Context;
			if (context is null)
			{
				return;
			}

			var thumbImageSource = slider.ThumbImageSource;
			if (thumbImageSource is not null)
			{
				var service = provider.GetRequiredImageSourceService(thumbImageSource);
				var result = await service.GetDrawableAsync(thumbImageSource, context);
				var thumbDrawable = result?.Value;

				if (seekBar.IsAlive())
				{
					if (thumbDrawable is not null)
					{
						SetThumbDrawable(seekBar, context, thumbDrawable);
					}
					else
					{
						SetDefaultThumb(seekBar, slider, context);
					}
				}
			}
			else
			{
				SetDefaultThumb(seekBar, slider, context);
			}
		}

		static void SetThumbDrawable(SeekBar seekBar, Context context, Drawable thumbDrawable)
		{
			int thumbSize = (int)context.ToPixels(ThumbDiameterDp);

			if (thumbSize <= 0)
			{
				return;
			}

			using (Bitmap bitmap = Bitmap.CreateBitmap(thumbSize, thumbSize, Bitmap.Config.Argb8888!))
			using (Canvas canvas = new Canvas(bitmap))
			{
				thumbDrawable.SetBounds(0, 0, thumbSize, thumbSize);
				thumbDrawable.Draw(canvas);

				using (BitmapDrawable finalDrawable = new BitmapDrawable(context.Resources, bitmap))
				{
					seekBar.SetThumb(finalDrawable);
				}
			}
		}

		static void SetDefaultThumb(SeekBar seekBar, ISlider slider, Context context)
		{
			seekBar.SetThumb(context.GetDrawable(Resource.Drawable.abc_seekbar_thumb_material));

			if (slider.ThumbColor is null && context.Theme is not null)
			{
				using var value = new TypedValue();
				if (context.Theme.ResolveAttribute(global::Android.Resource.Attribute.ColorAccent, value, true))
				{
					seekBar.Thumb?.SetColorFilter(new Color(value.Data), FilterMode.SrcIn);
				}
			}
			else
			{
				seekBar.UpdateThumbColor(slider);
			}
		}

		public static async Task UpdateThumbImageSourceAsync(this Slider mSlider, ISlider slider, IImageSourceServiceProvider provider)
		{
			var context = mSlider.Context;

			if (context is null)
			{
				return;
			}

			var thumbImageSource = slider.ThumbImageSource;

			if (thumbImageSource is not null)
			{
				var service = provider.GetRequiredImageSourceService(thumbImageSource);
				var result = await service.GetDrawableAsync(thumbImageSource, context);

				var thumbDrawable = result?.Value;

				if (mSlider.IsAlive() && thumbDrawable is not null)
				{
					if (thumbDrawable is DrawableWrapperCompat { Drawable: BitmapDrawable { Bitmap: { } sourceBitmap } })
					{
						// Material clones the drawable via constant state. Give it pixels that outlive Glide's request.
						using var sourceResult = result;
						using var bitmap = sourceBitmap.Copy(Bitmap.Config.Argb8888!, false)
							?? throw new InvalidOperationException("Unable to copy the slider thumb bitmap.");
						using var ownedDrawable = new BitmapDrawable(context.Resources, bitmap);
						SetCustomThumbDrawable(mSlider, slider, ownedDrawable);
					}
					else
					{
						SetCustomThumbDrawable(mSlider, slider, thumbDrawable);
					}
				}
			}
		}

		static void SetCustomThumbDrawable(Slider platformSlider, ISlider slider, Drawable drawable)
		{
			if (slider.ThumbColor is not null)
			{
				drawable = drawable.Mutate();
				drawable.SetColorFilter(slider.ThumbColor.ToPlatform(), FilterMode.SrcIn);
			}

			platformSlider.SetCustomThumbDrawable(drawable);
		}
	}
}
