#nullable enable
using System;
using GraphicsFontStyleType = Microsoft.Maui.Graphics.FontStyleType;
using GraphicsIFont = Microsoft.Maui.Graphics.IFont;

namespace Microsoft.Maui
{
	/// <summary>
	/// Lets <see cref="Microsoft.Maui.Graphics.ICanvas"/> use fonts registered through <c>ConfigureFonts</c>.
	/// </summary>
	/// <remarks>
	/// Microsoft.Maui.Graphics sits below this assembly and cannot see <see cref="IFontRegistrar"/>, so on its
	/// own it resolves font names only against platform fonts and app assets. Only registered names are
	/// routed through <see cref="IFontManager"/>; anything else keeps resolving the way Graphics always has.
	/// </remarks>
	static class GraphicsFontResolver
	{
		public static void Install(IFontRegistrar fontRegistrar, IFontManager fontManager) =>
			Install(fontRegistrar, () => fontManager);

		// The font manager is resolved on first use so registering fonts does not create it at startup.
		public static void Install(IFontRegistrar fontRegistrar, Func<IFontManager?> getFontManager)
		{
			var fontManager = new Lazy<IFontManager?>(getFontManager);

#if ANDROID
			Graphics.Platform.FontExtensions.TypefaceResolver = font =>
				fontRegistrar.GetFont(font.Name) is not null && fontManager.Value is IFontManager manager
					? manager.GetTypeface(ToFont(font))
					: null;
#elif IOS || MACCATALYST
			Graphics.Platform.FontExtensions.FontNameResolver = name =>
				fontRegistrar.GetFont(name) is not null && fontManager.Value is IFontManager manager
					? manager.GetFont(Font.OfSize(name, 0, enableScaling: false)).Name
					: null;
#elif WINDOWS
			Graphics.Platform.FontExtensions.FontFamilyResolver = name =>
				fontRegistrar.GetFont(name) is not null && fontManager.Value is IFontManager manager
					? manager.GetFontFamily(Font.OfSize(name, 0, enableScaling: false)).Source
					: null;
#endif
		}

		internal static Font ToFont(GraphicsIFont font)
		{
			var weight = font.Weight > 0 ? (FontWeight)font.Weight : FontWeight.Regular;

			var slant = font.StyleType switch
			{
				GraphicsFontStyleType.Italic => FontSlant.Italic,
				GraphicsFontStyleType.Oblique => FontSlant.Oblique,
				_ => FontSlant.Default,
			};

			return Font.OfSize(font.Name, 0, weight, slant, enableScaling: false);
		}
	}
}
