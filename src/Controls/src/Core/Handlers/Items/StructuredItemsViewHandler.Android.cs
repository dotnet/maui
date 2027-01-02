#nullable disable
using System;
using System.Collections.Generic;
using System.Text;
using AndroidX.RecyclerView.Widget;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public partial class StructuredItemsViewHandler<TItemsView> : ItemsViewHandler<TItemsView>, IScrollToEdgeHandler where TItemsView : StructuredItemsView
	{
		protected override IItemsLayout GetItemsLayout() => VirtualView.ItemsLayout;

		protected override StructuredItemsViewAdapter<TItemsView, IItemsViewSource> CreateAdapter() => new(VirtualView);

		private protected override void OnDisconnected(IElement oldVirtualView, Maui.ViewExtensions.HandlerDisconnectTraversal traversal)
		{
			base.OnDisconnected(oldVirtualView, traversal);

			if (oldVirtualView is CollectionView { Handler: null } collectionView)
				collectionView.DisconnectRecycledFooters(traversal);
		}

		// HeaderProperty and HeaderTemplateProperty (and the Footer equivalents) both route here, since the
		// shared PropertyMapper maps them to the same action. _lastHeaderTemplate/_lastFooterTemplate let us
		// tell a template swap (needs a full adapter rebuild) apart from a plain content change (doesn't).
		// _headerTemplateSeen/_footerTemplateSeen guard the very first mapper pass, where a preconfigured
		// template has no prior snapshot to compare against and must not be treated as a "change".
		DataTemplate _lastHeaderTemplate;
		DataTemplate _lastFooterTemplate;
		bool _headerTemplateSeen;
		bool _footerTemplateSeen;

		public static void MapHeaderTemplate(StructuredItemsViewHandler<TItemsView> handler, StructuredItemsView itemsView)
		{
			handler.UpdateHeaderFooter(true);
		}

		public static void MapFooterTemplate(StructuredItemsViewHandler<TItemsView> handler, StructuredItemsView itemsView)
		{
			handler.UpdateHeaderFooter(false);
		}

		public static void MapItemsLayout(StructuredItemsViewHandler<TItemsView> handler, StructuredItemsView itemsView)
		{
			if (handler.PlatformView is IMauiRecyclerView<TItemsView> recyclerView)
			{
				UpdateAdapterUnlessKeptWhileConnecting(recyclerView);
				recyclerView.UpdateScrollingMode();
				recyclerView.UpdateLayoutManager();
			}
		}

		public static void MapItemSizingStrategy(StructuredItemsViewHandler<TItemsView> handler, StructuredItemsView itemsView)
		{
			if (handler.PlatformView is IMauiRecyclerView<TItemsView> recyclerView)
			{
				UpdateAdapterUnlessKeptWhileConnecting(recyclerView);
			}
		}

		static void UpdateAdapterUnlessKeptWhileConnecting(IMauiRecyclerView<TItemsView> recyclerView)
		{
			if (recyclerView is IConnectingAdapterReuse { } reuse && reuse.KeepsAdapterWhileConnecting())
			{
				return;
			}

			recyclerView.UpdateAdapter();
		}

		/// <summary>Maps <see cref="StructuredItemsView.AnchorMode"/> to the platform view.</summary>
		/// <param name="handler">The handler for the items view.</param>
		/// <param name="itemsView">The items view.</param>
		public static void MapAnchorMode(StructuredItemsViewHandler<TItemsView> handler, StructuredItemsView itemsView)
			=> (handler.PlatformView as IScrollAnchorRecyclerView)?.UpdateAnchorMode();

		bool IScrollToEdgeHandler.ScrollToStart(bool animate)
			=> (PlatformView as IScrollAnchorRecyclerView)?.ScrollToStart(animate) ?? false;

		bool IScrollToEdgeHandler.ScrollToEnd(bool animate)
			=> (PlatformView as IScrollAnchorRecyclerView)?.ScrollToEnd(animate) ?? false;

		void UpdateHeaderFooter(bool isHeader)
		{
			var recyclerView = PlatformView as IMauiRecyclerView<TItemsView>;
			var adapter = (recyclerView as RecyclerView)?.GetAdapter();

			if (recyclerView is null || adapter is null)
			{
				return;
			}

			// A templated header or footer updates in place, without asking for a new adapter
			(recyclerView as IConnectingAdapterReuse)?.ForgetConnectingAdapterOnceConnected();

			var currentTemplate = isHeader ? VirtualView.HeaderTemplate : VirtualView.FooterTemplate;

			bool hasHeaderOrFooter = isHeader
			? (VirtualView.Header ?? VirtualView.HeaderTemplate) != null
			: (VirtualView.Footer ?? VirtualView.FooterTemplate) != null;

			bool exists = isHeader
			? DoesHeaderOrFooterExist(adapter, position: 0, ItemViewType.Header)
			: DoesHeaderOrFooterExist(adapter, position: adapter.ItemCount - 1, ItemViewType.Footer);

			// Seen-before guard: on the very first mapper pass there's no prior snapshot to compare against,
			// so a preconfigured template/content must not be mistaken for a change and trigger a rebuild.
			bool seenBefore = isHeader ? _headerTemplateSeen : _footerTemplateSeen;

			bool templateChanged = seenBefore && !ReferenceEquals(isHeader ? _lastHeaderTemplate : _lastFooterTemplate, currentTemplate);

			if (isHeader)
			{
				_lastHeaderTemplate = currentTemplate;
				_headerTemplateSeen = true;
			}
			else
			{
				_lastFooterTemplate = currentTemplate;
				_footerTemplateSeen = true;
			}

			// Footer added/removed in place preserves the RecyclerView scroll anchor (KeepScrollOffset).
			if (!isHeader && adapter is IItemsViewFooterUpdater footerUpdater && footerUpdater.TryUpdateFooterInPlace())
			{
				return;
			}

			if (hasHeaderOrFooter != exists)
			{
				// Header/footer was added or removed - item positions shift, so the adapter needs a full rebuild.
				UpdateAdapterUnlessKeptWhileConnecting(recyclerView);
			}
			else if (hasHeaderOrFooter && exists && templateChanged)
			{
				// The template itself changed - the existing ViewHolder type may no longer apply.
				UpdateAdapterUnlessKeptWhileConnecting(recyclerView);
			}
			else if (hasHeaderOrFooter && exists && currentTemplate is null && seenBefore)
			{
				// No template: header/footer content is baked into a SimpleViewHolder at creation time and
				// OnBindViewHolder never rebinds it, so a content-only change still needs a full rebuild.
				UpdateAdapterUnlessKeptWhileConnecting(recyclerView);
			}

			// Otherwise this is a content-only change on a templated header/footer;
			// StructuredItemsViewAdapter.ItemsViewPropertyChanged already rebinds just that position.
		}

		bool DoesHeaderOrFooterExist(RecyclerView.Adapter adapter, int position, int expectedViewType)
		{
			if (position < 0 || position >= adapter.ItemCount)
			{
				return false;
			}

			try
			{
				var viewType = adapter.GetItemViewType(position);
				return expectedViewType == ItemViewType.Footer ? ItemViewType.IsFooter(viewType) : viewType == expectedViewType;
			}
			catch
			{
				return false;
			}
		}
	}
}
