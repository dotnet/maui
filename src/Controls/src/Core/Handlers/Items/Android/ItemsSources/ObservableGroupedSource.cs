#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class ObservableGroupedSource : IGroupableItemsViewSource, ICollectionChangedNotifier, IObservableItemsViewSource
	{
		readonly GroupableItemsView _groupableItemsView;
		readonly ICollectionChangedNotifier _notifier;
		readonly IList _groupSource;
		readonly IDispatcher _dispatcher;
		readonly bool _disposeGroupSource;
		readonly HashSet<Dictionary<IEnumerable, Queue<ObservableItemsSource>>> _pendingGroupSnapshots = new();
		Dictionary<IEnumerable, int> _observedGroupCounts;
		bool _dispatchStopped;
		Dictionary<IEnumerable, Queue<ObservableItemsSource>> _deliveringGroupSnapshots;
		List<IItemsViewSource> _groups = new List<IItemsViewSource>();
		readonly bool _hasGroupHeaders;
		readonly bool _hasGroupFooters;
		bool _disposed;
		bool _hasNonGroupItems;

		public int Count
		{
			get
			{
				var groupContents = 0;

				for (int n = 0; n < _groups.Count; n++)
				{
					groupContents += _groups[n].Count;
				}

				return (HasHeader ? 1 : 0)
					 + (HasFooter ? 1 : 0)
					 + groupContents;
			}
		}

		internal int GroupCount => _groups.Count;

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
				_groupSource = new MarshalingObservableCollection.OwnedSnapshot(groupSource, dispatcher, recoverIndexlessAdd: true, isGroupedRoot: true)
				{
					PrepareChange = PrepareGroupChange
				};
				_observedGroupCounts = new(ReferenceEqualityComparer.Instance);
				UpdateObservableGroupCounts(_observedGroupCounts, _groupSource, 1);
				if (dispatcher is ItemsViewCollectionChangedDispatcher collectionDispatcher)
					collectionDispatcher.Disposed += ReleasePendingGroupSnapshots;
				_disposeGroupSource = true;
			}
			else
			{
				_groupSource = groupSource as IList ?? new ListSource(groupSource);
			}

			_hasGroupFooters = groupableItemsView.GroupFooterTemplate != null;
			_hasGroupHeaders = groupableItemsView.GroupHeaderTemplate != null;

			if (_groupSource is INotifyCollectionChanged incc)
			{
				incc.CollectionChanged += CollectionChanged;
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

			for (int groupIndex = 0; groupIndex < _groupSource.Count; groupIndex++)
			{
				if (_groupSource[groupIndex].Equals(item))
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

		public object GetItem(int position)
		{
			var (group, inGroup) = GetGroupAndIndex(position);

			if (IsGroupFooter(position) || IsGroupHeader(position))
			{
				// This is looping to find the group/index twice, need to make it less inefficient
				return _groupSource[group];
			}

			return _groups[group].GetItem(inGroup);
		}

		public object GetGroup(int groupIndex)
		{
			return _groupSource[groupIndex];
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
		public void NotifyDataSetChanged(bool itemsInserted = false)
		{
			if (_dispatcher == null)
				Reload();
			else
				// The child snapshot is current; rebuilding siblings would discard their queued changes.
				_notifier.NotifyDataSetChanged(itemsInserted);
		}

		public void NotifyItemChanged(IItemsViewSource group, int localIndex)
		{
			localIndex = GetAbsolutePosition(group, localIndex);
			_notifier.NotifyItemChanged(this, localIndex);
		}

		public void NotifyItemInserted(IItemsViewSource group, int localIndex)
		{
			localIndex = GetAbsolutePosition(group, localIndex);
			_notifier.NotifyItemInserted(this, localIndex);
		}

		public void NotifyItemMoved(IItemsViewSource group, int localFromIndex, int localToIndex)
		{
			localFromIndex = GetAbsolutePosition(group, localFromIndex);
			localToIndex = GetAbsolutePosition(group, localToIndex);
			_notifier.NotifyItemMoved(this, localFromIndex, localToIndex);
		}

		public void NotifyItemRangeChanged(IItemsViewSource group, int localStartIndex, int count)
		{
			localStartIndex = GetAbsolutePosition(group, localStartIndex);
			_notifier.NotifyItemRangeChanged(this, localStartIndex, count);
		}

		public void NotifyItemRangeInserted(IItemsViewSource group, int localIndex, int count)
		{
			localIndex = GetAbsolutePosition(group, localIndex);
			_notifier.NotifyItemRangeInserted(this, localIndex, count);
		}

		public void NotifyItemRangeRemoved(IItemsViewSource group, int localIndex, int count)
		{
			localIndex = GetAbsolutePosition(group, localIndex);
			_notifier.NotifyItemRangeRemoved(this, localIndex, count);
		}

		public void NotifyItemRemoved(IItemsViewSource group, int localIndex)
		{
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
				ClearGroupTracking();

				if (_groupSource is INotifyCollectionChanged notifyCollectionChanged)
				{
					notifyCollectionChanged.CollectionChanged -= CollectionChanged;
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

		void UpdateGroupTracking()
		{
			ClearGroupTracking();

			for (int n = 0; n < _groupSource.Count; n++)
			{
				var group = _groupSource[n];

				if (group is IEnumerable list && group is not string) // Exclude string: it implements IEnumerable<char> but is a scalar value, not a group
				{
					_groups.Add(CreateGroupSource(list));
				}
			}
			_hasNonGroupItems = _groupSource.Count != _groups.Count;
		}

		IItemsViewSource CreateGroupSource(IEnumerable group, Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared = null)
		{
			if (prepared?.TryGetValue(group, out var matches) == true &&
				matches.TryDequeue(out var source))
			{
				source.ObserveChanges = true;
				return source;
			}

			return CreateGroupSourceCore(group);
		}

		IItemsViewSource CreateGroupSourceCore(IEnumerable group)
		{
			var source = ItemsSourceFactory.Create(group, _groupableItemsView, this, _dispatcher);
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

			if (args.Action == NotifyCollectionChangedAction.Replace && args.NewItems.Count == args.OldItems.Count)
			{
				int i = 0;
				while (i < args.NewItems.Count && ReferenceEquals(args.NewItems[i], args.OldItems[i]))
					i++;
				if (i == args.NewItems.Count)
					return deliver;
			}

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
					if (deferred)
					{
						foreach (var (group, count) in _observedGroupCounts)
						{
							previous.TryGetValue(group, out var previousCount);
							for (int i = previousCount; i < count; i++)
								PrepareGroupSnapshot(ref snapshots, group);
						}
					}
				}
				else
				{
					if (args.OldItems != null)
						UpdateObservableGroupCounts(_observedGroupCounts, args.OldItems, -1);
					if (args.NewItems != null)
					{
						UpdateObservableGroupCounts(_observedGroupCounts, args.NewItems, 1);
						if (deferred)
							PrepareNewGroupSnapshots(ref snapshots, args.NewItems,
								args.Action == NotifyCollectionChangedAction.Replace ? args.OldItems : null);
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

		void PrepareNewGroupSnapshots(ref Dictionary<IEnumerable, Queue<ObservableItemsSource>> snapshots, IList newItems, IList replacedItems)
		{
			// ReplaceGroups can reuse only the occurrences in this event's old range.
			var single = replacedItems?.Count == 1 ? replacedItems[0] : null;
			Dictionary<IEnumerable, int> reusable = null;
			if (replacedItems?.Count > 1)
			{
				reusable = new(ReferenceEqualityComparer.Instance);
				UpdateObservableGroupCounts(reusable, replacedItems, 1);
			}

			for (int i = 0; i < newItems.Count; i++)
			{
				if (newItems[i] is not (IEnumerable group and INotifyCollectionChanged))
					continue;

				if (ReferenceEquals(single, group))
					single = null;
				else if (reusable?.TryGetValue(group, out var count) == true && count > 0)
					reusable[group] = count - 1;
				else
					PrepareGroupSnapshot(ref snapshots, group);
			}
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

		void ClearGroupTracking()
		{
			for (int n = _groups.Count - 1; n >= 0; n--)
			{
				_groups[n].Dispose();
				_groups.RemoveAt(n);
			}
		}

		void CollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			if (!ObserveChanges)
			{
				return;
			}

			if (_groupSource is MarshalingObservableCollection)
				CollectionChanged(args);
			else
				DispatchCollectionChanged(args);
		}

		void DispatchCollectionChanged(NotifyCollectionChangedEventArgs args) =>
			_groupableItemsView.Dispatcher.DispatchIfRequired(() => CollectionChanged(args));

		void CollectionChanged(NotifyCollectionChangedEventArgs args)
		{
			var prepared = _deliveringGroupSnapshots;
			_deliveringGroupSnapshots = null;
			if (_hasNonGroupItems || ContainsNonGroupItems(args.NewItems) || ContainsNonGroupItems(args.OldItems))
			{
				Reload(prepared: prepared);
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
					Replace(args, prepared);
					break;
				case NotifyCollectionChangedAction.Move:
					Move(args);
					break;
				case NotifyCollectionChangedAction.Reset:
					var logicalChange = (args as MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs)?.OriginalChange;
					Reload(logicalChange is { Action: NotifyCollectionChangedAction.Add, NewItems.Count: > 0 }, prepared);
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

		void Reload(bool itemsInserted = false, Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared = null)
		{
			// A root Add may add groups without adding any adapter rows.
			var previousCount = itemsInserted ? Count : 0;
			if (_groupSource is MarshalingObservableCollection)
				ReconcileGroupTracking(prepared);
			else
				UpdateGroupTracking();
			_notifier.NotifyDataSetChanged(itemsInserted && Count > previousCount);
		}

		void ReconcileGroupTracking(Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared)
		{
			// The root snapshot has already changed. Match child snapshots by reference,
			// keeping one per occurrence so repeated groups still notify each position.
			var snapshots = CaptureGroupSnapshots(0, _groups.Count);
			_groups.Clear();
			for (int n = 0; n < _groupSource.Count; n++)
			{
				if (_groupSource[n] is IEnumerable group && group is not string)
					_groups.Add(ReuseOrCreateGroupSource(snapshots, group, prepared));
			}
			_hasNonGroupItems = _groupSource.Count != _groups.Count;
			DisposeUnusedGroupSnapshots(snapshots);
		}

		Dictionary<IEnumerable, Queue<ObservableItemsSource>> CaptureGroupSnapshots(int index, int count)
		{
			var snapshots = new Dictionary<IEnumerable, Queue<ObservableItemsSource>>(ReferenceEqualityComparer.Instance);
			for (int n = index; n < index + count; n++)
			{
				var source = _groups[n];
				if (source is ObservableItemsSource observable && observable.OriginalCollection is { } group)
				{
					if (!snapshots.TryGetValue(group, out var matches))
						snapshots.Add(group, matches = new Queue<ObservableItemsSource>());
					matches.Enqueue(observable);
				}
				else
				{
					source.Dispose();
				}
			}

			return snapshots;
		}

		IItemsViewSource ReuseOrCreateGroupSource(Dictionary<IEnumerable, Queue<ObservableItemsSource>> snapshots, IEnumerable group,
			Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared)
			=> snapshots.TryGetValue(group, out var matches) && matches.TryDequeue(out var source)
				? source : CreateGroupSource(group, prepared);

		static void DisposeUnusedGroupSnapshots(Dictionary<IEnumerable, Queue<ObservableItemsSource>> snapshots)
		{
			foreach (var remaining in snapshots.Values)
			{
				while (remaining.TryDequeue(out var source))
					source.Dispose();
			}
		}

		void Add(NotifyCollectionChangedEventArgs args, Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared)
		{
			var groupIndex = args.NewStartingIndex > -1 ? args.NewStartingIndex : _groupSource.IndexOf(args.NewItems[0]);
			var previousGroupCount = _groups.Count;
			var absolutePosition = AdjustPositionForHeader(CountItemsInGroups(0, groupIndex));
			var itemCount = InsertGroups(groupIndex, args.NewItems, prepared);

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

		void RemoveGroups(int index, int count)
		{
			for (int n = 0; n < count; n++)
				_groups[index + n].Dispose();
			_groups.RemoveRange(index, count);
		}

		int InsertGroups(int index, IList groups, Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared)
		{
			if (groups.Count == 1)
			{
				var source = CreateGroupSource((IEnumerable)groups[0], prepared);
				_groups.Insert(index, source);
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
			return itemCount;
		}

		void Replace(NotifyCollectionChangedEventArgs args, Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared)
		{
			var groupCount = args.NewItems.Count;

			if (groupCount != args.OldItems.Count)
			{
				if (_groupSource is MarshalingObservableCollection &&
					args.OldStartingIndex >= 0 && args.NewStartingIndex >= 0)
				{
					// Keep surviving group snapshots so queued child changes are applied in order.
					ReplaceGroups(args.OldStartingIndex, args.OldItems.Count, args.NewStartingIndex, args.NewItems, prepared);
					_notifier.NotifyDataSetChanged();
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
			var firstGroupIndex = Math.Min(newStartIndex, oldStartIndex);
			var absolutePosition = GetAbsolutePosition(_groups[firstGroupIndex], 0);
			var newItemCount = ReplaceGroups(oldStartIndex, groupCount, newStartIndex, args.NewItems, prepared);
			if (newItemCount != oldItemCount)
			{
				_notifier.NotifyDataSetChanged();
			}
			else if (newItemCount == 1)
			{
				_notifier.NotifyItemChanged(this, absolutePosition);
			}
			else
			{
				_notifier.NotifyItemRangeChanged(this, absolutePosition, newItemCount);
			}
		}

		int ReplaceGroups(int oldIndex, int oldCount, int newIndex, IList newGroups,
			Dictionary<IEnumerable, Queue<ObservableItemsSource>> prepared)
		{
			if (_groupSource is not MarshalingObservableCollection)
			{
				RemoveGroups(oldIndex, oldCount);
				return InsertGroups(newIndex, newGroups, prepared);
			}

			// Match only within the replaced range and consume each old snapshot at most once.
			if (oldCount == 1 && newGroups.Count == 1)
			{
				if (_groups[oldIndex] is ObservableItemsSource single &&
					ReferenceEquals(single.OriginalCollection, newGroups[0]))
				{
					if (oldIndex != newIndex)
					{
						_groups.RemoveAt(oldIndex);
						_groups.Insert(newIndex, single);
					}
					return single.Count;
				}

				RemoveGroups(oldIndex, oldCount);
				return InsertGroups(newIndex, newGroups, prepared);
			}

			var snapshots = CaptureGroupSnapshots(oldIndex, oldCount);
			_groups.RemoveRange(oldIndex, oldCount);
			var sources = new IItemsViewSource[newGroups.Count];
			var itemCount = 0;
			for (int n = 0; n < sources.Length; n++)
			{
				sources[n] = ReuseOrCreateGroupSource(snapshots, (IEnumerable)newGroups[n], prepared);
				itemCount += sources[n].Count;
			}
			_groups.InsertRange(newIndex, sources);

			DisposeUnusedGroupSnapshots(snapshots);
			return itemCount;
		}

		void Move(NotifyCollectionChangedEventArgs args)
		{
			var start = Math.Min(args.OldStartingIndex, args.NewStartingIndex);
			var end = Math.Max(args.OldStartingIndex, args.NewStartingIndex) + args.NewItems.Count;

			var itemCount = CountItemsInGroups(start, end - start);
			var absolutePosition = GetAbsolutePosition(_groups[start], 0);

			var movedGroups = _groups.GetRange(args.OldStartingIndex, args.NewItems.Count);
			_groups.RemoveRange(args.OldStartingIndex, args.NewItems.Count);
			_groups.InsertRange(args.NewStartingIndex, movedGroups);
			_notifier.NotifyItemRangeChanged(this, absolutePosition, itemCount);
		}

		int GetAbsolutePosition(IItemsViewSource group, int indexInGroup)
		{
			var groupIndex = _groups.IndexOf(group);

			var runningIndex = 0;

			for (int n = 0; n < groupIndex; n++)
			{
				runningIndex += _groups[n].Count;
			}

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

			// Walk group by group rather than position by position: this is called for every span-size
			// lookup, so an O(position) walk here makes large grouped grids O(n²) to lay out.
			// Counts are read live on purpose; ReorderableItemsViewAdapter mutates groups with
			// ObserveChanges disabled, so a cached prefix table could not be kept in sync.
			var lastGroup = _groups.Count - 1;

			for (int group = 0; group < lastGroup; group++)
			{
				var groupCount = _groups[group].Count;

				if (absolutePosition < groupCount)
				{
					return (group, absolutePosition);
				}

				absolutePosition -= groupCount;
			}

			// Positions past the end resolve into the final group instead of indexing outside _groups.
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
