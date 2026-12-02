#nullable enable
using System;

namespace Microsoft.Maui
{
	static partial class GraphicsFontResolver
	{
		static partial void InstallPlatformResolver(IFontRegistrar fontRegistrar, Lazy<IFontManager?> fontManager) =>
			Graphics.Platform.FontExtensions.FontFamilyResolver = name =>
				fontRegistrar.GetFont(name) is not null && fontManager.Value is IFontManager manager
					? FontImageSourceService.GetWin2DFontSource(manager.GetFontFamily(Font.OfSize(name, 0, enableScaling: false)).Source)
					: null;
	}
}
