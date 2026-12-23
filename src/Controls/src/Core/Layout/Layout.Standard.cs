#nullable disable
using System;

namespace Microsoft.Maui.Controls
{
	public partial class Layout
	{
		/// <summary>
		/// Maps the abstract InputTransparent property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="layout">The associated <see cref="Layout"/> instance.</param>
		[Obsolete("MapInputTransparent is no longer used. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public static void MapInputTransparent(LayoutHandler handler, Layout layout) { }

		/// <summary>
		/// Maps the abstract InputTransparent property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="layout">The associated <see cref="Layout"/> instance.</param>
		[Obsolete("MapInputTransparent is no longer used. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public static void MapInputTransparent(ILayoutHandler handler, Layout layout) { }

		/// <summary>
		/// Maps the abstract InputTransparent property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="layout">The associated <see cref="IView"/> instance.</param>
		[Obsolete]
		static void MapInputTransparent(IViewHandler handler, IView layout) { }
	}
}
