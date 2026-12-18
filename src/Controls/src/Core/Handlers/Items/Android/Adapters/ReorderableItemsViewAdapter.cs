#nullable disable
using System;
using System.Collections;
using Android.Content;
using Android.Widget;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public class ReorderableItemsViewAdapter<TItemsView, TItemsViewSource> : GroupableItemsViewAdapter<TItemsView, TItemsViewSource>, IItemTouchHelperAdapter
		where TItemsView : ReorderableItemsView
		where TItemsViewSource : IGroupableItemsViewSource
	{
		public ReorderableItemsViewAdapter(TItemsView reorderableItemsView,
			Func<View, Context, ItemContentView> createView = null) : base(reorderableItemsView, createView)
		{
		}

		public bool OnItemMove(int fromPosition, int toPosition)
		{
			var itemsSource = ItemsSource;
			var itemsView = ItemsView;

			if (itemsSource == null || itemsView == null || CollectionChangedDispatcher.IsReorderingAhead)
			{
				return false;
			}

			// Headers and footers can't be dragged (see SimpleItemTouchHelperCallback.GetMovementFlags), but ItemTouchHelper
			// can still pick them as the target. Moving an item onto a footer would insert it past the end of its list,
			// so refuse it; the item stays where it is. Group headers remain valid targets for dropping into an empty group.
			if (itemsSource.IsHeader(toPosition) || itemsSource.IsFooter(toPosition)
				|| (itemsView.IsGrouped && itemsSource.IsGroupFooter(toPosition)))
			{
				return false;
			}

			if (itemsView.IsGrouped)
			{
				if (CollectionChangedDispatcher.IsDispatchRequired && !CollectionChangedDispatcher.CanAttemptReorderAhead)
					return false;

				var (fromGroupIndex, fromIndex) = itemsSource.GetGroupAndIndex(fromPosition);
				var fromList = (itemsSource is ObservableGroupedSource fromGrouped
					? fromGrouped.GetStagedGroup(fromGroupIndex) : itemsSource.GetGroup(fromGroupIndex)) as IList;
				var fromItemsSource = itemsSource.GetGroupItemsViewSource(fromGroupIndex);
				var fromItemIndex = fromIndex - (fromItemsSource?.HasHeader == true ? 1 : 0);

				var (toGroupIndex, toIndex) = itemsSource.GetGroupAndIndex(toPosition);
				var toList = (itemsSource is ObservableGroupedSource toGrouped
					? toGrouped.GetStagedGroup(toGroupIndex) : itemsSource.GetGroup(toGroupIndex)) as IList;
				var toItemsSource = itemsSource.GetGroupItemsViewSource(toGroupIndex);
				var toItemIndex = toIndex - (toItemsSource?.HasHeader == true ? 1 : 0);

				if (toGroupIndex != fromGroupIndex)
				{
					// When targeting the group header of a non-empty group, block the move.
					// This prevents an item from being prematurely inserted at the start of the
					// group as the drag passes over its header. Dropping onto an empty group's
					// header is still allowed to support the empty-group drag scenario.
					if (toItemsSource?.HasHeader == true && toIndex == 0 && toList?.Count > 0)
					{
						return false;
					}

					// When moving forward into a different group, adjust the target index
					// to insert after the resolved position rather than before it.
					if (toGroupIndex > fromGroupIndex)
					{
						toItemIndex = toItemIndex + 1;
					}
				}

				if (toGroupIndex != fromGroupIndex && !itemsView.CanMixGroups)
				{
					return false;
				}

				if (fromList == null || fromItemIndex < 0 || fromItemIndex >= fromList.Count)
				{
					return false;
				}

				if (toList == null || toItemIndex < 0 || toItemIndex > toList.Count)
				{
					return false;
				}

				var reorderAhead = CollectionChangedDispatcher.IsDispatchRequired;
				if (reorderAhead)
				{
					if (fromGroupIndex == toGroupIndex)
					{
						var canReorder = fromItemsSource is ObservableItemsSource { Snapshot: { } snapshot }
							? CollectionChangedDispatcher.TryBeginReorderAhead(snapshot, fromItemIndex, toItemIndex)
							: toItemIndex < fromList.Count && CollectionChangedDispatcher.TryBeginPlainGroupReorderAhead(fromList, fromGroupIndex);
						if (!canReorder)
							return false;
					}
					else
					{
						var canReorder = (fromItemsSource, toItemsSource) switch
						{
							(ObservableItemsSource { Snapshot: { } fromSnapshot }, ObservableItemsSource { Snapshot: { } toSnapshot }) =>
								CollectionChangedDispatcher.TryBeginCrossGroupReorderAhead(fromSnapshot, fromItemIndex, toSnapshot, toItemIndex),
							(ListSource, ListSource) =>
								CollectionChangedDispatcher.TryBeginPlainGroupReorderAhead(fromList, fromGroupIndex, toList, toGroupIndex),
							(ListSource plain, ObservableItemsSource { Snapshot: { } toSnapshot }) =>
								CollectionChangedDispatcher.TryBeginMixedGroupReorderAhead(plain, fromList, fromGroupIndex, toSnapshot, fromItemIndex, toItemIndex, fromPlain: true),
							(ObservableItemsSource { Snapshot: { } fromSnapshot }, ListSource plain) =>
								CollectionChangedDispatcher.TryBeginMixedGroupReorderAhead(plain, toList, toGroupIndex, fromSnapshot, fromItemIndex, toItemIndex, fromPlain: false),
							_ => false,
						};
						if (!canReorder)
							return false;
					}
				}

				bool notifyMove;
				try
				{
					var fromItem = fromList[fromItemIndex];
					SetObserveChanges(fromItemsSource, false);
					SetObserveChanges(toItemsSource, false);
					fromList.RemoveAt(fromItemIndex);
					toList.Insert(toItemIndex, fromItem);
					if (reorderAhead)
						CollectionChangedDispatcher.StagePlainReorderUntilReset();
					// Change observation is off, so the grouped source can't see that the group sizes changed.
					if (itemsSource is ObservableGroupedSource groupedSource)
					{
						groupedSource.InvalidateGroupOffsets();
					}

					notifyMove = !reorderAhead || CollectionChangedDispatcher.ReorderAheadUpdatedSnapshots;
					if (notifyMove)
						NotifyItemMoved(fromPosition, toPosition);
				}
				finally
				{
					SetObserveChanges(fromItemsSource, true);
					SetObserveChanges(toItemsSource, true);
					if (reorderAhead)
						CollectionChangedDispatcher.EndReorderAhead();
				}
				return CompleteReorder(itemsView, notifyMove);
			}
			else if (itemsView.ItemsSource is IList list)
			{
				var hasHeader = itemsSource.HasHeader;
				var fromPositionInSource = hasHeader ? fromPosition - 1 : fromPosition;
				var toPositionInSource = hasHeader ? toPosition - 1 : toPosition;
				var reorderAhead = CollectionChangedDispatcher.IsDispatchRequired;
				if (reorderAhead && (itemsSource is not UngroupedItemsSource { Snapshot: { } snapshot } ||
					!CollectionChangedDispatcher.TryBeginReorderAhead(snapshot, fromPositionInSource, toPositionInSource)))
					return false;

				bool notifyMove;
				try
				{
					var fromItem = list[fromPositionInSource];
					SetObserveChanges(itemsSource, false);
					list.RemoveAt(fromPositionInSource);
					list.Insert(toPositionInSource, fromItem);
					notifyMove = !reorderAhead || CollectionChangedDispatcher.ReorderAheadUpdatedSnapshots;
					if (notifyMove)
						NotifyItemMoved(fromPosition, toPosition);
				}
				finally
				{
					SetObserveChanges(itemsSource, true);
					if (reorderAhead)
						CollectionChangedDispatcher.EndReorderAhead();
				}
				return CompleteReorder(itemsView, notifyMove);
			}
			return false;
		}

		bool CompleteReorder(TItemsView itemsView, bool notifiedMove)
		{
			// A deferred reset will refresh the adapter; do not tell ItemTouchHelper to animate a stale move.
			if (notifiedMove || !CollectionChangedDispatcher.TryDispatchAfterPendingChanges(itemsView.SendReorderCompleted))
				itemsView.SendReorderCompleted();
			return notifiedMove;
		}

		void SetObserveChanges(IItemsViewSource itemsSource, bool enable)
		{
			if (itemsSource is IObservableItemsViewSource observableSource)
			{
				observableSource.ObserveChanges = enable;
			}
		}
	}
}