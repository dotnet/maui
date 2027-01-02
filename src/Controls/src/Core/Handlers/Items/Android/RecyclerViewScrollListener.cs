#nullable disable
using System;
using AndroidX.RecyclerView.Widget;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public class RecyclerViewScrollListener<TItemsView, TItemsViewSource> : RecyclerView.OnScrollListener
		where TItemsView : ItemsView
		where TItemsViewSource : IItemsViewSource
	{
		protected ItemsViewAdapter<TItemsView, TItemsViewSource> ItemsViewAdapter;
		bool _disposed;
		int _horizontalOffset, _verticalOffset;
		TItemsView _itemsView;
		bool _pendingRemainingItemsThresholdReached;
		readonly bool _getCenteredItemOnXAndY = false;
		bool _hasCompletedFirstLayout = false;

		public RecyclerViewScrollListener(TItemsView itemsView, ItemsViewAdapter<TItemsView, TItemsViewSource> itemsViewAdapter) : this(itemsView, itemsViewAdapter, false)
		{

		}

		public RecyclerViewScrollListener(TItemsView itemsView, ItemsViewAdapter<TItemsView, TItemsViewSource> itemsViewAdapter, bool getCenteredItemOnXAndY)
		{
			_itemsView = itemsView;
			UpdateAdapter(itemsViewAdapter);
			_getCenteredItemOnXAndY = getCenteredItemOnXAndY;
		}

		internal void UpdateAdapter(ItemsViewAdapter<TItemsView, TItemsViewSource> itemsViewAdapter)
		{
			ItemsViewAdapter = itemsViewAdapter;
			// Reset flag when adapter changes to handle ItemsSource updates
			_hasCompletedFirstLayout = false;
		}

		public override void OnScrolled(RecyclerView recyclerView, int dx, int dy)
		{
			base.OnScrolled(recyclerView, dx, dy);

			var itemCount = recyclerView.GetAdapter()?.ItemCount ?? 0;
			_horizontalOffset = itemCount == 0 ? 0 : _horizontalOffset + dx;
			_verticalOffset = itemCount == 0 ? 0 : _verticalOffset + dy;

			// Prevent the Scrolled event from firing on the very first layout callback only.
			// This is the initial OnScrolled(0,0) call when the view is first laid out.
			// After that, layout is marked as complete and all subsequent scroll events are allowed.
			// A first layout that realized only the visible part of the list (see ItemsViewHandler.TryMeasureFirstScreen)
			// is completed by a second layout pass, whose OnScrolled(0,0) is part of the initial load too.
			if (!_hasCompletedFirstLayout && dx == 0 && dy == 0
				&& (!recyclerView.IsLaidOut || recyclerView is IFirstLayoutDeferralTarget { IsCompletingDeferredFirstLayout: true }))
			{
				return;
			}

			// Mark that first layout has been processed - all future scrolls should fire events
			_hasCompletedFirstLayout = true;

			// Derived listeners can override GetVisibleItemsIndex, so keep calling it for them.
			bool lastIndexOnly = GetType() == typeof(RecyclerViewScrollListener<TItemsView, TItemsViewSource>) &&
				!_itemsView.HasScrolledObservers;
			if (lastIndexOnly && _itemsView.RemainingItemsThreshold == -1)
			{
				_pendingRemainingItemsThresholdReached = false;
				return;
			}

			var (First, Center, Last) = lastIndexOnly && HasBuiltInRecyclerViewType(recyclerView)
				? GetVisibleItemsIndex(recyclerView, includeScrolledIndexes: false)
				: GetVisibleItemsIndex(recyclerView);
			if (_itemsView.HasScrolledObservers)
			{
				_itemsView.SendScrolled(new ItemsViewScrolledEventArgs
				{
					HorizontalDelta = recyclerView.FromPixels(dx),
					VerticalDelta = recyclerView.FromPixels(dy),
					HorizontalOffset = recyclerView.FromPixels(_horizontalOffset),
					VerticalOffset = recyclerView.FromPixels(_verticalOffset),
					FirstVisibleItemIndex = First,
					CenterItemIndex = Center,
					LastVisibleItemIndex = Last
				});
			}

			_pendingRemainingItemsThresholdReached = false;

			// Don't send RemainingItemsThresholdReached event for non-linear layout managers
			// This can also happen if a layout pass has not happened yet
			if (Last == -1 || ItemsViewAdapter is null || _itemsView.RemainingItemsThreshold == -1)
			{
				return;
			}

			var itemsSource = ItemsViewAdapter.ItemsSource;
			int headerValue = itemsSource.HasHeader ? 1 : 0;
			int footerValue = itemsSource.HasFooter ? 1 : 0;

			// Calculate actual data item count (excluding header and footer positions).
			// Use ItemsSource.Count: the adapter's ItemCount is a virtual count for a looping CarouselView.
			int actualItemCount = itemsSource.Count - footerValue - headerValue;

			// Last is already a data item index (GetVisibleItemsIndex strips the header/footer and clamps to 0),
			// so use the raw position to tell "only the header is visible" apart from "the first item is visible".
			bool onlyHeaderVisible = itemsSource.HasHeader
				&& recyclerView.GetLayoutManager() is LinearLayoutManager layoutManager
				&& layoutManager.FindLastVisibleItemPosition() == 0;

			// Ensure a data item is visible
			if (onlyHeaderVisible || Last >= actualItemCount)
			{
				return;
			}

			// Check if we're at or within threshold distance from the last data item
			bool isThresholdReached = (Last == actualItemCount - 1) || (actualItemCount - 1 - Last <= _itemsView.RemainingItemsThreshold);

			if (isThresholdReached)
			{
				HandleRemainingItemsThresholdReached();
			}
		}

		public override void OnScrollStateChanged(RecyclerView recyclerView, int newState)
		{
			base.OnScrollStateChanged(recyclerView, newState);

			// If we have a pending threshold reached event and the RecyclerView is now idle,
			// it's safe to trigger the event without the risk of modifying the adapter during a scroll callback
			if (_pendingRemainingItemsThresholdReached && newState == RecyclerView.ScrollStateIdle)
			{
				_pendingRemainingItemsThresholdReached = false;
				if (!_disposed && _itemsView is not null)
				{
					_itemsView.SendRemainingItemsThresholdReached();
				}
			}
		}

		void HandleRemainingItemsThresholdReached()
		{
			// Mark that we need to trigger the threshold reached event
			// This will be handled when the RecyclerView transitions to idle state
			// to avoid the "Cannot call this method in a scroll callback" exception
			_pendingRemainingItemsThresholdReached = true;
		}

		static bool HasBuiltInRecyclerViewType(RecyclerView recyclerView)
		{
			var type = recyclerView.GetType();
			return type == typeof(RecyclerView) ||
				type == typeof(MauiRecyclerView<ReorderableItemsView, GroupableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>, IGroupableItemsViewSource>);
		}

		protected virtual (int First, int Center, int Last) GetVisibleItemsIndex(RecyclerView recyclerView)
			=> GetVisibleItemsIndex(recyclerView, includeScrolledIndexes: true);

		(int First, int Center, int Last) GetVisibleItemsIndex(RecyclerView recyclerView, bool includeScrolledIndexes)
		{
			var firstVisibleItemIndex = -1;
			var lastVisibleItemIndex = -1;
			var centerItemIndex = -1;

			if (recyclerView.GetLayoutManager() is LinearLayoutManager linearLayoutManager)
			{
				// Custom views and layout managers can run app code during index lookup.
				if (!includeScrolledIndexes)
				{
					var layoutType = linearLayoutManager.GetType();
					includeScrolledIndexes = layoutType != typeof(LinearLayoutManager) && layoutType != typeof(GridLayoutManager);
				}

				if (includeScrolledIndexes)
					firstVisibleItemIndex = linearLayoutManager.FindFirstVisibleItemPosition();

				lastVisibleItemIndex = linearLayoutManager.FindLastVisibleItemPosition();
				if (includeScrolledIndexes)
					centerItemIndex = recyclerView.CalculateCenterItemIndex(firstVisibleItemIndex, linearLayoutManager, _getCenteredItemOnXAndY);
			}

			bool hasHeader = ItemsViewAdapter.ItemsSource.HasHeader;
			bool hasFooter = ItemsViewAdapter.ItemsSource.HasFooter;
			int itemsCount = ItemsViewAdapter.ItemCount;

			// Adapter reads can also reach app code and add a Scrolled subscriber.
			if (!includeScrolledIndexes && _itemsView.HasScrolledObservers)
				return GetVisibleItemsIndex(recyclerView);


			if (!hasHeader && !hasFooter)
				return (firstVisibleItemIndex, centerItemIndex, lastVisibleItemIndex);

			if (hasFooter && lastVisibleItemIndex == itemsCount - 1)
				lastVisibleItemIndex--;

			int headerOffset = hasHeader ? 1 : 0;
			return (includeScrolledIndexes ? Math.Max(0, firstVisibleItemIndex - headerOffset) : -1,
				centerItemIndex, Math.Max(0, lastVisibleItemIndex - headerOffset));
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			if (disposing)
			{
				_itemsView = null;
				ItemsViewAdapter = null;
				_pendingRemainingItemsThresholdReached = false;
			}

			_disposed = true;

			base.Dispose(disposing);
		}
	}
}
