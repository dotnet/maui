#nullable disable
using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class ObservableGroupedSource : IGroupableItemsViewSource, ICollectionChangedNotifier, IObservableItemsViewSource
	{
		const int TooManyNativeMoveDestinations = -2;
		const int MaxPendingNativeRangeChanges = 64;
		const int NativeGroupLookupStepLimit = 32;

		// Opt out of using live ownership for ambiguous, undecorated move batches
		// whose changed group boundaries all fall within the notified move.
		const string StrictAmbiguousGroupMoveCountsSwitch = "Microsoft.Maui.Controls.Android.UseStrictAmbiguousGroupMoveCounts";
		// Opt in to broader matching of indexless group replacements and snapshots.
		const string LegacyIndexlessGroupRefreshSwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
		// Pure growth keeps granular notifications by default; apps can cap its synchronous replay.
		const string BoundedNativeGroupGrowthSwitch = "Microsoft.Maui.Controls.Android.UseBoundedNativeGroupGrowth";
		// Mixed-batch replay is bounded only when explicitly requested.
		const string BoundedNativeGroupBatchesSwitch = "Microsoft.Maui.Controls.Android.UseBoundedNativeGroupBatches";

		// Opt in to rebinding existing templates when an outer edit rematerializes their reference rows.
		const string RefreshRematerializedTemplatedRowsSwitch = "Microsoft.Maui.Controls.Android.RefreshRematerializedTemplatedGroupRows";

		static bool UseBoundedNativeGroupGrowth() =>
			AppContext.TryGetSwitch(BoundedNativeGroupGrowthSwitch, out var bounded) && bounded;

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

		internal bool IsForwardedBy(IGroupableItemsViewSource source, bool requireChildIdentity = false)
		{
			if (source.HasHeader != HasHeader || source.HasFooter != HasFooter)
				return false;

			var count = Count;
			var lastVisibleGroup = _groups.Count - 1;
			while (lastVisibleGroup >= 0 && _groups[lastVisibleGroup].Count == 0)
				lastVisibleGroup--;

			if (source.Count != count
				|| (lastVisibleGroup >= 0 && source.GetGroupAndIndex(count - (HasFooter ? 2 : 1)).group != lastVisibleGroup))
				return false;

			for (int n = 0; n < _groups.Count; n++)
			{
				// An unrelated replacement that omits empty trailing groups is not a forwarding match.
				var child = GetForwardedGroup(source, n, lastVisibleGroup);
				if (!ReferenceEquals(_groups[n], child) && (requireChildIdentity || !MatchesForwardedChild(source, n, child)))
					return false;
			}

			return true;
		}

		bool MatchesForwardedChild(IGroupableItemsViewSource source, int index, IItemsViewSource child)
		{
			var original = _groups[index];
			if (child == null || child.HasHeader != original.HasHeader || child.HasFooter != original.HasFooter)
				return false;

			var exposedGroup = source.GetGroup(index);
			var originalGroup = _groupItems[index];
			if (!ReferenceEquals(exposedGroup, originalGroup)
				&& !IsReadOnlyListView(exposedGroup, originalGroup))
				return false;

			var count = original.Count;
			if (child.Count != count)
				return false;

			var end = count - (original.HasFooter ? 1 : 0);
			for (int row = original.HasHeader ? 1 : 0; row < end; row++)
			{
				if (!Equals(original.GetItem(row), child.GetItem(row)))
					return false;
			}

			return true;
		}

		static bool IsReadOnlyListView(object exposed, object original)
		{
			// Framework collection views forward SyncRoot to their backing list.
			return exposed is IList view && original is IList list
				&& (HasGenericListBase(view.GetType(), readOnlyOnly: true) || view.GetType() == ReadOnlyArrayList.Type)
				&& (HasGenericListBase(list.GetType()) || list is ArrayList)
				&& ReferenceEquals(view.SyncRoot, list.SyncRoot);
		}

		static class ReadOnlyArrayList
		{
			internal static readonly Type Type = ArrayList.ReadOnly((IList)new ArrayList()).GetType();
		}

		static bool HasGenericListBase(Type type, bool readOnlyOnly = false)
		{
			for (; type != null; type = type.BaseType)
			{
				if (!type.IsGenericType)
					continue;

				var definition = type.GetGenericTypeDefinition();
				if (definition == typeof(System.Collections.ObjectModel.ReadOnlyCollection<>)
					|| !readOnlyOnly && (definition == typeof(List<>) || definition == typeof(System.Collections.ObjectModel.Collection<>)))
					return true;
			}

			return false;
		}

		static IItemsViewSource GetForwardedGroup(IGroupableItemsViewSource source, int index, int lastVisibleGroup)
		{
			try
			{
				return source.GetGroupItemsViewSource(index);
			}
			catch (ArgumentOutOfRangeException) when (index > lastVisibleGroup)
			{
				return null;
			}
			catch (IndexOutOfRangeException) when (index > lastVisibleGroup)
			{
				return null;
			}
		}
		DisposalState _disposalState;
		internal bool IsDisposed => _disposed;
		internal DisposalState GetDisposalState() => _disposalState ??= new() { IsDisposed = _disposed };

		internal sealed class DisposalState
		{
			internal bool IsDisposed;
		}

		internal (int Group, int Offset) NativeRangeLookup => _nativeRangeLookup;
		internal NativeGroupCountIndex NativeChangeGroupEnds => _nativeChangeGroupEnds;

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

		internal void NotifyItemReordered(int fromPosition, int toPosition, IItemsViewSource fromGroup, IItemsViewSource toGroup)
		{
			CheckDeferredNativeMoveCounts(fromGroup, toGroup);
			if (_nativeGroupCountsUncertain || _overflowNativeRangeChanges is { Count: > 0 }
				|| _pendingNativeInsertion != null || _pendingNativeMove != null)
			{
				Reload();
				return;
			}

			if (fromGroup != null && toGroup != null)
			{
				AdjustGroupCount(fromGroup, -1);
				AdjustGroupCount(toGroup, 1);
			}

			_notifier.NotifyItemMoved(this, fromPosition, toPosition);
		}

		internal void ReconcileNativeGroupMove(int fromPosition, int toPosition, int count)
		{
			if (count != 1)
				_recoverableDiscardedMoveStart = null;
			if (fromPosition != toPosition)
			{
				_pendingInsertionBetweenChanges = null;
				if (_recoverableDiscardedMoveStart is { } recoveryStart)
					_recoverableDiscardedMoveStart = Math.Min(recoveryStart, Math.Min(fromPosition, toPosition));
			}
			if (fromPosition != toPosition && _overflowNativeRangeChanges is { Count: > 0 } overflow
				&& (count != 1 || !IsCountNeutralNativeMove(fromPosition, toPosition)
					|| OverlapsOverflowNativeRanges(overflow, Math.Min(fromPosition, toPosition), Math.Max(fromPosition, toPosition))))
			{
				DiscardOverflowNativeRanges();
				MarkDiscardedMoveCoverage(count, Math.Min(overflow.Min.Start, Math.Min(fromPosition, toPosition)));
			}

			if (_notifier is AdapterNotifier notifier && notifier.TryConsumeItemMove(fromPosition, toPosition))
			{
				if (fromPosition != toPosition && _pendingNativeRangeChanges is { Count: > 0 } ranges)
				{
					var start = Math.Min(fromPosition, toPosition);
					var end = Math.Max(fromPosition, toPosition);
					var index = FindFirstTouchingNativeRange(ranges, start);
					if (index < ranges.Count && ranges[index].End == start)
						index++;
					if (index < ranges.Count && ranges[index].Start <= end)
					{
						_pendingNativeRangeChanges = RebaseNativeRangesForMove(ranges, fromPosition, toPosition);
						if (_pendingNativeRangeChanges == null)
							MarkDiscardedMoveCoverage(count, Math.Min(ranges[0].Start, start));
					}
				}
				return;
			}

			if (_pendingNativeGrowth != null || _unreconciledNativeCountChange != null
				|| _nativeGroupCountsUncertain || _pendingNativeInsertion != null || _pendingNativeMove != null || count != 1)
				_pendingNativeRangeChanges?.Clear();
			if (_pendingNativeGrowth is { } growth)
			{
				if (count == 1 && (IsMoveInUnchangedGrowthSuffix(growth, fromPosition, toPosition)
					|| TryRebaseGrowthForInGroupMove(growth, fromPosition, toPosition)))
					return;

				_nativeGroupCountsUncertain = true;
				_pendingNativeGrowth = null;
			}
			// A move before the edit or within an unchanged suffix group does not
			// reorder any rows that the pending structural replay depends on.
			if (_unreconciledNativeCountChange is { } countChange
				&& Math.Max(fromPosition, toPosition) >= countChange.Start)
			{
				if (count == 1 && fromPosition == toPosition)
					return;

				var start = Math.Min(fromPosition, toPosition) - countChange.Change;
				var end = Math.Max(fromPosition, toPosition) - countChange.Change;
				if (count == 1 && start >= countChange.End && end < int.MaxValue
					&& IsCountNeutralNativeMove((int)start, (int)end, countChange.End))
					return;

				if (count == 1 && (_hasGroupHeaders || _hasGroupFooters
					? IsMoveBetweenPublishedDecorations(fromPosition, toPosition, countChange.Operations,
						countChange.Start, countChange.Change)
					: IsMoveInsidePublishedUndecoratedGroup(fromPosition, toPosition, countChange.Operations,
						countChange.Start, countChange.Change)))
				{
					countChange.RequiresFullReplay = true;
					_unreconciledNativeCountChange = countChange;
					return;
				}

				if (count == 1 && CanUseLegacyNativeMoveCounts()
					&& (countChange.Operations != null || countChange.Change is >= int.MinValue and <= int.MaxValue))
				{
					var operations = countChange.Operations ?? new() { (countChange.Start, (int)countChange.Change) };
					// For undecorated groups a move affects the possible boundary positions
					// like a removal and insertion in the move's original callback order.
					RecordMixedNativeCountChange(operations, fromPosition, -1);
					RecordMixedNativeCountChange(operations, toPosition, 1);
					if (operations.Count != 0)
					{
						countChange.Start = Math.Min(countChange.Start, Math.Min(fromPosition, toPosition));
						countChange.Mixed = true;
						countChange.RequiresFullReplay = true;
						countChange.Operations = operations;
						_nativeGroupCountsUncertain = !TryReconcileMixedNativeGroupCounts(operations, countChange.Change);
						_unreconciledNativeCountChange = _nativeGroupCountsUncertain ? countChange : null;
						return;
					}
				}

				_unreconciledNativeCountChange = null;
				_nativeGroupCountsUncertain = true;
			}
			if (_nativeGroupCountsUncertain)
			{
				if (_unreconciledNativeCountChange is { } prefixBatch)
				{
					if (count != 1)
						_unreconciledNativeCountChange = null;
					else if (IsCountNeutralNativeMove(fromPosition, toPosition)
						&& (long)_nativeRangeLookup.Offset + (HasHeader ? 1 : 0) + _groupCounts[_nativeRangeLookup.Group] <= prefixBatch.Start)
						return;
					else if (TryReconcileNativePrefixTransfer(fromPosition, toPosition, prefixBatch.Start))
					{
						// The transfer leaves all saved edit positions unchanged. Still
						// require the structural history to account for every other group.
						prefixBatch.RequiresFullReplay = true;
						_unreconciledNativeCountChange = prefixBatch;
					}
					else
						_unreconciledNativeCountChange = null;
				}
				return;
			}

			if (_pendingNativeInsertion != null || count != 1)
			{
				if (count == 1 && _pendingNativeInsertion is { } insertion
					&& Math.Min(fromPosition, toPosition) >= (long)insertion.Position + insertion.Count
					&& IsCountNeutralNativeMove(fromPosition - insertion.Count, toPosition - insertion.Count,
						minimumGroupIndex: insertion.LastGroup + 1))
					return;

				_pendingNativeInsertion = null;
				_nativeGroupCountsUncertain = true;
				return;
			}

			if (_pendingNativeMove is { } pending)
			{
				_pendingNativeMove = null;
				var first = FindNextNativeTransfer(pending.Source, pending.FirstDestination, fromPosition, toPosition, out var firstLookup);
				(int From, int To, bool Complete) second = pending.SecondDestination >= 0
					? FindNextNativeTransfer(pending.Source, pending.SecondDestination, fromPosition, toPosition, out _)
					: (-1, -1, false);
				_nativeRangeLookup = default;
				if (first.Complete != second.Complete)
				{
					var (from, to, _) = first.Complete ? first : second;
					AdjustNativeTransferCounts(pending.Source, first.Complete ? pending.FirstDestination : pending.SecondDestination);
					AdjustNativeTransferCounts(from, to);
					_checkNativeMoveCounts = true;
				}
				else if (pending.SecondDestination < 0 && first.From == pending.FirstDestination)
				{
					// The next move has another unambiguous interior transit group.
					// Advance the published offsets, but keep the batch pending until it balances.
					AdjustNativeTransferCounts(pending.Source, pending.FirstDestination);
					_pendingNativeMove = (first.From, first.To, -1);
					_nativeRangeLookup = firstLookup;
				}
				else
				{
					_nativeGroupCountsUncertain = true;
				}
				return;
			}

			if (IsCountNeutralNativeMove(fromPosition, toPosition))
			{
				// A move within an unchanged group cannot invalidate disjoint content coverage.
				if (fromPosition != toPosition && _pendingNativeRangeChanges is { Count: > 0 } ranges)
				{
					var start = Math.Min(fromPosition, toPosition);
					var index = FindFirstTouchingNativeRange(ranges, start);
					if (index < ranges.Count && ranges[index].End == start)
						index++;
					if (index < ranges.Count && ranges[index].Start <= Math.Max(fromPosition, toPosition))
						ranges.Clear();
				}
				// Check unrelated groups only when a managed callback needs the published offsets.
				_checkNativeMoveCounts = true;
				return;
			}

			if (!_hasGroupHeaders && !_hasGroupFooters && _pendingNativeRangeChanges is { Count: > 0 } pendingRanges
				&& Math.Max(fromPosition, toPosition) < pendingRanges[0].Start
				&& IsMoveInsideSurvivingGroupPrefix(fromPosition, toPosition))
			{
				// The move does not publish the shifted boundary; keep waiting for content coverage.
				_checkNativeMoveCounts = true;
				return;
			}

			// Start at or before both endpoints, including any group ending at
			// the destination. Counts before this cursor are unchanged by the move.
			_pendingNativeRangeChanges?.Clear();
			var firstPosition = Math.Min(fromPosition, toPosition);
			var header = HasHeader ? 1 : 0;
			_nativeRangeLookup = FindNativeChangeGroup(_groupCounts, Math.Max(firstPosition, header) - header,
				_nativeRangeLookup, ref _nativeChangeGroupEnds);
			var (fromGroup, toGroup, otherDestination) = FindNativeTransfer(fromPosition, toPosition, _nativeRangeLookup);
			if (otherDestination == TooManyNativeMoveDestinations)
			{
				_nativeRangeLookup = default;
				_nativeGroupCountsUncertain = !TryUseLegacyNativeMoveCounts(fromPosition, toPosition);
			}
			else if (otherDestination >= 0)
			{
				_pendingNativeMove = (fromGroup, toGroup, otherDestination);
			}
			else if (toGroup >= 0)
			{
				// The live lists may include further transfers that have not been published yet.
				if (_groupCounts[toGroup] == _groups[toGroup].Count)
					_pendingNativeMove = (fromGroup, toGroup, -1);
				else
					AdjustNativeTransferCounts(fromGroup, toGroup);
			}
			else
			{
				// A flattened move can move a row within the growing group while
				// publishing a shift of the boundary from an adjacent group.
				if (fromGroup < 0 && fromPosition != toPosition
					&& TryUseLegacyNativeMoveCounts(fromPosition, toPosition, requireGrowingGroup: true))
					return;

				_checkNativeMoveCounts = true;
				CheckDeferredNativeMoveCounts();
			}
		}

		void MarkDiscardedMoveCoverage(int count, int firstAffectedPosition)
		{
			_recoverableDiscardedMoveStart = count == 1 && !_nativeGroupCountsUncertain && !_pendingSnapshotRefresh
				&& _pendingNativeGrowth == null && _unreconciledNativeCountChange == null
				&& _pendingNativeInsertion == null && _pendingNativeMove == null
				? firstAffectedPosition
				: null;
			_nativeGroupCountsUncertain = true;
		}

		bool TryRebaseGrowthForInGroupMove(List<(int Start, long End)> growth, int from, int to)
		{
			var start = Math.Min(from, to);
			var end = Math.Max(from, to);
			long offset = HasHeader ? 1 : 0;
			if (start < offset)
				return false;

			var rangeIndex = 0;
			for (int n = 0; n < _groups.Count; n++)
			{
				var group = _groups[n];
				var liveCount = CanReconcileNativeCount(group) ? group.Count : _groupCounts[n];
				var groupEnd = offset + liveCount;
				long inserted = 0;
				for (; rangeIndex < growth.Count && growth[rangeIndex].Start < groupEnd; rangeIndex++)
				{
					var range = growth[rangeIndex];
					inserted += Math.Max(0, Math.Min(groupEnd, range.End) - Math.Max(offset, range.Start));
					if (range.End > groupEnd)
						break;
				}

				// Live offsets are usable only through groups whose growth was published.
				if (liveCount - _groupCounts[n] != inserted)
					return false;
				if (start < groupEnd)
				{
					if (end >= groupEnd)
						return false;

					var limit = UseBoundedNativeGroupGrowth() ? MaxPendingNativeRangeChanges : int.MaxValue;
					_pendingNativeGrowth = RebaseNativeRangesForMove(growth, from, to, limit);
					return _pendingNativeGrowth != null;
				}
				offset = groupEnd;
			}

			return false;
		}

		bool TryReconcileNativePrefixTransfer(int fromPosition, int toPosition, int batchStart)
		{
			var header = HasHeader ? 1 : 0;
			var firstPosition = Math.Min(fromPosition, toPosition);
			if (fromPosition == toPosition || firstPosition < header || Math.Max(fromPosition, toPosition) >= batchStart)
				return false;

			var lookup = FindNativeChangeGroup(_groupCounts, firstPosition - header,
				_nativeRangeLookup, ref _nativeChangeGroupEnds);
			var (fromGroup, toGroup, otherDestination) = FindNativeTransfer(fromPosition, toPosition, lookup, batchStart);
			if (toGroup < 0 || otherDestination != -1
				|| _groups[toGroup].Count <= _groupCounts[toGroup])
				return false;

			// Apply just this move; the final replay verifies that subsequent notifications
			// account for any remaining differences between published and live boundaries.
			AdjustNativeTransferCounts(fromGroup, toGroup);
			return true;
		}

		bool IsCountNeutralNativeMove(int fromPosition, int toPosition, long minimumGroupStart = -1, int minimumGroupIndex = 0)
		{
			var header = HasHeader ? 1 : 0;
			var start = Math.Min(fromPosition, toPosition);
			if (start < header || start - header == int.MaxValue)
				return false;

			var position = start - header + 1;
			var (index, relativeOffset) =
				FindNativeChangeGroup(_groupCounts, position, _nativeRangeLookup, ref _nativeChangeGroupEnds);
			if (index < minimumGroupIndex || index >= _groups.Count)
				return false;

			var group = _groups[index];
			var offset = relativeOffset + header;
			var size = _groupCounts[index];
			if (offset < minimumGroupStart || start < offset + (group.HasHeader ? 1 : 0)
				|| Math.Max(fromPosition, toPosition) >= offset + size - (group.HasFooter ? 1 : 0)
				|| !CanReconcileNativeCount(group) || group.Count != size)
				return false;

			_nativeRangeLookup = (index, relativeOffset);
			return true;
		}

		bool IsMoveInsideSurvivingGroupPrefix(int fromPosition, int toPosition)
		{
			var start = Math.Min(fromPosition, toPosition);
			var end = Math.Max(fromPosition, toPosition);
			long offset = HasHeader ? 1 : 0;
			for (int n = 0; n < _groups.Count && offset <= start; n++)
			{
				var group = _groups[n];
				var published = _groupCounts[n];
				var live = CanReconcileNativeCount(group) ? group.Count : published;
				var publishedEnd = offset + published;
				var liveEnd = offset + live;
				if (live < published && end < liveEnd)
					return true;

				// A shifted earlier boundary would put the live and published offsets
				// in different coordinate systems.
				if (live != published || end < publishedEnd)
					return false;
				offset = publishedEnd;
			}

			return false;
		}

		bool IsMoveInUnchangedGrowthSuffix(List<(int Start, long End)> growth, int from, int to)
		{
			// Translate back to the tracked coordinates only when the entire
			// candidate group is beyond every pending insertion.
			var lastInsertionEnd = growth[^1].End;
			if (Math.Min(from, to) < lastInsertionEnd)
				return false;

			var inserted = 0;
			foreach (var range in growth)
				inserted += (int)(range.End - range.Start);
			return IsCountNeutralNativeMove(from - inserted, to - inserted, lastInsertionEnd - inserted);
		}

		void CheckDeferredNativeMoveCounts(IItemsViewSource fromGroup = null, IItemsViewSource toGroup = null)
		{
			if (!_checkNativeMoveCounts)
				return;

			_checkNativeMoveCounts = false;
			for (int n = 0; n < _groups.Count && !_nativeGroupCountsUncertain; n++)
			{
				var group = _groups[n];
				var expected = _groupCounts[n] - (group == fromGroup ? 1 : 0) + (group == toGroup ? 1 : 0);
				if (CanReconcileNativeCount(group) && group.Count != expected)
					_nativeGroupCountsUncertain = true;
			}
		}

		bool CanUseLegacyNativeMoveCounts() =>
			!_hasGroupHeaders && !_hasGroupFooters
			&& (!AppContext.TryGetSwitch(StrictAmbiguousGroupMoveCountsSwitch, out var strict) || !strict);

		bool TryUseLegacyNativeMoveCounts(int fromPosition, int toPosition, bool requireGrowingGroup = false)
		{
			if (!CanUseLegacyNativeMoveCounts())
				return false;

			var start = Math.Min(fromPosition, toPosition);
			var limit = Math.Max(fromPosition, toPosition) + 1L;
			long publishedEnd = HasHeader ? 1 : 0;
			var liveEnd = publishedEnd;
			var fitsGrowingGroup = false;
			for (int n = 0; n < _groups.Count; n++)
			{
				var group = _groups[n];
				var publishedCount = _groupCounts[n];
				var liveCount = CanReconcileNativeCount(group) ? group.Count : publishedCount;
				if (requireGrowingGroup && liveCount > publishedCount && start >= liveEnd && limit <= liveEnd + liveCount
					&& fromPosition >= publishedEnd && fromPosition < publishedEnd + publishedCount)
					fitsGrowingGroup = true;
				publishedEnd += publishedCount;
				liveEnd += liveCount;
				if (liveEnd != publishedEnd
					&& (Math.Min(liveEnd, publishedEnd) < start || Math.Max(liveEnd, publishedEnd) > limit))
					return false;
			}

			if (publishedEnd != liveEnd || limit > liveEnd || requireGrowingGroup && !fitsGrowingGroup)
				return false;

			_nativeChangeGroupEnds = null;
			for (int n = 0; n < _groups.Count; n++)
			{
				if (CanReconcileNativeCount(_groups[n]))
					_groupCounts[n] = _groups[n].Count;
			}
			return true;
		}

		void AdjustNativeTransferCounts(int from, int to)
		{
			ChangePublishedGroupCount(from, -1);
			ChangePublishedGroupCount(to, 1);
		}

		(int From, int To, bool Complete) FindNextNativeTransfer(int from, int to, int fromPosition, int toPosition,
			out (int Group, int Offset) lookup)
		{
			// A later move can disambiguate a shared boundary. Trial each pending destination
			// against the offsets that would have been published by the preceding move.
			AdjustNativeTransferCounts(from, to);
			try
			{
				var header = HasHeader ? 1 : 0;
				var position = Math.Max(Math.Min(fromPosition, toPosition), header) - header;
				lookup = FindNativeChangeGroup(_groupCounts, position, _nativeRangeLookup, ref _nativeChangeGroupEnds);
				var (nextFrom, nextTo, other) = FindNativeTransfer(fromPosition, toPosition, lookup);
				// Every matching destination still needs a row. One move cannot
				// account for the final sizes if two such destinations remain.
				if (nextTo < 0 || other != -1)
					return (-1, -1, false);

				// An unchanged destination cannot balance this move.
				if (_groups[nextTo].Count == _groupCounts[nextTo])
					return (nextFrom, nextTo, false);

				// Neither trial changes counts outside its endpoints. Validate
				// other groups before a managed notification uses these offsets.
				if (!MatchesTrialCount(from) || !MatchesTrialCount(to)
					|| !MatchesTrialCount(nextFrom) || !MatchesTrialCount(nextTo))
					return (-1, -1, false);

				return (nextFrom, nextTo, true);

				bool MatchesTrialCount(int n) =>
					!CanReconcileNativeCount(_groups[n])
					|| _groups[n].Count == _groupCounts[n] - (n == nextFrom ? 1 : 0) + (n == nextTo ? 1 : 0);
			}
			finally
			{
				AdjustNativeTransferCounts(to, from);
			}
		}

		(int From, int To, int OtherDestination) FindNativeTransfer(int fromPosition, int toPosition,
			(int Group, int Offset) start = default, long prefixEnd = long.MaxValue)
		{
			var startOffset = start.Offset + (HasHeader ? 1 : 0);
			var offset = startOffset;
			var fromGroup = -1;
			for (int n = start.Group; n < _groups.Count; n++)
			{
				var group = _groups[n];
				var end = offset + _groupCounts[n];
				if (end > prefixEnd)
					break;
				if (fromPosition < end)
				{
					if (fromPosition >= offset + (group.HasHeader ? 1 : 0)
						&& fromPosition < end - (group.HasFooter ? 1 : 0)
						&& CanReconcileNativeCount(group) && group.Count < _groupCounts[n])
						fromGroup = n;
					break;
				}
				offset = end;
			}

			if (fromGroup < 0)
				return (-1, -1, -1);

			// A move's destination is an insertion index after removing the old row.
			offset = startOffset;
			var toGroup = -1;
			var otherDestination = -1;
			var boundaryDestination = -1;
			var otherBoundaryDestination = -1;
			for (int n = start.Group; n < _groups.Count; n++)
			{
				var group = _groups[n];
				var end = offset + _groupCounts[n] - (n == fromGroup ? 1 : 0);
				if ((long)end + (n >= fromGroup ? 1 : 0) > prefixEnd)
					break;
				var firstRow = offset + (group.HasHeader ? 1 : 0);
				var afterLastRow = end - (group.HasFooter ? 1 : 0);
				if (n != fromGroup && toPosition >= firstRow && toPosition <= afterLastRow && CanReconcileNativeCount(group))
				{
					var liveCount = group.Count;
					if (liveCount > _groupCounts[n]
						|| liveCount == _groupCounts[n] && toPosition > offset && toPosition < end)
					{
						if (toGroup < 0)
							toGroup = n;
						else if (otherDestination < 0)
							otherDestination = n;
						else
							return (fromGroup, toGroup, TooManyNativeMoveDestinations);
					}
					else if (liveCount == _groupCounts[n] && afterLastRow > firstRow)
					{
						// At an undecorated boundary, a nonempty group can receive
						// a row and send one on in the next move. Only trial these
						// destinations if no stronger candidate fits this move.
						if (boundaryDestination < 0)
							boundaryDestination = n;
						else
							otherBoundaryDestination = n;
					}
				}
				if (end > toPosition)
					break;
				offset = end;
			}

			return toGroup >= 0 ? (fromGroup, toGroup, otherDestination)
				: (fromGroup, boundaryDestination, otherBoundaryDestination);
		}

		internal void UpdateGroupCounts(bool invalidateInFlightChildEvents = false)
		{
			_nativeChangeGroupEnds = null;
			_pendingInsertionBetweenChanges = null;
			_overflowNativeRangeChanges = null;
			_nativeRangeLookup = default;
			_pendingNativeInsertion = null;
			_pendingNativeGrowth = null;
			_pendingNativeMove = null;
			_pendingNativeRangeChanges?.Clear();
			_unreconciledNativeCountChange = null;
			_nativeGroupCountsUncertain = false;
			_recoverableDiscardedMoveStart = null;
			_checkNativeMoveCounts = false;
			// A full adapter refresh publishes live data, including unobserved group changes.
			for (int n = 0; n < _groups.Count; n++)
			{
				// Marshaled lists expose only changes already processed on the UI thread.
				// A live enumerable's count also includes changes with callbacks still queued.
				if (_groups[n] is ObservableItemsSource { CountRequiresEnumeration: true } observable)
					_groupCounts[n] = observable.RefreshCount(_groupCounts[n], invalidateInFlightChildEvents);
				else
					_groupCounts[n] = _groups[n].Count;
			}
		}

		internal void ReconcileNativeGroupCount(int position, int change)
		{
			if (change == 0)
				return;

			_recoverableDiscardedMoveStart = null;
			_pendingInsertionBetweenChanges = null;
			var managedChange = _notifier is AdapterNotifier notifier && notifier.TryConsumeItemCountChange(position, change);
			if (change > 0 && _overflowNativeRangeChanges is { Count: > 0 } overflow
				&& !managedChange && TryReconcileInsertionBesidePendingRanges(null, position, change, overflow.Max.End))
				return;

			if (DiscardOverflowNativeRanges())
				_nativeGroupCountsUncertain = true;

			if (managedChange)
			{
				_nativeRangeLookup = default;
				if (_pendingNativeRangeChanges is { } ranges)
				{
					// Map the published rows to their new positions. A managed insertion
					// inside a fragment also publishes the inserted rows.
					for (int n = ranges.Count - 1; n >= 0; n--)
					{
						var range = ranges[n];
						if (position >= range.End)
							break;

						var start = range.Start <= position ? range.Start : Math.Max(position, (long)range.Start + change);
						var end = Math.Max(position, range.End + change);
						if (start < end && start <= int.MaxValue)
							ranges[n] = ((int)start, end);
						else
							ranges.RemoveAt(n);
					}
				}
				return;
			}

			if (_pendingNativeGrowth is { } growth)
			{
				if (change < 0)
				{
					// Surviving growth ranges can be replayed as insertions in
					// ascending adapter order, followed by this removal.
					_pendingNativeGrowth = null;
					var growthOperations = new List<(int Position, int Change)>(growth.Count);
					long totalGrowth = 0;
					foreach (var (start, end) in growth)
					{
						if (end - start is <= 0 or > int.MaxValue)
						{
							_nativeGroupCountsUncertain = true;
							return;
						}
						var size = (int)(end - start);
						growthOperations.Add((start, size));
						totalGrowth += size;
					}
					_unreconciledNativeCountChange = (growth[0].Start, growth[^1].End, totalGrowth, false, true, growthOperations);
				}
				else
				{
					if (!TryAddNativeGrowthRange(growth, position, change))
						_pendingNativeGrowth = null;
					else if (growth.Count > MaxPendingNativeRangeChanges && UseBoundedNativeGroupGrowth())
					{
						_pendingNativeGrowth = null;
						_nativeGroupCountsUncertain = true;
					}
					else if (TryReconcileCompleteNativeGrowth(CollectionsMarshal.AsSpan(growth)))
					{
						_pendingNativeGrowth = null;
						_nativeGroupCountsUncertain = false;
					}
					return;
				}
			}

			if (_pendingNativeRangeChanges is { Count: > 0 } rangesToInvalidate)
			{
				if (change > 0 && TryReconcileInsertionBesidePendingRanges(rangesToInvalidate, position, change))
					return;

				// A native structural change can alter both the disputed group ownership
				// and the saved positions. Don't use those counts for a managed event.
				if (change > 0 && !_hasGroupHeaders && !_hasGroupFooters && !_nativeGroupCountsUncertain
					&& rangesToInvalidate.Count == 1 && rangesToInvalidate[0].End == position)
				{
					_pendingInsertionBetweenChanges = (rangesToInvalidate[0].Start, position, change);
				}
				rangesToInvalidate.Clear();
				_nativeGroupCountsUncertain = true;
				return;
			}

			if (change < 0 && _pendingNativeInsertion is { } insertion)
			{
				_pendingNativeInsertion = null;
				_nativeGroupCountsUncertain = true;
				_unreconciledNativeCountChange = (insertion.Position, insertion.Position, insertion.Count, false, false, null);
			}

			if (_unreconciledNativeCountChange is { } previous)
			{
				if ((_hasGroupHeaders || _hasGroupFooters) && !_nativeGroupCountsUncertain
					&& change > 0 && position < previous.Start)
				{
					var (first, last) = FindNativeInsertionGroups(position, change);
					var (lookupGroup, lookupOffset) = _nativeRangeLookup;
					if (first >= 0 && first == last && TryRebasePendingNativeCountChange(
						(long)lookupOffset + (HasHeader ? 1 : 0) + CountItemsInGroups(lookupGroup, first - lookupGroup + 1), change))
					{
						ChangePublishedGroupCount(first, change);
						return;
					}

					// Without a provably separate prefix, keep both edits for mixed replay.
					_nativeGroupCountsUncertain = true;
					previous.RequiresFullReplay = true;
				}

				// Project each operation's required group bounds back to the batch's
				// original coordinates. The live size may include more operations.
				var start = Math.Min(previous.Start, position);
				var end = Math.Max(previous.End, position - previous.Change - Math.Min(change, 0));
				var total = previous.Change + change;
				var mixed = previous.Mixed || (previous.Change < 0) != (change < 0);
				var operations = previous.Operations;
				operations ??= new() { (previous.Start, (int)previous.Change) };
				RecordMixedNativeCountChange(operations, position, change);
				if (mixed && operations is not { Count: 0 }
					&& (!previous.RequiresFullReplay && TryReconcileMixedNativeGroupCount(start, end, total)
						|| operations != null && TryReconcileMixedNativeGroupCounts(operations, total)))
				{
					_unreconciledNativeCountChange = null;
					_nativeGroupCountsUncertain = false;
					return;
				}

				if (_nativeGroupCountsUncertain || mixed && (_hasGroupHeaders || _hasGroupFooters))
				{
					// Later callbacks may finish the batch. Until then, its positions
					// cannot be interpreted against the old decoration boundaries.
					_nativeGroupCountsUncertain = true;
					_unreconciledNativeCountChange = (start, end, total, mixed, previous.RequiresFullReplay, operations);
					return;
				}

				_unreconciledNativeCountChange = null;
			}

			if (_nativeGroupCountsUncertain)
				return;

			if (_pendingNativeMove != null)
			{
				_pendingNativeMove = null;
				_nativeGroupCountsUncertain = true;
				return;
			}

			var pendingInsertion = _pendingNativeInsertion;
			_pendingNativeInsertion = null;
			if (change < 0)
			{
				if (!TryReconcileNativeGroupRemoval(position, -change))
				{
					MarkUnreconciledNativeRange(position, change);
					if (_nativeGroupCountsUncertain)
						_unreconciledNativeCountChange = (position, (long)position - change, change, false, false, null);
				}
				return;
			}

			// A notification inside or adjacent to the pending rows extends the same range.
			if (pendingInsertion is { } pending
				&& position >= pending.Position && position - pending.Position <= pending.Count
				&& TryReconcileNativeGroupInsertion(pending.Position, pending.Count + change))
				return;

			if (pendingInsertion is { } outstanding
				&& (position < outstanding.Position || position - outstanding.Position > outstanding.Count))
			{
				var before = position < outstanding.Position;
				if (before && outstanding.Position > int.MaxValue - change)
				{
					_nativeGroupCountsUncertain = true;
					return;
				}

				if (before
					? TryReconcileCompleteNativeGrowth(position, change, outstanding.Position + change, outstanding.Count)
					: TryReconcileCompleteNativeGrowth(outstanding.Position, outstanding.Count, position, change))
					return;

				var (first, last) = FindNativeInsertionGroups(before ? position : position - outstanding.Count, change);
				if (first >= 0 && first == last && (before ? first < outstanding.FirstGroup : first > outstanding.LastGroup))
				{
					ChangePublishedGroupCount(first, change);
					if (before)
						outstanding.Position += change;
					_pendingNativeInsertion = outstanding;
					return;
				}

				// Keep disjoint notifications in their current adapter coordinates.
				// Don't trust any of this growth until the ranges explain every live count.
				if (!_hasGroupHeaders && !_hasGroupFooters)
				{
					List<(int Start, long End)> growthRanges = new()
					{
						(outstanding.Position, (long)outstanding.Position + outstanding.Count),
					};
					if (TryAddNativeGrowthRange(growthRanges, position, change))
						_pendingNativeGrowth = growthRanges;
				}
			}

			if (pendingInsertion != null)
			{
				// Don't guess where the published rows went or send a reset from inside an adapter observer.
				_nativeGroupCountsUncertain = true;
				return;
			}

			if (!TryReconcileNativeGroupInsertion(position, change))
			{
				MarkUnreconciledNativeRange(position, change);
				_unreconciledNativeCountChange = (position, position, change, false, false, null);
			}
		}

		bool TryReconcileInsertionBesidePendingRanges(List<(int Start, long End)> ranges, int position, int count,
			long overflowEnd = 0)
		{
			var (first, last) = FindNativeInsertionGroups(position, count);
			if (first < 0 || first != last || HasDisputedGroupStart(first))
				return false;

			var group = _groups[first];
			var size = _groupCounts[first];
			if (group.Count - size != count)
				return false;

			var start = GetAbsolutePosition(group, 0);
			if (start < overflowEnd)
				return false;
			if (ranges is { Count: > 0 } && start < ranges[^1].End)
			{
				// The insertion must be in a group entirely before the saved ranges.
				if ((long)start + size > ranges[0].Start || (long)ranges[^1].Start + count > int.MaxValue)
					return false;

				for (int n = 0; n < ranges.Count; n++)
				{
					var (rangeStart, rangeEnd) = ranges[n];
					ranges[n] = (rangeStart + count, rangeEnd + count);
				}
			}

			ChangePublishedGroupCount(first, count);
			return true;
		}

		void RecordMixedNativeCountChange(List<(int Position, int Change)> operations, int position, int change)
		{
			// An empty list means the replay budget was exceeded. Never validate a partial history.
			if (operations.Count == 0)
				return;

			var last = operations[^1];
			var combined = (long)last.Change + change;
			if ((change < 0 && last.Change < 0 && position == last.Position && combined >= int.MinValue)
				|| (change > 0 && last.Change > 0 && position >= last.Position
					&& position - (long)last.Position <= last.Change && combined <= int.MaxValue))
			{
				// Contiguous edits have the same effect on every group boundary as one range edit.
				operations[^1] = (last.Position, (int)combined);
			}
			// Full replay visits each operation per group boundary. Keep the
			// existing minimum while allowing longer batches over few groups.
			else if (operations.Count >= Math.Max(MaxPendingNativeRangeChanges, 512 / Math.Max(1, _groups.Count))
				&& AppContext.TryGetSwitch(BoundedNativeGroupBatchesSwitch, out var bounded) && bounded)
				operations.Clear();
			else
				operations.Add((position, change));
		}

		bool TryReconcileMixedNativeGroupCount(int firstPosition, long requiredEnd, long netChange)
		{
			var header = HasHeader ? 1 : 0;
			// A single-group fix cannot change the published prefix before this lookup.
			var (first, relativeOffset) = _nativeRangeLookup =
				FindNativeChangeGroup(_groupCounts, Math.Max(firstPosition, header) - header,
					_nativeRangeLookup, ref _nativeChangeGroupEnds);
			var offset = relativeOffset + header;
			var match = -1;
			for (int n = first; n < _groups.Count && offset <= firstPosition; n++)
			{
				var group = _groups[n];
				var start = offset + (group.HasHeader ? 1 : 0);
				offset += _groupCounts[n];
				var end = offset - (group.HasFooter ? 1 : 0);
				if (firstPosition >= start && requiredEnd <= end
					&& CanReconcileNativeCount(group) && group.Count - _groupCounts[n] == netChange)
				{
					if (match >= 0)
					{
						_nativeGroupCountsUncertain = true;
						return false;
					}
					match = n;
				}
			}

			if (match < 0)
				return false;

			SetPublishedGroupCount(match, _groups[match].Count);
			return true;
		}

		bool TryReconcileMixedNativeGroupCounts(List<(int Position, int Change)> operations, long netChange)
		{
			long publishedEnd = HasHeader ? 1 : 0;
			long liveEnd = publishedEnd;
			for (int n = 0; n < _groups.Count; n++)
			{
				var group = _groups[n];
				var liveCount = group is ObservableItemsSource { ObserveChanges: true } observable
					? observable.GetCurrentCount() : group.Count;
				// Leave observable group counts alone: a changed count can have a managed callback queued.
				if (!CanReconcileNativeCount(group) && liveCount != _groupCounts[n])
					return false;

				publishedEnd += _groupCounts[n];
				liveEnd += liveCount;
			}

			if (liveEnd - publishedEnd != netChange)
				return false;

			foreach (var (position, change) in operations)
			{
				if (position < (HasHeader ? 1 : 0) || position - (long)Math.Min(change, 0) > publishedEnd)
					return false;
				publishedEnd += change;
			}

			publishedEnd = liveEnd = HasHeader ? 1 : 0;
			for (int n = 0; n < _groups.Count; n++)
			{
				var group = _groups[n];
				if (group.HasHeader && !NativeRowReachesPosition(operations, publishedEnd, liveEnd))
					return false;

				publishedEnd += _groupCounts[n];
				liveEnd += CanReconcileNativeCount(group) ? group.Count : _groupCounts[n];
				if (group.HasFooter && !NativeRowReachesPosition(operations, publishedEnd - 1, liveEnd - 1))
					return false;
				if (n == _groups.Count - 1)
					break;

				// Track where this boundary can land without moving a surviving row
				// into another group. An insertion at the boundary can straddle it.
				var first = publishedEnd;
				var last = publishedEnd;
				foreach (var (position, change) in operations)
					RebaseBoundary(ref first, ref last, position, change);
				if (liveEnd < first || liveEnd > last)
					return false;
			}

			for (int n = 0; n < _groups.Count; n++)
			{
				if (CanReconcileNativeCount(_groups[n]))
					_groupCounts[n] = _groups[n].Count;
			}
			_nativeRangeLookup = default;
			_nativeChangeGroupEnds = null;
			return true;
		}

		bool IsMoveBetweenPublishedDecorations(int from, int to, List<(int Position, int Change)> operations,
			int batchStart, long batchChange)
		{
			if (operations is { Count: 0 } || operations == null && (batchChange < int.MinValue || batchChange > int.MaxValue))
				return false;

			var start = Math.Min(from, to);
			var end = Math.Max(from, to);
			var firstRow = HasHeader ? 1L : 0L;
			var offset = firstRow;
			for (int n = 0; n < _groupCounts.Count; n++)
			{
				var nextGroup = offset + _groupCounts[n];
				// Use neighboring decorations when this group has no header or footer of its own.
				var implicitStart = !_hasGroupHeaders && n == 0;
				var before = implicitStart ? firstRow - 1 : Map(_hasGroupHeaders ? offset : offset - 1);
				var after = _hasGroupFooters ? Map(nextGroup - 1)
					: n < _groupCounts.Count - 1 ? Map(nextGroup) : nextGroup + batchChange;
				if (before >= start)
					return false;
				if ((implicitStart || before >= 0) && end < after)
					return true;
				offset = nextGroup;
			}

			return false;

			long Map(long row) => operations == null ? MapNativeRow(row, batchStart, (int)batchChange)
				: MapNativeRow(row, operations);
		}

		bool IsMoveInsidePublishedUndecoratedGroup(int from, int to, List<(int Position, int Change)> operations,
			int batchStart, long batchChange)
		{
			if (operations is { Count: 0 } || operations == null && (batchChange < int.MinValue || batchChange > int.MaxValue))
				return false;

			var start = Math.Min(from, to);
			var end = Math.Max(from, to);
			long boundary = HasHeader ? 1 : 0;
			var latestGroupStart = boundary;
			for (int n = 0; n < _groupCounts.Count && latestGroupStart <= start; n++)
			{
				boundary += _groupCounts[n];
				if (n == _groupCounts.Count - 1)
					return end < boundary + batchChange;

				// An insertion at a shared boundary can move it anywhere between first and last.
				// The move must stay in one group for every possible placement.
				var first = boundary;
				var last = boundary;
				if (operations == null)
					RebaseBoundary(ref first, ref last, batchStart, (int)batchChange);
				else
				{
					foreach (var (position, change) in operations)
						RebaseBoundary(ref first, ref last, position, change);
				}
				if (end < first)
					return true;

				latestGroupStart = last;
			}

			return false;
		}

		static void RebaseBoundary(ref long first, ref long last, int position, int change)
		{
			if (change < 0)
			{
				first -= Math.Clamp(first - position, 0, -(long)change);
				last -= Math.Clamp(last - position, 0, -(long)change);
			}
			else
			{
				if (position < first)
					first += change;
				if (position <= last)
					last += change;
			}
		}

		static bool NativeRowReachesPosition(List<(int Position, int Change)> operations, long row, long expected) =>
			MapNativeRow(row, operations) == expected;

		static long MapNativeRow(long row, List<(int Position, int Change)> operations)
		{
			// Decorations are existing rows: insertions shift them and removals must never consume them.
			foreach (var (position, change) in operations)
			{
				row = MapNativeRow(row, position, change);
				if (row < 0)
					break;
			}
			return row;
		}

		static long MapNativeRow(long row, int position, int change) =>
			position > row ? row : change < 0 && row - position < -(long)change ? -1 : row + change;

		internal void ReconcileNativeGroupChange(int position, int count)
		{
			// A managed replacement does not shift rows or publish a native group boundary.
			if (count > 0 && _notifier is AdapterNotifier notifier && notifier.TryConsumeRangeChange(position, count))
				return;

			if (count <= 0)
				return;

			if (_recoverableDiscardedMoveStart is { } moveStart && position <= moveStart
				&& TryRecoverDiscardedMoveCoverage(position, count))
				return;

			if (_pendingInsertionBetweenChanges is { } insertion)
			{
				_pendingInsertionBetweenChanges = null;
				if (position == (long)insertion.Position + insertion.Count
					&& TryCompleteInsertionBetweenChanges(insertion, (long)position + count))
				{
					_nativeGroupCountsUncertain = false;
				}
				return;
			}

			if (_unreconciledNativeCountChange is { } pendingCount && (long)position + count > pendingCount.Start)
			{
				// At or after the pending structural edit, cached offsets may not match the notification.
				// Keep the structural history, but require it to explain all live boundaries.
				_nativeGroupCountsUncertain = true;
				pendingCount.RequiresFullReplay = true;
				_unreconciledNativeCountChange = pendingCount;
			}
			// A content-only callback doesn't shift inserted rows. Keep their coverage;
			// only the structural replay can establish the final group counts.
			if (_nativeGroupCountsUncertain || _pendingNativeInsertion != null || _pendingNativeMove != null)
				return;

			var end = (long)position + count;
			var header = HasHeader ? 1 : 0;
			if (position < 0 || end <= header)
				return;

			position = Math.Max(position, header);
			var rangeIndex = 0;
			var overflow = _overflowNativeRangeChanges;
			if (overflow is not null)
				TakeJoinedOverflowNativeRanges(overflow, ref position, ref end);
			else if (_pendingNativeRangeChanges is { } ranges)
			{
				// Adjacent callbacks can publish a boundary that neither covers alone.
				rangeIndex = FindFirstTouchingNativeRange(ranges, position);

				var next = rangeIndex;
				while (next < ranges.Count && ranges[next].Start <= end)
				{
					position = Math.Min(position, ranges[next].Start);
					end = Math.Max(end, ranges[next].End);
					next++;
				}

				// A managed removal can make previously disjoint fragments adjacent.
				while (rangeIndex > 0 && ranges[rangeIndex - 1].End >= position)
					position = ranges[--rangeIndex].Start;

				ranges.RemoveRange(rangeIndex, next - rangeIndex);
			}

			var (first, relativeOffset) = _nativeRangeLookup =
				FindNativeChangeGroup(_groupCounts, position - header, _nativeRangeLookup, ref _nativeChangeGroupEnds);
			var offset = relativeOffset + header;

			// A content-only notification can publish boundary changes, but only
			// inside its range and without changing the total number of rows.
			var publishedEnd = offset;
			var liveEnd = offset;
			var last = first;
			var shifted = false;
			for (; last < _groups.Count && Math.Min(publishedEnd, liveEnd) < end; last++)
			{
				var group = _groups[last];
				publishedEnd += _groupCounts[last];
				liveEnd += CanReconcileNativeCount(group) ? group.Count : _groupCounts[last];
				if (liveEnd != publishedEnd)
				{
					if (Math.Min(liveEnd, publishedEnd) - (group.HasFooter ? 1 : 0) < position
						|| Math.Max(liveEnd, publishedEnd) + (_hasGroupHeaders ? 1L : 0) > end)
					{
						if (_unreconciledNativeCountChange != null)
						{
							_nativeGroupCountsUncertain = true;
							_unreconciledNativeCountChange = null;
							return;
						}

						if (overflow is not null)
						{
							overflow.Add((position, end));
						}
						else
						{
							var pending = _pendingNativeRangeChanges ??= new();
							if (pending.Count == MaxPendingNativeRangeChanges)
							{
								// Keep the small-list path, but avoid shifting its suffix for
								// each insertion in a highly fragmented burst.
								overflow = new(Comparer<(int Start, long End)>.Create(
									static (left, right) => left.Start.CompareTo(right.Start)));
								overflow.UnionWith(pending);
								overflow.Add((position, end));
								pending.Clear();
								_overflowNativeRangeChanges = overflow;
							}
							else
							{
								pending.Insert(rangeIndex, (position, end));
							}
						}
						return;
					}
					shifted = true;
				}
			}

			if (overflow is { Count: 0 })
				_overflowNativeRangeChanges = null;

			if (!shifted)
				return;

			if (publishedEnd != liveEnd)
			{
				_nativeGroupCountsUncertain = true;
				return;
			}

			for (int n = first; n < last; n++)
			{
				if (CanReconcileNativeCount(_groups[n]))
					SetPublishedGroupCount(n, _groups[n].Count);
			}
		}

		bool TryRecoverDiscardedMoveCoverage(int position, int count)
		{
			if (position < 0)
				return false;

			long publishedCount = HasHeader ? 1 : 0;
			var liveCount = publishedCount;
			for (int n = 0; n < _groups.Count; n++)
			{
				publishedCount += _groupCounts[n];
				var group = _groups[n];
				liveCount += CanReconcileNativeCount(group) ? group.Count : _groupCounts[n];
				// The unchanged prefix need not be republished, but any row
				// whose group ownership may have shifted must be in the range.
				if (liveCount != publishedCount && Math.Min(liveCount, publishedCount) - (group.HasFooter ? 1 : 0) < position)
					return false;
			}

			if (publishedCount != liveCount || (long)position + count != publishedCount + (HasFooter ? 1 : 0))
				return false;

			// The callback republishes through the final row without intervening structural edits.
			_nativeRangeLookup = default;
			_nativeChangeGroupEnds = null;
			for (int n = 0; n < _groups.Count; n++)
			{
				if (CanReconcileNativeCount(_groups[n]))
					_groupCounts[n] = _groups[n].Count;
			}

			_recoverableDiscardedMoveStart = null;
			_nativeGroupCountsUncertain = false;
			_checkNativeMoveCounts = false;
			return true;
		}

		bool TryCompleteInsertionBetweenChanges((int Start, int Position, int Count) insertion, long coverageEnd)
		{
			_nativeChangeGroupEnds = null;
			// Only the contiguous coverage of the two change ranges and the
			// inserted rows can establish the new ownership of published rows.
			long publishedEnd = HasHeader ? 1 : 0;
			var liveEnd = publishedEnd;
			var insertedEnd = (long)insertion.Position + insertion.Count;
			for (int n = 0; n < _groups.Count; n++)
			{
				publishedEnd += _groupCounts[n];
				liveEnd += CanReconcileNativeCount(_groups[n]) ? _groups[n].Count : _groupCounts[n];

				// A boundary at the insertion point could be on either side of the
				// new rows. Both positions are covered by the structural notification.
				var before = publishedEnd > insertion.Position ? publishedEnd + insertion.Count : publishedEnd;
				var after = publishedEnd >= insertion.Position ? publishedEnd + insertion.Count : publishedEnd;
				if ((liveEnd != before || liveEnd != after)
					&& (Math.Min(before, liveEnd) < insertion.Start || Math.Max(after, liveEnd) > coverageEnd))
				{
					return false;
				}
			}

			if (publishedEnd + insertion.Count != liveEnd || insertedEnd > liveEnd
				|| coverageEnd > liveEnd + (HasFooter ? 1 : 0))
				return false;

			_nativeRangeLookup = default;
			for (int n = 0; n < _groups.Count; n++)
			{
				if (CanReconcileNativeCount(_groups[n]))
					_groupCounts[n] = _groups[n].Count;
			}
			return true;
		}

		static void TakeJoinedOverflowNativeRanges(SortedSet<(int Start, long End)> ranges, ref int start, ref long end)
		{
			var previous = ranges.GetViewBetween((0, 0), (start, 0)).Max;
			if (previous.End >= start && previous.End != 0)
			{
				ranges.Remove(previous);
				start = previous.Start;
				end = Math.Max(end, previous.End);
			}

			var lastPosition = Math.Min(end, int.MaxValue);
			while (ranges.GetViewBetween((start, 0), ((int)lastPosition, 0)).Min is { End: > 0 } next)
			{
				ranges.Remove(next);
				end = Math.Max(end, next.End);
				lastPosition = Math.Min(end, int.MaxValue);
			}
		}

		bool DiscardOverflowNativeRanges()
		{
			var hadCoverage = _overflowNativeRangeChanges is { Count: > 0 };
			_overflowNativeRangeChanges = null;
			return hadCoverage;
		}

		static bool OverlapsOverflowNativeRanges(SortedSet<(int Start, long End)> ranges, int start, int end) =>
			ranges.GetViewBetween((0, 0), (start, 0)).Max.End > start
			|| ranges.GetViewBetween((start, 0), (end, 0)).Min.End > 0;

		internal static (int Group, int Offset) FindNativeChangeGroup(IReadOnlyList<int> groupCounts,
			int position, (int Group, int Offset) previous, ref NativeGroupCountIndex groupEnds)
		{
			if (groupEnds == null)
			{
				var found = FindNativeRangeGroup(groupCounts, position, previous, NativeGroupLookupStepLimit);
				if (found.Group >= 0)
					return found;

				// Index distant lookups while keeping nearby changes allocation-free.
				groupEnds = new(groupCounts);
			}

			return groupEnds.Find(position);
		}

		internal sealed class NativeGroupCountIndex
		{
			// A Fenwick tree keeps prefix lookup and count updates logarithmic.
			readonly long[] _sums;
			readonly int _highestStep;

			internal NativeGroupCountIndex(IReadOnlyList<int> counts)
			{
				_sums = new long[counts.Count + 1];
				_highestStep = 1 << System.Numerics.BitOperations.Log2((uint)counts.Count);
				for (int n = 1; n < _sums.Length; n++)
				{
					_sums[n] += counts[n - 1];
					var parent = n + (n & -n);
					if ((uint)parent < (uint)_sums.Length)
						_sums[parent] += _sums[n];
				}
			}

			internal void Add(int group, int delta)
			{
				for (int n = group + 1; (uint)n < (uint)_sums.Length; n += n & -n)
					_sums[n] += delta;
			}

			internal (int Group, int Offset) Find(int position)
			{
				var group = 0;
				long offset = 0;
				for (var step = _highestStep; step != 0; step >>= 1)
				{
					var next = group + step;
					// Keep the earliest group ending exactly at the position.
					if (next < _sums.Length && offset + _sums[next] < position)
					{
						offset += _sums[next];
						group = next;
					}
				}
				return (group, (int)offset);
			}
		}

		internal static (int Group, int Offset) FindNativeRangeGroup(IReadOnlyList<int> groupCounts,
			int position, (int Group, int Offset) previous, int maxSteps = int.MaxValue)
		{
			var (group, offset) = previous;
			// Keep the group ending exactly at position in the scan so a shifted
			// boundary can still be reconciled.
			if (offset >= position)
			{
				while (group > 0 && offset >= position)
				{
					if (maxSteps-- == 0)
						return (-1, 0);
					offset -= groupCounts[--group];
				}

				return (group, offset);
			}
			while (group < groupCounts.Count)
			{
				if (maxSteps-- == 0)
					return (-1, 0);
				var end = (long)offset + groupCounts[group];
				if (end >= position)
					break;
				offset = (int)end;
				group++;
			}
			return (group, offset);
		}

		static List<(int Start, long End)> RebaseNativeRangesForMove(List<(int Start, long End)> ranges, int from, int to,
			int limit = MaxPendingNativeRangeChanges)
		{
			var start = Math.Min(from, to);
			var end = (long)Math.Max(from, to) + 1;
			var rebased = new List<(int Start, long End)>(Math.Min(ranges.Count, limit));
			if (!Copy(0, start, 0))
				return null;
			if (from < to)
			{
				if (!Copy(start + 1L, end, -1) || !Copy(start, start + 1L, to - from))
					return null;
			}
			else
			{
				if (!Copy(end - 1, end, to - from) || !Copy(start, end - 1, 1))
					return null;
			}
			return Copy(end, long.MaxValue, 0) ? rebased : null;

			bool Copy(long lower, long upper, int shift)
			{
				if (lower >= upper || lower > int.MaxValue)
					return true;

				for (var index = FindFirstTouchingNativeRange(ranges, (int)lower);
					index < ranges.Count && ranges[index].Start < upper; index++)
				{
					var range = ranges[index];
					var left = Math.Max(range.Start, lower);
					var right = Math.Min(range.End, upper);
					if (left >= right)
						continue;

					if (rebased.Count > 0 && rebased[^1].End >= left + shift)
						rebased[^1] = (rebased[^1].Start, right + shift);
					else if (rebased.Count == limit)
						return false;
					else
						rebased.Add(((int)(left + shift), right + shift));
				}
				return true;
			}
		}

		internal static int FindFirstTouchingNativeRange(IReadOnlyList<(int Start, long End)> ranges, int position)
		{
			var high = ranges.Count;
			if (high == 0 || ranges[high - 1].End < position)
				return high;

			var low = 0;
			while (low < high)
			{
				var mid = low + (high - low) / 2;
				if (ranges[mid].End < position)
					low = mid + 1;
				else
					high = mid;
			}

			return low;
		}

		void MarkUnreconciledNativeRange(int position, int change)
		{
			var offset = HasHeader ? 1 : 0;
			if (position < offset || _groups.Count == 0)
				return;

			// A count change can be part of a mixed native batch even when its
			// direction disagrees with the live size. Don't count decorations as rows.
			if (!_hasGroupHeaders && !_hasGroupFooters)
			{
				var requiredEnd = (long)position - Math.Min(change, 0);
				_nativeGroupCountsUncertain = requiredEnd <= int.MaxValue
					&& FindNativeChangeGroup(_groupCounts, (int)requiredEnd - offset,
						_nativeRangeLookup, ref _nativeChangeGroupEnds).Group < _groups.Count;
				return;
			}

			var remaining = Math.Abs(change);
			for (int n = 0; n < _groups.Count; n++)
			{
				var group = _groups[n];
				var size = change > 0 && CanReconcileNativeCount(group) ? group.Count : _groupCounts[n];
				var start = offset + (group.HasHeader ? 1 : 0);
				var end = offset + size - (group.HasFooter ? 1 : 0);
				if (position < offset + size)
				{
					if (position < start || position >= end)
						return;

					var rows = Math.Min(remaining, end - position);
					if ((remaining -= rows) == 0)
					{
						_nativeGroupCountsUncertain = true;
						return;
					}

					position += rows;
					if (group.HasFooter)
						return;
				}

				offset += size;
			}
		}

		bool TryReconcileCompleteNativeGrowth(int first, int firstCount, int second, int secondCount) =>
			TryReconcileCompleteNativeGrowth([(first, (long)first + firstCount), (second, (long)second + secondCount)]);

		static bool TryAddNativeGrowthRange(List<(int Start, long End)> ranges, int position, int count)
		{
			if (Math.Max(ranges[^1].End, position) + count > int.MaxValue)
				return false;

			var range = (position, (long)position + count);
			if (position >= ranges[^1].End)
			{
				ranges.Add(range);
				return true;
			}

			var index = FindFirstTouchingNativeRange(ranges, position);
			var extendsRange = ranges[index].Start <= position;
			var firstShifted = extendsRange ? index + 1 : index;

			// Only previously published rows at or after the insertion move.
			for (int n = firstShifted; n < ranges.Count; n++)
			{
				var (start, end) = ranges[n];
				ranges[n] = (start + count, end + count);
			}

			if (extendsRange)
			{
				var (start, end) = ranges[index];
				ranges[index] = (start, end + count);
			}
			else
			{
				ranges.Insert(index, range);
			}

			return true;
		}

		bool TryReconcileCompleteNativeGrowth(ReadOnlySpan<(int Start, long End)> ranges)
		{
			// In the final coordinates, the ranges must cover exactly the live growth in
			// each group without covering decorations or unpublished observable rows.
			var offset = HasHeader ? 1 : 0;
			long remaining = 0;
			foreach (var (start, end) in ranges)
				remaining += end - start;

			var rangeIndex = 0;
			for (int n = 0; n < _groups.Count; n++)
			{
				var group = _groups[n];
				var liveCount = CanReconcileNativeCount(group) ? group.Count : _groupCounts[n];
				var start = offset + (group.HasHeader ? 1 : 0);
				var end = offset + liveCount - (group.HasFooter ? 1 : 0);
				long covered = 0;
				while (rangeIndex < ranges.Length && ranges[rangeIndex].Start < end)
				{
					var range = ranges[rangeIndex];
					covered += Math.Max(0, Math.Min(end, range.End) - Math.Max(start, range.Start));
					if (range.End > end)
						break;
					rangeIndex++;
				}
				if (liveCount - _groupCounts[n] != covered)
					return false;

				remaining -= covered;
				offset += liveCount;
			}

			if (remaining != 0)
				return false;

			_nativeRangeLookup = default;
			for (int n = 0; n < _groups.Count; n++)
			{
				if (CanReconcileNativeCount(_groups[n]))
					_groupCounts[n] = _groups[n].Count;
			}
			_nativeChangeGroupEnds = null;

			return true;
		}

		bool TryReconcileNativeGroupInsertion(int position, int change)
		{
			// A range at a shared boundary can publish the first group's tail and part of the next group.
			if (change > 1 && TryReconcileSpanningNativeInsertion(position, change))
				return true;

			var (matchingGroup, lastMatchingGroup) = FindNativeInsertionGroups(position, change);
			if (matchingGroup < 0)
				return false;

			if (lastMatchingGroup == matchingGroup)
				ChangePublishedGroupCount(matchingGroup, change);
			else
				_pendingNativeInsertion = (position, change, matchingGroup, lastMatchingGroup);

			return true;
		}

		(int FirstGroup, int LastGroup) FindNativeInsertionGroups(int position, int change)
		{
			var header = HasHeader ? 1 : 0;
			if (position < header)
				return (-1, -1);

			var (startGroup, relativeOffset) = _nativeRangeLookup =
				FindNativeChangeGroup(_groupCounts, position - header, _nativeRangeLookup, ref _nativeChangeGroupEnds);
			var offset = relativeOffset + header;
			var matchingGroup = -1;
			var lastMatchingGroup = -1;
			for (int n = startGroup; n < _groups.Count; n++)
			{
				var group = _groups[n];
				var oldCount = _groupCounts[n];
				var firstRow = offset + (group.HasHeader ? 1 : 0);
				var endRow = offset + oldCount - (group.HasFooter ? 1 : 0);
				// A bulk list edit can be followed by several smaller notifications.
				// Advance only by the published count, and only if the group is unambiguous.
				if (position >= firstRow && position <= endRow
					&& CanReconcileNativeCount(group)
					&& group.Count - oldCount >= change)
				{
					if (matchingGroup < 0)
						matchingGroup = n;
					lastMatchingGroup = n;
				}

				offset += oldCount;
				if (offset > position)
					break;
			}

			return (matchingGroup, lastMatchingGroup);
		}

		bool TryReconcileSpanningNativeInsertion(int position, int count)
		{
			var header = HasHeader ? 1 : 0;
			if (position < header)
				return false;

			// Like removal, insertion changes only counts at or after this cursor.
			var (startGroup, relativeOffset) = _nativeRangeLookup =
				FindNativeChangeGroup(_groupCounts, position - header, _nativeRangeLookup, ref _nativeChangeGroupEnds);
			var offset = relativeOffset + header;
			var firstGroup = -1;
			var remaining = count;
			for (int n = startGroup; n < _groups.Count; n++)
			{
				var group = _groups[n];
				var oldCount = _groupCounts[n];
				var oldEnd = offset + oldCount;

				var growth = CanReconcileNativeCount(group) ? group.Count - oldCount : 0;
				if (position == oldEnd && growth <= 0 && firstGroup < 0)
				{
					offset = oldEnd;
					continue;
				}

				var newEnd = oldEnd + growth;
				var inserted = Math.Min(remaining, newEnd - position);
				if (growth < 0 || inserted > growth
					|| position < offset + (group.HasHeader ? 1 : 0)
					|| position + inserted > newEnd - (group.HasFooter ? 1 : 0))
					return false;

				remaining -= inserted;
				if (remaining == 0)
				{
					if (firstGroup < 0)
						return false;

					// Earlier groups must have published all their growth to reach the next group.
					// The final group can still have more rows to publish in a subsequent callback.
					for (int index = firstGroup; index < n; index++)
					{
						if (CanReconcileNativeCount(_groups[index]))
							SetPublishedGroupCount(index, _groups[index].Count);
					}
					ChangePublishedGroupCount(n, inserted);
					return true;
				}

				if (firstGroup < 0)
					firstGroup = n;

				offset = position = newEnd;
			}

			return false;
		}

		bool TryReconcileNativeGroupRemoval(int position, int count)
		{
			var header = HasHeader ? 1 : 0;
			if (position < header)
				return false;

			// A removal only changes counts at or after this cursor, so its prefix
			// remains valid for the next notification in either direction.
			var (startGroup, relativeOffset) = _nativeRangeLookup =
				FindNativeChangeGroup(_groupCounts, position - header, _nativeRangeLookup, ref _nativeChangeGroupEnds);
			var offset = relativeOffset + header;
			var firstGroup = -1;
			var firstRemoved = 0;
			var remaining = count;
			for (int n = startGroup; n < _groups.Count; n++)
			{
				var oldCount = _groupCounts[n];
				var end = offset + oldCount;
				if (position < end)
				{
					var group = _groups[n];
					var removed = Math.Min(remaining, end - position);
					if (position < offset + (group.HasHeader ? 1 : 0)
						|| position + removed > end - (group.HasFooter ? 1 : 0)
						|| !CanReconcileNativeCount(group)
						|| oldCount - group.Count < removed)
					{
						return false;
					}

					remaining -= removed;
					if (remaining == 0)
					{
						// No cached count changes until the whole range is accounted for.
						ChangePublishedGroupCount(n, -removed);
						if (firstGroup >= 0)
						{
							ChangePublishedGroupCount(firstGroup, -firstRemoved);
							for (int skipped = firstGroup + 1; skipped < n; skipped++)
								SetPublishedGroupCount(skipped, 0);
						}

						return true;
					}

					if (firstGroup < 0)
					{
						firstGroup = n;
						firstRemoved = removed;
					}

					position += removed;
				}

				offset = end;
			}

			return false;
		}

		// An observable group can have its own managed notification waiting in the dispatcher.
		static bool CanReconcileNativeCount(IItemsViewSource group) =>
			group is not ObservableItemsSource { ObserveChanges: true };

		void SetPublishedGroupCount(int group, int count) =>
			ChangePublishedGroupCount(group, count - _groupCounts[group]);

		void ChangePublishedGroupCount(int group, int delta)
		{
			_groupCounts[group] += delta;
			if (delta != 0)
				_nativeChangeGroupEnds?.Add(group, delta);
		}

		void AdjustGroupCount(IItemsViewSource group, int change)
		{
			_pendingInsertionBetweenChanges = null;
			_pendingNativeGrowth = null;
			_nativeRangeLookup = default;
			var groupIndex = _groups.IndexOf(group);
			RebasePendingNativeCountChange(groupIndex, change);
			if (groupIndex >= 0)
			{
				if (_pendingNativeInsertion is { } pending)
				{
					if (groupIndex < pending.FirstGroup)
					{
						pending.Position += change;
						_pendingNativeInsertion = pending;
					}
					else if (groupIndex <= pending.LastGroup)
						_pendingNativeInsertion = null;
				}

				ChangePublishedGroupCount(groupIndex, change);
			}
			else
			{
				_nativeChangeGroupEnds = null;
			}
		}

		void RebasePendingNativeCountChange(int groupIndex, int change)
		{
			if (_unreconciledNativeCountChange == null)
				return;

			var header = HasHeader ? 1 : 0;
			long groupEnd = header;
			for (int n = 0; n <= groupIndex; n++)
				groupEnd += _groupCounts[n];

			if (groupIndex >= 0 && TryRebasePendingNativeCountChange(groupEnd, change))
				return;

			_unreconciledNativeCountChange = null;
			_nativeGroupCountsUncertain = true;
		}

		bool TryRebasePendingNativeCountChange(long previousEnd, int change)
		{
			if (_unreconciledNativeCountChange is not { } batch)
				return true;

			// A managed edit entirely before the batch shifts every saved coordinate equally.
			var start = (long)batch.Start + change;
			if (previousEnd <= batch.Start && start >= (HasHeader ? 1 : 0) && start <= int.MaxValue
				&& TryShiftNativeCountChanges(batch.Operations, change))
			{
				_unreconciledNativeCountChange = ((int)start, batch.End + change, batch.Change, batch.Mixed, batch.RequiresFullReplay, batch.Operations);
				return true;
			}

			return false;
		}

		static bool TryShiftNativeCountChanges(List<(int Position, int Change)> operations, int offset)
		{
			if (operations != null)
			{
				for (int n = 0; n < operations.Count; n++)
				{
					var operation = operations[n];
					var position = (long)operation.Position + offset;
					if (position < 0 || position > int.MaxValue)
						return false;
					operations[n] = ((int)position, operation.Change);
				}
			}

			return true;
		}

		protected virtual void Dispose(bool disposing)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			if (_disposalState != null)
				_disposalState.IsDisposed = true;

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

		void InsertGroups(int groupIndex, IList groups)
		{
			// Shift the surviving suffix once for range inserts; append without buffering on reload.
			var insertRange = groups.Count > 1 && groupIndex < _groups.Count;
			var sources = insertRange ? new List<IItemsViewSource>(groups.Count) : _groups;
			var items = insertRange ? new List<IEnumerable>(groups.Count) : _groupItems;
			var counts = insertRange ? new List<int>(groups.Count) : _groupCounts;
			var insertionIndex = insertRange ? 0 : groupIndex;

			for (int n = 0; n < groups.Count; n++)
			{
				var group = groups[n];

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

			if (insertRange)
			{
				_groups.InsertRange(groupIndex, sources);
				_groupItems.InsertRange(groupIndex, items);
				_groupCounts.InsertRange(groupIndex, counts);
			}
		}

		IItemsViewSource CreateGroupSource(IEnumerable group)
		{
			var source = ItemsSourceFactory.Create(group, _groupableItemsView, this);
			source.HasFooter = _hasGroupFooters;
			source.HasHeader = _hasGroupHeaders;
			return source;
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
			_nativeChangeGroupEnds = null;
			if (_disposed)
				return;

			_nativeRangeLookup = default;
			CheckDeferredNativeMoveCounts();
			if (args.Action is not (NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove))
			{
				_pendingNativeRangeChanges?.Clear();
				if (_unreconciledNativeCountChange != null)
					_nativeGroupCountsUncertain = true;
			}
			if (_pendingSnapshotRefresh || _nativeGroupCountsUncertain || _overflowNativeRangeChanges is { Count: > 0 }
				|| _pendingNativeInsertion != null || _pendingNativeMove != null)
			{
				// An outer change can invalidate a deferred range or need still-unassigned native rows.
				Reload();
				return;
			}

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
			_pendingSnapshotRefresh = false;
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
			if (groupCount != count)
			{
				Reload();
				return;
			}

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
					return;
				}
			}
			else
			{
				if (_pendingNativeRangeChanges is { Count: > 0 } ranges)
				{
					// A disjoint insertion can shift the saved range, but one inside
					// that range or at a disputed group boundary needs a full refresh.
					if (HasDisputedGroupStart(groupIndex))
					{
						Reload();
						return;
					}

					foreach (var range in ranges)
					{
						if (absolutePosition <= range.Start)
							break;
						if (absolutePosition < range.End)
						{
							Reload();
							return;
						}
					}
				}

				NotifyCountChangeAndRefreshedRows(absolutePosition, itemCount, refreshStart, refreshEnd);
				return;
			}

			NotifyRefreshedRows(refreshStart, refreshEnd, reconcileGroupBoundaries: true);
		}

		bool GroupAdditionMatchesSource(int start, IList addedGroups)
		{
			var end = start + addedGroups.Count;
			var expectedCount = _groupItems.Count + addedGroups.Count;
			if (_groupSource.Count < expectedCount)
				return false;

			// Raw and tracked indices agree as long as all ignored items trail the groups.
			for (int n = 0; n < expectedCount; n++)
			{
				var expected = n < start ? _groupItems[n]
					: n < end ? addedGroups[n - start] : _groupItems[n - addedGroups.Count];
				if (!SameGroup(expected, _groupSource[n]))
					return false;
			}

			return OnlyScalarsFollow(expectedCount);
		}

		bool OnlyScalarsFollow(int start)
		{
			for (int n = start; n < _groupSource.Count; n++)
			{
				if (_groupSource[n] is IEnumerable and not string)
					return false;
			}

			return true;
		}

		static bool SameGroup(object group, object current) =>
			ReferenceEquals(group, current) || (group is ValueType && group.Equals(current));

		int FindAddedGroupRange(IList addedGroups)
		{
			// Keep the historical first match if removing that range restores the previous group order.
			var preferred = _groupSource.IndexOf(addedGroups[0]);
			if (preferred >= 0 && preferred <= _groupItems.Count && GroupAdditionMatchesSource(preferred, addedGroups))
				return preferred;

			var expectedCount = _groupItems.Count + addedGroups.Count;
			if (_groupSource.Count < expectedCount || !OnlyScalarsFollow(expectedCount))
				return -1;

			// A candidate must preserve the tracked groups before and after the inserted range.
			var prefix = 0;
			while (prefix < _groupItems.Count && SameGroup(_groupItems[prefix], _groupSource[prefix]))
				prefix++;

			var suffix = 0;
			while (suffix < _groupItems.Count
				&& SameGroup(_groupItems[_groupItems.Count - 1 - suffix], _groupSource[expectedCount - 1 - suffix]))
				suffix++;

			var first = _groupItems.Count - suffix;
			if (first > prefix)
				return -1;

			var prefixes = ArrayPool<int>.Shared.Rent(addedGroups.Count);
			try
			{
				BuildMatchPrefixes(addedGroups, null, prefixes);
				var matched = 0;
				for (int n = first; n < prefix + addedGroups.Count; n++)
				{
					matched = AdvanceRefreshMatch(addedGroups, null, prefixes, matched, _groupSource[n], null);
					if (matched == addedGroups.Count)
						return n - matched + 1;
				}
			}
			finally
			{
				ArrayPool<int>.Shared.Return(prefixes);
			}

			return -1;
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
			var groupCount = args.OldItems.Count;
			if (groupIndex < 0 || groupIndex > _groups.Count - groupCount
				|| groupCount != count || !GroupRemovalMatchesSource(groupIndex, args.OldItems))
			{
				Reload();
				return;
			}
			if (_pendingNativeRangeChanges is { Count: > 0 }
				&& (HasDisputedGroupStart(groupIndex) || HasDisputedGroupStart(groupIndex + groupCount)))
			{
				Reload();
				return;
			}

			// If we have a start index, we can be more clever about removing the group(s) (and get the nifty animations)
			var absolutePosition = GetAbsolutePosition(_groups[groupIndex], 0);

			// Figure out how many items are in the groups we're removing
			var itemCount = CountItemsInGroups(groupIndex, groupCount);
			var previousGroupCount = _groups.Count;
			if (!TryRebasePendingNativeCountChange((long)absolutePosition + itemCount, -itemCount))
			{
				Reload();
				return;
			}

			UpdateGroupTracking(args);

			if (itemCount == 0)
			{
				if (previousGroupCount > 0 && GroupCount == 0)
				{
					_notifier.NotifyDataSetChanged();
					return;
				}
			}
			else
			{
				NotifyCountChangeAndRefreshedRows(absolutePosition, -itemCount, refreshStart, refreshEnd);
				return;
			}

			NotifyRefreshedRows(refreshStart, refreshEnd, reconcileGroupBoundaries: true);
		}

		bool GroupRemovalMatchesSource(int start, IList removedGroups)
		{
			var remainingCount = _groupItems.Count - removedGroups.Count;
			if (_groupSource.Count < remainingCount)
				return false;

			for (int n = 0; n < removedGroups.Count; n++)
			{
				if (!SameGroup(_groupItems[start + n], removedGroups[n]))
					return false;
			}

			for (int n = 0; n < remainingCount; n++)
			{
				if (!SameGroup(_groupItems[n < start ? n : n + removedGroups.Count], _groupSource[n]))
					return false;
			}

			return OnlyScalarsFollow(remainingCount);
		}

		void Replace(NotifyCollectionChangedEventArgs args)
		{
			var start = args.NewStartingIndex;
			var groupCount = args.NewItems.Count;
			if (start != args.OldStartingIndex || groupCount != args.OldItems.Count
				|| _groupSource.Count < _groups.Count
				|| !OnlyScalarsFollow(_groups.Count))
			{
				Reload();
				return;
			}

			var indexed = start >= 0;
			var legacyOverlap = false;
			var legacySameReferences = false;
			var legacyReplacement = false;
			if (start < 0)
				start = FindIndexlessRefreshRange(args.OldItems, args.NewItems,
					out legacyOverlap, out legacySameReferences, out legacyReplacement);

			if (start < 0 || start > _groups.Count - groupCount)
			{
				Reload();
				return;
			}

			var refreshesSameGroup = groupCount == 1 && SameGroup(args.OldItems[0], args.NewItems[0]);
			var end = start + groupCount;
			for (int n = 0; n < _groups.Count; n++)
			{
				_notifier.NotifyItemChanged(this, absolutePosition);
				UpdateGroupTracking(args);
			}

			var previousCount = CountItemsInGroups(start, groupCount);
			var allowEqualText = _groupableItemsView.ItemTemplate == null;
			var equalityAlias = !indexed && groupCount == 1 && previousCount > 0 && start > 0
				&& _groupItems[start] is IList && _groups[start] is ListSource previousRows
				&& args.NewItems[0] is IList replacementRows
				? FindLegacyEqualityAlias(start, args.OldItems[0], replacementRows, previousRows, previousCount, allowEqualText) : -1;
			var previousSnapshot = groupCount == 1 && previousCount == 1
				&& !_hasGroupHeaders && !_hasGroupFooters && _groupItems[start] is not IList
				? _groups[start] as ListSource : null;
			var previousSnapshotRow = previousSnapshot?.GetItem(0);
			// Compare the historical spans against the published counts before
			// swapping in the replacements, which may redistribute rows.
			var legacyReplacementRange = legacyReplacement && MatchesLegacyReplacement(
				start, groupCount, previousCount, args.OldItems[0], args.NewItems[0]);
			for (int n = start; n < end; n++)
			{
				var group = (IEnumerable)args.NewItems[n - start];
				var source = CreateGroupSource(group);
				_groups[n].Dispose();
				_groups[n] = source;
				_groupItems[n] = group;
				_groupCounts[n] = source.Count;
			}

			var refreshStart = start;
			var refreshEnd = end;
			if (!indexed && groupCount == 1 && !refreshesSameGroup)
			{
				// The replaced occurrence may not be the first reference to this group.
				for (int n = 0; n < start; n++)
				{
					if (SameGroup(_groupItems[n], args.OldItems[0]))
					{
						refreshStart = n;
						break;
					}
				}
			}
			else if (legacyReplacement && start > 0)
			{
				var oldGroups = new HashSet<object>(ReferenceEqualityComparer.Instance);
				for (int n = 0; n < groupCount; n++)
					oldGroups.Add(args.OldItems[n]);

				for (int n = 0; n < start; n++)
				{
					var group = _groupItems[n];
					if (oldGroups.Contains(group) || group is ValueType && ContainsSameGroup(args.OldItems, group))
					{
						refreshStart = n;
						break;
					}
				}
			}
			var aliasStart = refreshStart;
			var snapshotStart = _groups.Count;
			var snapshotEnd = 0;
			if (RefreshGroupSnapshots(start, groupCount, ref snapshotStart, ref snapshotEnd))
			{
				MoveChildSubscriptionsToEnd();
				return;
			}
			refreshStart = Math.Min(refreshStart, snapshotStart);
			refreshEnd = Math.Max(refreshEnd, snapshotEnd);

			var count = CountItemsInGroups(start, groupCount);
			if (previousCount != count)
			{
				MoveChildSubscriptionsToEnd();
				_notifier.NotifyDataSetChanged();
				return;
			}

			// Equal-size Replace previously rebuilt the child listeners after the callback.
			if (legacyReplacement && groupCount > 1 && count > 1 && snapshotEnd == 0
				&& TryNotifyLegacyAliasRange(args, aliasStart, start, count))
			{
				MoveChildSubscriptionsToEnd();
				return;
			}

			// The legacy callback targets the first equal group rather than the replaced group.
			if (equalityAlias >= 0 && snapshotEnd == 0 && _groupItems[start] is IList && _groups[start] is ListSource
				&& (!_hasGroupHeaders && !_hasGroupFooters || count > 1 && LegacyAliasRangeCoversReplacement(equalityAlias, start, 1, count))
				&& TryNotifyLegacyEqualityAlias(equalityAlias, count))
			{
				MoveChildSubscriptionsToEnd();
				return;
			}

			if (count == 1 && groupCount == 1 && aliasStart >= 0 && aliasStart < start && snapshotEnd == 0
				&& !_hasGroupHeaders && !_hasGroupFooters
				&& _groups[aliasStart] is ListSource && _groups[start] is ListSource
				&& _groupCounts[aliasStart] == 1
				&& _groupSource.IndexOf(args.NewItems[0]) == start
				&& _groupSource.IndexOf(args.OldItems[0]) == aliasStart
				&& (_groupItems[aliasStart] is IList && _groupItems[start] is IList
					|| previousSnapshot != null && _groupItems[aliasStart] is not IList && _groupItems[start] is not IList
						&& RowsMatchForLegacyAlias(previousSnapshotRow, _groups[start].GetItem(0),
							allowEqualText && previousSnapshotRow is ValueType)
						&& RowsMatchForLegacyAlias(previousSnapshotRow, _groups[aliasStart].GetItem(0),
							allowEqualText && previousSnapshotRow is ValueType))
				&& RowsMatchForLegacyAlias(_groups[aliasStart].GetItem(0), _groups[start].GetItem(0), allowEqualText))
			{
				// The historical callback reports only the first alias, even across intervening groups,
				// when the row is shared, has the same scalar value, or renders the same untemplated text.
				// Edits to other live rows still require their own notification.
				_notifier.NotifyItemChanged(this, GetAbsolutePosition(_groups[aliasStart], 0));
				MoveChildSubscriptionsToEnd();
				return;
			}

			if (count > 1 && (indexed || legacyOverlap || refreshesSameGroup || legacySameReferences || legacyReplacementRange
				|| groupCount == 1 && MatchesLegacyReplacement(start, 1, count, args.OldItems[0], args.NewItems[0])))
			{
				var position = GetAbsolutePosition(_groups[start], 0);
				var legacyCount = 2L * count;
				// The historical range was doubled. Only publish it when it fits
				// in the adapter and includes any refreshed snapshots.
				var fits = legacyCount <= (long)CountItemsInGroups(start, _groups.Count - start) + (HasFooter ? 1 : 0)
					&& HasAtLeastLiveRows(position + legacyCount);
				if (!fits && legacyOverlap)
				{
					MoveChildSubscriptionsToEnd();
					_notifier.NotifyDataSetChanged();
					return;
				}

				if (fits && refreshStart == start
					&& CountItemsInGroups(refreshStart, refreshEnd - refreshStart) <= legacyCount)
				{
					_notifier.NotifyItemRangeChanged(this, position, (int)legacyCount);
					MoveChildSubscriptionsToEnd();
					return;
				}
			}

			NotifyRefreshedRows(refreshStart, refreshEnd);
			MoveChildSubscriptionsToEnd();
		}

		bool TryNotifyLegacyAliasRange(NotifyCollectionChangedEventArgs args, int aliasStart, int start, int count)
		{
			if (aliasStart >= start || _groupSource.IndexOf(args.OldItems[0]) != aliasStart
				|| _groupSource.IndexOf(args.NewItems[0]) != start)
				return false;

			var position = GetAbsolutePosition(_groups[aliasStart], 0);
			var legacyCount = 2L * count;
			if (!LegacyAliasRangeCoversReplacement(aliasStart, start, args.OldItems.Count, count)
				&& (_hasGroupHeaders || _hasGroupFooters
				|| !MatchesUnchangedAliasRange(args.OldItems, args.NewItems, aliasStart, start, replacementInstalled: true)))
				return false;

			if (legacyCount > int.MaxValue
				|| legacyCount > (long)CountItemsInGroups(aliasStart, _groups.Count - aliasStart) + (HasFooter ? 1 : 0)
				|| !HasAtLeastLiveRows(position + legacyCount))
				return false;

			_notifier.NotifyItemRangeChanged(this, position, (int)legacyCount);
			return true;
		}

		bool LegacyAliasRangeCoversReplacement(int alias, int start, int groupCount, int count) =>
			alias <= start - groupCount
			&& CountItemsInGroups(alias, groupCount) == count
			&& CountItemsInGroups(alias, start - alias) <= count;

		static bool RowsMatchForLegacyAlias(object alias, object replacement, bool allowEqualText) =>
			ReferenceEquals(alias, replacement)
			|| HaveSameScalarRepresentation(alias, replacement)
			|| allowEqualText && (alias is string && replacement is string
				|| alias is ValueType && alias.GetType() == replacement?.GetType() && alias.Equals(replacement))
				&& string.Equals(alias.ToString(), replacement.ToString(), StringComparison.Ordinal);

		static bool HaveSameScalarRepresentation(object first, object second) => first switch
		{
			sbyte or byte or short or ushort or int or uint or long or ulong or bool or char or Guid or Enum => first.Equals(second),
			float value => second is float other && BitConverter.SingleToInt32Bits(value) == BitConverter.SingleToInt32Bits(other),
			double value => second is double other && BitConverter.DoubleToInt64Bits(value) == BitConverter.DoubleToInt64Bits(other),
			decimal value => second is decimal other && HaveSameDecimalRepresentation(value, other),
			DateTime value => second is DateTime other && value.Ticks == other.Ticks
				&& value.Kind == other.Kind && value.ToBinary() == other.ToBinary(),
			DateTimeOffset value => second is DateTimeOffset other && value.EqualsExact(other),
			TimeSpan value => second is TimeSpan other && value.Ticks == other.Ticks,
			_ => false,
		};

		static bool HaveSameDecimalRepresentation(decimal first, decimal second)
		{
			// Value equality alone does not compare decimal scale or signed zero.
			Span<int> firstBits = stackalloc int[4];
			Span<int> secondBits = stackalloc int[4];
			decimal.GetBits(first, firstBits);
			decimal.GetBits(second, secondBits);
			return firstBits.SequenceEqual(secondBits);
		}

		int FindLegacyEqualityAlias(int start, object oldGroup, IList newGroup, ListSource oldRows, int count, bool allowEqualText)
		{
			var alias = _groupSource.IndexOf(newGroup);
			var firstRow = _hasGroupHeaders ? 1 : 0;
			var itemCount = count - firstRow - (_hasGroupFooters ? 1 : 0);
			if ((uint)alias >= (uint)start || _groupSource.IndexOf(oldGroup) != alias
				|| SameGroup(_groupItems[alias], oldGroup) || _groupItems[alias] is not IList
				|| _groups[alias] is not ListSource aliasRows || _groupCounts[alias] != count
				|| oldRows.Count != count || newGroup.Count != itemCount)
				return -1;

			for (int n = 0; n < itemCount; n++)
			{
				var row = oldRows.GetItem(firstRow + n);
				if (!RowsMatchForLegacyAlias(row, newGroup[n], allowEqualText)
					|| !RowsMatchForLegacyAlias(row, aliasRows.GetItem(firstRow + n), allowEqualText))
					return -1;
			}

			return alias;
		}

		bool TryNotifyLegacyEqualityAlias(int alias, int count)
		{
			var position = GetAbsolutePosition(_groups[alias], 0);
			if (count == 1)
				_notifier.NotifyItemChanged(this, position);
			else if (count <= int.MaxValue / 2
				&& HasAtLeastPublishedRows(_groupCounts, position + 2L * count, HasHeader, HasFooter)
				&& HasAtLeastLiveRows(position + 2L * count))
				_notifier.NotifyItemRangeChanged(this, position, 2 * count);
			else
				return false;

			return true;
		}

		static bool ContainsSameGroup(IList groups, object group)
		{
			for (int n = 0; n < groups.Count; n++)
			{
				_notifier.NotifyItemRangeChanged(this, absolutePosition, newItemCount * 2);
				UpdateGroupTracking(args);
			}

			return false;
		}

		bool MatchesLegacyReplacement(int start, int groupCount, int count, object oldGroup, object newGroup)
		{
			// The historical notification started at the earlier of the two first
			// matches in the updated source, and only doubled equal-sized ranges.
			for (int n = 0; n < _groupItems.Count; n++)
			{
				var group = _groupSource[n];
				if (SameGroup(group, oldGroup))
					return n >= start && n <= _groupItems.Count - groupCount
						&& CountItemsInGroups(n, groupCount) == count;
				if (n < start && SameGroup(group, newGroup))
					return false;
			}

			return false;
		}

		bool HasAtLeastLiveRows(long count, IItemsViewSource refreshedChild = null)
		{
			// Check the live bounds without counting beyond the rows the range needs.
			count -= (HasHeader ? 1 : 0) + (HasFooter ? 1 : 0);
			for (int n = 0; n < _groups.Count && count > 0; n++)
			{
				var group = _groups[n];
				if (group is ObservableItemsSource { CountRequiresEnumeration: true } observable)
				{
					if (group == refreshedChild)
					{
						// Indexed replay already validated this child's current count.
						count -= observable.GetCurrentCount();
					}
					else
					{
						count -= (group.HasHeader ? 1 : 0) + (group.HasFooter ? 1 : 0);
						if (count > 0)
							count -= observable.CountItemsUpTo((int)Math.Min(count, int.MaxValue));
					}
				}
				else
				{
					count -= group.Count;
				}
			}

			return count <= 0;
		}

		internal static bool HasAtLeastPublishedRows(IReadOnlyList<int> groupCounts, long count, bool hasHeader, bool hasFooter)
		{
			count -= (hasHeader ? 1 : 0) + (hasFooter ? 1 : 0);
			for (int n = 0; n < groupCounts.Count && count > 0; n++)
				count -= groupCounts[n];

			return count <= 0;
		}

		int FindIndexlessRefreshRange(IList oldItems, IList newItems,
			out bool legacyOverlap, out bool legacySameReferences, out bool legacyReplacement)
		{
			legacyOverlap = false;
			legacySameReferences = false;
			legacyReplacement = false;
			if (newItems.Count == 0)
				return -1;

			var legacy = AppContext.TryGetSwitch(LegacyIndexlessGroupRefreshSwitch, out var enabled) && enabled;
			var strict = AppContext.TryGetSwitch("Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh", out var strictEnabled) && strictEnabled;
			var changesReferences = false;
			for (int n = 0; n < newItems.Count; n++)
			{
				if (!SameGroup(oldItems[n], newItems[n]))
				{
					if (strict)
						return -1;

					changesReferences = true;
				}
			}

			if (newItems.Count == 1)
			{
				// Preserve the historical first match unless strict mode requests
				// an ambiguous refresh reset. Replace checks that doubled ranges fit.
				var firstMatch = !changesReferences && !strict;
				var start = -1;
				for (int n = 0; n < _groupItems.Count; n++)
				{
					if (SameGroup(oldItems[0], _groupItems[n])
						&& (!changesReferences || SameGroup(newItems[0], _groupSource[n])))
					{
						if (start >= 0)
						{
							legacyOverlap = firstMatch;
							return legacyOverlap ? start : -1;
						}
						start = n;
					}
				}

				return start;
			}

			if (newItems.Count > _groupItems.Count)
				return -1;

			legacySameReferences = !strict && !changesReferences;
			legacyReplacement = legacy && changesReferences;

			// A prefix table avoids rescanning repeated group references for every start.
			var replacementItems = changesReferences ? newItems : null;
			var prefixes = ArrayPool<int>.Shared.Rent(oldItems.Count);
			try
			{
				BuildMatchPrefixes(oldItems, replacementItems, prefixes);
				var start = -1;
				var matched = 0;
				for (int n = 0; n < _groupItems.Count; n++)
				{
					matched = AdvanceRefreshMatch(oldItems, replacementItems,
						prefixes, matched, _groupItems[n], changesReferences ? _groupSource[n] : null);
					if (matched == newItems.Count)
					{
						if (start >= 0)
						{
							legacyOverlap = !strict && !changesReferences;
							return legacyOverlap ? start : -1;
						}
						start = n - matched + 1;
						matched = prefixes[matched - 1];
					}
				}

				if (start >= 0 && changesReferences && !legacy)
				{
					var alias = _groupSource.IndexOf(oldItems[0]);
					var count = CountItemsInGroups(start, newItems.Count);
					var coversReplacement = alias >= 0 && _groupSource.IndexOf(newItems[0]) == start
						&& (alias >= start
							? MatchesLegacyReplacement(start, newItems.Count, count, oldItems[0], newItems[0])
							: LegacyAliasRangeCoversReplacement(alias, start, newItems.Count, count));
					if (!coversReplacement && (alias < 0 || _hasGroupHeaders || _hasGroupFooters
						|| !MatchesUnchangedAliasRange(oldItems, newItems, alias, start)))
						return -1;

					legacyReplacement = true;
				}
				return start;
			}
			finally
			{
				ArrayPool<int>.Shared.Return(prefixes);
			}
		}

		bool MatchesUnchangedAliasRange(IList oldItems, IList newItems, int alias, int start, bool replacementInstalled = false)
		{
			if (alias > start - oldItems.Count || _groupSource.IndexOf(newItems[0]) != start)
				return false;

			// The historical range can omit the replacement. Keep the same
			// binding objects, or the same displayed value for untemplated rows.
			var allowEqualText = _groupableItemsView.ItemTemplate == null;
			for (int n = 0; n < oldItems.Count; n++)
			{
				if (!SameGroup(_groupItems[alias + n], oldItems[n])
					|| _groups[alias + n] is not ListSource oldRows
					|| newItems[n] is not IEnumerable newRows || newRows is string or INotifyCollectionChanged
					|| newRows is ICollection collection && oldRows.Count != collection.Count)
					return false;

				if (newRows is IList newList && _groupItems[alias + n] is IList)
				{
					for (int row = 0; row < oldRows.Count; row++)
					{
						if (!RowsMatchForLegacyAlias(oldRows.GetItem(row), newList[row], allowEqualText))
							return false;
					}
				}
				else if (newRows is not IList && _groupItems[alias + n] is not IList)
				{
					var replacedRows = _groups[start + n] as ListSource;
					if (replacedRows == null || replacedRows.Count != oldRows.Count)
						return false;

					if (replacementInstalled)
					{
						for (int i = 0; i < oldRows.Count; i++)
						{
							if (!RowsMatchForLegacyAlias(oldRows.GetItem(i), replacedRows.GetItem(i), allowEqualText))
								return false;
						}
						continue;
					}

					var row = 0;
					foreach (var item in newRows)
					{
						if (row >= oldRows.Count || !RowsMatchForLegacyAlias(oldRows.GetItem(row), item, allowEqualText)
							|| !RowsMatchForLegacyAlias(replacedRows.GetItem(row), item, allowEqualText))
							return false;
						row++;
					}
					if (row != oldRows.Count)
						return false;
				}
				else
					return false;
			}
			return true;
		}

		static void BuildMatchPrefixes(IList items, IList replacementItems, int[] prefixes)
		{
			prefixes[0] = 0;
			for (int n = 1; n < items.Count; n++)
				prefixes[n] = AdvanceRefreshMatch(items, replacementItems,
					prefixes, prefixes[n - 1], items[n], replacementItems?[n]);
		}

		static int AdvanceRefreshMatch(IList oldItems, IList newItems, int[] prefixes, int matched, object oldGroup, object newGroup)
		{
			while (!SameGroup(oldItems[matched], oldGroup) || newItems != null && !SameGroup(newItems[matched], newGroup))
			{
				if (matched == 0)
					return 0;
				matched = prefixes[matched - 1];
			}
			return matched + 1;
		}

		void Move(NotifyCollectionChangedEventArgs args)
		{
			var groupCount = args.NewItems.Count;
			var start = Math.Min(args.OldStartingIndex, args.NewStartingIndex);
			var lastStart = Math.Max(args.OldStartingIndex, args.NewStartingIndex);
			if (start < 0 || lastStart > _groups.Count - groupCount || _groupSource.Count < _groups.Count
				|| !OnlyScalarsFollow(_groups.Count))
			{
				Reload();
				return;
			}

			// A queued Move can arrive after an earlier notification has already read the live order.
			var replayMove = GroupOrderMatchesSource(args.OldStartingIndex, args.NewStartingIndex, groupCount);
			if (!replayMove && !GroupOrderMatchesSource(0, 0, 0))
			{
				Reload();
				return;
			}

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

			// A later group follows the published rows regardless of which group owns them.
			if (_pendingNativeInsertion is { } pending && groupIndex > pending.LastGroup)
				runningIndex += pending.Count;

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
				itemCount += _groupCounts[groupStartIndex + n];
			}
			return itemCount;
		}
	}
}
