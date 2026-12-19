#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class ObservableGroupedSource : IGroupableItemsViewSource, ICollectionChangedNotifier, IObservableItemsViewSource
	{
		internal const string LiveGroupedRootLookupSwitch = "Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewLiveGroupedRootLookupEnabled";

		readonly GroupableItemsView _groupableItemsView;
		readonly ICollectionChangedNotifier _notifier;
		readonly IList _rootGroupSource;
		readonly IList _liveGroupSource;
		IList _dispatchedGroupSource;
		IList _appliedOuterGroups;
		IList _groupSource => _dispatchedGroupSource ?? _rootGroupSource;
		readonly IDispatcher _dispatcher;
		readonly bool _disposeGroupSource;
		readonly HashSet<Dictionary<IEnumerable, Queue<ObservableItemsSource>>> _pendingGroupSnapshots = new();
		Dictionary<IEnumerable, int> _observedGroupCounts;
		bool _dispatchStopped;
		Dictionary<IEnumerable, Queue<ObservableItemsSource>> _deliveringGroupSnapshots;
		Dictionary<IEnumerable, List<object>> _deliveringReplacementRows;
		List<IItemsViewSource> _groups = new List<IItemsViewSource>();
		Dictionary<IEnumerable, (MarshalingObservableCollection Snapshot, int Index, bool Repeated)> _groupSnapshots;
		readonly bool _hasGroupHeaders;
		readonly bool _hasGroupFooters;
		readonly GroupOffsetTable _groupOffsets = new GroupOffsetTable();
		int _liveCountGroups;
		int _deferredItemGroups;
		bool _buildingGroupOffsets;
		bool _disposed;
		bool _hasNonGroupItems;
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
		internal bool HasOnlyGroupedItems => !_hasNonGroupItems;
		internal int IndexOfGroupSource(IItemsViewSource source) => _groups.IndexOf(source);
		internal bool HasDeferredItems => _deferredItemGroups != 0;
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
			(HasDeferredItems && _groups.Exists(static source => source is ObservableItemsSource { HasQueuedDeferredChanges: true }));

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
			: this(groupableItemsView, notifier, null)
		{
		}

		internal ObservableGroupedSource(GroupableItemsView groupableItemsView, ICollectionChangedNotifier notifier, IDispatcher dispatcher)
		{
			_groupableItemsView = groupableItemsView;
			_notifier = notifier;
			var groupSource = groupableItemsView.ItemsSource;
			_dispatcher = dispatcher;
			if (dispatcher != null && groupSource is INotifyCollectionChanged)
			{
				if (AppContext.TryGetSwitch(LiveGroupedRootLookupSwitch, out var enabled) && enabled)
					_liveGroupSource = groupSource as IList;

				_rootGroupSource = new MarshalingObservableCollection.OwnedSnapshot(groupSource, dispatcher, recoverIndexlessAdd: true, isGroupedRoot: true)
				{
					PrepareChange = PrepareGroupChange,
					PreserveSynchronousIndexlessInsert = groupSource is IList
				};
				_observedGroupCounts = new(ReferenceEqualityComparer.Instance);
				UpdateObservableGroupCounts(_observedGroupCounts, _groupSource, 1);
				if (dispatcher is ItemsViewCollectionChangedDispatcher collectionDispatcher)
					collectionDispatcher.Disposed += ReleasePendingGroupSnapshots;
				_disposeGroupSource = true;
			}
			else
			{
				_rootGroupSource = groupSource as IList ?? new ListSource(groupSource);
			}

			_hasGroupFooters = groupableItemsView.GroupFooterTemplate != null;
			_hasGroupHeaders = groupableItemsView.GroupHeaderTemplate != null;

			if (_groupSource is INotifyCollectionChanged incc)
			{
				if (!_disposeGroupSource)
					_appliedOuterGroups = new ArrayList(_rootGroupSource);
				_collectionChanged = CollectionChanged;
				_proxy = new WeakNotifyCollectionChangedProxy(incc, _collectionChanged);
				WeakEventProxyFinalizer.Track(ref _weakProxyFinalizer, _proxy);
			}

			UpdateGroupTracking();
			if (dispatcher is ItemsViewCollectionChangedDispatcher groupedDispatcher)
				groupedDispatcher.GroupedSource = this;
		}

		internal bool IsUniqueGroupSnapshot(MarshalingObservableCollection snapshot) => GetUniqueGroupIndex(snapshot) >= 0;

		internal bool IsUniquePlainGroup(IList list, int index)
		{
			if (_hasNonGroupItems || _groups[index] is not ListSource source || !source.WrapsList(list))
				return false;

			for (int i = 0; i < _groups.Count; i++)
				if (i != index && _groups[i] is ListSource other && other.WrapsList(list))
					return false;
			return true;
		}

		internal int GetUniqueGroupIndex(MarshalingObservableCollection snapshot)
		{
			return GetGroupSnapshots().TryGetValue(snapshot.OriginalCollection, out var group) &&
				!group.Repeated && ReferenceEquals(group.Snapshot, snapshot) ? group.Index : -1;
		}

		internal bool HasOnlyGroupOccurrencesAfter(MarshalingObservableCollection snapshot, int index) =>
			GetFirstGroupOccurrenceIndex(snapshot) > index;

		internal int GetFirstGroupOccurrenceIndex(MarshalingObservableCollection snapshot) =>
			GetGroupSnapshots().TryGetValue(snapshot.OriginalCollection, out var group) ? group.Index : -1;

		internal MarshalingObservableCollection GetUniqueSnapshotForGroup(IEnumerable source) =>
			GetGroupSnapshots().TryGetValue(source, out var group) && !group.Repeated ? group.Snapshot : null;

		Dictionary<IEnumerable, (MarshalingObservableCollection Snapshot, int Index, bool Repeated)> GetGroupSnapshots()
		{
			if (_groupSnapshots is null)
			{
				_groupSnapshots = new(ReferenceEqualityComparer.Instance);
				for (int i = 0; i < _groups.Count; i++)
					if (_groups[i] is ObservableItemsSource { Snapshot: { } child })
					{
						if (_groupSnapshots.TryGetValue(child.OriginalCollection, out var first))
							_groupSnapshots[child.OriginalCollection] = (first.Snapshot, first.Index, true);
						else
							_groupSnapshots.Add(child.OriginalCollection, (child, i, false));
					}
			}
			return _groupSnapshots;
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
			var liveRoot = GetLiveGroupLookupSource();
			for (int groupIndex = 0; groupIndex < _groups.Count; groupIndex++)
			{
				if (Equals(GetGroupForLookup(groupIndex, liveRoot), item))
				{
					return AdjustPositionForHeader(groupIndex);
				}

				var group = _groups[groupIndex];
				var inGroup = group.GetPosition(item);

				if (inGroup > -1)
				{
					return AdjustPositionForHeader(previousGroupsOffset + inGroup);
				}

				// The opt-in can find an appended live group before any rows are staged.
				if (liveRoot is not null && !_hasNonGroupItems)
					for (var index = _groups.Count; index < liveRoot.Count; index++)
						if (liveRoot[index] is IEnumerable and not string && Equals(liveRoot[index], item))
							return AdjustPositionForHeader(index);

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

			isDeferred = IsDeferred(source);
			fromUnappliedRows = source is ObservableItemsSource { HasQueuedDeferredPositionChanges: true, DeferredGroupSnapshot: null };
			return source.GetItem(inGroup);
		}

		public object GetGroup(int groupIndex) => GetGroupForLookup(groupIndex, GetLiveGroupLookupSource());

		object GetGroupForLookup(int groupIndex, IList liveRoot)
		{
			if (liveRoot is not null)
			{
				if (!_hasNonGroupItems && (uint)groupIndex < (uint)liveRoot.Count && liveRoot[groupIndex] is IEnumerable and not string)
					return liveRoot[groupIndex];
				if (_hasNonGroupItems)
				{
					var remaining = groupIndex;
					for (var i = 0; i < liveRoot.Count; i++)
						if (liveRoot[i] is IEnumerable and not string && remaining-- == 0)
							return liveRoot[i];
				}
			}

			return GetStagedGroup(groupIndex);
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

			return new ItemTappedEventArgs(GetStagedGroup(groupIndex), item, itemIndex);
		}

		IList GetLiveGroupLookupSource() => _liveGroupSource is not null &&
			_dispatcher is ItemsViewCollectionChangedDispatcher { CanReadLiveGroupedRoot: true }
			? _liveGroupSource : null;

		internal object GetStagedGroup(int groupIndex) => GetGroupReference(_groups[groupIndex]);

		int GetTrackedHeaderIndex(IList root, int index)
		{
			if (!_hasGroupHeaders || (uint)index >= (uint)root.Count ||
				root[index] is not IEnumerable or string)
				return -1;

			if (ReferenceEquals(root, _groupSource) && _disposeGroupSource && !_hasNonGroupItems)
				return (uint)index < (uint)_groups.Count ? index : -1;

			int trackedIndex = 0;
			for (int i = 0; i < index; i++)
			{
				if (root[i] is IEnumerable and not string)
					trackedIndex++;
			}

			return (uint)trackedIndex < (uint)_groups.Count ? trackedIndex : -1;
		}

		internal IItemsViewSource GetGroupHeaderOccurrence(int index) =>
			GetTrackedHeaderIndex(GetAppliedGroupRoot(), index) is var trackedIndex && trackedIndex >= 0 ? _groups[trackedIndex] : null;

		IList GetAppliedGroupRoot() => _dispatchedGroupSource ?? _appliedOuterGroups ?? _rootGroupSource;

		internal int GetGroupHeaderPosition(int? groupIndex, object group, bool allowLiveLookup = false)
		{
			if (allowLiveLookup && GetLiveGroupLookupSource() is { } liveRoot)
			{
				var liveIndex = groupIndex ?? liveRoot.IndexOf(group);
				var trackedIndex = GetTrackedHeaderIndex(liveRoot, liveIndex);
				// Offsets are still staged; don't use a live ordinal if group membership changed across scalar slots.
				return trackedIndex == GetTrackedHeaderIndex(_groupSource, liveIndex)
					? GetGroupHeaderPositionForIndex(trackedIndex)
					: -1;
			}
			if (!_hasGroupHeaders)
				return -1;
			if (groupIndex.HasValue)
				return GetGroupHeaderPositionForIndex(GetTrackedHeaderIndex(GetAppliedGroupRoot(), groupIndex.Value));
			for (var i = 0; i < _groups.Count; i++)
				if (Equals(GetStagedGroup(i), group))
					return GetGroupHeaderPositionForIndex(i);
			return -1;
		}

		internal int GetGroupHeaderPosition(IItemsViewSource occurrence) =>
			occurrence is not null ? GetGroupHeaderPositionForIndex(_groups.IndexOf(occurrence)) : -1;

		int GetGroupHeaderPositionForIndex(int index) =>
			index >= 0 ? AdjustPositionForHeader(CountItemsInGroups(0, index)) : -1;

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
		public void NotifyDataSetChanged(bool itemsInserted = false)
		{
			_groupOffsets.Invalidate();
			if (_dispatchedGroupSource is null && Volatile.Read(ref _queuedOuterChanges) != 0)
			{
				NotifyAllItemsChanged(itemsInserted);
				return;
			}
			if (_dispatcher == null)
			{
				UpdateGroupTracking(preserveDeferredItems: true);
				NotifyAllItemsChanged(itemsInserted);
				OnGroupTrackingChanged();
				return;
			}

			// A non-observable root may have changed without notifying the adapter.
			if (!_disposeGroupSource && _groupSource is ListSource root)
				root.RefreshMaterializedItems();
			if (_disposeGroupSource || (_hasNonGroupItems == (_groupSource.Count != _groups.Count) && HasTrackedRootMembership()))
				RefreshMaterializedGroups();
			else
			{
				_groupSnapshots = null;
				if (_dispatcher is ItemsViewCollectionChangedDispatcher dispatcher)
					dispatcher.InvalidateGroupedBacklog();
				ReconcileGroupTracking(null, null, unstagedRoot: true);
			}
			NotifyAllItemsChanged(itemsInserted);
			OnGroupTrackingChanged();
		}

		void NotifyAllItemsChanged(bool itemsInserted = false)
		{
			ItemsInvalidating?.Invoke(0, int.MaxValue);
			_notifier.NotifyDataSetChanged(itemsInserted);
		}

		bool HasTrackedRootMembership()
		{
			var tracked = 0;
			for (int i = 0; i < _groupSource.Count; i++)
			{
				if (_groupSource[i] is not IEnumerable group || group is string)
					continue;
				if (tracked == _groups.Count)
					return false;

				if (!ReferenceEquals(group, GetGroupReference(_groups[tracked++])))
					return false;
			}
			return tracked == _groups.Count;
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
				if (_dispatcher is ItemsViewCollectionChangedDispatcher groupedDispatcher &&
					ReferenceEquals(groupedDispatcher.GroupedSource, this))
					groupedDispatcher.GroupedSource = null;
				ItemsInvalidating = null;
				DeferredChangesDrained = null;
				ClearGroupTracking();

				if (_proxy is not null)
				{
					_proxy.Unsubscribe();
					WeakEventProxyFinalizer.Untrack(_weakProxyFinalizer, _proxy);
				}
				if (_disposeGroupSource)
				{
					((MarshalingObservableCollection)_groupSource).Dispose();
					if (_dispatcher is ItemsViewCollectionChangedDispatcher collectionDispatcher)
						collectionDispatcher.Disposed -= ReleasePendingGroupSnapshots;
					ReleasePendingGroupSnapshots();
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

		internal bool TryGetGroupOffsets(out GroupOffsetTable offsets)
		{
			offsets = _groupOffsets;
			if (_liveCountGroups != 0 || _buildingGroupOffsets)
				return false;

			if (!offsets.IsValid)
			{
				_buildingGroupOffsets = true;
				try
				{
					var groups = _groups;
					var groupCount = groups.Count;
					offsets.Reset(groupCount);
					for (int n = 0; n < groupCount && n < groups.Count && ReferenceEquals(groups, _groups); n++)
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

		void UpdateGroupTracking(bool preserveDeferredItems = false)
		{
			Dictionary<int, IItemsViewSource> snapshots = null;
			HashSet<IItemsViewSource> retainedSources = null;
			if (preserveDeferredItems && HasDeferredItems)
			{
				var tapEnabled = _groupableItemsView.IsItemTapEnabled;
				var selected = tapEnabled ? null : GetActiveTapSelections(_groupableItemsView);
				for (int i = 0, groupIndex = 0; i < _groupSource.Count && groupIndex < _groups.Count; i++)
				{
					var group = _groupSource[i];
					if (group is not IEnumerable or string)
						continue;

					var source = _groups[groupIndex++];
					if (IsDeferred(source) && ReferenceEquals(group, GetGroupReference(source)) &&
						(tapEnabled || (selected is not null && ContainsSelection(source, selected))))
					{
						(snapshots ??= new()).Add(i, source);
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
					if (snapshots is not null && snapshots.TryGetValue(n, out var snapshot))
					{
						TrackGroupSource(snapshot);
						_groups.Add(snapshot);
					}
					else
						_groups.Add(CreateGroupSource(list));
				}
			}
			_groupOffsets.Invalidate();
			_hasNonGroupItems = _groupSource.Count != _groups.Count;
		}

		IItemsViewSource CreateGroupSource(IEnumerable group, Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared = null)
		{
			if (prepared?.TryGetValue(group, out var matches) == true &&
				matches.TryDequeue(out var source))
			{
				TrackGroupSource(source);
				source.ObserveChanges = true;
				return source;
			}

			var newSource = CreateGroupSourceCore(group);
			TrackGroupSource(newSource);
			return newSource;
		}

		static bool HasLiveCount(IItemsViewSource source) =>
			source is ListSource { HasLiveCount: true } or ObservableItemsSource { HasLiveCount: true };

		static bool IsDeferred(IItemsViewSource source) =>
			source is ListSource { HasDeferredItems: true } or ObservableItemsSource { HasDeferredItems: true };

		void TrackGroupSource(IItemsViewSource source)
		{
			if (HasLiveCount(source))
				_liveCountGroups++;
			if (IsDeferred(source))
				_deferredItemGroups++;
		}

		void UntrackGroupSource(IItemsViewSource source)
		{
			if (HasLiveCount(source))
				_liveCountGroups--;
			if (IsDeferred(source))
				_deferredItemGroups--;
		}

		IItemsViewSource CreateGroupSourceCore(IEnumerable group)
		{
			// Without a layout dispatcher, non-list observables can retain their live counts.
			var source = _dispatcher == null && group is INotifyCollectionChanged && group is not IList
				? new ObservableItemsSource(group, _groupableItemsView, this)
				: ItemsSourceFactory.Create(group, _groupableItemsView, this, _dispatcher);
			source.HasFooter = _hasGroupFooters;
			source.HasHeader = _hasGroupHeaders;
			return source;
		}

		void ReleasePendingGroupSnapshots()
		{
			lock (_pendingGroupSnapshots)
			{
				_dispatchStopped = true;
				foreach (var snapshots in _pendingGroupSnapshots)
					DisposeUnusedGroupSnapshots(snapshots);
				_pendingGroupSnapshots.Clear();
				_observedGroupCounts.Clear();
			}
		}

		static void UpdateObservableGroupCounts(Dictionary<IEnumerable, int> counts, IList items, int delta)
		{
			for (int i = 0; i < items.Count; i++)
			{
				if (items[i] is not (IEnumerable group and INotifyCollectionChanged))
					continue;

				counts.TryGetValue(group, out var count);
				if (count + delta <= 0)
					counts.Remove(group);
				else
					counts[group] = count + delta;
			}
		}

		internal Action PrepareGroupChange(NotifyCollectionChangedEventArgs args, bool deferred, Action deliver)
		{
			if (args.Action == NotifyCollectionChangedAction.Move)
				return deliver;

			lock (_pendingGroupSnapshots)
			{
				if (_disposed || _dispatchStopped)
					return deliver;

				Dictionary<IEnumerable, Queue<ObservableItemsSource>> snapshots = null;
				if (args is MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs reset)
				{
					// Compare with the previous root event, not with the possibly older delivered snapshot.
					var previous = _observedGroupCounts;
					_observedGroupCounts = new(ReferenceEqualityComparer.Instance);
					UpdateObservableGroupCounts(_observedGroupCounts, reset.Items, 1);
					// The last pending change can still be notifying observers when the queue is empty.
					var captureResetRows = reset.OriginalChange is null &&
						(deferred || _dispatcher is ItemsViewCollectionChangedDispatcher { CanReadLiveGroupedRoot: false });
					if (deferred || captureResetRows)
					{
						Dictionary<IEnumerable, List<object>> resetRows = null;
						foreach (var (group, count) in _observedGroupCounts)
						{
							previous.TryGetValue(group, out var previousCount);
							if (previousCount > 0 && captureResetRows && group is IList list)
							{
								// Capture silent edits now, without reading ahead of younger child notifications.
								(resetRows ??= new(ReferenceEqualityComparer.Instance)).Add(group, CaptureListRows(list));
							}
							if (deferred)
								for (int i = previousCount; i < count; i++)
									PrepareGroupSnapshot(ref snapshots, group);
						}
						if (resetRows is not null)
							deliver = CreateResetRowsDelivery(resetRows, deliver);
					}
					if (reset.OriginalChange is { Action: NotifyCollectionChangedAction.Replace } replacement)
					{
						// New subscriptions were prepared from the reset membership above.
						var rows = PrepareNewGroupSnapshots(ref snapshots, replacement.NewItems, replacement.OldItems, deferred: false);
						if (rows is not null)
							deliver = CreateReplacementRowsDelivery(rows, deliver);
					}
				}
				else
				{
					if (args.OldItems != null)
						UpdateObservableGroupCounts(_observedGroupCounts, args.OldItems, -1);
					if (args.NewItems != null)
					{
						UpdateObservableGroupCounts(_observedGroupCounts, args.NewItems, 1);
						var replaced = args.Action == NotifyCollectionChangedAction.Replace ? args.OldItems : null;
						if (deferred || replaced is not null)
						{
							var rows = PrepareNewGroupSnapshots(ref snapshots, args.NewItems, replaced, deferred);
							if (rows is not null)
								deliver = CreateReplacementRowsDelivery(rows, deliver);
						}
					}
				}

				if (snapshots == null)
					return deliver;

				_pendingGroupSnapshots.Add(snapshots);
				return CreatePreparedGroupDelivery(snapshots, deliver);
			}
		}

		Action CreatePreparedGroupDelivery(Dictionary<IEnumerable, Queue<ObservableItemsSource>> snapshots, Action deliver) =>
			() => DeliverPreparedGroupChange(snapshots, deliver);

		Action CreateResetRowsDelivery(Dictionary<IEnumerable, List<object>> rows, Action deliver) => () =>
		{
			if (_disposed || _dispatchStopped)
				return;

			foreach (var group in _groups)
			{
				if (group is ObservableItemsSource { Snapshot: { } snapshot } &&
					rows.TryGetValue(snapshot.OriginalCollection, out var items))
				{
					snapshot.Clear();
					snapshot.AddRange(items);
				}
			}
			deliver();
		};

		Action CreateReplacementRowsDelivery(Dictionary<IEnumerable, List<object>> rows, Action deliver) => () =>
		{
			var previous = _deliveringReplacementRows;
			_deliveringReplacementRows = rows;
			try
			{
				deliver();
			}
			finally
			{
				_deliveringReplacementRows = previous;
			}
		};

		Dictionary<IEnumerable, List<object>> PrepareNewGroupSnapshots(
			ref Dictionary<IEnumerable, Queue<ObservableItemsSource>> snapshots, IList newItems, IList replacedItems, bool deferred)
		{
			// ReplaceGroups can reuse only the occurrences in this event's old range.
			var single = replacedItems?.Count == 1 ? replacedItems[0] : null;
			Dictionary<IEnumerable, int> reusable = null;
			if (replacedItems?.Count > 1)
			{
				reusable = new(ReferenceEqualityComparer.Instance);
				UpdateObservableGroupCounts(reusable, replacedItems, 1);
			}

			Dictionary<IEnumerable, List<object>> rows = null;
			for (int i = 0; i < newItems.Count; i++)
			{
				if (newItems[i] is not (IEnumerable group and INotifyCollectionChanged))
					continue;

				var retained = ReferenceEquals(single, group);
				if (retained)
					single = null;
				else if (reusable?.TryGetValue(group, out var count) == true && count > 0)
				{
					reusable[group] = count - 1;
					retained = true;
				}

				if (retained && group is IList list && rows?.ContainsKey(group) != true)
				{
					// Publish silent child edits at the root replacement, not at a younger child event.
					(rows ??= new(ReferenceEqualityComparer.Instance)).Add(group, CaptureListRows(list));
				}
				else if (!retained && deferred)
					PrepareGroupSnapshot(ref snapshots, group);
			}
			return rows;
		}

		static List<object> CaptureListRows(IList list)
		{
			var rows = new List<object>(list.Count);
			for (int n = 0; n < list.Count; n++)
				rows.Add(list[n]);
			return rows;
		}

		void PrepareGroupSnapshot(ref Dictionary<IEnumerable, Queue<ObservableItemsSource>> snapshots, IEnumerable group)
		{
			snapshots ??= new(ReferenceEqualityComparer.Instance);
			if (!snapshots.TryGetValue(group, out var matches))
				snapshots.Add(group, matches = new Queue<ObservableItemsSource>());
			// Subscribe now but do not notify the adapter before this occurrence is visible.
			var source = (ObservableItemsSource)CreateGroupSourceCore(group);
			source.ObserveChanges = false;
			matches.Enqueue(source);
		}

		void DeliverPreparedGroupChange(Dictionary<IEnumerable, Queue<ObservableItemsSource>> snapshots, Action deliver)
		{
			lock (_pendingGroupSnapshots)
			{
				if (!_pendingGroupSnapshots.Remove(snapshots))
					return;
			}

			var previous = _deliveringGroupSnapshots;
			_deliveringGroupSnapshots = snapshots;
			try
			{
				deliver();
			}
			finally
			{
				_deliveringGroupSnapshots = previous;
				DisposeUnusedGroupSnapshots(snapshots);
			}
		}

		static bool ContainsSelection(IItemsViewSource source, HashSet<object> selected)
		{
			IList items = source switch
			{
				ListSource list => list.WrappedList,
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

		void ClearGroupTracking(HashSet<IItemsViewSource> retainedSources = null)
		{
			_groupSnapshots = null;
			_groupOffsets.Invalidate();
			_liveCountGroups = 0;
			_deferredItemGroups = 0;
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

			if (_groupSource is MarshalingObservableCollection)
			{
				CollectionChanged(args);
				OnGroupTrackingChanged();
				return;
			}

			var dispatcher = _groupableItemsView.Dispatcher;
			if (dispatcher.IsDispatchRequired || Volatile.Read(ref _queuedOuterChanges) != 0)
			{
				// The indices in this notification describe this version of the outer list.
				Interlocked.Increment(ref _queuedOuterChanges);
				var dispatched = false;
				try
				{
					var groups = new ArrayList(_rootGroupSource);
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
			else
			{
				CollectionChanged(args, new ArrayList(_rootGroupSource));
				OnGroupTrackingChanged();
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
			_appliedOuterGroups = groups;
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
				if (_disposed)
					return;

			if (!TryTrimGroupSnapshotIndex(args))
			{
				_groupSnapshots = null;
				if (_dispatcher is ItemsViewCollectionChangedDispatcher dispatcher)
					dispatcher.InvalidateGroupedBacklog();
			}
			var prepared = _deliveringGroupSnapshots;
			_deliveringGroupSnapshots = null;
			var replacementRows = _deliveringReplacementRows;
			_deliveringReplacementRows = null;
			var reset = args as MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs;
			var logicalChange = reset?.OriginalChange ?? reset;
			var rootEditIndex = reset?.RootEditIndex ?? -1;
			if (rootEditIndex >= 0 && logicalChange is { Action: NotifyCollectionChangedAction.Replace } &&
				TryReconcileIndexlessReplacement(logicalChange, prepared, replacementRows, rootEditIndex))
			{
				NotifyAllItemsChanged();
				return;
			}

			var rootRemovalIndex = logicalChange is { Action: NotifyCollectionChangedAction.Remove } ? rootEditIndex : -1;
			if (_hasNonGroupItems && args is { Action: NotifyCollectionChangedAction.Remove, OldStartingIndex: >= 0, OldItems.Count: > 0 } &&
				ContainsOnlyNonGroupItems(args.OldItems) && HasTrackedRootMembership())
			{
				_hasNonGroupItems = _groupSource.Count != _groups.Count;
				return;
			}

			if (_hasNonGroupItems || ContainsNonGroupItems(args.NewItems) || ContainsNonGroupItems(args.OldItems))
			{
				// Keep the full-refresh notification, but retain group identity across identifiable root edits.
				logicalChange ??= args;
				if (TryReconcileIndexedMixedRootChange(logicalChange, prepared, rootEditIndex, replacementRows))
					NotifyAllItemsChanged();
				else
					Reload(prepared: prepared, logicalChange: logicalChange, notifyInsertion: false,
						rootRemovalIndex: rootRemovalIndex, replacementRows: replacementRows);
				return;
			}

			switch (args.Action)
			{
				case NotifyCollectionChangedAction.Add:
					Add(args, prepared);
					break;
				case NotifyCollectionChangedAction.Remove:
					Remove(args);
					break;
				case NotifyCollectionChangedAction.Replace:
					Replace(args, prepared, replacementRows);
					break;
				case NotifyCollectionChangedAction.Move:
					Move(args);
					break;
				case NotifyCollectionChangedAction.Reset:
					Reload(prepared: prepared, logicalChange: logicalChange, rootRemovalIndex: rootRemovalIndex, replacementRows: replacementRows);
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
		}

		static bool ContainsNonGroupItems(IList items)
		{
			if (items == null)
				return false;

			for (int n = 0; n < items.Count; n++)
			{
				if (items[n] is not IEnumerable || items[n] is string)
					return true;
			}
			return false;
		}

		bool TryTrimGroupSnapshotIndex(NotifyCollectionChangedEventArgs args)
		{
			if (_groupSnapshots is not { } snapshots || _hasNonGroupItems || _liveCountGroups != 0 ||
				args is not { Action: NotifyCollectionChangedAction.Remove, OldStartingIndex: >= 0, OldItems.Count: > 0 } ||
				args.OldStartingIndex != _groups.Count - args.OldItems.Count ||
				_dispatcher is not ItemsViewCollectionChangedDispatcher dispatcher)
				return false;

			// A tail removal cannot change the indices of surviving groups. If an occurrence
			// is shared or has queued edits, let the backlog revalidate membership as usual.
			for (int n = args.OldStartingIndex; n < _groups.Count; n++)
			{
				var source = _groups[n];
				if (!ReferenceEquals(GetGroupReference(source), args.OldItems[n - args.OldStartingIndex]))
					return false;
				if (source is ObservableItemsSource { Snapshot: { } child } &&
					(!snapshots.TryGetValue(child.OriginalCollection, out var entry) || entry.Repeated ||
					 !ReferenceEquals(entry.Snapshot, child) || dispatcher.HasIndexedChangesForGroup(child)))
					return false;
			}

			for (int n = args.OldStartingIndex; n < _groups.Count; n++)
				if (_groups[n] is ObservableItemsSource { Snapshot: { } child })
					snapshots.Remove(child.OriginalCollection);

			return true;
		}

		static bool ContainsOnlyNonGroupItems(IList items)
		{
			for (int n = 0; n < items.Count; n++)
			{
				if (items[n] is IEnumerable and not string)
					return false;
			}
			return true;
		}

		bool TryReconcileIndexedMixedRootChange(NotifyCollectionChangedEventArgs change,
			Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared, int inferredMoveSourceIndex,
			Dictionary<IEnumerable, List<object>> replacementRows)
		{
			if (change is not ({ Action: NotifyCollectionChangedAction.Add, NewStartingIndex: >= 0 } or
				{ Action: NotifyCollectionChangedAction.Replace, NewStartingIndex: >= 0, OldStartingIndex: >= 0 } or
				{ Action: NotifyCollectionChangedAction.Move, NewStartingIndex: >= 0 }))
				return false;

			var newIndex = change.NewStartingIndex;
			var oldIndex = change.Action == NotifyCollectionChangedAction.Add ? newIndex : change.OldStartingIndex;
			var incoming = change.NewItems;
			var removed = change.OldItems;
			var moving = change.Action == NotifyCollectionChangedAction.Move;
			if (moving && oldIndex < 0)
				oldIndex = inferredMoveSourceIndex;
			if (incoming is not { Count: > 0 } || newIndex > _groupSource.Count - incoming.Count ||
				oldIndex < 0 || oldIndex > _groupSource.Count - incoming.Count || (moving && removed?.Count != incoming.Count))
				return false;

			for (var n = 0; n < incoming.Count; n++)
				if (!MatchesRootItem(_groupSource[newIndex + n], incoming[n]))
					return false;

			// Reverse the edit to verify the old filtered order, including repeated references.
			var groupIndex = 0;
			var oldGroupIndex = 0;
			var removedGroupCount = 0;
			var stationaryCount = _groupSource.Count - incoming.Count;
			for (var n = 0; n <= stationaryCount; n++)
			{
				if (n == oldIndex)
				{
					oldGroupIndex = groupIndex;
					if (removed is not null)
						foreach (var item in removed)
							if (!MatchesOldGroup(item))
								return false;
					removedGroupCount = groupIndex - oldGroupIndex;
				}
				if (n < stationaryCount && !MatchesOldGroup(_groupSource[n < newIndex ? n : n + incoming.Count]))
					return false;
			}
			if (groupIndex != _groups.Count)
				return false;

			var newGroupIndex = 0;
			for (var n = 0; n < newIndex; n++)
				if (_groupSource[n] is IEnumerable and not string)
					newGroupIndex++;

			if (moving)
			{
				var moved = _groups.GetRange(oldGroupIndex, removedGroupCount);
				_groups.RemoveRange(oldGroupIndex, removedGroupCount);
				_groups.InsertRange(newGroupIndex, moved);
			}
			else
			{
				var added = new List<IEnumerable>();
				foreach (var item in incoming)
					if (item is IEnumerable group and not string)
						added.Add(group);
				ReplaceGroups(oldGroupIndex, removedGroupCount, newGroupIndex, added, prepared, replacementRows);
			}
			_groupOffsets.Invalidate();
			_hasNonGroupItems = _groupSource.Count != _groups.Count;
			RefreshMaterializedGroups();
			return true;

			bool MatchesOldGroup(object item) => item is not IEnumerable or string ||
				(groupIndex < _groups.Count && ReferenceEquals(GetGroupReference(_groups[groupIndex++]), item));
		}

		void Reload(Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared = null,
			NotifyCollectionChangedEventArgs logicalChange = null, bool notifyInsertion = true, int rootRemovalIndex = -1,
			Dictionary<IEnumerable, List<object>> replacementRows = null)
		{
			// A root Add may add groups without adding any adapter rows.
			var itemsInserted = notifyInsertion && logicalChange is { Action: NotifyCollectionChangedAction.Add, NewItems.Count: > 0 };
			var previousCount = itemsInserted ? Count : 0;
			ReconcileGroupTracking(prepared, logicalChange, rootRemovalIndex: rootRemovalIndex, replacementRows: replacementRows);
			NotifyAllItemsChanged(itemsInserted && Count > previousCount);
		}

		void ReconcileGroupTracking(Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared, NotifyCollectionChangedEventArgs logicalChange,
			bool unstagedRoot = false, int rootRemovalIndex = -1, Dictionary<IEnumerable, List<object>> replacementRows = null)
		{
			if (logicalChange is { Action: NotifyCollectionChangedAction.Replace } &&
				TryReconcileIndexlessReplacement(logicalChange, prepared, replacementRows))
				return;

			// The root snapshot has already changed. Match child snapshots by reference,
			// keeping one per occurrence so repeated groups still notify each position.
			var removed = logicalChange is { Action: NotifyCollectionChangedAction.Remove } ? logicalChange.OldItems : null;
			var reportedRemovalIndex = logicalChange is { Action: NotifyCollectionChangedAction.Remove, OldStartingIndex: >= 0 }
				? logicalChange.OldStartingIndex
				: rootRemovalIndex;
			var (removedIndex, removedCount) = reportedRemovalIndex >= 0
				? FindIndexedRemoval(reportedRemovalIndex, removed)
				: (-1, 0);
			if (removedIndex < 0)
			{
				IList after = _groupSource;
				var removedGroups = removed;
				if (removed is { Count: > 0 } &&
					(_hasNonGroupItems || ContainsNonGroupItems(removed) || ContainsNonGroupItems(after)))
				{
					after = FilterGroups(after);
					removedGroups = FilterGroups(removed);
				}
				removedIndex = FindUniqueIndexlessRemoval(after, removedGroups);
				removedCount = removedIndex >= 0 ? removedGroups.Count : removed?.Count ?? 0;
			}
			if (removedIndex >= 0)
			{
				for (int n = removedIndex; n < removedIndex + removedCount; n++)
					_groups[n].Dispose();
				_groups.RemoveRange(removedIndex, removedCount);
			}

			var moved = logicalChange is { Action: NotifyCollectionChangedAction.Move } ? logicalChange.NewItems : null;
			var (oldMoveIndex, newMoveIndex, movedGroupCount) = moved is { Count: > 0 }
				? FindUniqueIndexlessMove(logicalChange.NewStartingIndex, moved) : (-1, -1, 0);
			if (oldMoveIndex >= 0)
			{
				var sources = _groups.GetRange(oldMoveIndex, movedGroupCount);
				_groups.RemoveRange(oldMoveIndex, movedGroupCount);
				_groups.InsertRange(newMoveIndex, sources);
			}

			// Indexless removal identifies which references could have lost an occurrence. All other
			// references retain their relative order, including repeated references.
			HashSet<object> excludedGroups = null;
			if (removedIndex < 0 && removedCount > 0)
			{
				for (int n = 0; n < removedCount; n++)
					if (removed[n] is IEnumerable and not string)
						(excludedGroups ??= new(ReferenceEqualityComparer.Instance)).Add(removed[n]);
				// Keep observable snapshots for queued child notifications, but don't treat
				// their wrappers as proof that a scroll's original occurrence survived.
				if (excludedGroups is not null)
					foreach (var group in _groups)
						if (group is ObservableItemsSource child && excludedGroups.Contains(child.SourceCollection))
							child.GroupOccurrenceVersion++;
			}
			var preserveNonObservableGroups = unstagedRoot || logicalChange is
				{ Action: NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Move or
					NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace };
			if (preserveNonObservableGroups && removed is null)
			{
				if (logicalChange is { Action: NotifyCollectionChangedAction.Replace })
				{
					excludedGroups = new HashSet<object>(ReferenceEqualityComparer.Instance);
					foreach (var group in logicalChange.OldItems)
						excludedGroups.Add(group);
					foreach (var group in logicalChange.NewItems)
						excludedGroups.Add(group);
					// Reuse snapshots for queued child edits, not as evidence of occurrence identity.
					foreach (var group in _groups)
						if (group is ObservableItemsSource child && excludedGroups.Contains(child.SourceCollection))
							child.GroupOccurrenceVersion++;
				}
				if (logicalChange is { Action: NotifyCollectionChangedAction.Add, NewStartingIndex: < 0, NewItems: { } added })
				{
					// Only references being inserted can have ambiguous occurrence identities.
					foreach (var item in added)
						if (item is IEnumerable and not string and not INotifyCollectionChanged)
							(excludedGroups ??= new(ReferenceEqualityComparer.Instance)).Add(item);
				}
				else if (oldMoveIndex < 0)
				{
					// Even if the old move index is ambiguous, other references retain their relative order.
					HashSet<object> movedGroups = null;
					if (moved is { Count: > 0 })
					{
						movedGroups = new(ReferenceEqualityComparer.Instance);
						for (int n = 0; n < moved.Count; n++)
							movedGroups.Add(moved[n]);
					}

					var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
					for (int n = 0; n < _groups.Count; n++)
						if (_groups[n] is ListSource list && (movedGroups is null || movedGroups.Contains(list.OriginalSource)) &&
							!seen.Add(list.OriginalSource))
							(excludedGroups ??= new(ReferenceEqualityComparer.Instance)).Add(list.OriginalSource);
					if (movedGroups is null)
					{
						seen.Clear();
						for (int n = 0; n < _groupSource.Count; n++)
							if (_groupSource[n] is IEnumerable and not INotifyCollectionChanged && !seen.Add(_groupSource[n]))
								(excludedGroups ??= new(ReferenceEqualityComparer.Instance)).Add(_groupSource[n]);
					}
				}
			}
			var isRootReset = !unstagedRoot && (logicalChange is null || logicalChange.Action == NotifyCollectionChangedAction.Reset);
			// When live reads are unsafe, the root Reset already captured retained list rows.
			var refreshObservableLists = logicalChange is MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs &&
				_dispatcher is ItemsViewCollectionChangedDispatcher { CanReadLiveGroupedRoot: true };
			var snapshots = CaptureGroupSnapshots(0, _groups.Count, includePlainLists: preserveNonObservableGroups || isRootReset,
				excludedGroups, includeMaterializedGroups: preserveNonObservableGroups || isRootReset,
				includeLiveObservables: preserveNonObservableGroups || isRootReset);
			if (isRootReset)
				InvalidateAmbiguousResetOccurrences(snapshots);
			if (logicalChange is { Action: NotifyCollectionChangedAction.Add, NewItems.Count: > 0 })
			{
				// Reuse existing subscriptions, but don't reinterpret a captured scroll as another occurrence.
				var invalidated = new HashSet<IEnumerable>(ReferenceEqualityComparer.Instance);
				foreach (var item in logicalChange.NewItems)
					if (item is IEnumerable group and INotifyCollectionChanged &&
						snapshots.TryGetValue(group, out var occurrences) && invalidated.Add(group))
						foreach (var occurrence in occurrences)
							if (occurrence is ObservableItemsSource child)
								child.GroupOccurrenceVersion++;
			}
			if (oldMoveIndex < 0 && moved is { Count: > 0 })
			{
				// FIFO reuse preserves subscriptions, not the identity of an ambiguous moved occurrence.
				var invalidated = new HashSet<IEnumerable>(ReferenceEqualityComparer.Instance);
				foreach (var item in moved)
					if (item is IEnumerable group and INotifyCollectionChanged &&
						snapshots.TryGetValue(group, out var occurrences) && occurrences.Count > 1 && invalidated.Add(group))
						foreach (var occurrence in occurrences)
							if (occurrence is ObservableItemsSource child)
								child.GroupOccurrenceVersion++;
			}
			_groups.Clear();
			_groupOffsets.Invalidate();
			_liveCountGroups = 0;
			_deferredItemGroups = 0;
			for (int n = 0; n < _groupSource.Count; n++)
			{
				if (_groupSource[n] is IEnumerable group && group is not string)
				{
					var source = ReuseOrCreateGroupSource(snapshots, group, prepared, refreshDeferredItems: isRootReset,
						refreshObservableLists: refreshObservableLists);
					RefreshReplacementRows(source, replacementRows);
					_groups.Add(source);
				}
			}
			_groupOffsets.Invalidate();
			_hasNonGroupItems = _groupSource.Count != _groups.Count;
			DisposeUnusedGroupSnapshots(snapshots);
		}

		void InvalidateAmbiguousResetOccurrences(Dictionary<IEnumerable, Queue<IItemsViewSource>> snapshots)
		{
			// A Reset carries no occurrence mapping. Retain the subscriptions, not a pending scroll's identity.
			var seen = new HashSet<IEnumerable>(ReferenceEqualityComparer.Instance);
			var repeated = new HashSet<IEnumerable>(ReferenceEqualityComparer.Instance);
			for (int n = 0; n < _groupSource.Count; n++)
				if (_groupSource[n] is IEnumerable group && snapshots.ContainsKey(group) && !seen.Add(group))
					repeated.Add(group);
			foreach (var (group, occurrences) in snapshots)
				if (occurrences.Count > 1 || repeated.Contains(group))
				{
					if (occurrences.Peek() is ListSource)
					{
						// Plain groups need no retained subscription; create new wrappers for ambiguous occurrences.
						while (occurrences.TryDequeue(out var occurrence))
							occurrence.Dispose();
					}
					else
					{
						foreach (var occurrence in occurrences)
							if (occurrence is ObservableItemsSource child)
								child.GroupOccurrenceVersion++;
					}
				}
		}

		bool TryReconcileIndexlessReplacement(NotifyCollectionChangedEventArgs change,
			Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared, Dictionary<IEnumerable, List<object>> replacementRows,
			int rootReplacementIndex = -1)
		{
			if (GetGroupReferences() is not { } before)
				return false;

			IList after = _groupSource;
			if (_hasNonGroupItems || ContainsNonGroupItems(change.NewItems) ||
				ContainsNonGroupItems(change.OldItems) || ContainsNonGroupItems(_groupSource))
			{
				// Count groups before the proven root splice before discarding scalar evidence.
				if (rootReplacementIndex >= 0)
				{
					var groupIndex = 0;
					for (var n = 0; n < rootReplacementIndex; n++)
						if (_groupSource[n] is IEnumerable and not string)
							groupIndex++;
					rootReplacementIndex = groupIndex;
				}
				var oldGroups = FilterGroups(change.OldItems);
				var newGroups = FilterGroups(change.NewItems);
				after = FilterGroups(_groupSource);
				if (oldGroups.Count == 0 && newGroups.Count == 0)
				{
					if (before.Length != after.Count)
						return false;
					for (var n = 0; n < before.Length; n++)
						if (!ReferenceEquals(before[n], after[n]))
							return false;

					_hasNonGroupItems = _groupSource.Count != _groups.Count;
					RefreshMaterializedGroups();
					return true;
				}
				change = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newGroups, oldGroups);
			}

			var index = rootReplacementIndex >= 0 ? rootReplacementIndex :
				MarshalingObservableCollection.FindReplacementIndex(before, after, change);
			if (index < 0)
				return false;

			// The range finder accepts equality for boxed values; group occurrences require reference identity.
			var removed = change.OldItems;
			var added = change.NewItems;
			for (int n = 0; n < before.Length; n++)
			{
				var expected = n < index ? after[n] :
					n < index + removed.Count ? removed[n - index] : after[n + added.Count - removed.Count];
				if (!ReferenceEquals(before[n], expected))
					return false;
			}
			for (int n = 0; n < added.Count; n++)
			{
				if (!ReferenceEquals(after[index + n], added[n]))
					return false;
			}

			ReplaceGroups(index, removed.Count, index, added, prepared, replacementRows);
			_hasNonGroupItems = _groupSource.Count != _groups.Count;
			RefreshMaterializedGroups(index, index + added.Count);
			return true;
		}

		static List<IEnumerable> FilterGroups(IList items)
		{
			var groups = new List<IEnumerable>();
			for (int n = 0; n < items.Count; n++)
				if (items[n] is IEnumerable group and not string)
					groups.Add(group);
			return groups;
		}

		object[] GetGroupReferences()
		{
			var references = new object[_groups.Count];
			for (int n = 0; n < references.Length; n++)
			{
				references[n] = GetGroupReference(_groups[n]);
				if (references[n] is null)
					return null;
			}
			return references;
		}

		static object GetGroupReference(IItemsViewSource source) => source switch
		{
			ObservableItemsSource child => child.SourceCollection,
			ListSource list => list.OriginalSource,
			_ => null
		};

		(int Index, int Count) FindIndexedRemoval(int rootIndex, IList removed)
		{
			if (removed is not { Count: > 0 } || rootIndex > _groupSource.Count)
				return (-1, 0);

			// The root snapshot is already updated. Reconstruct the old filtered order
			// to validate the index and distinguish otherwise identical group occurrences.
			var groupIndex = 0;
			var removedIndex = -1;
			var removedGroups = 0;
			for (int n = 0; n <= _groupSource.Count; n++)
			{
				if (n == rootIndex)
				{
					removedIndex = groupIndex;
					for (int i = 0; i < removed.Count; i++)
					{
						var item = removed[i];
						if (item is not IEnumerable or string)
							continue;
						if (groupIndex == _groups.Count || !ReferenceEquals(GetGroupReference(_groups[groupIndex++]), item))
							return (-1, 0);
						removedGroups++;
					}
				}
				if (n < _groupSource.Count && _groupSource[n] is IEnumerable group and not string &&
					(groupIndex == _groups.Count || !ReferenceEquals(GetGroupReference(_groups[groupIndex++]), group)))
					return (-1, 0);
			}
			return groupIndex == _groups.Count ? (removedIndex, removedGroups) : (-1, 0);
		}

		(int OldIndex, int NewIndex, int Count) FindUniqueIndexlessMove(int destination, IList moved)
		{
			if (destination < 0 || destination > _groupSource.Count - moved.Count)
				return (-1, -1, 0);
			for (int n = 0; n < moved.Count; n++)
				if (!MatchesRootItem(_groupSource[destination + n], moved[n]))
					return (-1, -1, 0);

			// Removing the destination range leaves the stationary groups in their original order.
			var movedGroups = FilterGroups(moved);
			if (movedGroups.Count == 0)
				return (-1, -1, 0);

			var remaining = new List<IEnumerable>(_groups.Count);
			for (int n = 0; n < destination; n++)
				if (_groupSource[n] is IEnumerable group and not string)
					remaining.Add(group);
			var newIndex = remaining.Count;
			for (int n = destination + moved.Count; n < _groupSource.Count; n++)
				if (_groupSource[n] is IEnumerable group and not string)
					remaining.Add(group);

			return (FindUniqueIndexlessRemoval(remaining, movedGroups), newIndex, movedGroups.Count);
		}

		static bool MatchesRootItem(object actual, object reported) =>
			ReferenceEquals(actual, reported) ||
			(actual is ValueType and not IEnumerable && reported is ValueType and not IEnumerable && Equals(actual, reported));

		int FindUniqueIndexlessRemoval(IList after, IList removed)
		{
			if (removed is not { Count: > 0 } || _groups.Count - after.Count != removed.Count ||
				GetGroupReferences() is not { } before)
				return -1;

			// Reversing the change turns removal into insertion. Verify reference identity
			// as well, since the item matcher also accepts equal boxed values.
			var index = MarshalingObservableCollection.FindInsertionIndex(after, before, removed);
			if (index < 0)
				return -1;
			for (int n = 0; n < before.Length; n++)
			{
				var expected = n < index ? after[n] :
					n < index + removed.Count ? removed[n - index] : after[n - removed.Count];
				if (!ReferenceEquals(before[n], expected))
					return -1;
			}
			return index;
		}

		Dictionary<IEnumerable, Queue<IItemsViewSource>> CaptureGroupSnapshots(int index, int count,
			bool includePlainLists, HashSet<object> excludedGroups = null, bool includeMaterializedGroups = false,
			bool includeLiveObservables = false)
		{
			var snapshots = new Dictionary<IEnumerable, Queue<IItemsViewSource>>(ReferenceEqualityComparer.Instance);
			for (int n = index; n < index + count; n++)
			{
				var source = _groups[n];
				var group = source switch
				{
					ObservableItemsSource observable => includeLiveObservables ? observable.SourceCollection : observable.OriginalCollection,
					ListSource { HasLiveCount: true } list when includePlainLists && excludedGroups?.Contains(list.WrappedList) != true
						=> list.WrappedList,
					ListSource { HasLiveCount: false } list when includeMaterializedGroups && excludedGroups?.Contains(list.OriginalSource) != true
						=> list.OriginalSource,
					_ => null,
				};
				if (group is not null)
				{
					if (!snapshots.TryGetValue(group, out var matches))
						snapshots.Add(group, matches = new Queue<IItemsViewSource>());
					matches.Enqueue(source);
				}
				else
				{
					source.Dispose();
				}
			}

			return snapshots;
		}

		IItemsViewSource ReuseOrCreateGroupSource(Dictionary<IEnumerable, Queue<IItemsViewSource>> snapshots, IEnumerable group,
			Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared, bool refreshDeferredItems = false, bool refreshObservableLists = false)
		{
			if (!snapshots.TryGetValue(group, out var matches) || !matches.TryDequeue(out var source))
				return CreateGroupSource(group, prepared);

			TrackGroupSource(source);
			if (source is ListSource { HasLiveCount: false } list &&
				(refreshDeferredItems || !KeepMaterializedItems(list, GetActiveTapSelections(_groupableItemsView))))
				list.RefreshMaterializedItems();
			else if (refreshObservableLists && group is IList liveList &&
				source is ObservableItemsSource { Snapshot: { } snapshot })
			{
				snapshot.Clear();
				for (int i = 0; i < liveList.Count; i++)
					snapshot.Add(liveList[i]);
			}
			return source;
		}

		static void DisposeUnusedGroupSnapshots<TSource>(Dictionary<IEnumerable, Queue<TSource>> snapshots) where TSource : IItemsViewSource
		{
			foreach (var remaining in snapshots.Values)
			{
				while (remaining.TryDequeue(out var source))
					source.Dispose();
			}
		}

		void Add(NotifyCollectionChangedEventArgs args, Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared)
		{
			if (args.NewItems.Count == 0)
				return;

			var groupIndex = args.NewStartingIndex;
			if (groupIndex < 0 && (groupIndex = ResolveAddedRangeIndex(args.NewItems)) < 0)
			{
				Reload(prepared, args);
				return;
			}
			var previousGroupCount = _groups.Count;
			var countChanged = RefreshMaterializedGroups();
			var absolutePosition = AdjustPositionForHeader(CountItemsInGroups(0, groupIndex));
			var itemCount = InsertGroups(groupIndex, args.NewItems, prepared);

			if (countChanged)
			{
				NotifyAllItemsChanged(itemsInserted: itemCount > 0);
				return;
			}

			if (itemCount == 0)
			{
				if (previousGroupCount == 0 && GroupCount > 0)
				{
					NotifyAllItemsChanged();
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
				if (!MatchesRootItem(_groupSource[i], first))
					continue;

				if (start >= 0)
					return -1;
				start = i;
			}

			if (start >= 0)
			{
				for (var i = 1; i < addedItems.Count; i++)
				{
					if (!MatchesRootItem(_groupSource[start + i], addedItems[i]))
						return -1;
				}
			}
			return start;
		}

		void Remove(NotifyCollectionChangedEventArgs args)
		{
			var groupIndex = args.OldStartingIndex;

			if (groupIndex < 0)
			{
				// INCC implementation isn't giving us enough information to know where the removed groups was in the
				// collection. So the best we can do is a full reload.
				Reload();
				return;
			}

			var groupCount = args.OldItems.Count;
			if (groupCount == 0)
				return;

			// If we have a start index, we can be more clever about removing the group(s) (and get the nifty animations)
			var absolutePosition = GetAbsolutePosition(_groups[groupIndex], 0);

			// Figure out how many items are in the groups we're removing
			var itemCount = CountItemsInGroups(groupIndex, groupCount);
			var previousGroupCount = _groups.Count;
			RemoveGroups(groupIndex, groupCount);

			if (RefreshMaterializedGroups())
			{
				NotifyAllItemsChanged();
				return;
			}

			if (itemCount == 0)
			{
				if (previousGroupCount > 0 && GroupCount == 0)
				{
					NotifyAllItemsChanged();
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

		bool RefreshMaterializedGroups() => RefreshMaterializedGroups(0, 0).CountChanged;

		(bool CountChanged, int Start, int End) RefreshMaterializedGroups(int skipStart, int skipEnd)
		{
			var countChanged = false;
			var start = _groups.Count;
			var end = 0;
			var selected = _groupableItemsView.IsItemTapEnabled ? null : GetActiveTapSelections(_groupableItemsView);
			for (int n = 0; n < _groups.Count; n++)
			{
				if ((n >= skipStart && n < skipEnd) || _groups[n] is not ListSource { HasLiveCount: false } list ||
					KeepMaterializedItems(list, selected))
					continue;

				var previousCount = list.Count;
				list.RefreshMaterializedItems();
				countChanged |= list.Count != previousCount;
				start = Math.Min(start, n);
				end = n + 1;
			}

			if (countChanged)
				_groupOffsets.Invalidate();
			return (countChanged, start, end);
		}

		bool KeepMaterializedItems(ListSource list, HashSet<object> selected) =>
			list.HasDeferredItems && (_groupableItemsView.IsItemTapEnabled ||
				(selected is not null && ContainsSelection(list, selected)));

		void RemoveGroups(int index, int count)
		{
			for (int n = 0; n < count; n++)
			{
				var source = _groups[index + n];
				UntrackGroupSource(source);
				source.Dispose();
			}
			_groups.RemoveRange(index, count);
			_groupOffsets.Invalidate();
		}

		int InsertGroups(int index, IList groups, Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared)
		{
			if (groups.Count == 1)
			{
				var source = CreateGroupSource((IEnumerable)groups[0], prepared);
				_groups.Insert(index, source);
				_groupOffsets.Invalidate();
				return source.Count;
			}

			var sources = new IItemsViewSource[groups.Count];
			var itemCount = 0;
			for (int n = 0; n < sources.Length; n++)
			{
				var source = CreateGroupSource((IEnumerable)groups[n], prepared);
				sources[n] = source;
				itemCount += source.Count;
			}
			_groups.InsertRange(index, sources);
			_groupOffsets.Invalidate();
			return itemCount;
		}

		void Replace(NotifyCollectionChangedEventArgs args, Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared,
			Dictionary<IEnumerable, List<object>> replacementRows)
		{
			var groupCount = args.NewItems.Count;

			if (groupCount != args.OldItems.Count)
			{
				if (_groupSource is MarshalingObservableCollection &&
					args.OldStartingIndex >= 0 && args.NewStartingIndex >= 0)
				{
					// Keep surviving group snapshots so queued child changes are applied in order.
					ReplaceGroups(args.OldStartingIndex, args.OldItems.Count, args.NewStartingIndex, args.NewItems, prepared, replacementRows);
					RefreshMaterializedGroups(args.NewStartingIndex, args.NewStartingIndex + groupCount);
					NotifyAllItemsChanged();
					return;
				}

				// The original and replacement sets are of unequal size; this means that most everything currently in 
				// view will have to be updated. So just reload the whole thing.
				Reload(prepared: prepared);
				return;
			}

			var newStartIndex = args.NewStartingIndex > -1 ? args.NewStartingIndex : _groupSource.IndexOf(args.NewItems[0]);
			var oldStartIndex = args.OldStartingIndex > -1 ? args.OldStartingIndex : _groupSource.IndexOf(args.OldItems[0]);

			var oldItemCount = CountItemsInGroups(oldStartIndex, groupCount);
			var start = Math.Min(oldStartIndex, newStartIndex);
			var end = Math.Max(oldStartIndex, newStartIndex) + groupCount;
			var absolutePosition = GetAbsolutePosition(_groups[start], 0);
			var newItemCount = ReplaceGroups(oldStartIndex, groupCount, newStartIndex, args.NewItems, prepared, replacementRows);
			// The incoming range was already materialized by ReplaceGroups. Rebind any refreshed siblings too.
			var refreshed = RefreshMaterializedGroups(newStartIndex, newStartIndex + groupCount);
			if (newItemCount != oldItemCount || refreshed.CountChanged)
			{
				NotifyAllItemsChanged();
				return;
			}

			var itemCount = newItemCount;
			if (refreshed.Start < start)
			{
				start = refreshed.Start;
				absolutePosition = GetAbsolutePosition(_groups[start], 0);
			}
			if (end - start != groupCount || refreshed.End > end)
				itemCount = CountItemsInGroups(start, Math.Max(end, refreshed.End) - start);
			ItemsInvalidating?.Invoke(absolutePosition, itemCount);
			if (itemCount == 1)
			{
				_notifier.NotifyItemChanged(this, absolutePosition);
			}
			else
			{
				_notifier.NotifyItemRangeChanged(this, absolutePosition, itemCount);
			}
		}

		int ReplaceGroups(int oldIndex, int oldCount, int newIndex, IList newGroups,
			Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared, Dictionary<IEnumerable, List<object>> replacementRows = null)
		{
			// Match only within the replaced range and consume each old snapshot at most once.
			if (oldCount == 1 && newGroups.Count == 1)
			{
				var single = _groups[oldIndex];
				if ((single is ObservableItemsSource observable && ReferenceEquals(observable.SourceCollection, newGroups[0])) ||
					(single is ListSource list && ReferenceEquals(list.OriginalSource, newGroups[0])))
				{
					var previousCount = single.Count;
					if (single is ListSource plain)
						plain.RefreshMaterializedItems();
					else
						RefreshReplacementRows(single, replacementRows);
					if (oldIndex != newIndex)
					{
						_groups.RemoveAt(oldIndex);
						_groups.Insert(newIndex, single);
					}
					if (oldIndex != newIndex || previousCount != single.Count)
						_groupOffsets.Invalidate();
					return single.Count;
				}

				RemoveGroups(oldIndex, oldCount);
				return InsertGroups(newIndex, newGroups, prepared);
			}

			var snapshots = CaptureGroupSnapshots(oldIndex, oldCount, includePlainLists: true, includeMaterializedGroups: true,
				includeLiveObservables: true);
			for (int n = oldIndex; n < oldIndex + oldCount; n++)
				UntrackGroupSource(_groups[n]);
			_groups.RemoveRange(oldIndex, oldCount);
			_groupOffsets.Invalidate();
			var sources = new IItemsViewSource[newGroups.Count];
			var itemCount = 0;
			for (int n = 0; n < sources.Length; n++)
			{
				sources[n] = ReuseOrCreateGroupSource(snapshots, (IEnumerable)newGroups[n], prepared, refreshDeferredItems: true);
				RefreshReplacementRows(sources[n], replacementRows);
				itemCount += sources[n].Count;
			}
			_groups.InsertRange(newIndex, sources);
			_groupOffsets.Invalidate();

			DisposeUnusedGroupSnapshots(snapshots);
			return itemCount;
		}

		static void RefreshReplacementRows(IItemsViewSource source, Dictionary<IEnumerable, List<object>> rows)
		{
			if (rows is not null && source is ObservableItemsSource { Snapshot: { } snapshot } &&
				rows.TryGetValue(snapshot.OriginalCollection, out var items))
			{
				snapshot.Clear();
				snapshot.AddRange(items);
			}
		}

		void Move(NotifyCollectionChangedEventArgs args)
		{
			var start = Math.Min(args.OldStartingIndex, args.NewStartingIndex);
			var end = Math.Max(args.OldStartingIndex, args.NewStartingIndex) + args.NewItems.Count;

			var movedGroups = _groups.GetRange(args.OldStartingIndex, args.NewItems.Count);
			_groups.RemoveRange(args.OldStartingIndex, args.NewItems.Count);
			_groups.InsertRange(args.NewStartingIndex, movedGroups);

			// Refresh the same enumerable groups as a full rebuild without losing the child snapshots.
			_groupOffsets.Invalidate();
			var refreshed = RefreshMaterializedGroups(0, 0);
			if (refreshed.CountChanged)
				NotifyAllItemsChanged();
			else
			{
				start = Math.Min(start, refreshed.Start);
				end = Math.Max(end, refreshed.End);
				var absolutePosition = GetAbsolutePosition(_groups[start], 0);
				var itemCount = CountItemsInGroups(start, end - start);
				ItemsInvalidating?.Invoke(absolutePosition, itemCount);
				_notifier.NotifyItemRangeChanged(this, absolutePosition, itemCount);
			}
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
