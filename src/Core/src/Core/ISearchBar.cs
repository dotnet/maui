using System.ComponentModel;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui
{
	/// <summary>
	/// Represents a View used to initiating a search.
	/// </summary>
	public interface ISearchBar : IView, ITextInput, ITextAlignment
	{
		/// <summary>
		/// Gets the color of the cancel button.
		/// </summary>
		/// <remarks>
		/// On iOS and Mac Catalyst, a no-op <c>CancelButtonColor</c> handler mapping no longer keeps
		/// the outer cancel button hidden. The <c>ClearButtonVisibility</c> handler mapping still
		/// runs for search bars that do not implement <see cref="ISearchBarClearButtonVisibility"/>.
		/// Customize that mapping to override visibility.
		/// </remarks>
		Color CancelButtonColor { get; }

		/// <summary>
		/// Gets the color of the Search icon.
		/// </summary>
		Color SearchIconColor { get; }

		/// <summary>
		/// Gets an enumeration value that controls the appearance of the return button.
		/// </summary>
		ReturnType ReturnType { get; }

		/// <summary>
		/// Notify when the user presses the Search button.
		/// </summary>
		void SearchButtonPressed();
	}

	/// <summary>
	/// Provides optional control over the cancel and clear buttons of an <see cref="ISearchBar"/>.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public interface ISearchBarClearButtonVisibility
	{
		/// <summary>
		/// Gets when the platform's cancel and clear buttons are shown.
		/// </summary>
		/// <remarks>
		/// <see cref="ClearButtonVisibility.Never"/> hides both buttons.
		/// <see cref="ClearButtonVisibility.WhileEditing"/> shows them only while the search bar
		/// has focus and its text is not null or empty.
		/// <see cref="ClearButtonVisibility.PlatformDefault"/> retains the behavior of search bars
		/// that do not implement this interface.
		/// </remarks>
		ClearButtonVisibility ClearButtonVisibility { get; }
	}

	internal static class SearchBarVisibilityExtensions
	{
		internal static void SynchronizeRetainedFocus(this IElementHandler handler, IView view, object retainedPlatformView, bool isFocused)
		{
			if (view.IsFocused == isFocused)
				return;

			// Focus callbacks can disconnect the handler or attach it to another view.
			view.IsFocused = isFocused;
			if (ReferenceEquals(handler.VirtualView, view) && ReferenceEquals(handler.PlatformView, retainedPlatformView))
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
		}

		internal static ClearButtonVisibility? GetClearButtonVisibilityOverride(this ISearchBar searchBar)
		{
			var mode = (searchBar as ISearchBarClearButtonVisibility)?.ClearButtonVisibility;
			return mode == ClearButtonVisibility.PlatformDefault ? null : mode;
		}

		internal static bool AllowsCancelButton(this ISearchBar searchBar) =>
			searchBar.GetClearButtonVisibilityOverride() switch
			{
				null => true,
				ClearButtonVisibility.WhileEditing => searchBar.IsFocused,
				_ => false,
			};
	}
}