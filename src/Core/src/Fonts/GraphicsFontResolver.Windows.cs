#nullable enable
using System;

namespace Microsoft.Maui
{
	static partial class GraphicsFontResolver
	{
		internal const string UseNativeWindowsFontNamesSwitch = "Microsoft.Maui.Graphics.UseNativeWindowsFontNames";

		static partial void InstallPlatformResolver(IFontRegistrar fontRegistrar, Lazy<IFontManager?> fontManager)
		{
			if (AppContext.TryGetSwitch(UseNativeWindowsFontNamesSwitch, out var useNativeNames) && useNativeNames)
			{
				Graphics.Platform.FontExtensions.FontFamilyResolver = null;
				return;
			}

			Graphics.Platform.FontExtensions.FontFamilyResolver = name =>
				fontRegistrar.GetFont(name) is not null && fontManager.Value is IFontManager manager
					? FontImageSourceService.GetWin2DFontSource(manager.GetFontFamily(Font.OfSize(name, 0, enableScaling: false)).Source)
					: null;
		}
	}
}
