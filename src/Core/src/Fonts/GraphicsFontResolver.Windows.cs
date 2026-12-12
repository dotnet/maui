#nullable enable
using System;
using System.Collections.Concurrent;

namespace Microsoft.Maui
{
	static partial class GraphicsFontResolver
	{
		internal const string UseNativeWindowsFontNamesSwitch = "Microsoft.Maui.Graphics.UseNativeWindowsFontNames";

		static partial void InstallPlatformResolver(IFontRegistrar fontRegistrar, Lazy<IFontManager?> fontManager, AppLifetime? lifetime)
		{
			var resolver = AppContext.TryGetSwitch(UseNativeWindowsFontNamesSwitch, out var useNativeNames) && useNativeNames
				? null
				: CreateFontFamilyResolver(fontRegistrar, fontManager, FontImageSourceService.GetWin2DFontSource);
			SetResolver(() => Graphics.Platform.FontExtensions.FontFamilyResolver,
				value => Graphics.Platform.FontExtensions.FontFamilyResolver = value, resolver, lifetime);
		}

		internal static Func<string, string?> CreateFontFamilyResolver(
			IFontRegistrar fontRegistrar, Lazy<IFontManager?> fontManager, Func<string, string> normalizeSource)
		{
			var normalizedSources = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
			return name =>
				fontRegistrar.GetFont(name) is not null && fontManager.Value is IFontManager manager
					? normalizedSources.GetOrAdd(
						manager.GetFontFamily(Font.OfSize(name, 0, enableScaling: false)).Source,
						normalizeSource)
					: null;
		}
	}
}
