#nullable disable
using System;
using System.Collections.Generic;
using Android.Content;
using Android.Views;
using AndroidX.RecyclerView.Widget;
using Object = Java.Lang.Object;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public class SelectableItemsViewAdapter<TItemsView, TItemsSource> : StructuredItemsViewAdapter<TItemsView, TItemsSource>
		where TItemsView : SelectableItemsView
		where TItemsSource : IItemsViewSource
	{
		List<SelectableViewHolder> _currentViewHolders = new List<SelectableViewHolder>();
		HashSet<object> _selectedSet = new HashSet<object>();
		WeakReference<RecyclerView> _recyclerView;
		EventHandler<int> _selectableClicked;
		bool _hasUsedDeferredTapIdentity;
		bool _itemTapWasEnabled;
		bool _seedDeferredSnapshotAfterDrain;
		bool _refreshUngroupedBindingsAfterDrain;
		bool _refreshGroupedBindingsAfterDrain;
		HashSet<ObservableItemsSource> _pendingGroupedSnapshotSeeds;
		SelectableViewHolder _clickedDeferredHolder;

		EventHandler<int> SelectableClickedHandler => _selectableClicked ??= SelectableClicked;

		internal bool IsComputingLayout() =>
			_recyclerView is { } attachment && attachment.TryGetTarget(out var recyclerView) && recyclerView.IsComputingLayout;

		protected internal SelectableItemsViewAdapter(TItemsView selectableItemsView,
			Func<View, Context, ItemContentView> createView = null) : base(selectableItemsView, createView)
		{
			_itemTapWasEnabled = selectableItemsView.IsItemTapEnabled;
			if (UngroupedDeferredSource is { } source)
			{
				source.ItemsInvalidating += ItemsInvalidating;
				source.DeferredChangesDrained += OnUngroupedDeferredChangesDrained;
				source.DeferredSnapshotNeedsSeeding += ReseedUngroupedSnapshot;
				// The first bind can occur before a queued change reaches RecyclerView.
				if (_itemTapWasEnabled)
					source.InitializeDeferredItems();
			}
			else if (ItemsSource is ObservableGroupedSource grouped)
			{
				grouped.ItemsInvalidating += ItemsInvalidating;
				grouped.DeferredChangesDrained += SeedGroupedDeferredSnapshotAfterDrain;
				// Grouped rows can also bind before their queued changes reach RecyclerView.
				if (_itemTapWasEnabled)
					grouped.InitializeDeferredItems();
			}
		}

		void OnUngroupedDeferredChangesDrained()
		{
			var refreshBindings = _refreshUngroupedBindingsAfterDrain;
			_refreshUngroupedBindingsAfterDrain = false;
			if (!ItemsView.IsItemTapEnabled)
			{
				ReleaseUnusedUngroupedSnapshot();
				if (refreshBindings)
					NotifyDataSetChanged();
				return;
			}

			if (UngroupedDeferredSource is not { } source)
				return;

			if (_seedDeferredSnapshotAfterDrain)
				SeedDeferredSnapshot(source);

			if (refreshBindings)
			{
				source.InitializeDeferredItems();
				NotifyDataSetChanged();
			}
		}

		void ReseedUngroupedSnapshot()
		{
			// The source already has the applied rows; only the surviving holder identities need seeding.
			if (UngroupedDeferredSource is { } source)
				SeedDisplayedItems(source);
		}

		void SeedDeferredSnapshot(ObservableItemsSource source)
		{
			_seedDeferredSnapshotAfterDrain = source.HasQueuedDeferredChanges;
			if (_seedDeferredSnapshotAfterDrain)
				return;

			source.InitializeDeferredItems();
			SeedDisplayedItems(source);
		}

		void SeedDisplayedItems(ObservableItemsSource source)
		{
			for (int i = 0; i < _currentViewHolders.Count; i++)
			{
				var holder = _currentViewHolders[i];
				var position = holder.BindingAdapterPosition;
				if (holder.CanSeedDeferredSnapshot && position >= 0 && !source.IsHeader(position))
					source.KeepDisplayedItem(position, holder.BoundItem);
			}
		}

		void SeedGroupedDeferredSnapshotAfterDrain(ObservableItemsSource source)
		{
			if (_recyclerView is null || ItemsSource is not ObservableGroupedSource grouped)
				return;

			if (!ItemsView.IsItemTapEnabled)
			{
				if (_refreshGroupedBindingsAfterDrain && !grouped.HasQueuedDeferredChanges)
				{
					_refreshGroupedBindingsAfterDrain = false;
					NotifyDataSetChanged();
				}
				return;
			}

			if (source is { IsDisposed: false, DeferredGroupSnapshot: null })
				(_pendingGroupedSnapshotSeeds ??= new()).Add(source);

			var pending = _pendingGroupedSnapshotSeeds;
			if (pending is null && !_refreshGroupedBindingsAfterDrain)
				return;

			if (source is null)
				pending?.RemoveWhere(static child => child.IsDisposed);

			// A different group's queued change can shift the absolute positions of these holders.
			if (grouped.HasQueuedDeferredChanges)
				return;

			_pendingGroupedSnapshotSeeds = null;
			if (pending is { Count: > 0 })
			{
				foreach (var holder in _currentViewHolders)
				{
					if (holder.CanSeedDeferredSnapshot && holder.BindingAdapterPosition is >= 0 and var position)
						grouped.KeepDisplayedItem(position, holder.BoundItem, pending);
				}
			}

			if (_refreshGroupedBindingsAfterDrain)
			{
				_refreshGroupedBindingsAfterDrain = false;
				grouped.InitializeDeferredItems();
				NotifyDataSetChanged();
			}
		}

		void ItemsInvalidating(int start, int count)
		{
			foreach (var holder in _currentViewHolders)
			{
				// This holder still displays the previous item until RecyclerView rebinds it.
				if (holder.BindingAdapterPosition is >= 0 and var position &&
					(uint)(position - start) < (uint)count)
					holder.CanSeedDeferredSnapshot = false;
			}
		}

		public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
		{
			// Header and footer view holders should not participate in selection tracking.
			// They are not data items and calling GetItem() on their positions would cause
			// an ArgumentOutOfRangeException due to the header index adjustment.
			if (holder is not SelectableViewHolder selectable || ItemsSource.IsHeader(position) || ItemsSource.IsFooter(position))
			{
				base.OnBindViewHolder(holder, position);
				return;
			}

			// Apply changes in click policy without reclaiming a listener removed by the app.
			UpdateClickListener(selectable);
			var tapEnabledBeforeBinding = ItemsView.IsItemTapEnabled;
			var viewEnabledBeforeBinding = tapEnabledBeforeBinding && ItemsView.IsEnabled;
			base.OnBindViewHolder(holder, position);

			var tapEnabledAfterBinding = ItemsView.IsItemTapEnabled;
			// Binding can opt in before a new holder appears in the observer update's seed pass.
			if (!tapEnabledBeforeBinding && tapEnabledAfterBinding && selectable.CanSeedDeferredSnapshot)
			{
				if (ItemsSource is ObservableGroupedSource grouped)
					grouped.KeepDisplayedItem(position, selectable.BoundItem);
				else if (UngroupedDeferredSource is { HasQueuedDeferredChanges: false } source)
					source.KeepDisplayedItem(position, selectable.BoundItem);
			}

			// A new holder misses IsEnabled updates while binding because it is not tracked yet.
			if (tapEnabledBeforeBinding != tapEnabledAfterBinding ||
				(tapEnabledAfterBinding && viewEnabledBeforeBinding != ItemsView.IsEnabled))
				UpdateClickListener(selectable);

			// RecyclerView can rebind a holder without recycling it first.
			if (!IsCurrentViewHolder(selectable))
			{
				selectable.Clicked += SelectableClickedHandler;
				AddCurrentViewHolder(selectable);
			}

			// Make sure that if this item is one of the selected items, it's marked as selected
			selectable.UpdateIsSelected(PositionIsSelected(position, selectable));
		}

		private protected override object GetItemForBinding(int position, out bool isDeferred)
		{
			if (ItemsSource is ObservableGroupedSource grouped)
			{
				var item = grouped.GetItem(position, out isDeferred, out var fromUnappliedRows);
				if (fromUnappliedRows)
				{
					// RecyclerView will shift this holder as if it had bound before the edit.
					isDeferred = false;
					_refreshGroupedBindingsAfterDrain = true;
				}
				return item;
			}

			var ungrouped = UngroupedDeferredSource;
			var ungroupedItem = ItemsSource.GetItem(position);
			isDeferred = ungrouped is not null;
			if (ungrouped is { HasQueuedDeferredPositionChanges: true, DeferredGroupSnapshot: null })
			{
				// This row came from the already-mutated live projection, not the snapshot
				// RecyclerView is about to apply. It cannot seed that snapshot.
				isDeferred = false;
				_refreshUngroupedBindingsAfterDrain = true;
			}
			return ungroupedItem;
		}

		private protected override void OnItemBound(RecyclerView.ViewHolder holder, object item, bool isDeferred)
		{
			if (holder is not SelectableViewHolder selectable)
				return;

			selectable.ClearBoundItem();
			// A tap observer may be attached after this row is already on screen.
			if (isDeferred)
			{
				selectable.BoundItem = item;
				selectable.HasBoundItem = true;
				selectable.CanSeedDeferredSnapshot = true;
			}
		}

		public override void OnViewRecycled(Object holder)
		{
			if (holder is SelectableViewHolder selectable)
			{
				if (ReferenceEquals(_clickedDeferredHolder, selectable))
					_clickedDeferredHolder = null;
				if (IsCurrentViewHolder(selectable) && RemoveCurrentViewHolder(selectable))
					selectable.Clicked -= SelectableClickedHandler;
				selectable.ClearBoundItem();
				selectable.UpdateIsSelected(false);
			}

			base.OnViewRecycled(holder);
		}

		/// <summary>
		/// Returns whether this adapter tracks <paramref name="holder"/>, without scanning the tracked holders.
		/// </summary>
		/// <remarks>
		/// <see cref="List{T}.Contains"/> would call Java.Lang.Object.Equals, a JNI IsSameObject call, for every
		/// tracked holder each time a recycled holder is bound again. While an adapter tracks a holder, the holder's
		/// <see cref="SelectableViewHolder.TrackingAdapter"/> is that adapter, or
		/// <see cref="SelectableViewHolder.SharedTracking"/> if another adapter has tracked it at the same time.
		/// </remarks>
		bool IsCurrentViewHolder(SelectableViewHolder holder)
		{
			var trackingAdapter = holder.TrackingAdapter;
			if (ReferenceEquals(trackingAdapter, this))
				return true;

			return ReferenceEquals(trackingAdapter, SelectableViewHolder.SharedTracking) && IndexOfCurrentViewHolder(holder) >= 0;
		}

		void AddCurrentViewHolder(SelectableViewHolder holder)
		{
			// One field can't name two adapters; a holder tracked by both is then found by scanning.
			holder.TrackingAdapter = holder.TrackingAdapter is null ? this : SelectableViewHolder.SharedTracking;
			_currentViewHolders.Add(holder);
		}

		bool RemoveCurrentViewHolder(SelectableViewHolder holder)
		{
			if (ReferenceEquals(holder.TrackingAdapter, this))
				holder.TrackingAdapter = null;

			// Scrolling forward recycles the holders bound longest ago, at the start of the list.
			// RemoveAt keeps the order the other holders are visited in.
			var index = IndexOfCurrentViewHolder(holder);
			if (index < 0)
				return false;

			_currentViewHolders.RemoveAt(index);
			return true;
		}

		// List<T>.IndexOf would call Java.Lang.Object.Equals; each holder has a single managed peer.
		int IndexOfCurrentViewHolder(SelectableViewHolder holder)
		{
			for (int i = 0; i < _currentViewHolders.Count; i++)
			{
				if (ReferenceEquals(_currentViewHolders[i], holder))
					return i;
			}

			return -1;
		}

		internal void ClearPlatformSelection()
		{
			for (int i = 0; i < _currentViewHolders.Count; i++)
			{
				_currentViewHolders[i].IsSelected = false;
			}
		}

		internal void UpdateSelectionMode()
		{
			ReleaseUnusedSnapshots();
			var selectionEnabled = ItemsView.SelectionMode != SelectionMode.None;
			// A selection-only refresh can reclaim a native listener slot the app has cleared.
			var selectionOnly = !ItemsView.IsItemTapEnabled;
			// Selection-only mode changes used to clear even an app-installed row listener.
			var clearSelectionListener = !selectionEnabled && selectionOnly;
			foreach (var holder in _currentViewHolders)
			{
				if (holder.UsesAdapterClickPolicy)
					UpdateClickListener(holder, clearSelectionListener, refreshSelectionListener: selectionOnly);
				else
					holder.UpdateClickListener(selectionEnabled, clearSelectionListener: clearSelectionListener, refreshSelectionListener: selectionOnly);
			}
		}

		internal void UpdateItemTapEnabled()
		{
			var tapEnabled = ItemsView.IsItemTapEnabled;
			if (tapEnabled != _itemTapWasEnabled)
			{
				_itemTapWasEnabled = tapEnabled;
				_pendingGroupedSnapshotSeeds = null;
				if (ItemsSource is ObservableGroupedSource { HasDeferredItems: true } groupedSource)
				{
					groupedSource.UpdateTapSelectionRetention(ItemsView, tapEnabled);
					if (tapEnabled)
						groupedSource.InitializeDeferredItems();
				}
				else if (tapEnabled && UngroupedDeferredSource is { } source)
					SeedDeferredSnapshot(source);
				else
				{
					_seedDeferredSnapshotAfterDrain = false;
					ReleaseUnusedUngroupedSnapshot();
				}
			}

			if (tapEnabled && ItemsSource is ObservableGroupedSource { HasDeferredItems: true } grouped &&
				_recyclerView is { } attachment && attachment.TryGetTarget(out var recyclerView))
			{
				for (int i = 0; i < _currentViewHolders.Count; i++)
				{
					var holder = _currentViewHolders[i];
					if (!holder.HasBoundItem)
						continue;

					var position = holder.BindingAdapterPosition;
					if (position < 0 || position >= grouped.Count || grouped.IsHeader(position) || grouped.IsFooter(position))
						continue;

					var (groupIndex, index) = grouped.GetGroupAndIndex(position);
					var source = grouped.GetGroupItemsViewSource(groupIndex);
					if (source is not (ListSource { HasDeferredItems: true } or ObservableItemsSource { HasDeferredItems: true }) ||
						source.IsHeader(index) || source.IsFooter(index) || ReferenceEquals(holder.BoundItem, source.GetItem(index)))
						continue;

					// Sibling edits while tapping was disabled can replace snapshots without rebinding these rows.
					if (recyclerView.IsComputingLayout)
						recyclerView.Post(() =>
						{
							if (ReferenceEquals(attachment, _recyclerView))
								UpdateItemTapEnabled();
						});
					else
						NotifyDataSetChanged();
					break;
				}
			}

			for (int i = 0; i < _currentViewHolders.Count; i++)
				UpdateClickListener(_currentViewHolders[i]);
		}

		void UpdateClickListener(SelectableViewHolder holder, bool clearSelectionListener = false, bool refreshSelectionListener = false)
		{
			if (!holder.UsesAdapterClickPolicy)
				return;

			var enabled = IsClickEnabled(holder);
			var tapFeedback = ItemsView.IsItemTapEnabled && holder.CanTrackClickListener;
			holder.UpdateClickListener(enabled, tapFeedback, clearSelectionListener: clearSelectionListener && !enabled,
				refreshSelectionListener: refreshSelectionListener);
		}

		internal void MarkPlatformSelection(SelectableItemsView selectableItemsView)
		{
			_clickedDeferredHolder = null;
			ReleaseUnusedSnapshots();
			if (_currentViewHolders.Count == 0)
			{
				return;
			}

			_selectedSet.Clear();
			int? selectedDeferredPosition = null;
			HashSet<object> boundItemSelection = null;

			switch (selectableItemsView.SelectionMode)
			{
				case SelectionMode.None:
					ClearPlatformSelection();
					return;

				case SelectionMode.Single:
					var selectedItem = selectableItemsView.SelectedItem;
					if (selectedItem == null)
					{
						ClearPlatformSelection();
						return;
					}

					_selectedSet.Add(selectedItem);
					if (UsesDeferredSelectionPosition)
						selectedDeferredPosition = GetPositionForItem(selectedItem);
					break;

				case SelectionMode.Multiple:
					var selectedItems = selectableItemsView.SelectedItems;
					if (selectedItems == null || selectedItems.Count == 0)
					{
						ClearPlatformSelection();
						return;
					}

					_selectedSet.UnionWith(selectedItems);
					if (ReferenceEquals(selectableItemsView, ItemsView))
						boundItemSelection = _selectedSet;
					break;

				default:
					return;
			}

			for (int i = 0; i < _currentViewHolders.Count; i++)
			{
				var holder = _currentViewHolders[i];
				if (holder.BindingAdapterPosition >= 0)
				{
					var position = holder.BindingAdapterPosition;
					bool shouldBeSelected = selectedDeferredPosition is int selectedPosition
						? IsDeferredPositionSelected(position, selectedPosition, holder, selectableItemsView.SelectedItem)
						: _selectedSet.Contains(GetItem(holder, position, boundItemSelection));

					if (holder.IsSelected != shouldBeSelected)
					{
						holder.IsSelected = shouldBeSelected;
					}
				}
			}
		}

		int[] GetSelectedPositions()
		{
			switch (ItemsView.SelectionMode)
			{
				case SelectionMode.None:
					return Array.Empty<int>();

				case SelectionMode.Single:
					var selectedItem = ItemsView.SelectedItem;
					if (selectedItem == null)
					{
						return Array.Empty<int>();
					}

					return new int[1] { GetPositionForItem(selectedItem) };

				case SelectionMode.Multiple:
					var selectedItems = ItemsView.SelectedItems;
					var result = new int[selectedItems.Count];

					for (int n = 0; n < result.Length; n++)
					{
						result[n] = GetPositionForItem(selectedItems[n]);
					}

					return result;
			}

			return Array.Empty<int>();
		}

		protected override bool IsSelectionEnabled(ViewGroup parent, int viewType)
		{
			if (ItemsView == null)
			{
				return false;
			}
			// Disable click listeners when items can be neither selected nor tapped to prevent TalkBack from announcing items as clickable
			return IsItemClickEnabled;
		}

		bool IsItemClickEnabled => ItemsView.SelectionMode != SelectionMode.None ||
			(ItemsView.IsItemTapEnabled && ItemsView.IsEnabled);

		// Goes through IsSelectionEnabled so that adapters overriding it keep control over which items are clickable
		bool IsClickEnabled(SelectableViewHolder holder)
		{
			RecyclerView recyclerView = null;
			_recyclerView?.TryGetTarget(out recyclerView);
			var parent = holder.ItemView.Parent as ViewGroup ?? recyclerView;

			return IsSelectionEnabled(parent, holder.ItemViewType);
		}

		public override void OnAttachedToRecyclerView(RecyclerView recyclerView)
		{
			base.OnAttachedToRecyclerView(recyclerView);
			_recyclerView = new WeakReference<RecyclerView>(recyclerView);
		}

		public override void OnDetachedFromRecyclerView(RecyclerView recyclerView)
		{
			_recyclerView = null;
			_clickedDeferredHolder = null;
			_seedDeferredSnapshotAfterDrain = false;
			_refreshUngroupedBindingsAfterDrain = false;
			_refreshGroupedBindingsAfterDrain = false;
			_pendingGroupedSnapshotSeeds = null;
			base.OnDetachedFromRecyclerView(recyclerView);
		}

		bool PositionIsSelected(int position, SelectableViewHolder holder)
		{
			if (ItemsView.SelectionMode == SelectionMode.None)
				return false;

			if (TryGetBoundItem(holder, position, out var boundItem, checkDeferredPosition: false))
			{
				if (ItemsView.SelectionMode == SelectionMode.Single && UsesDeferredSelectionPosition)
					return ItemsView.SelectedItem is { } selectedItem && ItemsEqual(boundItem, selectedItem) &&
						IsDeferredPositionSelected(position, GetDeferredSelectionPosition(position, holder, selectedItem), holder, selectedItem);

				return IsBoundItemSelected(boundItem);
			}

			var selectedPositions = GetSelectedPositions();
			foreach (var selectedPosition in selectedPositions)
			{
				case SelectionMode.Single:
					var selectedItem = ItemsView.SelectedItem;
					return selectedItem is not null && GetPositionForItem(selectedItem) == position;

				case SelectionMode.Multiple:
					var selectedItems = ItemsView.SelectedItems;
					for (int n = 0; n < selectedItems.Count; n++)
					{
						if (GetPositionForItem(selectedItems[n]) == position)
						{
							return true;
						}
					}

					return false;
			}

			return false;
		}

		static bool ItemsEqual(object item, object selectedItem) =>
			item == selectedItem || (item is not null && item.Equals(selectedItem));

		bool UsesDeferredSelectionPosition => (ItemsView.IsItemTapEnabled || _hasUsedDeferredTapIdentity) &&
			(ItemsSource is ObservableGroupedSource { HasDeferredItems: true } || HasUngroupedDeferredItems);

		ObservableItemsSource UngroupedDeferredSource => ItemsSource switch
		{
			ObservableItemsSource { HasDeferredItems: true } observable => observable,
			UngroupedItemsSource ungrouped => ungrouped.DeferredItemsSource,
			_ => null
		};

		bool HasUngroupedDeferredItems => UngroupedDeferredSource is not null;

		void ReleaseUnusedSnapshots()
		{
			if (ItemsSource is ObservableGroupedSource { HasDeferredItems: true } grouped)
				grouped.ReleaseUnusedChildSnapshots(ItemsView);
			else
				ReleaseUnusedUngroupedSnapshot();
		}

		void ReleaseUnusedUngroupedSnapshot()
		{
			if (ItemsView.IsItemTapEnabled || UngroupedDeferredSource is not { HasQueuedDeferredChanges: false } source)
				return;

			var hasSelection = ItemsView.SelectionMode switch
			{
				SelectionMode.Single => ItemsView.SelectedItem is not null,
				SelectionMode.Multiple => ItemsView.SelectedItems?.Count > 0,
				_ => false
			};
			if (!hasSelection)
			{
				source.ReleaseDeferredItems();
				_hasUsedDeferredTapIdentity = false;
			}
		}

		int GetDeferredSelectionPosition(int position, SelectableViewHolder holder, object selectedItem)
		{
			// A click can select a later equal row. Use its holder's current position, not an index
			// cached before items could be inserted or removed.
			if (_clickedDeferredHolder is { HasBoundItem: true } clicked && ItemsEqual(clicked.BoundItem, selectedItem))
			{
				var clickedPosition = ReferenceEquals(clicked, holder) ? position : clicked.BindingAdapterPosition;
				if (clickedPosition >= 0)
					return clickedPosition;
			}

			return GetPositionForItem(selectedItem);
		}

		bool IsDeferredPositionSelected(int position, int selectedPosition, SelectableViewHolder holder, object selectedItem) =>
			position == selectedPosition ||
			// An ungrouped enumerable can produce new instances on every read. In that case only
			// the holder that is still bound to the exact selected instance should be marked.
			(selectedPosition < 0 && HasUngroupedDeferredItems && holder.HasBoundItem && ReferenceEquals(holder.BoundItem, selectedItem));

		bool IsBoundItemSelected(object item, HashSet<object> selectedSet = null) => ItemsView.SelectionMode switch
		{
			SelectionMode.Single => ItemsView.SelectedItem is { } selectedItem && ItemsEqual(item, selectedItem),
			SelectionMode.Multiple => ItemsView.SelectedItems is { } selectedItems &&
				(selectedSet is not null && selectedItems is SelectionList { UsesDefaultContains: true }
					? selectedSet.Contains(item)
					: selectedItems.Contains(item)),
			_ => false
		};

		void SelectableClicked(object sender, int adapterPosition)
		{
			if (!ItemsView.IsItemTapEnabled && ItemsView.SelectionMode == SelectionMode.None)
				return;

			if (adapterPosition >= 0 && adapterPosition < ItemsSource?.Count)
			{
				var item = GetItem(sender as SelectableViewHolder, adapterPosition);
				var tap = CreateItemTappedEventArgs(adapterPosition, item);
				var handler = ItemsView.Handler;
				var platformView = handler?.PlatformView;
				var attachment = _recyclerView;

				UpdateMauiSelection(item);
				if (handler is not null && (!ReferenceEquals(handler, ItemsView.Handler) ||
					!ReferenceEquals(platformView, handler.PlatformView)))
				{
					return;
				}

				// Sync Single selection even when a value-equal item suppresses PropertyChanged.
				if (ReferenceEquals(attachment, _recyclerView) && ItemsView.SelectedItem is not null &&
					ItemsView.SelectionMode == SelectionMode.Single && sender is SelectableViewHolder clickedHolder)
				{
					ClearPlatformSelection();
					clickedHolder.IsSelected = true;
					if (HasUngroupedDeferredItems && UsesDeferredSelectionPosition)
						_clickedDeferredHolder = clickedHolder;
				}

				ItemsView.SendItemTapped(tap);
			}
		}

		object GetItem(SelectableViewHolder holder, int position, HashSet<object> selectedSet = null) =>
			TryGetBoundItem(holder, position, out var item, selectedSet) ? item : ItemsSource.GetItem(position);

		bool TryGetBoundItem(SelectableViewHolder holder, int position, out object item, HashSet<object> selectedSet = null,
			bool checkDeferredPosition = true)
		{
			// Keep the legacy lookup until opt-in. A projected selection must still be toggleable
			// after the last observer is removed. During binding HasBoundItem already describes this position.
			if (holder is { HasBoundItem: true } &&
				(ItemsView.IsItemTapEnabled || (_hasUsedDeferredTapIdentity && IsBoundItemSelected(holder.BoundItem, selectedSet))) &&
				(!checkDeferredPosition || HasDeferredItems(position)))
			{
				_hasUsedDeferredTapIdentity = true;
				item = holder.BoundItem;
				return true;
			}

			item = null;
			return false;
		}

		bool HasDeferredItems(int position)
		{
			if (ItemsSource is ObservableGroupedSource { HasDeferredItems: true } grouped)
			{
				var (groupIndex, _) = grouped.GetGroupAndIndex(position);
				return groupIndex >= 0 &&
					grouped.GetGroupItemsViewSource(groupIndex) is
						ObservableItemsSource { HasDeferredItems: true } or ListSource { HasDeferredItems: true };
			}

			return HasUngroupedDeferredItems;
		}

		ItemTappedEventArgs CreateItemTappedEventArgs(int adapterPosition, object item)
		{
			if (!ItemsView.IsItemTapEnabled)
			{
				return null;
			}

			if (ItemsView is GroupableItemsView { IsGrouped: true } && ItemsSource is IGroupableItemsViewSource groupableSource)
			{
				var (groupIndex, indexInGroup) = groupableSource.GetGroupAndIndex(adapterPosition);

				if (groupIndex >= 0)
				{
					if (groupableSource is ObservableGroupedSource groupedSource)
					{
						return groupedSource.CreateItemTappedEventArgs(item, adapterPosition, groupIndex);
					}

					// Positions within a group include the group header, when there is one
					if (groupableSource.GetGroupItemsViewSource(groupIndex)?.HasHeader == true)
					{
						indexInGroup--;
					}

					// The shared resolver uses filtered group indices, like GetGroupAndIndex.
					return ItemsView.CreateItemTappedEventArgs(item, groupableSource.GetGroup(groupIndex), groupIndex, indexInGroup);
				}
			}

			return ItemsView.CreateItemTappedEventArgs(item, null, -1, adapterPosition - (ItemsSource.HasHeader ? 1 : 0));
		}

		void UpdateMauiSelection(object item)
		{
			var mode = ItemsView.SelectionMode;

			switch (mode)
			{
				case SelectionMode.None:
					// Selection's not even on, so there's nothing to do here
					return;
				case SelectionMode.Single:
					ItemsView.SelectedItem = item;
					return;
				case SelectionMode.Multiple:
					var selectedItems = ItemsView.SelectedItems;

					if (selectedItems.Contains(item))
					{
						selectedItems.Remove(item);
					}
					else
					{
						selectedItems.Add(item);
					}
					return;
			}
		}
	}
}
