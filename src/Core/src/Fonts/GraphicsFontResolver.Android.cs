#nullable enable
using System;
using GraphicsFontStyleType = Microsoft.Maui.Graphics.FontStyleType;
using GraphicsIFont = Microsoft.Maui.Graphics.IFont;

namespace Microsoft.Maui
{
	static partial class GraphicsFontResolver
	{
		internal const string UseNativeAndroidFontNamesSwitch = "Microsoft.Maui.Graphics.UseNativeAndroidFontNames";

		static partial void InstallPlatformResolver(IFontRegistrar fontRegistrar, Lazy<IFontManager?> fontManager, AppLifetime? lifetime)
		{
			Func<GraphicsIFont, global::Android.Graphics.Typeface?>? resolver = null;
			if (!AppContext.TryGetSwitch(UseNativeAndroidFontNamesSwitch, out var useNativeNames) || !useNativeNames)
				resolver = font =>
					fontRegistrar.GetFont(font.Name) is not null && fontManager.Value is IFontManager manager
						? manager.GetTypeface(ToFont(font))
						: null;

			SetResolver(() => Graphics.Platform.FontExtensions.TypefaceResolver,
				value => Graphics.Platform.FontExtensions.TypefaceResolver = value, resolver, lifetime);
		}

		internal static Font ToFont(GraphicsIFont font)
		{
			var weight = font.Weight > 0 ? (FontWeight)Math.Min(font.Weight, 1000) : FontWeight.Regular;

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
