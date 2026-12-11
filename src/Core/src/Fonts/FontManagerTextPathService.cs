#if ANDROID || IOS || MACCATALYST || WINDOWS
#nullable enable
using System;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
#if IOS || MACCATALYST
using CoreText;
#elif WINDOWS
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Maui.ApplicationModel;
using WFontStyle = Windows.UI.Text.FontStyle;
using WFontWeight = Windows.UI.Text.FontWeight;
#endif

namespace Microsoft.Maui
{
	/// <summary>
	/// An <see cref="ITextPathService"/> that resolves fonts, including <c>ConfigureFonts</c> aliases, with <see cref="IFontManager"/>.
	/// </summary>
	/// <remarks>The service is stateless; font caching is owned by the thread-safe <see cref="IFontManager"/>.</remarks>
	sealed class FontManagerTextPathService : ITextPathService
	{
		readonly IFontManager _fontManager;

		public FontManagerTextPathService(IFontManager fontManager)
		{
			_fontManager = fontManager ?? throw new ArgumentNullException(nameof(fontManager));
		}

		public PathF GetTextPath(string? text, IFont? font, float fontSize, TextPathOrigin origin = TextPathOrigin.TopLeft)
		{
			var line = TextPathText.Prepare(text, fontSize, origin);
			if (line.Length == 0)
				return new PathF();

			// Paths must be deterministic, so accessibility font scaling is disabled.
			var mauiFont = Font.OfSize(font?.Name, fontSize, GetWeight(font), GetSlant(font), enableScaling: false);

#if ANDROID
			// Typefaces are cached and shared by the font manager, so they are not disposed here.
			return PlatformTextPathService.CreateTextPath(line, _fontManager.GetTypeface(mauiFont), fontSize, origin);
#elif IOS || MACCATALYST
			// The UIFont is cached by the font manager. Rebuilding the font from its descriptor keeps system font
			// attributes that a name-based lookup would lose; the new CTFont is owned here.
			var uiFont = _fontManager.GetFont(mauiFont);
			using var uiDescriptor = uiFont.FontDescriptor;
			using var descriptor = new CTFontDescriptor(new CTFontDescriptorAttributes(uiDescriptor.FontAttributes.Dictionary));
			using var ctFont = new CTFont(descriptor, uiFont.PointSize);
			return PlatformTextPathService.CreateTextPath(line, ctFont, origin);
#elif WINDOWS
			using var format = new CanvasTextFormat
			{
				FontFamily = GetFontSource(mauiFont),
				FontSize = fontSize,
				FontWeight = new WFontWeight { Weight = (ushort)mauiFont.Weight },
				FontStyle = mauiFont.Slant switch
				{
					FontSlant.Italic => WFontStyle.Italic,
					FontSlant.Oblique => WFontStyle.Oblique,
					_ => WFontStyle.Normal,
				},
			};
			return PlatformTextPathService.CreateTextPath(line, format, origin);
#endif
		}

		// Graphics weights are arbitrary integers; native font managers expect the standard weight steps.
		static FontWeight GetWeight(IFont? font)
		{
			if (font is null || font.Weight <= 0)
				return FontWeight.Regular;

			var weight = (int)Math.Round(font.Weight / 100.0, MidpointRounding.AwayFromZero) * 100;
			return (FontWeight)Math.Clamp(weight, (int)FontWeight.Thin, (int)FontWeight.Black);
		}

		static FontSlant GetSlant(IFont? font) =>
			font?.StyleType switch
			{
				FontStyleType.Italic => FontSlant.Italic,
				FontStyleType.Oblique => FontSlant.Oblique,
				_ => FontSlant.Default,
			};

#if WINDOWS
		// Mirrors FontImageSourceService: CanvasTextFormat accepts a single family, not a fallback list.
		string GetFontSource(Font font)
		{
			var source = _fontManager.GetFontFamily(font).Source;
			var families = source.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

			if (families.Length > 1)
			{
				source = families[0];
				if (!string.IsNullOrEmpty(font.Family))
				{
					foreach (var family in families)
					{
						if (family.Contains(font.Family, StringComparison.Ordinal))
						{
							source = family;
							break;
						}
					}
				}
			}

			return AppInfoUtils.IsPackagedApp ? source : FontImageSourceService.GetUnpackagedFontSource(source);
		}
#endif
	}
}
#endif
