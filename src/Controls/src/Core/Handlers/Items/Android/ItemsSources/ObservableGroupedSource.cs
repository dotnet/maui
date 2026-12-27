#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class ObservableGroupedSource : IGroupableItemsViewSource, ICollectionChangedNotifier, IObservableItemsViewSource
	{
		readonly GroupableItemsView _groupableItemsView;
		readonly ICollectionChangedNotifier _notifier;
		readonly IList _liveGroupSource;
		IList _dispatchedGroupSource;
		IList _groupSource => _dispatchedGroupSource ?? _liveGroupSource;
		List<IItemsViewSource> _groups = new List<IItemsViewSource>();
		readonly List<(object Group, int SourceIndex)> _displayedGroups = new();
		readonly bool _hasGroupHeaders;
		readonly bool _hasGroupFooters;
		readonly GroupOffsetTable _groupOffsets = new GroupOffsetTable();
		bool _hasLiveCountGroups;
		bool _buildingGroupOffsets;
		bool _disposed;
		int _queuedOuterChanges;
		ConditionalWeakTable<object, object> _tapSelections;
		bool _releaseChildSnapshotsAfterDrain;
		static readonly object NullTapSelection = new();
		readonly WeakNotifyCollectionChangedProxy _proxy;
		readonly NotifyCollectionChangedEventHandler _collectionChanged;
		WeakEventProxyFinalizer _weakProxyFinalizer;

		public int Count
		{
			get
			{
				return (HasHeader ? 1 : 0)
					 + (HasFooter ? 1 : 0)
					 + (TryGetGroupOffsets(out var offsets) ? offsets.TotalCount : CountItemsInGroups(0, _groups.Count));
			}
		}

		internal int GroupCount => _groups.Count;
		internal bool HasDeferredItems { get; private set; }
		internal event Action<int, int> ItemsInvalidating;
		internal event Action<ObservableItemsSource> DeferredChangesDrained;

		internal void InitializeDeferredItems()
		{
			var groups = _groups;
			for (int i = 0; i < groups.Count && ReferenceEquals(groups, _groups); i++)
			{
				if (groups[i] is ObservableItemsSource { HasDeferredItems: true } observable)
					observable.InitializeDeferredItems();
			}
		}

		internal bool HasQueuedDeferredChanges =>
			Volatile.Read(ref _queuedOuterChanges) != 0 ||
			_groups.Exists(static source => source is ObservableItemsSource { HasQueuedDeferredChanges: true });

		internal void OnChildDeferredChangesDrained(ObservableItemsSource source)
		{
			ReleaseChildSnapshotsAfterDrain();
			DeferredChangesDrained?.Invoke(source);
		}

		void ReleaseChildSnapshotsAfterDrain()
		{
			if (_releaseChildSnapshotsAfterDrain && _groupableItemsView is SelectableItemsView selectable)
				ReleaseUnusedChildSnapshots(selectable);
		}

		internal void NotifyChildItemsRemoved(ObservableItemsSource source, int start, int count)
		{
			var position = InvalidateChildItems(source, start, count);
			if (count == 1)
				_notifier.NotifyItemRemoved(this, position);
			else
				_notifier.NotifyItemRangeRemoved(this, position, count);
		}

		internal void NotifyChildItemsChanged(ObservableItemsSource source, int start, int count)
		{
			var position = InvalidateChildItems(source, start, count);
			if (count == 1)
				_notifier.NotifyItemChanged(this, position);
			else
				_notifier.NotifyItemRangeChanged(this, position, count);
		}

		int InvalidateChildItems(ObservableItemsSource source, int start, int count)
		{
			_groupOffsets.Invalidate();
			var position = GetAbsolutePosition(source, start);
			ItemsInvalidating?.Invoke(position, count);
			return position;
		}

		public bool HasHeader { get; set; }
		public bool HasFooter { get; set; }
		public bool ObserveChanges { get; set; } = true;

		public ObservableGroupedSource(GroupableItemsView groupableItemsView, ICollectionChangedNotifier notifier)
		{
			_groupableItemsView = groupableItemsView;
			_notifier = notifier;
			var groupSource = groupableItemsView.ItemsSource;
			_liveGroupSource = groupSource as IList ?? new ListSource(groupSource);

			_hasGroupFooters = groupableItemsView.GroupFooterTemplate != null;
			_hasGroupHeaders = groupableItemsView.GroupHeaderTemplate != null;

			if (_groupSource is INotifyCollectionChanged incc)
			{
				_collectionChanged = CollectionChanged;
				_proxy = new WeakNotifyCollectionChangedProxy(incc, _collectionChanged);
				WeakEventProxyFinalizer.Track(ref _weakProxyFinalizer, _proxy);
			}

			UpdateGroupTracking();
		}

		public void Dispose()
		{
			Dispose(true);
		}

		public bool IsFooter(int position)
		{
			if (!HasFooter)
			{
				return false;
			}

			return position == Count - 1;
		}

		public bool IsHeader(int position)
		{
			return HasHeader && position == 0;
		}

		public bool IsGroupHeader(int position)
		{
			if (IsFooter(position) || IsHeader(position))
			{
				return false;
			}

			var (group, inGroup) = GetGroupAndIndex(position);

			return _groups[group].IsHeader(inGroup);
		}

		public bool IsGroupFooter(int position)
		{
			if (IsFooter(position) || IsHeader(position))
			{
				return false;
			}

			var (group, inGroup) = GetGroupAndIndex(position);

			return _groups[group].IsFooter(inGroup);
		}

		public int GetPosition(object item)
		{
			int previousGroupsOffset = 0;

			for (int groupIndex = 0; groupIndex < _groups.Count; groupIndex++)
			{
				if (_displayedGroups[groupIndex].Group.Equals(item))
				{
					return AdjustPositionForHeader(groupIndex);
				}

				var group = _groups[groupIndex];
				var inGroup = group.GetPosition(item);

				if (inGroup > -1)
				{
					return AdjustPositionForHeader(previousGroupsOffset + inGroup);
				}

				previousGroupsOffset += group.Count;
			}

			return -1;
		}

		public object GetItem(int position) => GetItem(position, out _, out _);

		internal object GetItem(int position, out bool isDeferred, out bool fromUnappliedRows)
		{
			var (group, inGroup) = GetGroupAndIndex(position);
			var source = _groups[group];
			fromUnappliedRows = false;

			if (!IsHeader(position) && !IsFooter(position) &&
				(source.IsFooter(inGroup) || source.IsHeader(inGroup)))
			{
				isDeferred = false;
				return GetGroup(group);
			}

			isDeferred = source is ObservableItemsSource { HasDeferredItems: true } or ListSource { HasDeferredItems: true };
			fromUnappliedRows = source is ObservableItemsSource { HasQueuedDeferredPositionChanges: true, DeferredGroupSnapshot: null };
			return source.GetItem(inGroup);
		}

		public object GetGroup(int groupIndex)
		{
			return _displayedGroups[groupIndex].Group;
		}

		internal void KeepDisplayedItem(int position, object item, HashSet<ObservableItemsSource> eligibleSources = null)
		{
			if (Volatile.Read(ref _queuedOuterChanges) != 0 || (uint)position >= (uint)Count ||
				IsHeader(position) || IsFooter(position))
				return;

			var (group, index) = GetGroupAndIndex(position);
			if ((uint)group < (uint)_groups.Count &&
				_groups[group] is ObservableItemsSource { HasDeferredItems: true, HasQueuedDeferredChanges: false } source &&
				(eligibleSources is null || eligibleSources.Contains(source)) &&
				!source.IsHeader(index) && !source.IsFooter(index))
			{
				source.KeepDisplayedItem(index, item);
			}
		}

		internal ItemTappedEventArgs CreateItemTappedEventArgs(object item, int position, int groupIndex)
		{
			// The adapter position includes the collection header and group footers, and may omit group headers.
			var itemIndex = position - (HasHeader ? 1 : 0) - (_hasGroupFooters ? groupIndex : 0) +
				(_hasGroupHeaders ? 0 : groupIndex + 1);

			return new ItemTappedEventArgs(_displayedGroups[groupIndex].Group, item, itemIndex);
		}

		internal int GetGroupHeaderPosition(int? groupIndex, object group)
		{
			if (!_hasGroupHeaders)
				return -1;

			int position = 0;
			for (int i = 0; i < _displayedGroups.Count; i++)
			{
				var displayed = _displayedGroups[i];
				if (groupIndex.HasValue ? displayed.SourceIndex == groupIndex.Value : Equals(displayed.Group, group))
					return AdjustPositionForHeader(position);

				position += _groups[i].Count;
			}

			return -1;
		}

		public IItemsViewSource GetGroupItemsViewSource(int groupIndex)
		{
			// The uint cast is being used as an optimization to handle both negative numbers and out-of-bounds indices in a single comparison
			if ((uint)groupIndex >= (uint)_groups.Count)
			{
				System.Diagnostics.Debug.WriteLine($"Invalid Group index: {groupIndex}, Group count: {_groups.Count}");
				return null;
			}

			return _groups[groupIndex];
		}

		// The ICollectionChangedNotifier methods are called by child observable items sources (i.e., the groups)
		// This class can then translate their local changes into global positions for upstream notification 
		// (e.g., to the actual RecyclerView.Adapter, so that it can notify the RecyclerView and handle animating
		// the changes)
		public void NotifyDataSetChanged()
		{
			// A full refresh also invalidates old positions past the new count.
			ItemsInvalidating?.Invoke(0, int.MaxValue);
			// A queued outer edit has not updated the displayed group indices yet.
			if (_dispatchedGroupSource is null && Volatile.Read(ref _queuedOuterChanges) != 0)
				_groupOffsets.Invalidate();
			else
				UpdateGroupTracking(childChange: true);
			_notifier.NotifyDataSetChanged();
			OnGroupTrackingChanged();
		}

		public void NotifyItemChanged(IItemsViewSource group, int localIndex)
		{
			_groupOffsets.Invalidate();
			localIndex = GetAbsolutePosition(group, localIndex);
			_notifier.NotifyItemChanged(this, localIndex);
		}

		public void NotifyItemInserted(IItemsViewSource group, int localIndex)
		{
			_groupOffsets.Invalidate();
			localIndex = GetAbsolutePosition(group, localIndex);
			_notifier.NotifyItemInserted(this, localIndex);
		}

		public void NotifyItemMoved(IItemsViewSource group, int localFromIndex, int localToIndex)
		{
			_groupOffsets.Invalidate();
			localFromIndex = GetAbsolutePosition(group, localFromIndex);
			localToIndex = GetAbsolutePosition(group, localToIndex);
			_notifier.NotifyItemMoved(this, localFromIndex, localToIndex);
		}

		public void NotifyItemRangeChanged(IItemsViewSource group, int localStartIndex, int count)
		{
			_groupOffsets.Invalidate();
			localStartIndex = GetAbsolutePosition(group, localStartIndex);
			_notifier.NotifyItemRangeChanged(this, localStartIndex, count);
		}

		public void NotifyItemRangeInserted(IItemsViewSource group, int localIndex, int count)
		{
			_groupOffsets.Invalidate();
			localIndex = GetAbsolutePosition(group, localIndex);
			_notifier.NotifyItemRangeInserted(this, localIndex, count);
		}

		public void NotifyItemRangeRemoved(IItemsViewSource group, int localIndex, int count)
		{
			_groupOffsets.Invalidate();
			localIndex = GetAbsolutePosition(group, localIndex);
			_notifier.NotifyItemRangeRemoved(this, localIndex, count);
		}

		public void NotifyItemRemoved(IItemsViewSource group, int localIndex)
		{
			_groupOffsets.Invalidate();
			localIndex = GetAbsolutePosition(group, localIndex);
			_notifier.NotifyItemRemoved(this, localIndex);
		}

		protected virtual void Dispose(bool disposing)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;

			if (disposing)
			{
				ItemsInvalidating = null;
				DeferredChangesDrained = null;
				ClearGroupTracking();

				if (_proxy is not null)
				{
					_proxy.Unsubscribe();
					WeakEventProxyFinalizer.Untrack(_weakProxyFinalizer, _proxy);
				}
			}
		}

		/// <summary>
		/// Drops the cached group offsets. Call this after changing the item count of a group while change
		/// observation is disabled (as <see cref="ReorderableItemsViewAdapter{TItemsView, TItemsViewSource}"/> does),
		/// since no notification will reach this source in that case.
		/// </summary>
		internal void InvalidateGroupOffsets()
		{
			_groupOffsets.Invalidate();
		}

		bool TryGetGroupOffsets(out GroupOffsetTable offsets)
		{
			offsets = _groupOffsets;
			if (_hasLiveCountGroups || _buildingGroupOffsets)
				return false;

			if (!offsets.IsValid)
			{
				_buildingGroupOffsets = true;
				try
				{
					var groups = _groups;
					offsets.Reset(groups.Count);
					for (int n = 0; n < groups.Count && ReferenceEquals(groups, _groups); n++)
						offsets.Append(groups[n].Count);
					offsets.Complete();
				}
				finally
				{
					_buildingGroupOffsets = false;
				}
			}

			// Count can synchronously notify a change. If this build became stale, use live counts
			// for this read rather than publishing partial offsets or retrying without a bound.
			return offsets.IsValid;
		}

		void UpdateGroupTracking(NotifyCollectionChangedEventArgs change = null, int resolvedAddIndex = -1, bool childChange = false)
		{
			Dictionary<int, IItemsViewSource> snapshots = null;
			HashSet<IItemsViewSource> retainedSources = null;
			if ((change is not null || childChange) && HasDeferredItems && _groupableItemsView is SelectableItemsView selectable)
			{
				var tapEnabled = selectable.IsItemTapEnabled;
				var selected = tapEnabled ? null : GetActiveTapSelections(selectable);
				for (int i = 0; i < _groups.Count; i++)
				{
					var source = _groups[i];
					if (source is not (ListSource { HasDeferredItems: true } or ObservableItemsSource { HasDeferredItems: true }))
						continue;

					var (group, oldIndex) = _displayedGroups[i];
					var newIndex = childChange ? oldIndex : MapSourceIndex(oldIndex, change, resolvedAddIndex);
					if ((uint)newIndex < (uint)_groupSource.Count &&
						IsSameGroup(group, _groupSource[newIndex]) &&
						(tapEnabled || (selected is not null && ContainsSelection(source, selected))))
					{
						(snapshots ??= new()).Add(newIndex, source);
						(retainedSources ??= new()).Add(source);
					}
				}
			}

			ClearGroupTracking(retainedSources);

			for (int n = 0; n < _groupSource.Count; n++)
			{
				var group = _groupSource[n];

				if (group is IEnumerable list && group is not string) // Exclude string: it implements IEnumerable<char> but is a scalar value, not a group
				{
					var source = snapshots is not null && snapshots.TryGetValue(n, out var snapshot)
						? snapshot
						: ItemsSourceFactory.Create(list, _groupableItemsView, this);
					// Directly wrapped lists and observables can change before this source sees a notification.
					_hasLiveCountGroups |= (list is IList && source is ListSource)
						|| source is ObservableItemsSource { HasLiveCount: true };
					HasDeferredItems |= source is ObservableItemsSource { HasDeferredItems: true } or
						ListSource { HasDeferredItems: true };
					source.HasFooter = _hasGroupFooters;
					source.HasHeader = _hasGroupHeaders;
					_groups.Add(source);
					_displayedGroups.Add((group, n));
				}
			}
		}

		static bool ContainsSelection(IItemsViewSource source, HashSet<object> selected)
		{
			IList items = source switch
			{
				ListSource list => list.Items,
				ObservableItemsSource observable => observable.DeferredGroupSnapshot,
				_ => null
			};
			if (items is null)
				return false;

			for (int i = 0; i < items.Count; i++)
			{
				if (selected.Contains(items[i] ?? NullTapSelection))
					return true;
			}

			return false;
		}

		internal void UpdateTapSelectionRetention(SelectableItemsView selectable, bool tapEnabled)
		{
			_tapSelections = null;
			_releaseChildSnapshotsAfterDrain = false;
			if (tapEnabled)
				return;

			if (selectable.SelectionMode == SelectionMode.Single && selectable.SelectedItem is { } item)
			{
				Capture(item);
			}
			else if (selectable.SelectionMode == SelectionMode.Multiple)
			{
				var items = selectable.SelectedItems;
				for (int i = 0; i < items.Count; i++)
					Capture(items[i]);
			}

			ReleaseUnusedChildSnapshots(selectable, tapJustDisabled: true);

			void Capture(object selected) =>
				(_tapSelections ??= new()).TryAdd(selected ?? NullTapSelection, NullTapSelection);
		}

		internal void ReleaseUnusedChildSnapshots(SelectableItemsView selectable, bool tapJustDisabled = false)
		{
			if (selectable.IsItemTapEnabled || (!tapJustDisabled && _tapSelections is null && !_releaseChildSnapshotsAfterDrain))
				return;

			// Until notifications drain, adapter positions still use the applied child counts.
			_releaseChildSnapshotsAfterDrain = HasQueuedDeferredChanges;
			if (_releaseChildSnapshotsAfterDrain)
				return;

			var selected = GetActiveTapSelections(selectable);
			if (selected is null)
				_tapSelections = null;
			foreach (var group in _groups)
			{
				if (group is ObservableItemsSource { DeferredGroupSnapshot: not null } observable &&
					(selected is null || !ContainsSelection(observable, selected)))
					observable.ReleaseDeferredItems();
			}
		}

		HashSet<object> GetActiveTapSelections(SelectableItemsView selectable)
		{
			// Do not retain items selected after tap opt-out or root rows that are no longer selected.
			if (_tapSelections is null)
				return null;

			HashSet<object> selected = null;
			if (selectable.SelectionMode == SelectionMode.Single)
			{
				if (selectable.SelectedItem is { } item && _tapSelections.TryGetValue(item, out _))
					selected = new(ReferenceEqualityComparer.Instance) { item };
			}
			else if (selectable.SelectionMode == SelectionMode.Multiple)
			{
				var items = selectable.SelectedItems;
				for (int i = 0; i < items.Count; i++)
				{
					var item = items[i] ?? NullTapSelection;
					if (_tapSelections.TryGetValue(item, out _))
						(selected ??= new(ReferenceEqualityComparer.Instance)).Add(item);
				}
			}

			return selected;
		}

		static int MapSourceIndex(int index, NotifyCollectionChangedEventArgs change, int resolvedAddIndex = -1)
		{
			var oldCount = change.OldItems?.Count ?? 0;
			var newCount = change.NewItems?.Count ?? 0;
			var oldIndex = change.OldStartingIndex;
			var newIndex = resolvedAddIndex >= 0 ? resolvedAddIndex : change.NewStartingIndex;
			if (index < 0 || (oldCount > 0 && oldIndex < 0) || (newCount > 0 && newIndex < 0))
				return -1;

			// Track occurrences by their indexes so repeated group references keep distinct rows.
			if (oldCount > 0 && index >= oldIndex)
			{
				if (index - oldIndex < oldCount)
					return change.Action == NotifyCollectionChangedAction.Move ? newIndex + index - oldIndex : -1;

				index -= oldCount;
			}

			return newCount > 0 && index >= newIndex ? index + newCount : index;
		}

		void ShiftDisplayedGroupIndices(NotifyCollectionChangedEventArgs change, int resolvedAddIndex = -1)
		{
			for (int i = 0; i < _displayedGroups.Count; i++)
			{
				var (group, index) = _displayedGroups[i];
				_displayedGroups[i] = (group, MapSourceIndex(index, change, resolvedAddIndex));
			}
		}

		void ClearGroupTracking(HashSet<IItemsViewSource> retainedSources = null)
		{
			_displayedGroups.Clear();
			_groupOffsets.Invalidate();
			_hasLiveCountGroups = false;
			HasDeferredItems = false;
			var groups = _groups;
			if (_buildingGroupOffsets)
				_groups = new List<IItemsViewSource>();

			for (int n = groups.Count - 1; n >= 0; n--)
			{
				if (retainedSources?.Contains(groups[n]) != true)
					groups[n].Dispose();
			}

			if (ReferenceEquals(groups, _groups))
				groups.Clear();
		}

		void CollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			if (!ObserveChanges)
			{
				return;
			}

			var dispatcher = _groupableItemsView.Dispatcher;
			if (dispatcher.IsDispatchRequired || Volatile.Read(ref _queuedOuterChanges) != 0)
			{
				DispatchCollectionChanged(dispatcher, args);
			}
			else
			{
				CollectionChanged(args, _dispatchedGroupSource is null ? null : new ArrayList(_liveGroupSource));
				OnGroupTrackingChanged();
			}
		}

		// Kept separate from CollectionChanged: the closure below captures args, and the compiler
		// allocates it on entry to the method that declares it, even on the synchronous path.
		void DispatchCollectionChanged(Microsoft.Maui.Dispatching.IDispatcher dispatcher, NotifyCollectionChangedEventArgs args)
		{
			// The indices in this notification describe this version of the outer list.
			Interlocked.Increment(ref _queuedOuterChanges);
			var dispatched = false;
			try
			{
				var groups = new ArrayList(_liveGroupSource);
				dispatched = dispatcher.Dispatch(() =>
				{
					try
					{
						CollectionChanged(args, groups);
					}
					finally
					{
						Interlocked.Decrement(ref _queuedOuterChanges);
					}

					OnGroupTrackingChanged();
				});
			}
			finally
			{
				if (!dispatched)
					Interlocked.Decrement(ref _queuedOuterChanges);
			}
		}

		void OnGroupTrackingChanged()
		{
			if (_disposed)
				return;

			// A retired child will not signal its drain, even if a callback was queued.
			ReleaseChildSnapshotsAfterDrain();
			DeferredChangesDrained?.Invoke(null);

			// Child enumeration can notify another change. Seed only after the outer change is applied.
			if (HasDeferredItems && _groupableItemsView.IsItemTapEnabled)
				InitializeDeferredItems();
		}

		void CollectionChanged(NotifyCollectionChangedEventArgs args, IList groups)
		{
			if (_disposed)
				return;

			var previous = _dispatchedGroupSource;
			_dispatchedGroupSource = groups;
			try
			{
				CollectionChanged(args);
			}
			finally
			{
				_dispatchedGroupSource = previous;
			}
		}

		void CollectionChanged(NotifyCollectionChangedEventArgs args)
		{
			switch (args.Action)
			{
				case NotifyCollectionChangedAction.Add:
					Add(args);
					break;
				case NotifyCollectionChangedAction.Remove:
					Remove(args);
					break;
				case NotifyCollectionChangedAction.Replace:
					Replace(args);
					break;
				case NotifyCollectionChangedAction.Move:
					Move(args);
					break;
				case NotifyCollectionChangedAction.Reset:
					Reload();
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
		}

		void Reload()
		{
			UpdateGroupTracking();
			_notifier.NotifyDataSetChanged();
		}

		void Add(NotifyCollectionChangedEventArgs args)
		{
			if (args.NewItems.Count == 0)
				return;

			var sourceIndex = args.NewStartingIndex;
			if (sourceIndex < 0 && (sourceIndex = ResolveAddedRangeIndex(args.NewItems)) < 0)
			{
				Reload();
				return;
			}

			var count = 0;

			foreach (var item in args.NewItems)
			{
				// Count only real groups (IEnumerable but not string); flat scalar items like strings
				// must not trigger a section insertion — they would cause _groups[groupIndex] to be
				// out-of-range after UpdateGroupTracking skips non-group items.
				// string implements IEnumerable<char> but is a scalar value, not a group.
				if (item is IEnumerable and not string)
				{
					count++;
				}
			}

			if (count == 0)
			{
				ShiftDisplayedGroupIndices(args, sourceIndex);
				return;
			}

			var previousGroupCount = _groups.Count;

			UpdateGroupTracking(args, sourceIndex);

			// Source indexes include scalars that do not appear in the displayed groups.
			var groupIndex = Math.Min(sourceIndex, _groups.Count - 1);
			while (groupIndex > 0 && _displayedGroups[groupIndex - 1].SourceIndex >= sourceIndex)
				groupIndex--;

			// Determine the absolute starting position and the number of items in the groups being added
			var absolutePosition = GetAbsolutePosition(_groups[groupIndex], 0);
			var itemCount = CountItemsInGroups(groupIndex, count);

			if (itemCount == 0)
			{
				if (previousGroupCount == 0 && GroupCount > 0)
				{
					_notifier.NotifyDataSetChanged();
				}

				return;
			}

			if (itemCount == 1)
			{
				_notifier.NotifyItemInserted(this, absolutePosition);
				return;
			}

			_notifier.NotifyItemRangeInserted(this, absolutePosition, itemCount);
		}

		int ResolveAddedRangeIndex(IList addedItems)
		{
			var start = -1;
			var first = addedItems[0];
			var lastPossibleStart = _groupSource.Count - addedItems.Count;
			for (var i = 0; i <= lastPossibleStart; i++)
			{
				if (!IsSameGroup(first, _groupSource[i]))
					continue;

				if (start >= 0)
					return -1;
				start = i;
			}

			if (start >= 0)
			{
				for (var i = 1; i < addedItems.Count; i++)
				{
					if (!IsSameGroup(addedItems[i], _groupSource[start + i]))
						return -1;
				}
			}
			return start;
		}

		static bool IsSameGroup(object expected, object current) =>
			ReferenceEquals(expected, current) || (current is ValueType && Equals(expected, current));

		void Remove(NotifyCollectionChangedEventArgs args)
		{
			var count = 0;

			foreach (var item in args.OldItems)
			{
				// Count only real groups (IEnumerable but not string); flat scalar items like strings
				// must not trigger a section removal — they would cause _groups[groupIndex] to be
				// out-of-range after UpdateGroupTracking skips non-group items.
				if (item is IEnumerable and not string)
				{
					count++;
				}
			}

			if (count == 0)
			{
				ShiftDisplayedGroupIndices(args);
				return;
			}

			var groupIndex = args.OldStartingIndex;

			if (groupIndex < 0)
			{
				// INCC implementation isn't giving us enough information to know where the removed groups was in the
				// collection. So the best we can do is a full reload.
				Reload();
				return;
			}

			// If we have a start index, we can be more clever about removing the group(s) (and get the nifty animations)
			var groupCount = args.OldItems.Count;

			var absolutePosition = GetAbsolutePosition(_groups[groupIndex], 0);

			// Figure out how many items are in the groups we're removing
			var itemCount = CountItemsInGroups(groupIndex, groupCount);
			var previousGroupCount = _groups.Count;

			UpdateGroupTracking(args);

			if (itemCount == 0)
			{
				if (previousGroupCount > 0 && GroupCount == 0)
				{
					_notifier.NotifyDataSetChanged();
				}

				return;
			}

			if (itemCount == 1)
			{
				_notifier.NotifyItemRemoved(this, absolutePosition);
				return;
			}

			_notifier.NotifyItemRangeRemoved(this, absolutePosition, itemCount);
		}

		void Replace(NotifyCollectionChangedEventArgs args)
		{
			var groupCount = args.NewItems.Count;

			if (groupCount != args.OldItems.Count)
			{
				// The original and replacement sets are of unequal size; this means that most everything currently in 
				// view will have to be updated. So just reload the whole thing.
				Reload();
				return;
			}

			var newStartIndex = args.NewStartingIndex > -1 ? args.NewStartingIndex : _groupSource.IndexOf(args.NewItems[0]);
			var oldStartIndex = args.OldStartingIndex > -1 ? args.OldStartingIndex : _groupSource.IndexOf(args.OldItems[0]);

			var newItemCount = CountItemsInGroups(newStartIndex, groupCount);
			var oldItemCount = CountItemsInGroups(oldStartIndex, groupCount);

			if (newItemCount != oldItemCount)
			{
				// The original and replacement sets are of unequal size; this means that most everything currently in 
				// view will have to be updated. So just reload the whole thing.
				Reload();
				return;
			}

			// We are replacing one set of items with a set of equal size; we can do a simple item or range notification 
			var firstGroupIndex = Math.Min(newStartIndex, oldStartIndex);
			var absolutePosition = GetAbsolutePosition(_groups[firstGroupIndex], 0);

			if (newItemCount == 1)
			{
				_notifier.NotifyItemChanged(this, absolutePosition);
				UpdateGroupTracking(args);
			}
			else
			{
				_notifier.NotifyItemRangeChanged(this, absolutePosition, newItemCount * 2);
				UpdateGroupTracking(args);
			}
		}

		void Move(NotifyCollectionChangedEventArgs args)
		{
			var start = Math.Min(args.OldStartingIndex, args.NewStartingIndex);
			var end = Math.Max(args.OldStartingIndex, args.NewStartingIndex) + args.NewItems.Count;

			var itemCount = CountItemsInGroups(start, end - start);
			var absolutePosition = GetAbsolutePosition(_groups[start], 0);

			// A range change does not remap holder positions to the moved groups.
			ItemsInvalidating?.Invoke(absolutePosition, itemCount);
			_notifier.NotifyItemRangeChanged(this, absolutePosition, itemCount);

			UpdateGroupTracking(args);
		}

		int GetAbsolutePosition(IItemsViewSource group, int indexInGroup)
		{
			var groupIndex = _groups.IndexOf(group);
			var runningIndex = groupIndex <= 0 ? 0 : TryGetGroupOffsets(out var offsets)
				? offsets.GetGroupStart(groupIndex)
				: CountItemsInGroups(0, _groups.IndexOf(group));

			return AdjustPositionForHeader(runningIndex + indexInGroup);
		}

		public (int group, int index) GetGroupAndIndex(int absolutePosition)
		{
			absolutePosition = AdjustIndexForHeader(absolutePosition);

			// The ItemsView header sits before every group; keep returning (0, 0) for it as before.
			if (absolutePosition < 0)
			{
				return (0, 0);
			}

			// This runs for every bind, view-type and span-size query, so it binary-searches cached group
			// offsets instead of walking the groups. The cache is dropped whenever a group or its items
			// change, including reorders made with ObserveChanges disabled (see InvalidateGroupOffsets).
			// Positions past the end resolve into the final group instead of indexing outside _groups.
			if (TryGetGroupOffsets(out var offsets))
				return offsets.GetGroupAndIndex(absolutePosition);

			var lastGroup = _groups.Count - 1;
			for (int group = 0; group < lastGroup; group++)
			{
				var count = _groups[group].Count;
				if (absolutePosition < count)
					return (group, absolutePosition);
				absolutePosition -= count;
			}

			return (Math.Max(lastGroup, 0), absolutePosition);
		}

		int AdjustIndexForHeader(int index)
		{
			return index - (HasHeader ? 1 : 0);
		}

		int AdjustPositionForHeader(int position)
		{
			return position + (HasHeader ? 1 : 0);
		}

		int CountItemsInGroups(int groupStartIndex, int groupCount)
		{
			var itemCount = 0;
			for (int n = 0; n < groupCount; n++)
			{
				itemCount += _groups[groupStartIndex + n].Count;
			}
			return itemCount;
		}
	}
}
