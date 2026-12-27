#nullable disable

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal static class ItemsViewSourceExtensions
	{
		/// <summary>
		/// Equivalent to <c>source.ItemCount == 0</c>. For grouped sources, it avoids summing the
		/// counts of all groups, which UIKit would otherwise trigger once per section on every reload.
		/// </summary>
		internal static bool HasNoItems(this IItemsViewSource source) =>
			source is ObservableGroupedSource grouped ? grouped.HasNoItems() : source.ItemCount == 0;
	}
}
