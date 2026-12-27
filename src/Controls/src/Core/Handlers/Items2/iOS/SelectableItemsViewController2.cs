#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using Foundation;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Platform;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	public class SelectableItemsViewController2<TItemsView> : StructuredItemsViewController2<TItemsView>
		where TItemsView : SelectableItemsView
	{
		bool _updateSelectionWhenAttached;
		SelectionMode _mappedSelectionMode;

		public SelectableItemsViewController2(TItemsView selectableItemsView, UICollectionViewLayout layout)
			: base(selectableItemsView, layout)
		{
		}

		protected override UICollectionViewDelegateFlowLayout CreateDelegator()
		{
			return new SelectableItemsViewDelegator2<TItemsView, SelectableItemsViewController2<TItemsView>>(ItemsViewLayout, this);
		}

		// _Only_ called if the user initiates the selection change; will not be called for programmatic selection
		public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
		{
			if (_itemTapDisconnected)
				return;

			var preparedTap = _preparedTap;
			_preparedTap = null;
			var capturedTap = preparedTap is { } prepared && prepared.Section == indexPath.Section && prepared.Item == indexPath.Item
				? prepared.Tap
				: null;

			if (ItemsView?.ItemsSource is null || !ItemsView.IsEnabled ||
				(capturedTap is not null && (!ReferenceEquals(preparedTap.Value.Source, ItemsView.ItemsSource) ||
					!IsPreparedTapAtIndex(capturedTap, indexPath))))
			{
				QueueItemTapped(capturedTap, selected: true);
				return;
			}

			var tap = capturedTap ?? CreateItemTappedEventArgs(indexPath);
			FormsSelectItem(indexPath);
			QueueItemTapped(tap, selected: true);
		}

		// _Only_ called if the user initiates the selection change; will not be called for programmatic selection
		public override void ItemDeselected(UICollectionView collectionView, NSIndexPath indexPath)
		{
			if (_itemTapDisconnected || ItemsView?.ItemsSource is null || !ItemsView.IsEnabled)
			{
				return;
			}

			var selectingAnotherRow = _preparedTap is { Tap: not null } prepared &&
				(prepared.Section != indexPath.Section || prepared.Item != indexPath.Item);
			var tap = selectingAnotherRow ? null : CreateItemTappedEventArgs(indexPath);
			FormsDeselectItem(indexPath);
			QueueItemTapped(tap, selected: false);
		}

		// _Only_ called if the user initiates the selection change; will not be called for programmatic selection
		internal bool ShouldSelectItemCore(NSIndexPath indexPath)
		{
			if (_itemTapDisconnected)
				return false;

			// Leave native selection policy to UIKit unless the app opts in to ItemTapped.
			if (ItemsView is { IsItemTapEnabled: false })
			{
				return true;
			}

			if (ItemsView?.ItemsSource is null || !ItemsView.IsEnabled)
			{
				return false;
			}

			if (ItemsView.SelectionMode != SelectionMode.None)
			{
				// UIKit can deselect another row before calling ItemSelected. Capture the target before
				// SelectionChanged from that deselection can synchronously replace the source.
				_preparedTap = (indexPath.Section, indexPath.Item, ItemsView.ItemsSource, CreateItemTappedEventArgs(indexPath));
				EnsureTapDispatch();
				return true;
			}

			// Selection is only allowed in None mode so that taps are reported; the item itself never becomes selected
			QueueItemTapped(CreateItemTappedEventArgs(indexPath), selected: true);
			return false;
		}

		ItemTappedEventArgs _pendingTap;
		(nint Section, nint Item, object Source, ItemTappedEventArgs Tap)? _preparedTap;
		bool _pendingTapSelected;
		bool _isTapQueued;
		bool _itemTapDisconnected;

		internal void DisconnectItemTaps()
		{
			_itemTapDisconnected = true;
			_pendingTap = null;
			_preparedTap = null;
		}

		bool IsPreparedTapAtIndex(ItemTappedEventArgs tap, NSIndexPath indexPath) =>
			ItemsSource.IsIndexPathValid(indexPath) &&
			IsSameItem(tap.Item, GetItemAtIndex(indexPath)) &&
			IsSameItem(tap.Group, ItemsSource.Group(indexPath));

		static bool IsSameItem(object expected, object current) =>
			ReferenceEquals(expected, current) || (expected is ValueType && Equals(expected, current));

		// One click or tap can make UIKit deselect other items besides selecting the tapped one: the previous item in
		// Single mode, and on Mac Catalyst every other item in Multiple mode, because a plain click replaces the
		// selection. Collect the callbacks of one event and report a single tap: the selected item if there is one,
		// otherwise the deselected item (a tap that deselects it in Multiple mode).
		void QueueItemTapped(ItemTappedEventArgs tap, bool selected)
		{
			if (tap is null || _itemTapDisconnected)
			{
				return;
			}

			if (_pendingTap is null || selected || !_pendingTapSelected)
			{
				_pendingTap = tap;
				_pendingTapSelected = selected;
			}

			EnsureTapDispatch();
		}

		void EnsureTapDispatch()
		{
			if (!_isTapQueued && !_itemTapDisconnected && ItemsView?.Handler is { } handler)
			{
				_isTapQueued = true;
				CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => SendPendingItemTapped(handler));
			}
		}

		void SendPendingItemTapped(IElementHandler handler)
		{
			var tap = _pendingTap;
			_pendingTap = null;
			_preparedTap = null;
			_isTapQueued = false;

			if (!_itemTapDisconnected && ItemsView is { } itemsView && ReferenceEquals(itemsView.Handler, handler))
			{
				CompleteItemTapOptOut();
				itemsView.SendItemTapped(tap);
			}
		}

		ItemTappedEventArgs CreateItemTappedEventArgs(NSIndexPath indexPath)
		{
			if (!ItemsView.IsItemTapEnabled)
			{
				return null;
			}

			var item = GetItemAtIndex(indexPath);

			if (ItemsView is GroupableItemsView { IsGrouped: true })
			{
				return new ItemTappedEventArgs(ItemsSource.Group(indexPath), item, ItemsSource.GetGroupedTapIndex(indexPath));
			}

			return ItemsView.CreateItemTappedEventArgs(item, null, -1, (int)indexPath.Item);
		}

		// Track only selection enabled by the tap feature, not selection enabled by the app.
		bool _enabledSelectionForItemTap;
		string _selectionMappingThatEnabledItemTap;
		bool _reapplyingSelectionMappingAfterItemTap;
		bool _itemTapOptOutPending;

		internal void UpdateItemTapEnabled()
		{
			UpdateItemTapSelection();
			// Both the selected item and the incoming item of a replacement click can use this snapshot.
			_itemTapOptOutPending = !ItemsView.IsItemTapEnabled && HasSelectionOrPreparedTap();
			if (!_itemTapOptOutPending)
				UpdateItemTapSource();
			CollectionView.UpdateAccessibilityTraits(ItemsView, updateSelectionTraitForDefaultCell: false);
		}

		void UpdateItemTapSource()
		{
			if ((ItemsSource is Items.ObservableGroupedSource groups && groups.UpdateItemTapEnabled(ItemsView.IsItemTapEnabled)) ||
				(ItemsSource is Items.ObservableItemsSource items && items.UpdateItemTapEnabled(ItemsView.IsItemTapEnabled)))
				ReloadData();
		}

		bool HasSelection() => ItemsView.SelectionMode switch
		{
			SelectionMode.Single => ItemsView.SelectedItem is not null,
			SelectionMode.Multiple => ItemsView.SelectedItems.Count > 0,
			_ => false
		};

		bool HasSelectionOrPreparedTap() => _preparedTap is { Tap: not null } || HasSelection();

		void UpdateItemTapSelection()
		{
			if (ItemsView.SelectionMode == SelectionMode.None && ItemsView.IsEnabled && ItemsView.IsItemTapEnabled)
			{
				if (!CollectionView.AllowsSelection)
				{
					CollectionView.AllowsSelection = true;
					_enabledSelectionForItemTap = true;
				}
			}
			else if (_enabledSelectionForItemTap)
			{
				_enabledSelectionForItemTap = false;
				var mapping = CollectionView.AllowsSelection ? _selectionMappingThatEnabledItemTap : null;
				_selectionMappingThatEnabledItemTap = null;
				// UIKit also turns off multiple selection when selection is turned off.
				var allowedMultipleSelection = CollectionView.AllowsMultipleSelection;
				CollectionView.AllowsSelection = false;

				if (mapping is null || ItemsView.Handler is not { } handler)
					return;

				// Reapply customization from the mapping whose framework step enabled native selection.
				_reapplyingSelectionMappingAfterItemTap = true;
				try
				{
					handler.UpdateValue(mapping);
				}
				finally
				{
					_reapplyingSelectionMappingAfterItemTap = false;
				}

				// The framework step for SelectionMode.None does not run again, so keep the
				// app's multiple selection if its customization enabled selection again.
				if (allowedMultipleSelection && CollectionView.AllowsSelection && !CollectionView.AllowsMultipleSelection)
					CollectionView.AllowsMultipleSelection = true;
			}
		}

		// Called by Forms to mark an item selected 
		internal void SelectItem(object selectedItem)
		{
			if (ItemsView?.ItemsSource is not object originalSource)
			{
				return;
			}

			var index = GetIndexForItem(selectedItem);

			if (index.Section > -1 && index.Item > -1)
			{
				// Ensure the selected index is updated after the collection view's items generation is completed
				if (!CollectionView.IsLoaded())
				{
					_updateSelectionWhenAttached = true;
				}
				else
				{
					ValidateAndSelectItem(selectedItem, originalSource);
				}
			}
		}

		private protected override void AttachingToWindow()
		{
			base.AttachingToWindow();

			if (!_updateSelectionWhenAttached)
			{
				return;
			}

			_updateSelectionWhenAttached = false;
			UpdatePlatformSelection();
		}

		private void ValidateAndSelectItem(object selectedItem, object originalSource)
		{
			// Ensure ItemsSource hasn't been disposed
			if (ItemsSource is Items.EmptySource)
			{
				return;
			}

			// Exit if the ItemsSource reference no longer matches the one captured at invocation.
			if (!ReferenceEquals(ItemsView.ItemsSource, originalSource))
			{
				return;
			}

			// Recalculate the index for the selectedItem now that the collection may have changed.(Adding, deleting etc..)
			var updatedIndex = GetIndexForItem(selectedItem);
			if (updatedIndex.Section < 0 || updatedIndex.Item < 0)
			{
				return;
			}

			// Retrieve the current item at that index and verify it still equals the intended selection.
			var liveItem = GetItemAtIndex(updatedIndex);
			if (!Equals(liveItem, selectedItem))
			{
				return;
			}

			CollectionView.SelectItem(updatedIndex, true, UICollectionViewScrollPosition.None);
		}

		// Called by Forms to clear the native selection
		internal void ClearSelection()
		{
			if (ItemsView?.ItemsSource is null)
			{
				return;
			}

			var selectedItemIndexes = CollectionView.GetIndexPathsForSelectedItems();

			foreach (var index in selectedItemIndexes)
			{
				CollectionView.DeselectItem(index, true);
			}
		}

		void FormsSelectItem(NSIndexPath indexPath)
		{
			var mode = ItemsView.SelectionMode;

			switch (mode)
			{
				case SelectionMode.None:
					break;
				case SelectionMode.Single:
					ItemsView.SelectedItem = GetItemAtIndex(indexPath);
					break;
				case SelectionMode.Multiple:
					ItemsView.SelectedItems.Add(GetItemAtIndex(indexPath));
					break;
			}
		}

		void FormsDeselectItem(NSIndexPath indexPath)
		{
			var mode = ItemsView.SelectionMode;

			switch (mode)
			{
				case SelectionMode.None:
					break;
				case SelectionMode.Single:
					break;
				case SelectionMode.Multiple:
					ItemsView.SelectedItems.Remove(GetItemAtIndex(indexPath));
					break;
			}
		}

		internal void UpdatePlatformSelection()
		{
			if (ItemsView?.ItemsSource is null)
			{
				return;
			}

			var mode = ItemsView.SelectionMode;

			switch (mode)
			{
				case SelectionMode.None:
					break;
				case SelectionMode.Single:
					var selectedItem = ItemsView.SelectedItem;

					if (selectedItem != null)
					{
						SelectItem(selectedItem);
					}
					else
					{
						// SelectedItem has been set to null; if an item is selected, we need to de-select it
						ClearSelection();
					}

					break;
				case SelectionMode.Multiple:
					SynchronizePlatformSelectionWithSelectedItems();
					break;
			}

			CompleteItemTapOptOut();
		}

		void CompleteItemTapOptOut()
		{
			if (_itemTapOptOutPending && !HasSelectionOrPreparedTap())
			{
				_itemTapOptOutPending = false;
				UpdateItemTapSource();
			}
		}

		internal void UpdateSelectionMode(string mapping = nameof(SelectableItemsView.SelectionMode))
		{
			var mode = ItemsView.SelectionMode;
			var isEnabled = ItemsView.IsEnabled;

			// Releasing tap-owned input does not change modes or clear native selection.
			if (_reapplyingSelectionMappingAfterItemTap)
			{
				_reapplyingSelectionMappingAfterItemTap = false;
				if (mode == SelectionMode.None && !ItemsView.IsItemTapEnabled)
					return;
			}

			_enabledSelectionForItemTap = false;
			_selectionMappingThatEnabledItemTap = null;
			var previousMode = _mappedSelectionMode;
			_mappedSelectionMode = mode;
			switch (mode)
			{
				case SelectionMode.None:
					if (previousMode != SelectionMode.None && ItemsView.IsItemTapEnabled)
						ClearSelection();

					_enabledSelectionForItemTap = isEnabled && ItemsView.IsItemTapEnabled;
					if (_enabledSelectionForItemTap)
						_selectionMappingThatEnabledItemTap = mapping;
					CollectionView.AllowsSelection = _enabledSelectionForItemTap;
					CollectionView.AllowsMultipleSelection = false;
					ClearsSelectionOnViewWillAppear = true;
					break;
				case SelectionMode.Single:
					CollectionView.AllowsSelection = isEnabled;
					CollectionView.AllowsMultipleSelection = false;
					ClearsSelectionOnViewWillAppear = false;
					break;
				case SelectionMode.Multiple:
					CollectionView.AllowsSelection = isEnabled;
					CollectionView.AllowsMultipleSelection = isEnabled;
					ClearsSelectionOnViewWillAppear = false;
					break;
			}

			UpdatePlatformSelection();
			CollectionView.UpdateAccessibilityTraits(ItemsView);
		}

		void SynchronizePlatformSelectionWithSelectedItems()
		{
			var selectedItems = ItemsView.SelectedItems.ToHashSet();
			var selectedIndexPaths = CollectionView.GetIndexPathsForSelectedItems();

			foreach (var path in selectedIndexPaths)
			{
				var itemAtPath = GetItemAtIndex(path);
				if (!selectedItems.Contains(itemAtPath))
				{
					CollectionView.DeselectItem(path, true);
				}
				else
				{
					selectedItems.Remove(itemAtPath);
				}
			}

			foreach (var item in selectedItems)
			{
				SelectItem(item);
			}
		}
	}
}
