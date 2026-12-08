using System;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Graphics.Platform;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public static class SliderExtensions
	{
		public static void UpdateMinimum(this UISlider uiSlider, ISlider slider)
		{
			bool stepped = SliderSteps.TryCreate(slider, out _);
			uiSlider.MinValue = stepped ? 0f : (float)slider.Minimum;
			if (stepped)
				uiSlider.UpdateValue(slider);
		}

		public static void UpdateMaximum(this UISlider uiSlider, ISlider slider)
		{
			bool stepped = SliderSteps.TryCreate(slider, out _);
			uiSlider.MaxValue = stepped ? 1f : (float)slider.Maximum;
			if (stepped)
				uiSlider.UpdateValue(slider);
		}

		public static void UpdateValue(this UISlider uiSlider, ISlider slider)
		{
			float value = SliderSteps.TryCreate(slider, out var steps) ? (float)steps.Position(slider.Value) : (float)slider.Value;
			if (value != uiSlider.Value)
			{
				uiSlider.Value = value;
			}
		}

		public static void UpdateMinimumTrackColor(this UISlider uiSlider, ISlider slider)
		{
			if (slider.MinimumTrackColor is not null)
			{
				uiSlider.MinimumTrackTintColor = slider.MinimumTrackColor.ToPlatform();
			}
		}

		public static void UpdateMaximumTrackColor(this UISlider uiSlider, ISlider slider)
		{
			if (slider.MaximumTrackColor is not null)
			{
				uiSlider.MaximumTrackTintColor = slider.MaximumTrackColor.ToPlatform();
			}
		}

		public static void UpdateThumbColor(this UISlider uiSlider, ISlider slider)
		{
			if (slider.ThumbImageSource is not null && slider.Handler is not null)
			{
				var provider = slider.Handler.GetRequiredService<IImageSourceServiceProvider>();
				uiSlider.UpdateThumbImageSourceAsync(slider, provider).FireAndForget();
			}
			else if (slider.ThumbColor is not null)
			{
				uiSlider.ThumbTintColor = slider.ThumbColor.ToPlatform();
			}
		}

		public static async Task UpdateThumbImageSourceAsync(this UISlider uiSlider, ISlider slider, IImageSourceServiceProvider provider)
		{
			var thumbImageSource = slider.ThumbImageSource;
			if (thumbImageSource is not null)
			{
				// Clear the thumb color if we have a thumb image, so that slider doesn't clear image when sliding
				uiSlider.ThumbTintColor = null;
				var service = provider.GetRequiredImageSourceService(thumbImageSource);
				var scale = uiSlider.GetDisplayDensity();
				var result = await service.GetImageAsync(thumbImageSource, scale);
				var thumbImageSize = result?.Value?.Size ?? CGSize.Empty;
				var defaultThumbSize = CalculateDefaultThumbSize(uiSlider);

				UIImage? thumbImage;
				if (thumbImageSize.IsEmpty || defaultThumbSize.IsEmpty)
				{
					thumbImage = result?.Value;
				}
				else
				{
					// Resize the image if the size is valid
					thumbImage = result?.Value?.ResizeImageSource(defaultThumbSize.Width, defaultThumbSize.Height, thumbImageSize);
				}

				if (thumbImage is not null && slider.ThumbColor is not null)
				{
					thumbImage = thumbImage.ApplyTintColor(slider.ThumbColor.ToPlatform());
				}

				uiSlider.SetThumbImage(thumbImage, UIControlState.Normal);
			}
			else
			{
				uiSlider.SetThumbImage(null, UIControlState.Normal);
				uiSlider.UpdateThumbColor(slider);
			}

			// On iOS 26+, SetThumbImage() no longer triggers a layout pass that recalculates
			// the thumb position at runtime. Explicitly call SetNeedsLayout() to restore this.
			if (OperatingSystem.IsIOSVersionAtLeast(26))
			{
				uiSlider.SetNeedsLayout();
			}
		}

		static CGSize CalculateDefaultThumbSize(UISlider uiSlider)
		{
			if (uiSlider.Bounds.IsEmpty)
			{
				var thumbDiameter = uiSlider.IntrinsicContentSize.Height;
				if (thumbDiameter > 0)
				{
					return new CGSize(thumbDiameter, thumbDiameter);
				}
			}

			var trackRect = uiSlider.TrackRectForBounds(uiSlider.Bounds);
			var thumbRect = uiSlider.ThumbRectForBounds(uiSlider.Bounds, trackRect, 0);
			return thumbRect.Size;
		}
	}
}
