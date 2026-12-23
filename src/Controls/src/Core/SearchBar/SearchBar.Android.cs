#nullable disable
using System;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;

namespace Microsoft.Maui.Controls
{
	public partial class SearchBar
	{
		public static void MapText(SearchBarHandler handler, SearchBar searchBar) =>
			MapText((ISearchBarHandler)handler, searchBar);

		public static void MapText(ISearchBarHandler handler, SearchBar searchBar)
		{
			var query = TextTransformUtilities.GetTransformedText(searchBar.Text, searchBar.TextTransform);
			SearchBarHandler.UpdateTextAndClearButtonVisibility(handler, searchBar, query);
		}

		// Material3 specific overload for SearchBarHandler2
		public static void MapText(SearchBarHandler2 handler, SearchBar searchBar)
		{
			IElementHandler elementHandler = handler;
			if (!ReferenceEquals(elementHandler.VirtualView, searchBar) ||
				elementHandler.PlatformView is not MauiMaterialSearchBarTextInputLayout platformView ||
				platformView.EditText is not { } editor)
			{
				return;
			}

			var attachmentVersion = handler.AttachmentVersion;
			var textVersion = handler.TextChangeVersion;
			var newText = Platform.EditTextExtensions.GetTransformedText(editor, searchBar.Text, searchBar);
			if (!PlatformInterop.TextMatches(editor, newText))
			{
				handler.SetQueryText(editor, newText);

				// Native text callbacks can replace the attachment or edit before selection is updated.
				if (!IsCurrentAttachment() || unchecked(handler.TextChangeVersion - textVersion) > 1)
					return;

				editor.SetSelection(Math.Min(newText.Length, editor.Length()));
			}

			if (IsCurrentAttachment())
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));

			bool IsCurrentAttachment() => handler.AttachmentVersion == attachmentVersion &&
				ReferenceEquals(platformView.EditText, editor);
		}
	}
}
