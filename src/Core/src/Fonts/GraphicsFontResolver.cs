#nullable enable
using System;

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
	static partial class GraphicsFontResolver
	{
		public static void Install(IFontRegistrar fontRegistrar, IFontManager fontManager) =>
			Install(fontRegistrar, () => fontManager);

		// The font manager is resolved on first use so registering fonts does not create it at startup.
		public static void Install(IFontRegistrar fontRegistrar, Func<IFontManager?> getFontManager) =>
			InstallPlatformResolver(fontRegistrar, new Lazy<IFontManager?>(getFontManager));

		static partial void InstallPlatformResolver(IFontRegistrar fontRegistrar, Lazy<IFontManager?> fontManager);
	}
}
