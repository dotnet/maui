#nullable enable
using System;

namespace Microsoft.Maui
{
	static partial class GraphicsFontResolver
	{
		internal const string UseNativeAppleFontNamesSwitch = "Microsoft.Maui.Graphics.UseNativeAppleFontNames";

		static partial void InstallPlatformResolver(IFontRegistrar fontRegistrar, Lazy<IFontManager?> fontManager, AppLifetime? lifetime)
		{
			Func<string, string?>? resolver = null;
			if (!AppContext.TryGetSwitch(UseNativeAppleFontNamesSwitch, out var useNativeNames) || !useNativeNames)
				resolver = name =>
					fontRegistrar.GetFont(name) is not null && fontManager.Value is IFontManager manager
						? manager.GetFont(Font.OfSize(name, 0, enableScaling: false)).Name
						: null;

			SetResolver(() => Graphics.Platform.FontExtensions.FontNameResolver,
				value => Graphics.Platform.FontExtensions.FontNameResolver = value, resolver, lifetime);
		}
	}
}
