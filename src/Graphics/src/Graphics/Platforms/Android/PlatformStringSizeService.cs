using System.Threading;
using Android.Graphics;
using Android.Text;

namespace Microsoft.Maui.Graphics.Platform
{
	public class PlatformStringSizeService : IStringSizeService
	{
		// One measuring paint shared by all the services. A thread that finds it taken creates its own.
		static TextPaint s_measuringPaint;

		public SizeF GetStringSize(string value, IFont font, float fontSize)
		{
			if (value == null)
				return new SizeF();

			return GetStringSize(value, font, fontSize, Layout.Alignment.AlignNormal);
		}

		public SizeF GetStringSize(string aString, IFont font, float aFontSize, HorizontalAlignment aHorizontalAlignment, VerticalAlignment aVerticalAlignment)
		{
			if (aString == null)
				return new SizeF();

			Layout.Alignment vAlignment;
			switch (aHorizontalAlignment)
			{
				case HorizontalAlignment.Center:
					vAlignment = Layout.Alignment.AlignCenter;
					break;
				case HorizontalAlignment.Right:
					vAlignment = Layout.Alignment.AlignOpposite;
					break;
				default:
					vAlignment = Layout.Alignment.AlignNormal;
					break;
			}

			return GetStringSize(aString, font, aFontSize, vAlignment);
		}

		static SizeF GetStringSize(string value, IFont font, float fontSize, Layout.Alignment alignment)
		{
			var textPaint = Interlocked.Exchange(ref s_measuringPaint, null) ?? new TextPaint();
			try
			{
				// Only the text size and typeface are ever changed. Resetting also picks up the current locale,
				// which a paint keeps from when it was created.
				textPaint.Reset();
				textPaint.TextSize = fontSize;
				textPaint.SetTypeface(font?.ToTypeface() ?? Typeface.Default);

				using var staticLayout = TextLayoutUtils.CreateLayout(value, textPaint, null, alignment);
				return staticLayout.GetTextSizeAsSizeF(false);
			}
			finally
			{
				if (Interlocked.CompareExchange(ref s_measuringPaint, textPaint, null) is not null)
					textPaint.Dispose();
			}
		}
	}
}
