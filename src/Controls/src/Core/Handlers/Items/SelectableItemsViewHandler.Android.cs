#nullable disable
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Controls.Platform;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public partial class SelectableItemsViewHandler<TItemsView> : StructuredItemsViewHandler<TItemsView>
		where TItemsView : SelectableItemsView
	{
		protected override SelectableItemsViewAdapter<TItemsView, IItemsViewSource> CreateAdapter() => new(VirtualView);

		public static void MapSelectedItem(SelectableItemsViewHandler<TItemsView> handler, SelectableItemsView itemsView)
			=> handler.PlatformView.UpdateSelection(itemsView);

		public static void MapSelectedItems(SelectableItemsViewHandler<TItemsView> handler, SelectableItemsView itemsView)
			=> handler.PlatformView.UpdateSelection(itemsView);

		public static void MapSelectionMode(SelectableItemsViewHandler<TItemsView> handler, SelectableItemsView itemsView)
		{
			// CollectionView (the only SelectableItemsView today) uses ReorderableItemsViewAdapter at runtime.
			// The cast is intentional; invariant generics prevent casting through the SelectableItemsViewAdapter base.
			var adapter = handler.PlatformView.GetAdapter() as ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>;
			adapter?.UpdateSelectionMode();

			handler.PlatformView.UpdateSelection(itemsView);
		}

		partial void UpdateIsItemTapEnabled(SelectableItemsView itemsView)
		{
			if (((IElementHandler)this).PlatformView is not RecyclerView recyclerView)
				return;

			var adapter = recyclerView.GetAdapter();
			if (adapter is EmptyViewAdapter && recyclerView is
				MauiRecyclerView<ReorderableItemsView, GroupableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>,
					IGroupableItemsViewSource> mauiRecyclerView)
				adapter = mauiRecyclerView.BackingItemsAdapter;

			(adapter as ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>)?.UpdateItemTapEnabled();
		}
	}
}
