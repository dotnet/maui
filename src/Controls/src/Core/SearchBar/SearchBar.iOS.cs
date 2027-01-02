#nullable disable
namespace Microsoft.Maui.Controls
{
	public partial class SearchBar
	{
		public static void MapText(SearchBarHandler handler, SearchBar searchBar) =>
			MapText((ISearchBarHandler)handler, searchBar);

		public static void MapSearchBarStyle(SearchBarHandler handler, SearchBar searchBar) =>
			MapSearchBarStyle((ISearchBarHandler)handler, searchBar);

		public static void MapSearchBarStyle(ISearchBarHandler handler, SearchBar searchBar)
		{
			Platform.SearchBarExtensions.UpdateSearchBarStyle(handler.PlatformView, searchBar);
		}

		public static void MapText(ISearchBarHandler handler, SearchBar searchBar)
		{
			var elementHandler = (IElementHandler)handler;
			if (!ReferenceEquals(elementHandler.VirtualView, searchBar) ||
				elementHandler.PlatformView is not Microsoft.Maui.Platform.MauiSearchBar platformView)
				return;

			var attachmentVersion = platformView.AttachmentVersion;
			Platform.SearchBarExtensions.UpdateText(platformView, searchBar);
			SearchBarHandler.UpdateTextFormattingAndVisibility(handler, searchBar, platformView, attachmentVersion);
		}

		internal static void MapUserInteraction(ISearchBarHandler handler, SearchBar searchBar)
		{
			handler.PlatformView.UserInteractionEnabled = searchBar.IsEnabled && !searchBar.IsReadOnly && !searchBar.InputTransparent;
		}
	}
}
