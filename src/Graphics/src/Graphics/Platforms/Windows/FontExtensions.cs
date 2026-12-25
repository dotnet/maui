using Microsoft.Graphics.Canvas.Text;
using Windows.UI.Text;
using System;
#if NETFX_CORE
using Windows.UI.Xaml.Media;
#else
using Microsoft.UI.Xaml.Media;
#endif

#if MAUI_GRAPHICS_WIN2D
namespace Microsoft.Maui.Graphics.Win2D
#else
namespace Microsoft.Maui.Graphics.Platform
#endif
{
	internal static class FontExtensions
	{
#if !MAUI_GRAPHICS_WIN2D
		/// <summary>
		/// Set by Microsoft.Maui so fonts registered through ConfigureFonts resolve here too.
		/// Maps a font name to a font family Win2D can load, such as "ms-appx:///Fonts/MyFont.ttf#My Font".
		/// </summary>
		internal static Func<string, string> FontFamilyResolver { get; set; }

		internal static string ResolveFontFamily(string name)
			=> string.IsNullOrEmpty(name)
				? name
				: FontFamilyResolver?.Invoke(name) ?? name;
#endif

		public static FontStyle ToFontStyle(this FontStyleType fontStyleType)
			=> fontStyleType switch
			{
				FontStyleType.Italic => FontStyle.Italic,
				FontStyleType.Oblique => FontStyle.Oblique,
				FontStyleType.Normal => FontStyle.Normal,
				_ => FontStyle.Normal
			};

		public static CanvasTextFormat ToCanvasTextFormat(this IFont font, float size)
			=> new CanvasTextFormat
			{
				FontFamily = global::Microsoft.Maui.Graphics.Platform.FontExtensions.ResolveFontFamily(font?.Name) ?? FontFamily.XamlAutoFontFamily.Source,
				FontSize = size,
				// Ensure font weight stays within the valid range (1–999) to avoid runtime errors
				FontWeight = new FontWeight { Weight = (ushort)Math.Clamp(font?.Weight ?? FontWeights.Regular, 1, 999) },
				FontStyle = (font?.StyleType ?? FontStyleType.Normal).ToFontStyle()
			};
	}
}
