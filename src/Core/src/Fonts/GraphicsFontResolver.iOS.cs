#nullable enable
using System;

namespace Microsoft.Maui
{
	static partial class GraphicsFontResolver
	{
		internal const string UseNativeAppleFontNamesSwitch = "Microsoft.Maui.Graphics.UseNativeAppleFontNames";

		static partial void InstallPlatformResolver(IFontRegistrar fontRegistrar, Lazy<IFontManager?> fontManager)
		{
			if (AppContext.TryGetSwitch(UseNativeAppleFontNamesSwitch, out var useNativeNames) && useNativeNames)
			{
				Graphics.Platform.FontExtensions.FontNameResolver = null;
				return;
			}

			Graphics.Platform.FontExtensions.FontNameResolver = name =>
				fontRegistrar.GetFont(name) is not null && fontManager.Value is IFontManager manager
					? manager.GetFont(Font.OfSize(name, 0, enableScaling: false)).Name
					: null;
		}
	}
}
