#nullable disable
using System.Collections.Generic;

namespace Microsoft.Maui.Controls.StyleSheets
{
	static class StyleSheetExtensions
	{
		/// <summary>
		/// Returns the stylesheets declared directly on <paramref name="resourcesProvider"/>, or <see langword="null"/>
		/// when there are none. Avoids allocating (and forcing creation of) the resource dictionary on the common empty path.
		/// </summary>
		public static IList<StyleSheet> GetStyleSheets(this IResourcesProvider resourcesProvider)
		{
			if (!resourcesProvider.IsResourcesCreated)
				return null;
			var styleSheets = resourcesProvider.Resources.StyleSheets;
			return styleSheets is { Count: > 0 } ? styleSheets : null;
		}
	}
}
