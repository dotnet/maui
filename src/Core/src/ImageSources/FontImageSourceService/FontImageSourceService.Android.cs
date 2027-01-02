#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Widget;
using Microsoft.Extensions.Logging;
using AColor = Android.Graphics.Color;

namespace Microsoft.Maui
{
	public partial class FontImageSourceService
	{
		// Glyphs are drawn synchronously and shown in the view directly, so a load leaves nothing to release.
		static readonly Task<IImageSourceServiceResult?> s_shownInView =
			Task.FromResult<IImageSourceServiceResult?>(new ShownInViewResult());

		static readonly Task<IImageSourceServiceResult?> s_noResult =
			Task.FromResult<IImageSourceServiceResult?>(null);

		public override Task<IImageSourceServiceResult?> LoadDrawableAsync(IImageSource imageSource, ImageView imageView, CancellationToken cancellationToken = default)
		{
			var fontImageSource = (IFontImageSource)imageSource;
			if (!fontImageSource.IsEmpty)
			{
				var (color, textSize, typeface) = GetGlyphStyle(fontImageSource, imageView.Context);

				try
				{
					return PlatformInterop.SetImageFromFont(imageView, color, fontImageSource.Glyph, typeface, textSize)
						? s_shownInView
						: s_noResult;
				}
				catch (Exception ex)
				{
					Logger?.LogWarning(ex, "Unable to generate font image '{Glyph}'.", fontImageSource.Glyph);
					throw;
				}
			}
			return s_noResult;
		}

		public override Task<IImageSourceServiceResult<Drawable>?> GetDrawableAsync(IImageSource imageSource, Context context, CancellationToken cancellationToken = default)
		{
			var fontImageSource = (IFontImageSource)imageSource;
			if (!fontImageSource.IsEmpty)
			{
				var (color, textSize, typeface) = GetGlyphStyle(fontImageSource, context);

				try
				{
					var drawable = PlatformInterop.GetImageFromFont(context, color, fontImageSource.Glyph, typeface, textSize);
					return Task.FromResult<IImageSourceServiceResult<Drawable>?>(
						drawable is null ? null : new ImageSourceServiceResult(drawable));
				}
				catch (Exception ex)
				{
					Logger?.LogWarning(ex, "Unable to generate font image '{Glyph}'.", fontImageSource.Glyph);
					throw;
				}
			}
			return Task.FromResult<IImageSourceServiceResult<Drawable>?>(null);
		}

		(AColor Color, float TextSize, Typeface? Typeface) GetGlyphStyle(IFontImageSource fontImageSource, Context? context)
		{
			var size = FontManager.GetFontSize(fontImageSource.Font);
			var unit = fontImageSource.Font.AutoScalingEnabled ? ComplexUnitType.Sp : ComplexUnitType.Dip;
			var textSize = TypedValue.ApplyDimension(unit, size.Value, context?.Resources?.DisplayMetrics);
			var typeface = FontManager.GetTypeface(fontImageSource.Font);
			var color = (fontImageSource.Color ?? Graphics.Colors.White).ToPlatform();
			return (color, textSize, typeface);
		}

		sealed class ShownInViewResult : IImageSourceServiceResult
		{
			public bool IsResolutionDependent => false;

			public bool IsDisposed => false;

			public void Dispose()
			{
			}
		}
	}
}
