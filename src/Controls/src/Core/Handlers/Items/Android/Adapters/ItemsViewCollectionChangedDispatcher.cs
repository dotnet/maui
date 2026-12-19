using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal sealed class ItemsViewCollectionChangedDispatcher : IDispatcher, MarshalingObservableCollection.ICollectionChangeDispatcher, IDisposable
	{
		internal const string SynchronousAppendSwitch = "Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewSynchronousAppendEnabled";
		internal const string SynchronousMoveSwitch = "Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewSynchronousMoveEnabled";
		internal const string PreserveBackgroundDispatchOrderSwitch = "Microsoft.Maui.RuntimeFeature.IsAndroidItemsViewPreserveBackgroundDispatchOrderEnabled";

		readonly IDispatcher _dispatcher;
		readonly Action _drain;
		readonly Queue<BackgroundDispatch>? _backgroundDispatches;
		bool _layoutRetryPosted;
		const int MaxDrainBatchSize = 64;
		readonly CollectionView? _collectionView;
		readonly CarouselView? _carouselView;
		enum PendingKind { FollowUp, Selection, BackgroundChange, MainThreadChange, ReentrantReplacement }

		sealed class BackgroundDispatch
		{
			internal bool Ready;
		}

		readonly Queue<(Action Action, PendingKind Kind, NotifyCollectionChangedEventArgs? Change, MarshalingObservableCollection? Snapshot)> _pending = new();
		MarshalingObservableCollection? _indexedSuffixSnapshot;
		int _indexedSuffixCount;
		Queue<int>? _orderedAddIndices;
		int _lastOrderedAddIndex;
		int _orderedRemovalCount;
		int _lastOrderedRemovalIndex;
		int _replacementMinStart = int.MaxValue;
		int _replacementMaxEnd;
		Dictionary<int, int>? _pendingReplacementIndices;
		IndexedBacklog? _indexedBacklog;
		(MarshalingObservableCollection? Snapshot, int Index, object? Item, Action<int> Apply, bool ReportMissing, bool WaitForLayout)? _indexScroll;
		RecyclerView? _recyclerView;
		internal ObservableGroupedSource? GroupedSource { get; set; }
		internal Action<RecyclerView.Adapter>? NotifyItemsInsertedWithReset { get; set; }
		bool _scheduled;
		volatile int _pendingChangeCount;
		volatile int _pendingSelectionCount;
		volatile int _pendingMainThreadChangeCount;
		int _pendingReentrantReplacementCount;
		bool _deliveringBackgroundChange;
		bool _deliveringBackgroundInsertion;
		MarshalingObservableCollection? _backgroundReplacementSnapshot;
		int _backgroundReplacementEnd;
		bool _deliveringMainThreadChange;
		bool _deliveringSelection;
		bool _reorderingPlainGroup;
		(MarshalingObservableCollection? FromSnapshot, MarshalingObservableCollection? ToSnapshot,
			object? Item, int From, int To, int Delivered)? _reorderAhead;
		(Action Action, NotifyCollectionChangedEventArgs Change, MarshalingObservableCollection Snapshot)? _reorderRemoval;
		ListSource? _mixedReorderPlainSource;
		bool _mixedReorderHasQueuedReset;
		volatile bool _disposed;
		internal event Action? Disposed;

		public ItemsViewCollectionChangedDispatcher(IDispatcher dispatcher, ItemsView? itemsView = null)
		{
			_dispatcher = dispatcher;
			_drain = () =>
			{
				_layoutRetryPosted = false;
				Drain();
			};
			_collectionView = itemsView as CollectionView;
			_carouselView = itemsView as CarouselView;
			if (AppContext.TryGetSwitch(PreserveBackgroundDispatchOrderSwitch, out var preserveOrder) && preserveOrder)
				_backgroundDispatches = new();
		}

		// Summarize unordered shifts and mixed-group edits once per backlog instead of
		// repeating a suffix scan from every observer.
		sealed class IndexedBacklog
		{
			readonly Dictionary<MarshalingObservableCollection, ChildBacklog> _children = new();
			readonly HashSet<ChildBacklog> _unverified = new();
			int _unsupported;
			int _nonUnique;
			int _shiftCount;
			int _moveCount;
			bool _groupMembershipChanged;
			long _nextChildId;
			SortedSet<(int Index, long Id)>? _groupShifts;
			SortedSet<(int Index, long Id)>? _nonUniqueGroups;
			(IEnumerable? Source, int Start, int End, bool CanReplace) _repeatedReplacement;

			internal bool HasMoves => _moveCount != 0;
			internal bool HasUnsupportedChanges => _unsupported != 0;
			internal int GroupShiftBoundsBuildCount { get; private set; }
			internal int GroupMembershipCheckCount { get; private set; }
			internal int RepeatedReplacementScanCount { get; private set; }
			internal int UnverifiedChildCount => _unverified.Count;
			internal bool HasOnlyMovesAndReplacements(MarshalingObservableCollection snapshot) =>
				HasMoves && _unsupported == 0 && _shiftCount == 0 && _children.Count == 1 &&
				_children.ContainsKey(snapshot);

			internal bool HasOnlyMovesAndReplacementsBefore(MarshalingObservableCollection snapshot, int index) =>
				HasOnlyMovesAndReplacements(snapshot) && _children[snapshot].HasOnlyNonShiftingChangesBefore(index, index);

			internal bool HasOnlyMovesAndReplacementsBefore(MarshalingObservableCollection snapshot, int index, int protectedIndex)
			{
				if (!HasOnlyMovesAndReplacements(snapshot))
					return false;

				var child = _children[snapshot];
				return child.HasOnlyNonShiftingChangesBefore(index, index) &&
					!child.OverlapsMove(protectedIndex, protectedIndex + 1) && child.CanOvertake(protectedIndex, protectedIndex + 1);
			}

			internal bool CanAppendRootGroups(ObservableGroupedSource grouped, IList added)
			{
				if (!HasOnlyUniqueNonShiftingChildChanges(grouped, allowMoves: false))
					return false;

				// A second occurrence of a pending child would start with live, not staged, items.
				for (int i = 0; i < added.Count; i++)
					if (added[i] is not IList list ||
						(grouped.GetUniqueSnapshotForGroup(list) is { } snapshot && _children.ContainsKey(snapshot)))
						return false;

				return true;
			}

			internal bool CanRemoveRootGroups(ObservableGroupedSource grouped, IList removed)
			{
				if (!HasOnlyUniqueChildReplacements(grouped))
					return false;

				for (int i = 0; i < removed.Count; i++)
					if (removed[i] is IEnumerable group &&
						grouped.GetUniqueSnapshotForGroup(group) is { } snapshot && _children.ContainsKey(snapshot))
						return false;

				return true;
			}

			internal bool ContainsChild(MarshalingObservableCollection snapshot) => _children.ContainsKey(snapshot);

			internal bool HasOnlyUniqueChildReplacements(ObservableGroupedSource grouped) =>
				HasOnlyUniqueNonShiftingChildChanges(grouped, allowMoves: false);

			bool HasOnlyUniqueNonShiftingChildChanges(ObservableGroupedSource grouped, bool allowMoves)
			{
				if (_unsupported != 0 || _shiftCount != 0 || (!allowMoves && HasMoves))
					return false;

				VerifyGroups(grouped);
				return _nonUnique == 0;
			}

			internal int MoveCoverageBuildCount
			{
				get
				{
					var count = 0;
					foreach (var child in _children.Values)
						count += child.MoveCoverageBuildCount;
					return count;
				}
			}
			internal int ShiftRecordCount
			{
				get
				{
					var count = 0;
					foreach (var child in _children.Values)
						count += child.ShiftRecordCount;
					return count;
				}
			}

			internal int ReplacementIndexBuildCount
			{
				get
				{
					var count = 0;
					foreach (var child in _children.Values)
						count += child.ReplacementIndexBuildCount;
					return count;
				}
			}

			internal void InvalidateGroupMembership()
			{
				_groupMembershipChanged = true;
				_groupShifts = null;
				_nonUniqueGroups = null;
			}

			internal bool HasOnlyOtherChildReplacements(ObservableGroupedSource grouped, MarshalingObservableCollection snapshot) =>
				!_children.ContainsKey(snapshot) && HasOnlyUniqueNonShiftingChildChanges(grouped, allowMoves: false);

			internal bool HasOnlyOtherChildMovesAndReplacements(ObservableGroupedSource grouped, MarshalingObservableCollection snapshot) =>
				HasMoves && !_children.ContainsKey(snapshot) && HasOnlyUniqueNonShiftingChildChanges(grouped, allowMoves: true);

			internal bool OnlyUnrelatedGroups(ObservableGroupedSource grouped, int lastEndpointGroup,
				MarshalingObservableCollection? endpoint, int endpointIndex, int moveBoundary, int disjointRootMoves)
			{
				if (_unsupported != disjointRootMoves)
					return false;

				VerifyGroups(grouped);
				if (_nonUnique != 0 || (endpoint is not null && _children.TryGetValue(endpoint, out var endpointChild) &&
					!endpointChild.HasOnlyNonShiftingChangesBefore(endpointIndex, moveBoundary)))
					return false;
				if (_shiftCount == 0)
					return true;

				foreach (var child in _children.Values)
				{
					if (child.ShiftCount != 0 && grouped.GetUniqueGroupIndex(child.Snapshot) <= lastEndpointGroup)
						return false;
				}
				return true;
			}

			static bool IsSupported(MarshalingObservableCollection? snapshot, NotifyCollectionChangedEventArgs? change) =>
				snapshot is { IsGroupedRoot: false } && change is not null &&
				(change is { Action: NotifyCollectionChangedAction.Add, NewStartingIndex: >= 0 } or
					{ Action: NotifyCollectionChangedAction.Remove, OldStartingIndex: >= 0 } ||
					IsIndexedReplacement(change) || IsIndexedMove(change));

			internal void Enqueue(MarshalingObservableCollection? snapshot, NotifyCollectionChangedEventArgs? change)
			{
				_repeatedReplacement = default;
				if (!IsSupported(snapshot, change))
				{
					_unsupported++;
					return;
				}
				if (!_children.TryGetValue(snapshot!, out var child))
				{
					_children.Add(snapshot!, child = new ChildBacklog(snapshot!, _nextChildId++));
					_unverified.Add(child);
				}
				var hadShift = child.ShiftCount != 0;
				child.Update(change!, add: true);
				if (!hadShift && child.ShiftCount != 0 && child.GroupKey.Index != int.MaxValue)
					_groupShifts?.Add(child.GroupKey);
				if (change!.Action == NotifyCollectionChangedAction.Move)
					_moveCount++;
				else if (change.Action != NotifyCollectionChangedAction.Replace)
					_shiftCount++;
			}

			internal void Dequeue(MarshalingObservableCollection? snapshot, NotifyCollectionChangedEventArgs? change)
			{
				_repeatedReplacement = default;
				if (!IsSupported(snapshot, change))
				{
					_unsupported--;
					return;
				}
				var child = _children[snapshot!];
				var hadShift = child.ShiftCount != 0;
				child.Update(change!, add: false);
				if (hadShift && child.ShiftCount == 0)
					_groupShifts?.Remove(child.GroupKey);
				if (change!.Action == NotifyCollectionChangedAction.Move)
					_moveCount--;
				else if (change.Action != NotifyCollectionChangedAction.Replace)
					_shiftCount--;
				if (child.Count == 0)
				{
					_children.Remove(snapshot!);
					_unverified.Remove(child);
					if (child.IsNonUnique)
					{
						_nonUnique--;
						_nonUniqueGroups?.Remove(child.GroupKey);
					}
				}
			}

			internal bool CanOvertake(ObservableGroupedSource? grouped, MarshalingObservableCollection snapshot, int start, int end,
				bool allowOtherGroupShifts, int groupIndex, bool replacementsOnly, bool reorder, bool replaceAcrossMoves,
				int disjointRootMoves)
			{
				if (_unsupported != disjointRootMoves || (HasMoves && !reorder && !replaceAcrossMoves) ||
					(replacementsOnly && _shiftCount != 0))
					return false;
				if (grouped is null)
					return _children.Count == 0 || (_children.Count == 1 &&
						_children.TryGetValue(snapshot, out var onlyChild) && onlyChild.CanOvertake(start, end) &&
						(!replaceAcrossMoves || !onlyChild.OverlapsMove(start, end)));

				VerifyGroups(grouped);
				_children.TryGetValue(snapshot, out var child);
				if (!allowOtherGroupShifts && _shiftCount != (child?.ShiftCount ?? 0))
				{
					if (groupIndex < 0)
						return false;
					EnsureGroupShiftBounds(grouped);
					var shifts = _groupShifts!;
					if (shifts.Count != 0 && shifts.Min.Index <= groupIndex)
					{
						if (child is null || shifts.Min != child.GroupKey)
							return false;

						using var remaining = shifts.GetEnumerator();
						remaining.MoveNext();
						if (remaining.MoveNext() && remaining.Current.Index <= groupIndex)
							return false;
					}
				}
				if ((child is null || _children.Count > 1) && _nonUnique != 0)
				{
					if (groupIndex < 0 || _shiftCount == 0)
						return false;
					EnsureGroupShiftBounds(grouped);
					if (_nonUniqueGroups!.Count != 0 && _nonUniqueGroups.Min.Index <= groupIndex)
						return false;
				}
				if (child is null)
					return grouped.IsUniqueGroupSnapshot(snapshot);
				return child.CanOvertake(start, end) && (!replaceAcrossMoves || !child.OverlapsMove(start, end));
			}

			void EnsureGroupShiftBounds(ObservableGroupedSource grouped)
			{
				if (_groupShifts is not null)
					return;

				// Build once for the current root order; child edits maintain the frontier.
				GroupShiftBoundsBuildCount++;
				_groupShifts = new();
				_nonUniqueGroups = new();
				foreach (var child in _children.Values)
					IndexGroup(grouped, child);
			}

			void IndexGroup(ObservableGroupedSource grouped, ChildBacklog child)
			{
				child.GroupKey = (grouped.GetFirstGroupOccurrenceIndex(child.Snapshot), child.GroupKey.Id);
				if (child.ShiftCount != 0)
					_groupShifts!.Add(child.GroupKey);
				if (child.IsNonUnique)
					_nonUniqueGroups!.Add(child.GroupKey);
			}

			internal bool CanReplaceInRepeatedGroup(MarshalingObservableCollection snapshot, int start, int end)
			{
				if (_unsupported != 0 || HasMoves || _shiftCount != 0)
					return false;

				var source = snapshot.OriginalCollection;
				if (ReferenceEquals(_repeatedReplacement.Source, source) &&
					_repeatedReplacement.Start == start && _repeatedReplacement.End == end)
					return _repeatedReplacement.CanReplace;

				// Each occurrence of the same producer receives the same edit against the same backlog.
				RepeatedReplacementScanCount++;
				foreach (var child in _children.Values)
					if (!ReferenceEquals(source, child.Snapshot.OriginalCollection) ||
						!child.CanOvertake(start, end))
					{
						_repeatedReplacement = (source, start, end, false);
						return false;
					}

				_repeatedReplacement = (source, start, end, true);
				return true;
			}

			void VerifyGroups(ObservableGroupedSource grouped)
			{
				if (_groupMembershipChanged)
				{
					// Root edits can change which wrappers are unique, but not the queued edits on each wrapper.
					_nonUnique = 0;
					foreach (var other in _children.Values)
						VerifyGroup(other);
					_groupMembershipChanged = false;
				}
				else
					foreach (var other in _unverified)
						VerifyGroup(other);
				_unverified.Clear();

				void VerifyGroup(ChildBacklog other)
				{
					GroupMembershipCheckCount++;
					other.IsNonUnique = !grouped.IsUniqueGroupSnapshot(other.Snapshot);
					if (other.IsNonUnique)
						_nonUnique++;
					if (_groupShifts is not null)
						IndexGroup(grouped, other);
				}
			}

			sealed class ChildBacklog(MarshalingObservableCollection snapshot, long id)
			{
				PriorityQueue<long, int>? _shifts;
				Dictionary<int, int>? _replacements;
				int _replacementMaxEnd;
				SortedSet<int>? _replacementIndices;
				Dictionary<(int Start, int End), int>? _moves;
				MoveCoverage? _moveCoverage;
				(int Start, int End) _moveBounds;
				long _enqueuedShifts;
				long _deliveredShifts;
				internal MarshalingObservableCollection Snapshot { get; } = snapshot;
				internal (int Index, long Id) GroupKey { get; set; } = (int.MaxValue, id);
				internal int Count { get; private set; }
				internal bool IsNonUnique { get; set; }
				internal long ShiftCount => _enqueuedShifts - _deliveredShifts;
				internal int ShiftRecordCount => _shifts?.Count ?? 0;
				internal int MoveCoverageBuildCount { get; private set; }
				internal int ReplacementIndexBuildCount { get; private set; }

				internal void Update(NotifyCollectionChangedEventArgs change, bool add)
				{
					var delta = add ? 1 : -1;
					Count += delta;
					if (change.Action == NotifyCollectionChangedAction.Replace)
					{
						var replacements = _replacements ??= new();
						var end = change.NewStartingIndex + change.NewItems!.Count;
						for (var replacementIndex = change.NewStartingIndex; replacementIndex < end; replacementIndex++)
							if (UpdateIndexCount(replacements, replacementIndex, delta) && _replacementIndices is { } indices)
							{
								if (add)
									indices.Add(replacementIndex);
								else
									indices.Remove(replacementIndex);
							}
						if (add)
							_replacementMaxEnd = Math.Max(_replacementMaxEnd, end);
						else if (replacements.Count == 0)
							_replacementMaxEnd = 0;
						return;
					}
					if (change.Action == NotifyCollectionChangedAction.Move)
					{
						var start = Math.Min(change.OldStartingIndex, change.NewStartingIndex);
						var end = Math.Max(change.OldStartingIndex, change.NewStartingIndex) + change.NewItems!.Count;
						if (add)
							_moveBounds = _moves is { Count: > 0 }
								? (Math.Min(start, _moveBounds.Start), Math.Max(end, _moveBounds.End))
								: (start, end);
						if (UpdateIndexCount(_moves ??= new(), (start, end), delta) && _moveCoverage is { } coverage)
							coverage.Update(start, end, delta);
						return;
					}

					var index = change.Action == NotifyCollectionChangedAction.Add ? change.NewStartingIndex : change.OldStartingIndex;
					if (add)
						(_shifts ??= new()).Enqueue(_enqueuedShifts++, index);
					else
					{
						_deliveredShifts++;
						if (ShiftCount == 0)
							_shifts!.Clear();
						else if (_shifts!.Count > 32 && _shifts.Count - ShiftCount >= ShiftCount)
						{
							// A delivered entry can be buried below live entries indefinitely.
							var live = new List<(long, int)>((int)ShiftCount);
							foreach (var entry in _shifts.UnorderedItems)
								if (entry.Element >= _deliveredShifts)
									live.Add(entry);
							_shifts = new(live);
						}
					}
				}

				internal bool HasOnlyNonShiftingChangesBefore(int index, int moveBoundary)
				{
					if (ShiftCount != 0)
						return false;
					if (_moves is { Count: > 0 } &&
						(moveBoundary <= _moveBounds.Start || OverlapsMove(moveBoundary, int.MaxValue)))
						return false;
					if (_replacementMaxEnd <= index)
						return true;

					// Pay for an ordered index only when the cheap bound can't answer the query.
					if (_replacementIndices is null)
					{
						_replacementIndices = new(_replacements!.Keys);
						ReplacementIndexBuildCount++;
					}
					_replacementMaxEnd = _replacementIndices.Max + 1;
					return _replacementMaxEnd <= index;
				}

				internal bool OverlapsMove(int start, int end)
				{
					if (_moves is not { Count: > 0 } moves)
						return false;
					// Delivered moves can leave the bounds wider than necessary, but never too narrow.
					if (end <= _moveBounds.Start || start >= _moveBounds.End)
						return false;

					if (_moveCoverage is null)
					{
						_moveCoverage = new();
						foreach (var move in moves.Keys)
							_moveCoverage.Update(move.Start, move.End, 1);
						MoveCoverageBuildCount++;
					}

					return _moveCoverage.Overlaps(start, end);
				}

				// Split only occupied ranges; both enqueue and delivery update the same covered segments.
				sealed class MoveCoverage
				{
					const int Limit = int.MaxValue;
					Node? _root;

					internal void Update(int start, int end, int delta) => Update(ref _root, 0, Limit, start, end, delta);

					internal bool Overlaps(int start, int end) => Overlaps(_root, 0, Limit, start, end);

					static void Update(ref Node? node, int left, int right, int start, int end, int delta)
					{
						node ??= new();
						if (start <= left && right <= end)
							node.Count += delta;
						else
						{
							var mid = left + (right - left) / 2;
							if (start < mid)
								Update(ref node.Left, left, mid, start, end, delta);
							if (mid < end)
								Update(ref node.Right, mid, right, start, end, delta);
						}
						if (node.Count == 0 && node.Left is null && node.Right is null)
							node = null;
					}

					static bool Overlaps(Node? node, int left, int right, int start, int end)
					{
						if (node is null)
							return false;
						if (node.Count > 0 || (start <= left && right <= end))
							return true;
						var mid = left + (right - left) / 2;
						return (start < mid && Overlaps(node.Left, left, mid, start, end)) ||
							(mid < end && Overlaps(node.Right, mid, right, start, end));
					}

					sealed class Node
					{
						internal int Count;
						internal Node? Left;
						internal Node? Right;
					}
				}

				internal bool CanOvertake(int start, int end)
				{
					if (_shifts is not null)
					{
						// Shifts are delivered FIFO, regardless of their index priority.
						while (_shifts.TryPeek(out var order, out var index))
						{
							if (order >= _deliveredShifts)
							{
								if (index < end)
									return false;
								break;
							}
							_shifts.Dequeue();
						}
					}
					if (_replacements is not null)
						for (int i = start; i < end; i++)
							if (_replacements.ContainsKey(i))
								return false;
					return true;
				}
			}
		}

		internal void InvalidateGroupedBacklog()
		{
			lock (_pending)
				_indexedBacklog?.InvalidateGroupMembership();
		}

		internal bool HasIndexedChangesForGroup(MarshalingObservableCollection snapshot)
		{
			lock (_pending)
				return _indexedBacklog?.ContainsChild(snapshot) == true;
		}

		internal int PendingGroupMembershipCheckCount
		{
			get
			{
				lock (_pending)
					return _indexedBacklog?.GroupMembershipCheckCount ?? 0;
			}
		}

		internal int PendingIndexedShiftRecordCount
		{
			get
			{
				lock (_pending)
					return _indexedBacklog?.ShiftRecordCount ?? 0;
			}
		}

		internal int PendingGroupShiftBoundsBuildCount
		{
			get
			{
				lock (_pending)
					return _indexedBacklog?.GroupShiftBoundsBuildCount ?? 0;
			}
		}

		internal int PendingUnverifiedChildCount
		{
			get
			{
				lock (_pending)
					return _indexedBacklog?.UnverifiedChildCount ?? 0;
			}
		}

		internal int PendingRepeatedReplacementScanCount
		{
			get
			{
				lock (_pending)
					return _indexedBacklog?.RepeatedReplacementScanCount ?? 0;
			}
		}

		internal int PendingMoveCoverageBuildCount
		{
			get
			{
				lock (_pending)
					return _indexedBacklog?.MoveCoverageBuildCount ?? 0;
			}
		}

		internal int PendingReplacementIndexBuildCount
		{
			get
			{
				lock (_pending)
					return _indexedBacklog?.ReplacementIndexBuildCount ?? 0;
			}
		}

		// A pending selection must see the snapshot before any younger observer-triggered change.
		public bool IsDispatchRequired => _disposed || _dispatcher.IsDispatchRequired || _pendingChangeCount > 0 ||
			_pendingSelectionCount > 0 || _deliveringSelection || _recyclerView?.IsComputingLayout == true;

		internal bool HasPendingChanges => _pendingChangeCount > 0;
		internal bool HasScheduledDrain
		{
			get
			{
				lock (_pending)
					return _scheduled;
			}
		}
		internal bool HasPendingMainThreadChanges => _pendingMainThreadChangeCount > 0;
		internal bool HasPendingMainThreadChangesBeforeIndexScroll =>
			_pendingMainThreadChangeCount > _pendingReentrantReplacementCount;
		internal bool IsReorderingAhead => _reorderAhead is not null || _reorderingPlainGroup;
		internal bool CanAttemptReorderAhead => !IsReorderingAhead && !_deliveringBackgroundChange &&
			!_deliveringSelection && !_disposed && !_dispatcher.IsDispatchRequired && _recyclerView?.IsComputingLayout != true;

		internal bool CanReadLiveGroupedRoot =>
			!IsDispatchRequired && !IsReorderingAhead && !_deliveringBackgroundChange && !_deliveringMainThreadChange;

		internal bool TryBeginReorderAhead(MarshalingObservableCollection snapshot, int from, int to)
		{
			if (!CanAttemptReorderAhead ||
				(uint)from >= (uint)snapshot.Count || (uint)to >= (uint)snapshot.Count)
				return false;

			var start = Math.Min(from, to);
			var end = Math.Max(from, to) + 1;
			lock (_pending)
			{
				var groupIndex = GroupedSource?.GetUniqueGroupIndex(snapshot) ?? -1;
				if ((GroupedSource is not null && groupIndex < 0) ||
					!CanOvertake(snapshot, start, end, allowOtherGroups: true, allowOtherGroupShifts: false,
						groupIndex: groupIndex, reorder: true))
					return false;

				_reorderAhead = (snapshot, snapshot, snapshot[from], from, to, 0);
			}
			return true;
		}

		internal bool TryBeginCrossGroupReorderAhead(MarshalingObservableCollection fromSnapshot, int from,
			MarshalingObservableCollection toSnapshot, int to)
		{
			if (!CanAttemptReorderAhead || GroupedSource is not { } grouped ||
				(uint)from >= (uint)fromSnapshot.Count || (uint)to > (uint)toSnapshot.Count)
				return false;

			lock (_pending)
			{
				var fromGroup = grouped.GetUniqueGroupIndex(fromSnapshot);
				var toGroup = grouped.GetUniqueGroupIndex(toSnapshot);
				if (fromGroup < 0 || toGroup < 0)
					return false;

				var lastEndpointGroup = Math.Max(fromGroup, toGroup);
				// For a forward drag the target row is immediately before the insertion index.
				var destinationMoveBoundary = toGroup > fromGroup ? to - 1 : to;
				foreach (var pending in _pending)
				{
					// The remove and insert shift local indices at and after each endpoint.
					if (pending.Snapshot is not { } snapshot || pending.Change is not { } change)
						return false;
					if (snapshot.IsGroupedRoot)
					{
						// A root move strictly after both endpoints preserves their flattened positions.
						if (pending.Kind == PendingKind.BackgroundChange && grouped.HasOnlyGroupedItems &&
							IsRootMoveAfter(snapshot, change, lastEndpointGroup))
							continue;
						return false;
					}
					if (IsIndexedMove(change))
					{
						var moveEnd = Math.Max(change.OldStartingIndex, change.NewStartingIndex) + change.NewItems!.Count;
						if (ReferenceEquals(snapshot, fromSnapshot)
							? moveEnd <= from
							: ReferenceEquals(snapshot, toSnapshot)
								? moveEnd <= destinationMoveBoundary
								: grouped.IsUniqueGroupSnapshot(snapshot))
							continue;
						return false;
					}
					if (!IsIndexedReplacement(change))
					{
						// Shifts strictly after both endpoint groups leave the adapter move positions unchanged.
						if (change is not ({ Action: NotifyCollectionChangedAction.Add, NewStartingIndex: >= 0 } or
							{ Action: NotifyCollectionChangedAction.Remove, OldStartingIndex: >= 0 }) ||
							grouped.GetUniqueGroupIndex(snapshot) <= lastEndpointGroup)
							return false;
						continue;
					}
					var end = change.NewStartingIndex + change.NewItems!.Count;
					if ((ReferenceEquals(snapshot, fromSnapshot) && end > from) ||
						(ReferenceEquals(snapshot, toSnapshot) && end > to))
						return false;
				}

				_reorderAhead = (fromSnapshot, toSnapshot, fromSnapshot[from], from, to, 0);
			}
			return true;
		}

		internal bool TryBeginPlainGroupReorderAhead(IList list, int groupIndex, IList? destination = null, int destinationIndex = -1)
		{
			if (!CanAttemptReorderAhead || GroupedSource is not { } grouped ||
				list is INotifyCollectionChanged || destination is INotifyCollectionChanged)
				return false;

			lock (_pending)
			{
				if (!grouped.IsUniquePlainGroup(list, groupIndex) ||
					(destination is not null && !grouped.IsUniquePlainGroup(destination, destinationIndex)) ||
					!OnlyUnrelatedGroupsForReorder(grouped, Math.Max(groupIndex, destinationIndex), sameGroup: destination is null))
					return false;

				_reorderingPlainGroup = true;
				return true;
			}
		}

		internal bool TryBeginMixedGroupReorderAhead(ListSource plainSource, IList plain, int plainGroupIndex, MarshalingObservableCollection observable,
			int from, int to, bool fromPlain)
		{
			if (!CanAttemptReorderAhead || GroupedSource is not { } grouped || plain is INotifyCollectionChanged ||
				!grouped.IsUniquePlainGroup(plain, plainGroupIndex) ||
				grouped.GetUniqueGroupIndex(observable) is not (>= 0 and var observableGroupIndex) ||
				(fromPlain ? (uint)to > (uint)observable.Count : (uint)from >= (uint)observable.Count))
				return false;

			var item = fromPlain ? plain[from] : observable[from];
			lock (_pending)
			{
				// A forward cross-group drag inserts after the target row; a queued move must not relocate that row.
				var moveBoundary = fromPlain && observableGroupIndex > plainGroupIndex ? to - 1 : fromPlain ? to : from;
				if (!OnlyUnrelatedGroupsForReorder(grouped, Math.Max(plainGroupIndex, observableGroupIndex),
					observable, fromPlain ? to : from, moveBoundary))
					return false;

				_reorderAhead = fromPlain
					? (null, observable, item, from, to, Delivered: 1)
					: (observable, null, item, from, to, Delivered: 0);
				_mixedReorderPlainSource = plainSource;
				return true;
			}
		}

		bool OnlyUnrelatedGroupsForReorder(ObservableGroupedSource grouped, int lastEndpointGroup,
			MarshalingObservableCollection? endpoint = null, int endpointIndex = -1, int moveBoundary = -1, bool sameGroup = false)
		{
			if (_pendingMainThreadChangeCount != 0 || _pending.Count != _pendingChangeCount)
				return false;
			if (_pending.Count == 0)
				return true;
			if (_indexedSuffixCount == _pending.Count && _indexedSuffixSnapshot is { IsGroupedRoot: false } sibling)
			{
				var index = grouped.GetUniqueGroupIndex(sibling);
				var hasShifts = _orderedAddIndices is { Count: > 0 } || _orderedRemovalCount != 0;
				if (!ReferenceEquals(sibling, endpoint))
					return index >= 0 && (index > lastEndpointGroup || !hasShifts);
				if (index < 0 || hasShifts)
					return false;
				if (_replacementMaxEnd <= endpointIndex)
					return true;
			}
			var backlog = GetIndexedBacklog();
			var disjointRootMoves = sameGroup && backlog.HasUnsupportedChanges
				? CountRootMovesAfter(grouped, lastEndpointGroup) : 0;
			return backlog.OnlyUnrelatedGroups(grouped, lastEndpointGroup, endpoint, endpointIndex, moveBoundary, disjointRootMoves);
		}

		int CountRootMovesAfter(ObservableGroupedSource grouped, int groupIndex)
		{
			if (!grouped.HasOnlyGroupedItems)
				return 0;

			// Such moves leave both the dragged rows and their flattened positions unchanged.
			var count = 0;
			foreach (var pending in _pending)
				if (pending.Kind == PendingKind.BackgroundChange && pending.Snapshot is { IsGroupedRoot: true } root &&
					pending.Change is { } change && IsRootMoveAfter(root, change, groupIndex))
					count++;
			return count;
		}

		static bool IsRootMoveAfter(MarshalingObservableCollection root, NotifyCollectionChangedEventArgs change, int groupIndex) =>
			root.OriginalCollection is IList && IsIndexedMove(change) &&
			Math.Min(change.OldStartingIndex, change.NewStartingIndex) > groupIndex &&
			Math.Max(change.OldStartingIndex, change.NewStartingIndex) <= root.Count - change.NewItems!.Count;

		internal bool ReorderAheadUpdatedSnapshots => _reorderingPlainGroup || _reorderAhead is
			{ Delivered: 2 } or { Delivered: 1, ToSnapshot: null };

		internal void StagePlainReorderUntilReset()
		{
			if (_mixedReorderHasQueuedReset && _mixedReorderPlainSource is { } plain && _reorderAhead is { } reorder)
			{
				var fromPlain = reorder.FromSnapshot is null;
				plain.StageBeforeReorder(fromPlain ? reorder.From : reorder.To, reorder.Item, removed: fromPlain);
				Disposed += plain.ResumeLiveItems;
			}
		}

		internal void EndReorderAhead()
		{
			try
			{
				if (_reorderRemoval is { } removal)
				{
					_reorderRemoval = null;
					var reorder = _reorderAhead!.Value;
					reorder.Delivered = -1;
					_reorderAhead = reorder;
					DispatchChange(removal.Action, false, removal.Change, removal.Snapshot);
				}
			}
			finally
			{
				_reorderAhead = null;
				_reorderingPlainGroup = false;
				_mixedReorderPlainSource = null;
				_mixedReorderHasQueuedReset = false;
			}
		}

		internal void DeliverSelection(Action action)
		{
			var wasDeliveringSelection = _deliveringSelection;
			_deliveringSelection = true;
			try
			{
				action();
			}
			finally
			{
				_deliveringSelection = wasDeliveringSelection;
			}
		}

		internal bool TryDispatchAfterPendingChanges(Action action, bool ordersSelection = false)
		{
			lock (_pending)
			{
				if (_pendingChangeCount == 0)
					return false;

				if (ordersSelection)
					_pendingSelectionCount++;
				Enqueue(action, ordersSelection ? PendingKind.Selection : PendingKind.FollowUp, null, null);
				return true;
			}
		}

		internal void TrackIndexScroll(MarshalingObservableCollection? snapshot, int index, object? item, Action<int> apply,
			bool reportMissing = false, bool waitForLayout = false)
		{
			// A resolved request replaces the previous one; track just that occurrence as changes are delivered.
			var queueCompletion = _indexScroll is null or { WaitForLayout: true };
			_indexScroll = (snapshot, index, item, apply, reportMissing, waitForLayout);
			if (queueCompletion && !waitForLayout)
				CompleteIndexScroll();
		}

		internal void ReleaseLayoutIndexScroll()
		{
			if (_indexScroll is not { WaitForLayout: true } scroll)
				return;

			scroll.WaitForLayout = false;
			_indexScroll = scroll;
			CompleteIndexScroll();
		}

		internal void CancelLayoutIndexScroll()
		{
			if (_indexScroll is { WaitForLayout: true })
				_indexScroll = null;
		}

		internal int GetTrackedIndexAfterPendingChanges(MarshalingObservableCollection snapshot)
		{
			if (_indexScroll is not { Index: >= 0 } target || !ReferenceEquals(target.Snapshot, snapshot))
				return -1;

			List<NotifyCollectionChangedEventArgs>? changes = null;
			lock (_pending)
				foreach (var pending in _pending)
					if (ReferenceEquals(pending.Snapshot, snapshot) && pending.Change is { } change)
						(changes ??= new()).Add(change);

			// The tracked index already includes the edit that triggered the rebuild.
			return MapIndexThroughChanges(target.Index, target.Item, changes, 0,
				CaptureBeforeSnapshot(snapshot, changes, 0));
		}

		void CompleteIndexScroll()
		{
			if (_indexScroll is { WaitForLayout: true } ||
				TryDispatchAfterPendingChanges(CompleteIndexScroll, ordersSelection: true))
				return;

			var scroll = _indexScroll;
			_indexScroll = null;
			if (scroll is { } target && (target.Index >= 0 || target.ReportMissing))
				target.Apply(target.Index);
		}

		internal int GetIndexAfterPendingChanges(Action request, int index, object? item, MarshalingObservableCollection snapshot)
		{
			List<NotifyCollectionChangedEventArgs>? changes = null;
			var start = -1;
			lock (_pending)
			{
				// The request's index already includes every change ahead of its queue entry.
				foreach (var pending in _pending)
				{
					if (ReferenceEquals(pending.Action, request))
						start = changes?.Count ?? 0;
					if (ReferenceEquals(pending.Snapshot, snapshot) && pending.Change is { } change)
						(changes ??= new()).Add(change);
				}
			}

			if (start < 0)
				return -1;
			return MapIndexThroughChanges(index, item, changes, start,
				CaptureBeforeSnapshot(snapshot, changes, start));
		}

		static (List<object?>? Items, int LastIndexlessChange) CaptureBeforeSnapshot(
			List<object> snapshot, List<NotifyCollectionChangedEventArgs>? changes, int start)
		{
			if (changes is not null)
				for (var i = changes.Count - 1; i >= start; i--)
					if (changes[i] is MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs { OriginalChange: var original } &&
						(original?.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Move or
							NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace ||
						 original is null))
						return (new List<object?>(snapshot), i);

			return (null, -1);
		}

		static void AdvanceSnapshot(List<object?> snapshot, NotifyCollectionChangedEventArgs change)
		{
			if (change is MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs reset)
			{
				snapshot.Clear();
				AddSnapshotRange(snapshot, 0, reset.Items);
				return;
			}

			if (change.Action == NotifyCollectionChangedAction.Move)
			{
				var count = change.OldItems!.Count;
				var moved = snapshot.GetRange(change.OldStartingIndex, count);
				snapshot.RemoveRange(change.OldStartingIndex, count);
				snapshot.InsertRange(change.NewStartingIndex, moved);
				return;
			}

			if (change.OldItems is { } oldItems)
				snapshot.RemoveRange(change.OldStartingIndex, oldItems.Count);
			if (change.NewItems is { } newItems)
				AddSnapshotRange(snapshot, change.NewStartingIndex, newItems);
		}

		static void AddSnapshotRange(List<object?> snapshot, int index, IList items)
		{
			if (items.Count == 1)
				snapshot.Insert(index, items[0]);
			else
			{
				var range = new object?[items.Count];
				items.CopyTo(range, 0);
				snapshot.InsertRange(index, range);
			}
		}

		internal bool TryDispatchMappedIndexAfterPendingChanges(int index, object? item, MarshalingObservableCollection snapshot, Action<int> apply)
		{
			List<NotifyCollectionChangedEventArgs>? changes = null;
			lock (_pending)
			{
				if (_pendingChangeCount == 0)
					return false;

				foreach (var pending in _pending)
					if (ReferenceEquals(pending.Snapshot, snapshot) && pending.Change is { } change)
						(changes ??= new()).Add(change);

				var before = CaptureBeforeSnapshot(snapshot, changes, 0);
				_pendingSelectionCount++;
				Enqueue(() => apply(MapIndexThroughChanges(index, item, changes, 0, before)), PendingKind.Selection, null, null);
				return true;
			}
		}

		static int MapIndexThroughChanges(int index, object? item, List<NotifyCollectionChangedEventArgs>? changes, int start,
			(List<object?>? Items, int LastIndexlessChange) before)
		{
			// Snapshot identity checks can invoke equality on producer-defined value types.
			if (changes is not null)
			{
				for (var i = 0; i < changes.Count; i++)
				{
					var change = changes[i];
					if (i >= start)
					{
						var previous = i <= before.LastIndexlessChange ? before.Items : null;
						index = previous is not null &&
							change is MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs { OriginalChange: null } reset
								? MapUniqueIndexAcrossReset(index, item, previous, reset.Items)
								: MapIndex(index, item, change, previous);
						if (index < 0)
							return -1;
					}
					if (before.Items is { } snapshot && i < before.LastIndexlessChange)
						AdvanceSnapshot(snapshot, change);
				}
			}
			return index;
		}

		// A Reset has no occurrence mapping; both snapshots must identify this row uniquely.
		static int MapUniqueIndexAcrossReset(int index, object? item, IList before, IList after) =>
			FindUniqueIndex(before, item) == index ? FindUniqueIndex(after, item) : -1;

		static int MapIndex(int index, object? item, NotifyCollectionChangedEventArgs change, IList? before = null)
		{
			var start = change.OldStartingIndex;
			var end = start + (change.OldItems?.Count ?? 0);
			var newStart = change.NewStartingIndex;
			var newCount = change.NewItems?.Count ?? 0;
			switch (change.Action)
			{
				case NotifyCollectionChangedAction.Add:
					return index >= newStart ? index + newCount : index;
				case NotifyCollectionChangedAction.Remove:
					return index >= end ? index - (end - start) : index >= start ? -1 : index;
				case NotifyCollectionChangedAction.Replace:
					return MapReplacementIndex(index, item, start, newStart, change.OldItems!, change.NewItems!);
				case NotifyCollectionChangedAction.Move:
					return MapMovedIndex(index, start, newStart, newCount);
				case NotifyCollectionChangedAction.Reset when
					change is MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs { OriginalChange: { } original } reset:
					if (original is { Action: NotifyCollectionChangedAction.Add, NewItems: { } added })
					{
						// A uniquely located insertion preserves occurrences even when the target repeats.
						var insertion = before is null
							? MarshalingObservableCollection.FindUniqueRange(reset.Items, added)
							: MarshalingObservableCollection.FindInsertionIndex(before, reset.Items, added);
						if (insertion >= 0)
						{
							var mapped = index >= insertion ? index + added.Count : index;
							return mapped < reset.Items.Count && SameSnapshotItem(reset.Items[mapped], item) ? mapped : -1;
						}
					}

					if (original.Action == NotifyCollectionChangedAction.Move)
						return MapIndexlessMove(index, item, original, before, reset.Items);
					if (original is { Action: NotifyCollectionChangedAction.Remove, OldItems: { } removed } && before is not null)
					{
						var removal = MarshalingObservableCollection.FindInsertionIndex(reset.Items, before, removed);
						if (removal >= 0)
						{
							var mapped = index < removal ? index : index >= removal + removed.Count ? index - removed.Count : -1;
							return mapped >= 0 && mapped < reset.Items.Count && SameSnapshotItem(reset.Items[mapped], item) ? mapped : -1;
						}
					}
					if (before is not null && original.Action == NotifyCollectionChangedAction.Replace)
					{
						var replacement = MarshalingObservableCollection.FindReplacementIndex(before, reset.Items, original);
						if (replacement >= 0)
						{
							var mapped = MapReplacementIndex(index, item, replacement, replacement, original.OldItems!, original.NewItems!);
							return mapped >= 0 && mapped < reset.Items.Count && SameSnapshotItem(reset.Items[mapped], item) ? mapped : -1;
						}
					}

					// If we cannot locate the replacement, fall back to a unique occurrence in the whole snapshot.
					if (HasSnapshotItem(original.OldItems, item) &&
						(original.Action != NotifyCollectionChangedAction.Replace ||
						 FindUniqueIndex(original.OldItems!, item) < 0 ||
						 original.NewItems is not { } replacementItems || FindUniqueIndex(replacementItems, item) < 0))
						return -1;
					return FindUniqueIndex(reset.Items, item);
				default:
					return -1;
			}
		}

		static int MapReplacementIndex(int index, object? item, int oldStart, int newStart, IList oldItems, IList newItems)
		{
			if (index >= oldStart + oldItems.Count)
				return index + newItems.Count - oldItems.Count;
			if (index < oldStart)
				return index;

			var offset = index - oldStart;
			if (offset < newItems.Count && SameSnapshotItem(newItems[offset], item))
				return index;

			var replacementIndex = FindUniqueIndex(newItems, item);
			return replacementIndex >= 0 && FindUniqueIndex(oldItems, item) == offset ? newStart + replacementIndex : -1;
		}

		static int MapMovedIndex(int index, int oldStart, int newStart, int count)
		{
			if (index >= oldStart && index < oldStart + count)
				return newStart + index - oldStart;
			if (index >= oldStart + count)
				index -= count;
			return index >= newStart ? index + count : index;
		}

		static int MapIndexlessMove(int index, object? item, NotifyCollectionChangedEventArgs move, IList? before, IList after)
		{
			var uniqueIndex = FindUniqueIndex(after, item);
			if (uniqueIndex >= 0 || before is null || move.NewItems is not { Count: > 0 } moved)
				return uniqueIndex;

			var newStart = move.NewStartingIndex;
			var oldStart = MarshalingObservableCollection.FindIndexlessMoveSourceIndex(before, after, newStart, moved);
			if (oldStart < 0)
				return -1;

			var mapped = MapMovedIndex(index, oldStart, newStart, moved.Count);
			return mapped >= 0 && mapped < after.Count && SameSnapshotItem(after[mapped], item) ? mapped : -1;
		}

		static bool HasSnapshotItem(IList? items, object? item)
		{
			if (items is not null)
				for (int i = 0; i < items.Count; i++)
					if (SameSnapshotItem(items[i], item))
						return true;
			return false;
		}

		static int FindUniqueIndex(IList items, object? item)
		{
			var found = -1;
			for (int i = 0; i < items.Count; i++)
			{
				if (!SameSnapshotItem(items[i], item))
					continue;
				if (found >= 0)
					return -1;
				found = i;
			}
			return found;
		}

		internal static bool SameSnapshotItem(object? first, object? second) =>
			ReferenceEquals(first, second) || (first?.GetType().IsValueType == true && first.Equals(second));

		// EmptyView temporarily replaces the adapter, but its collection still belongs to this RecyclerView.
		internal void Attach(RecyclerView recyclerView) => _recyclerView = recyclerView;

		public bool Dispatch(Action action) => DispatchChange(action, preservesIndices: false, null, null);

		void MarshalingObservableCollection.ICollectionChangeDispatcher.BeforeSynchronousChange(
			MarshalingObservableCollection snapshot, NotifyCollectionChangedEventArgs change)
		{
			if (_indexScroll is { WaitForLayout: true })
				MapTrackedIndex(snapshot, change);
		}

		void MarshalingObservableCollection.ICollectionChangeDispatcher.DispatchChange(Action action, bool preservesIndices,
			NotifyCollectionChangedEventArgs change, MarshalingObservableCollection snapshot)
			=> DispatchChange(action, preservesIndices, change, snapshot);

		bool DispatchChange(Action action, bool preservesIndices, NotifyCollectionChangedEventArgs? change, MarshalingObservableCollection? snapshot)
		{
			bool deliverInline;
			BackgroundDispatch? backgroundDispatch = null;
			Action? reorderRemoval = null;
			lock (_pending)
			{
				if (_disposed)
					return false;

				var kind = _dispatcher.IsDispatchRequired ? PendingKind.BackgroundChange : PendingKind.MainThreadChange;
				var canDeliverInline = kind == PendingKind.MainThreadChange &&
					_recyclerView?.IsComputingLayout != true && snapshot is not null && change is not null;
				if (canDeliverInline && TryAcceptReorderChange(snapshot!, change!))
				{
					if (_reorderAhead is { Delivered: 1, ToSnapshot: not null })
					{
						// Don't apply just the removal if the producer reports the insertion as a reset.
						_reorderRemoval = (action, change!, snapshot!);
						return true;
					}

					reorderRemoval = _reorderRemoval?.Action;
					_reorderRemoval = null;
					deliverInline = true;
				}
				else if (kind == PendingKind.MainThreadChange && _reorderAhead is { } reorder &&
					!ReorderAheadUpdatedSnapshots)
				{
					reorder.Delivered = -1;
					_reorderAhead = reorder;
					if (_reorderRemoval is { } removal)
					{
						_pendingChangeCount++;
						_pendingMainThreadChangeCount++;
						Enqueue(removal.Action, kind, removal.Change, removal.Snapshot);
						_reorderRemoval = null;
					}
					if (!_mixedReorderHasQueuedReset && _mixedReorderPlainSource is { } plain &&
						change?.Action == NotifyCollectionChangedAction.Reset &&
						ReferenceEquals(snapshot, reorder.FromSnapshot ?? reorder.ToSnapshot))
					{
						// Publish both endpoints together when the queued Reset refreshes the adapter.
						var reset = action;
						action = () =>
						{
							Disposed -= plain.ResumeLiveItems;
							plain.ResumeLiveItems();
							reset();
						};
						_mixedReorderHasQueuedReset = true;
					}
					deliverInline = false;
				}
				else
					deliverInline = canDeliverInline &&
						(CanDeliverInsertionInline(snapshot!, change!) ||
						 CanDeliverRootAppendInline(snapshot!, change!) ||
						 CanDeliverRemovalInline(snapshot!, change!) ||
						 (!_deliveringSelection && (preservesIndices
							? ((_deliveringBackgroundChange || (!_deliveringMainThreadChange &&
								UsesSynchronousReplacementCompatibilityMode(snapshot!) &&
								_pendingMainThreadChangeCount == 0)) &&
								CanDeliverReplacementInline(snapshot!, change!)) ||
								CanDeliverAnchoredReplacementAheadOfMoves(snapshot!, change!)
							: CanDeliverMoveInline(snapshot!, change!))));
				if (!deliverInline)
				{
					// Publish pending work before enqueueing so the lock-free UI guard cannot miss it.
					_pendingChangeCount++;
					if (kind == PendingKind.MainThreadChange)
					{
						_pendingMainThreadChangeCount++;
						if (preservesIndices && _deliveringBackgroundChange && _recyclerView?.IsComputingLayout != true)
						{
							kind = PendingKind.ReentrantReplacement;
							_pendingReentrantReplacementCount++;
						}
					}
					Enqueue(action, kind, change, snapshot);
					if (kind == PendingKind.BackgroundChange && _backgroundDispatches is not null)
						_backgroundDispatches.Enqueue(backgroundDispatch = new());
					else if (_scheduled)
						return true;

					_scheduled = true;
				}
			}

			bool TryAcceptReorderChange(MarshalingObservableCollection snapshot, NotifyCollectionChangedEventArgs change)
			{
				// Only the two notifications suppressed at the adapter by the native drag may overtake the queue.
				if (_reorderAhead is not { } reorder)
					return false;

				var items = reorder.Delivered switch
				{
					0 when ReferenceEquals(snapshot, reorder.FromSnapshot) &&
						change.Action == NotifyCollectionChangedAction.Remove && change.OldStartingIndex == reorder.From => change.OldItems,
					1 when ReferenceEquals(snapshot, reorder.ToSnapshot) &&
						change.Action == NotifyCollectionChangedAction.Add && change.NewStartingIndex == reorder.To => change.NewItems,
					_ => null,
				};
				// Value-type notifications may rebox the item; don't invoke producer equality while holding the queue lock.
				if (items is not { Count: 1 } || !(ReferenceEquals(items[0], reorder.Item) || reorder.Item is ValueType))
					return false;

				reorder.Delivered++;
				_reorderAhead = reorder;
				return true;
			}

			if (deliverInline)
			{
				if (_indexScroll is { WaitForLayout: true })
					MapTrackedIndex(snapshot, change);
				reorderRemoval?.Invoke();
				if (_backgroundReplacementSnapshot is { } backgroundReplacement)
				{
					// A nested notification may still be visiting observers for a different range.
					_backgroundReplacementSnapshot = null;
					try
					{
						action();
					}
					finally
					{
						_backgroundReplacementSnapshot = backgroundReplacement;
					}
				}
				else
					action();
				return true;
			}

			try
			{
				if (backgroundDispatch is null)
					ScheduleDrain();
				else
					ScheduleBackgroundDispatch(backgroundDispatch);
				return true;
			}
			catch
			{
				Dispose();
				throw;
			}
		}

		bool UsesSynchronousReplacementCompatibilityMode(MarshalingObservableCollection snapshot) =>
			_collectionView is { AnchorMode: ScrollAnchorMode.None, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset } or
				{ IsGrouped: false, AnchorMode: ScrollAnchorMode.None, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepItemsInView } ||
			(!IsReorderingAhead && _collectionView is { } collectionView &&
			 (!collectionView.IsGrouped || ((collectionView.ItemsUpdatingScrollMode is ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView ||
				(collectionView.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView && snapshot.OriginalCollection is IList)) &&
				GroupedSource?.IsUniqueGroupSnapshot(snapshot) == true)) &&
			 HasScrollAnchor(collectionView) &&
			 IsSynchronousAppendEnabled() &&
			 (HasOnlyBackgroundReplacements(snapshot) ||
			  (_indexScroll is null && collectionView is { IsGrouped: false, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset } &&
			   _indexedSuffixCount == _pending.Count && ReferenceEquals(snapshot, _indexedSuffixSnapshot) &&
			   (_orderedRemovalCount == 0 && _orderedAddIndices is { Count: > 0 } && _orderedAddIndices.Peek() == snapshot.Count ||
				_orderedRemovalCount > 0 && _orderedAddIndices is not { Count: > 0 } && snapshot.OriginalCollection is IList &&
				collectionView is { Header: null, HeaderTemplate: null, Footer: null, FooterTemplate: null })) ||
			  (_indexScroll is null && collectionView.IsGrouped && HasOnlyBackgroundReplacementsInOtherGroups(snapshot)))) ||
			(_carouselView is { ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView } &&
			 HasOnlyBackgroundReplacements(snapshot)) ||
			(_carouselView is { Loop: true, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepLastItemInView } &&
			 _recyclerView is MauiCarouselRecyclerView { IsInitialized: true } && !IsReorderingAhead &&
			 _pendingSelectionCount == 0 && _indexScroll is null && snapshot.OriginalCollection is IList &&
			 HasOnlyBackgroundReplacements(snapshot)) ||
			(_carouselView is { Loop: false,
				ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView } &&
			 _recyclerView is MauiCarouselRecyclerView { IsInitialized: true } && !IsReorderingAhead &&
			 _pendingSelectionCount == 0 && _indexScroll is null && snapshot.OriginalCollection is IList &&
			 _indexedSuffixCount == _pending.Count && ReferenceEquals(snapshot, _indexedSuffixSnapshot) && _orderedRemovalCount == 0 &&
			 (_carouselView.ItemsUpdatingScrollMode != ItemsUpdatingScrollMode.KeepItemsInView ||
			  _orderedAddIndices is not { Count: > 0 } || _orderedAddIndices.Peek() == snapshot.Count)) ||
			(_collectionView is { IsGrouped: false, AnchorMode: ScrollAnchorMode.None, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepLastItemInView } &&
			 _pendingMainThreadChangeCount == 0 &&
			 ((_indexedSuffixCount == _pending.Count && ReferenceEquals(snapshot, _indexedSuffixSnapshot) && _orderedRemovalCount == 0) ||
			  (_pending.Count != 0 && !IsReorderingAhead && snapshot.OriginalCollection is IList &&
			   GetIndexedBacklog().HasOnlyMovesAndReplacements(snapshot)))) ||
			(!IsReorderingAhead &&
			 _collectionView is { IsGrouped: true, AnchorMode: ScrollAnchorMode.None,
				ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView } &&
			 !snapshot.IsGroupedRoot && GroupedSource is { } grouped &&
			 (_collectionView.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepItemsInView ||
			  snapshot.OriginalCollection is IList || grouped.IsUniqueGroupSnapshot(snapshot)));

		bool UsesSynchronousInsertionCompatibilityMode(MarshalingObservableCollection snapshot, bool append) =>
			_collectionView is { AnchorMode: ScrollAnchorMode.None,
				ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView } ||
			_carouselView is { Loop: false, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset } ||
			(!_deliveringMainThreadChange && !IsReorderingAhead && _indexScroll is null &&
			 ((append && (_carouselView is { Loop: false, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepItemsInView } ||
				(_carouselView is { Loop: false, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepLastItemInView } &&
				 _pendingSelectionCount == 0) ||
				((_carouselView is { Loop: true, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset } ||
				  (_carouselView is { Loop: true, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepItemsInView, Position: 0 } &&
				   _replacementMinStart > 0) ||
				  (_carouselView is { Loop: true, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepLastItemInView, Position: >= 0 } carousel &&
				   snapshot.OriginalCollection is IList && carousel.Position == snapshot.Count - 1 &&
				   _replacementMaxEnd <= carousel.Position)) &&
				 _recyclerView is MauiCarouselRecyclerView { IsInitialized: true, ScrollState: RecyclerView.ScrollStateIdle } &&
				 _pendingSelectionCount == 0) ||
				(_collectionView is { } collectionView && HasScrollAnchor(collectionView) &&
				 collectionView.ItemsUpdatingScrollMode is ItemsUpdatingScrollMode.KeepScrollOffset or
					ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView))) ||
			  _collectionView is
			  {
				  AnchorMode: ScrollAnchorMode.None,
				  ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepLastItemInView
			  }));

		bool HasOnlyBackgroundReplacements(MarshalingObservableCollection snapshot) =>
			_pendingMainThreadChangeCount == 0 &&
			_indexedSuffixCount == _pending.Count && ReferenceEquals(snapshot, _indexedSuffixSnapshot) &&
			_orderedAddIndices is not { Count: > 0 } && _orderedRemovalCount == 0;

		bool CanDeliverInsertionInline(MarshalingObservableCollection snapshot, NotifyCollectionChangedEventArgs change) =>
			// Keep queued notification order by default. Apps that need the old immediate
			// lookup can opt into overtaking background edits that don't affect the insertion index.
			!_deliveringSelection &&
			change is { Action: NotifyCollectionChangedAction.Add, NewStartingIndex: >= 0, NewItems.Count: > 0 } &&
			(!_deliveringBackgroundChange ||
			 ((_deliveringBackgroundInsertion ||
			   (ReferenceEquals(_backgroundReplacementSnapshot, snapshot) && _backgroundReplacementEnd <= change.NewStartingIndex)) &&
			  change.NewStartingIndex == snapshot.Count &&
			  !IsReorderingAhead && _indexScroll is null &&
			  _collectionView is { IsGrouped: false, AnchorMode: ScrollAnchorMode.None,
				ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset })) &&
			(change.NewStartingIndex == snapshot.Count ||
			 (change.NewStartingIndex < snapshot.Count && _replacementMaxEnd <= change.NewStartingIndex &&
			  !_deliveringMainThreadChange && !IsReorderingAhead && _indexScroll is null)) &&
			IsSynchronousAppendEnabled() &&
			UsesSynchronousInsertionCompatibilityMode(snapshot, change.NewStartingIndex == snapshot.Count) &&
			(_carouselView is not null || _collectionView is { IsGrouped: false } ||
			 (!snapshot.IsGroupedRoot && GroupedSource?.IsUniqueGroupSnapshot(snapshot) == true)) &&
			(HasOnlyBackgroundReplacements(snapshot) || CanAppendAheadOfGroupedReplacements(snapshot, change.NewStartingIndex) ||
			 CanAppendAheadOfBackgroundMoves(snapshot, change.NewStartingIndex));

		bool CanAppendAheadOfBackgroundMoves(MarshalingObservableCollection snapshot, int index)
		{
			if (index != snapshot.Count || snapshot.OriginalCollection is not IList || snapshot.IsGroupedRoot ||
				_deliveringBackgroundChange || _deliveringMainThreadChange || IsReorderingAhead || _indexScroll is not null ||
				_pendingMainThreadChangeCount != 0 || _pending.Count != _pendingChangeCount || _indexedSuffixCount == _pending.Count)
				return false;

			if (_carouselView is { Loop: false,
				ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView,
				Position: >= 0 } carousel)
				return _recyclerView is MauiCarouselRecyclerView { IsInitialized: true } && carousel.Position < index &&
					(carousel.ItemsUpdatingScrollMode != ItemsUpdatingScrollMode.KeepLastItemInView || carousel.Position == index - 1) &&
					_pendingSelectionCount == 0 &&
					(carousel.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView
						? GetIndexedBacklog().HasOnlyMovesAndReplacementsBefore(snapshot, carousel.Position)
						: GetIndexedBacklog().HasOnlyMovesAndReplacementsBefore(snapshot, index, protectedIndex: carousel.Position));

			if (_collectionView is not
				{
					AnchorMode: ScrollAnchorMode.None,
					ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView
				} &&
				(_collectionView is not { } anchored || !HasScrollAnchor(anchored) ||
				 anchored is not ({ Footer: null, FooterTemplate: null } or
				 { IsGrouped: false, AnchorMode: ScrollAnchorMode.Start or ScrollAnchorMode.End, Header: null, HeaderTemplate: null } or
				 {
					 AnchorMode: ScrollAnchorMode.Start or ScrollAnchorMode.End,
					 ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepItemsInView,
					 HeaderTemplate: null, Footer: not null, FooterTemplate: null
				 } or
				 {
					 IsGrouped: false, AnchorMode: ScrollAnchorMode.Start or ScrollAnchorMode.End,
					 ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset,
					 Header: not null, HeaderTemplate: null, Footer: not null, FooterTemplate: null
				 }) ||
				 anchored.ItemsUpdatingScrollMode is not (ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView)))
				return false;

			var backlog = GetIndexedBacklog();
			return backlog.HasOnlyMovesAndReplacementsBefore(snapshot, index) ||
				(_collectionView is { IsGrouped: true } && GroupedSource is { } grouped &&
				 backlog.HasOnlyOtherChildMovesAndReplacements(grouped, snapshot));
		}

		static bool IsSynchronousAppendEnabled() =>
			AppContext.TryGetSwitch(SynchronousAppendSwitch, out var enabled) && enabled;

		bool CanDeliverRootAppendInline(MarshalingObservableCollection snapshot, NotifyCollectionChangedEventArgs change)
		{
			if (!snapshot.IsGroupedRoot ||
				change is not { Action: NotifyCollectionChangedAction.Add, NewItems.Count: > 0 } ||
				change.NewStartingIndex != snapshot.Count || _deliveringBackgroundChange || _deliveringMainThreadChange ||
				_deliveringSelection || IsReorderingAhead || _indexScroll is not null ||
				_collectionView is not { IsGrouped: true,
					ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView } view ||
				(view.AnchorMode != ScrollAnchorMode.None && !HasScrollAnchor(view)) ||
				!IsSynchronousAppendEnabled() || _pending.Count == 0 || _pending.Count != _pendingChangeCount ||
				_pendingMainThreadChangeCount != 0 || GroupedSource is not { HasOnlyGroupedItems: true } grouped)
				return false;

			if (_indexedSuffixCount != _pending.Count)
				return GetIndexedBacklog().CanAppendRootGroups(grouped, change.NewItems!);

			if (_indexedSuffixSnapshot is not { IsGroupedRoot: false } pendingChild ||
				!HasOnlyBackgroundReplacements(pendingChild) || !grouped.IsUniqueGroupSnapshot(pendingChild))
				return false;

			// A new occurrence of the pending child would start with the live, not the staged, rows.
			for (var i = 0; i < change.NewItems!.Count; i++)
				if (change.NewItems[i] is not IList || ReferenceEquals(change.NewItems[i], pendingChild.OriginalCollection))
					return false;

			return true;
		}

		bool CanAppendAheadOfGroupedReplacements(MarshalingObservableCollection snapshot, int index) =>
			index == snapshot.Count && _collectionView is { IsGrouped: true } view &&
			(view.AnchorMode == ScrollAnchorMode.None || HasScrollAnchor(view)) &&
			!_deliveringMainThreadChange && !IsReorderingAhead && _indexScroll is null &&
			// Appending changes no existing child indices. Pending replacements resolve flattened offsets at delivery.
			_pendingMainThreadChangeCount == 0 && GroupedSource is not null &&
			CanOvertake(snapshot, index, index, allowOtherGroups: true, replacementsOnly: true);

		bool CanDeliverMoveInline(MarshalingObservableCollection snapshot, NotifyCollectionChangedEventArgs change)
		{
			if (!IsIndexedMove(change))
				return false;
			if (snapshot.IsGroupedRoot)
				return CanDeliverRootMoveInline(snapshot, change);

			var unanchoredListOffset = snapshot.OriginalCollection is IList &&
				_collectionView is { AnchorMode: ScrollAnchorMode.None, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset };
			var optedIntoSynchronousMoves = !unanchoredListOffset &&
				(IsUnanchoredListCollection(snapshot) ||
				  (snapshot.OriginalCollection is IList && _collectionView is { IsGrouped: true,
					  AnchorMode: ScrollAnchorMode.None,
					  ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView })) &&
				AppContext.TryGetSwitch(SynchronousMoveSwitch, out var enabled) && enabled;
			var optedIntoAnchoredMoves = snapshot.OriginalCollection is IList &&
				_collectionView is { ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or
					ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView } view &&
				HasScrollAnchor(view) && AppContext.TryGetSwitch(SynchronousMoveSwitch, out var anchoredEnabled) && anchoredEnabled;
			var canOvertakeAnchoredShifts = optedIntoAnchoredMoves && _indexScroll is null &&
				_collectionView is
				{
					IsGrouped: false,
					ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset,
					Header: null, HeaderTemplate: null, Footer: null, FooterTemplate: null
				} &&
				_indexedSuffixCount == _pending.Count && ReferenceEquals(snapshot, _indexedSuffixSnapshot) &&
				(_orderedAddIndices is { Count: > 0 } additions
					? _orderedRemovalCount == 0 && additions.Peek() == snapshot.Count
					: _orderedRemovalCount != 0);
			var canOvertakeTrailingRemovals = unanchoredListOffset || canOvertakeAnchoredShifts ||
				(optedIntoSynchronousMoves && _indexScroll is null &&
				 _collectionView is { ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepItemsInView or
					ItemsUpdatingScrollMode.KeepLastItemInView });
			var start = Math.Min(change.NewStartingIndex, change.OldStartingIndex);
			var count = change.NewItems!.Count;
			var end = Math.Max(change.NewStartingIndex, change.OldStartingIndex) + count;
			var optedIntoCarouselMoves = snapshot.OriginalCollection is IList && _pendingSelectionCount == 0 &&
				(_carouselView is { Loop: false, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or
					ItemsUpdatingScrollMode.KeepItemsInView } ||
				 _carouselView is { Loop: false, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepLastItemInView, Position: var lastPosition } &&
				 lastPosition == snapshot.Count - 1) &&
				_recyclerView is MauiCarouselRecyclerView { IsInitialized: true } &&
				AppContext.TryGetSwitch(SynchronousMoveSwitch, out var carouselEnabled) && carouselEnabled;
			var canOvertakeMoves = (unanchoredListOffset || optedIntoSynchronousMoves || optedIntoAnchoredMoves || optedIntoCarouselMoves) &&
				!_deliveringBackgroundChange &&
				!_deliveringMainThreadChange && !IsReorderingAhead && _pendingMainThreadChangeCount == 0 &&
				_pending.Count == _pendingChangeCount && _indexScroll is null &&
				_indexedSuffixCount != _pending.Count &&
				(_carouselView is { ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepItemsInView or
					ItemsUpdatingScrollMode.KeepLastItemInView, Position: var position }
					? (uint)position < (uint)snapshot.Count && (position < start || position >= end) &&
					  GetIndexedBacklog().HasOnlyMovesAndReplacementsBefore(snapshot, snapshot.Count, protectedIndex: position)
					: GetIndexedBacklog().HasOnlyMovesAndReplacements(snapshot));
			var canOvertakeOtherGroup = (unanchoredListOffset || optedIntoSynchronousMoves || optedIntoAnchoredMoves) && !_deliveringBackgroundChange &&
				_collectionView!.IsGrouped && _indexScroll is null && _indexedSuffixSnapshot is { IsGroupedRoot: false } other &&
				HasOnlyBackgroundReplacements(other);
			if (_collectionView is null)
			{
				var optedIntoLoopingMove = snapshot.OriginalCollection is IList &&
					_carouselView is { Loop: true, Position: var selected,
						ItemsUpdatingScrollMode: var scrollMode } &&
					(scrollMode is ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView ||
					 (scrollMode == ItemsUpdatingScrollMode.KeepLastItemInView && selected == snapshot.Count - 1)) &&
					(uint)selected < (uint)snapshot.Count && (selected < start || selected >= end) &&
					_recyclerView is MauiCarouselRecyclerView { IsInitialized: true, ScrollState: RecyclerView.ScrollStateIdle } &&
					!_deliveringMainThreadChange && !_deliveringBackgroundChange && !IsReorderingAhead &&
					_indexScroll is null && _pendingSelectionCount == 0 &&
					AppContext.TryGetSwitch(SynchronousMoveSwitch, out var loopingEnabled) && loopingEnabled &&
					HasOnlyBackgroundReplacements(snapshot) && CanOvertake(snapshot, selected, selected + 1);
				if (!optedIntoLoopingMove && !canOvertakeMoves && !UsesSynchronousCarouselStructuralCompatibility(snapshot,
					allowKeepItemsInView: _carouselView is { Position: >= 0 } carousel &&
						start > carousel.Position,
					allowKeepLastItemInView: snapshot.OriginalCollection is IList &&
						_carouselView is { Position: >= 0 } lastItemCarousel &&
						(start > lastItemCarousel.Position ||
						 (end <= lastItemCarousel.Position && lastItemCarousel.Position == snapshot.Count - 1 &&
						  _replacementMaxEnd <= lastItemCarousel.Position))))
					return false;
			}
			else if (!_deliveringBackgroundChange &&
				(_deliveringMainThreadChange || IsReorderingAhead ||
				 !(UsesSynchronousCollectionMoveCompatibility(snapshot) ||
				   canOvertakeAnchoredShifts || (optedIntoAnchoredMoves && (canOvertakeMoves || canOvertakeOtherGroup))) ||
				 _pendingMainThreadChangeCount != 0 ||
				 (!canOvertakeMoves && (_indexedSuffixCount != _pending.Count ||
				  (!ReferenceEquals(snapshot, _indexedSuffixSnapshot) && !canOvertakeOtherGroup))) ||
				 (_orderedRemovalCount != 0 && (!canOvertakeTrailingRemovals || (_collectionView.IsGrouped && _indexScroll is not null))) ||
				 (_collectionView.IsGrouped && GroupedSource?.IsUniqueGroupSnapshot(snapshot) != true)))
				return false;

			return count > 0 && end <= snapshot.Count &&
				CanOvertake(snapshot, start, end, allowOtherGroups: canOvertakeOtherGroup, allowOtherGroupShifts: false,
					replaceAcrossMoves: canOvertakeMoves);
		}

		bool CanDeliverRootMoveInline(MarshalingObservableCollection snapshot, NotifyCollectionChangedEventArgs change) =>
			snapshot.OriginalCollection is IList &&
			Math.Max(change.OldStartingIndex, change.NewStartingIndex) <= snapshot.Count - change.NewItems!.Count &&
			_collectionView is { IsGrouped: true, AnchorMode: ScrollAnchorMode.None,
				ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView or
					ItemsUpdatingScrollMode.KeepLastItemInView } &&
			!_deliveringBackgroundChange && !_deliveringMainThreadChange && !IsReorderingAhead &&
			_indexScroll is null && _pendingSelectionCount == 0 &&
			AppContext.TryGetSwitch(SynchronousMoveSwitch, out var enabled) && enabled &&
			_pendingMainThreadChangeCount == 0 && _pending.Count != 0 && _pending.Count == _pendingChangeCount &&
			GroupedSource is { HasOnlyGroupedItems: true } grouped &&
			MatchesStagedRootMove(snapshot, change) &&
			// Each replacement resolves its flattened offset after the root move.
			(_indexedSuffixCount == _pending.Count
				? _indexedSuffixSnapshot is { IsGroupedRoot: false } child &&
					HasOnlyBackgroundReplacements(child) && grouped.IsUniqueGroupSnapshot(child)
				: GetIndexedBacklog().HasOnlyUniqueChildReplacements(grouped));

		static bool MatchesStagedRootMove(MarshalingObservableCollection snapshot, NotifyCollectionChangedEventArgs change)
		{
			var moved = change.NewItems!;
			for (var i = 0; i < moved.Count; i++)
				if (!ReferenceEquals(snapshot[change.OldStartingIndex + i], moved[i]))
					return false;
			return true;
		}

		bool UsesSynchronousCollectionMoveCompatibility(MarshalingObservableCollection snapshot) =>
			_collectionView is
			{
				AnchorMode: ScrollAnchorMode.None,
				ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView
			} ||
			(_collectionView is { } anchored && HasScrollAnchor(anchored) &&
			 (anchored.ItemsUpdatingScrollMode is ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView ||
			  (anchored.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView && snapshot.OriginalCollection is IList)) &&
			 _indexScroll is null && HasOnlyBackgroundReplacements(snapshot));

		bool IsUnanchoredListCollection(MarshalingObservableCollection snapshot) =>
			snapshot.OriginalCollection is IList &&
			_collectionView is { IsGrouped: false, AnchorMode: ScrollAnchorMode.None };

		bool CanDeliverRemovalInline(MarshalingObservableCollection snapshot, NotifyCollectionChangedEventArgs change)
		{
			if (_deliveringMainThreadChange || _deliveringSelection || IsReorderingAhead || _indexScroll is not null ||
				change is not { Action: NotifyCollectionChangedAction.Remove, OldStartingIndex: >= 0 and var index, OldItems.Count: > 0 and var count } ||
				index > snapshot.Count - count ||
				(_deliveringBackgroundChange &&
				 !(_collectionView is { IsGrouped: false, AnchorMode: ScrollAnchorMode.None,
					ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset } &&
				   snapshot.OriginalCollection is IList && ReferenceEquals(snapshot, _backgroundReplacementSnapshot) &&
				   _backgroundReplacementEnd <= index)))
				return false;

			if (CanRemoveCarouselTailAheadOfBackgroundMoves(snapshot, index, count))
				return true;

			if (snapshot.IsGroupedRoot)
				return CanDeliverRootRemovalInline(snapshot, change.OldItems!, index, count);

			return ((_collectionView is { } view &&
				  ((view.AnchorMode == ScrollAnchorMode.None &&
					view.ItemsUpdatingScrollMode is ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView) ||
				   (HasScrollAnchor(view) &&
					(view.ItemsUpdatingScrollMode is ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView ||
					 (view.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView && snapshot.OriginalCollection is IList)))) &&
				  (!view.IsGrouped || GroupedSource?.IsUniqueGroupSnapshot(snapshot) == true)) ||
				 (_carouselView is { Position: var position } && position < snapshot.Count - count &&
				  UsesSynchronousCarouselStructuralCompatibility(snapshot,
					  allowKeepItemsInView: position >= 0 && index > position,
					  allowKeepLastItemInView: position >= 0 && index > position && snapshot.OriginalCollection is IList))) &&
				((HasOnlyBackgroundReplacements(snapshot) && _replacementMaxEnd <= index) ||
				 (!_deliveringBackgroundChange && CanRemoveAheadOfBackgroundMoves(snapshot, index, count)) ||
				 CanRemoveAheadOfOtherChildReplacements(snapshot));
		}

		bool CanDeliverRootRemovalInline(MarshalingObservableCollection snapshot, IList removed, int index, int count)
		{
			if (_collectionView is not { IsGrouped: true, AnchorMode: ScrollAnchorMode.None,
					ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView or
						ItemsUpdatingScrollMode.KeepLastItemInView } ||
				snapshot.OriginalCollection is not IList || _pendingMainThreadChangeCount != 0 ||
				_pendingSelectionCount != 0 || _pending.Count == 0 || _pending.Count != _pendingChangeCount ||
				GroupedSource is not { HasOnlyGroupedItems: true } grouped)
				return false;

			for (var i = 0; i < count; i++)
				if (!ReferenceEquals(snapshot[index + i], removed[i]))
					return false;

			if (_indexedSuffixCount == _pending.Count)
			{
				if (_indexedSuffixSnapshot is not { IsGroupedRoot: false } child || !HasOnlyBackgroundReplacements(child))
					return false;
				var groupIndex = grouped.GetUniqueGroupIndex(child);
				return groupIndex >= 0 && (groupIndex < index || groupIndex >= index + count);
			}

			return GetIndexedBacklog().CanRemoveRootGroups(grouped, removed);
		}

		bool CanRemoveAheadOfBackgroundMoves(MarshalingObservableCollection snapshot, int index, int count)
		{
			if (_collectionView is not { } view ||
				snapshot.OriginalCollection is not IList ||
				_pendingMainThreadChangeCount != 0 || _pending.Count != _pendingChangeCount || _indexedSuffixCount == _pending.Count)
				return false;

			if (view.AnchorMode != ScrollAnchorMode.None &&
				(view is not
				{
					ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView,
					Header: null, HeaderTemplate: null, Footer: null, FooterTemplate: null } ||
				 !HasScrollAnchor(view) || index != snapshot.Count - count ||
				 ((view.IsGrouped || view.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepItemsInView) &&
				  !(AppContext.TryGetSwitch(SynchronousMoveSwitch, out var enabled) && enabled))))
				return false;

			if (view.ItemsUpdatingScrollMode != ItemsUpdatingScrollMode.KeepScrollOffset &&
				view.ItemsUpdatingScrollMode != ItemsUpdatingScrollMode.KeepItemsInView &&
				(index != snapshot.Count - count ||
				 view.ItemsUpdatingScrollMode != ItemsUpdatingScrollMode.KeepLastItemInView))
				return false;

			var backlog = GetIndexedBacklog();
			if (backlog.HasOnlyMovesAndReplacementsBefore(snapshot, index))
				return true;

			return view.IsGrouped && GroupedSource is { } grouped &&
				backlog.HasOnlyOtherChildMovesAndReplacements(grouped, snapshot);
		}

		bool CanRemoveCarouselTailAheadOfBackgroundMoves(MarshalingObservableCollection snapshot, int index, int count) =>
			_pendingSelectionCount == 0 &&
			_carouselView is { Loop: false, Position: >= 0 } carousel &&
			(carousel.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepScrollOffset ||
			 ((carousel.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepItemsInView ||
			   (carousel.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView && carousel.Position == index - 1)) &&
			  AppContext.TryGetSwitch(SynchronousMoveSwitch, out var enabled) && enabled)) &&
			_recyclerView is MauiCarouselRecyclerView { IsInitialized: true } && snapshot.OriginalCollection is IList &&
			index > carousel.Position && index == snapshot.Count - count &&
			_pendingMainThreadChangeCount == 0 && _pending.Count == _pendingChangeCount && _indexedSuffixCount != _pending.Count &&
			GetIndexedBacklog().HasOnlyMovesAndReplacementsBefore(snapshot, index, protectedIndex: carousel.Position);

		bool CanRemoveAheadOfOtherChildReplacements(MarshalingObservableCollection snapshot)
		{
			if (_collectionView is not { IsGrouped: true } view ||
				(view.AnchorMode != ScrollAnchorMode.None &&
				 (!HasScrollAnchor(view) ||
				  (view.ItemsUpdatingScrollMode != ItemsUpdatingScrollMode.KeepScrollOffset && !IsSynchronousAppendEnabled()))) ||
				snapshot.OriginalCollection is not IList)
				return false;

			return HasOnlyBackgroundReplacementsInOtherGroups(snapshot);
		}

		bool HasOnlyBackgroundReplacementsInOtherGroups(MarshalingObservableCollection snapshot)
		{
			if (snapshot.IsGroupedRoot || _pendingMainThreadChangeCount != 0 ||
				_pending.Count == 0 || _pending.Count != _pendingChangeCount || GroupedSource is not { } grouped)
				return false;

			if (_indexedSuffixCount == _pending.Count)
				return _indexedSuffixSnapshot is { IsGroupedRoot: false } other && !ReferenceEquals(snapshot, other) &&
					HasOnlyBackgroundReplacements(other) && grouped.IsUniqueGroupSnapshot(other);

			return GetIndexedBacklog().HasOnlyOtherChildReplacements(grouped, snapshot);
		}

		static bool HasScrollAnchor(CollectionView view) =>
			(view.AnchorMode & (ScrollAnchorMode.Start | ScrollAnchorMode.End)) != ScrollAnchorMode.None;

		bool UsesSynchronousCarouselStructuralCompatibility(MarshalingObservableCollection snapshot, bool allowKeepItemsInView = false,
			bool allowKeepLastItemInView = false) =>
			(_carouselView is { Loop: false, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset } ||
			 (_recyclerView is MauiCarouselRecyclerView { IsInitialized: true } && _carouselView is { Loop: false } carousel &&
			  ((allowKeepItemsInView && carousel.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepItemsInView) ||
			   (allowKeepLastItemInView && carousel.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView)))) &&
			!_deliveringMainThreadChange && !_deliveringBackgroundChange && !IsReorderingAhead &&
			_indexScroll is null && _pendingSelectionCount == 0 && HasOnlyBackgroundReplacements(snapshot);

		void Enqueue(Action action, PendingKind kind, NotifyCollectionChangedEventArgs? change, MarshalingObservableCollection? snapshot)
		{
			// Indexed replacements, nondecreasing insertions and nonincreasing removals share a suffix summary.
			var add = change is { Action: NotifyCollectionChangedAction.Add, NewStartingIndex: >= 0 };
			var remove = change is { Action: NotifyCollectionChangedAction.Remove, OldStartingIndex: >= 0 };
			if (snapshot is not null && (add || remove || (change is not null && IsIndexedReplacement(change))))
			{
				if (!ReferenceEquals(snapshot, _indexedSuffixSnapshot) ||
					(add && _orderedAddIndices is { Count: > 0 } && change!.NewStartingIndex < _lastOrderedAddIndex) ||
					(remove && _orderedRemovalCount > 0 && change!.OldStartingIndex > _lastOrderedRemovalIndex))
					ClearIndexedSuffix();

				_indexedSuffixSnapshot = snapshot;
				_indexedSuffixCount++;
				if (add)
				{
					_lastOrderedAddIndex = change!.NewStartingIndex;
					(_orderedAddIndices ??= new()).Enqueue(_lastOrderedAddIndex);
				}
				else if (remove)
				{
					_lastOrderedRemovalIndex = change!.OldStartingIndex;
					_orderedRemovalCount++;
				}
				else
				{
					_replacementMinStart = Math.Min(_replacementMinStart, change!.NewStartingIndex);
					_replacementMaxEnd = Math.Max(_replacementMaxEnd, change.NewStartingIndex + change.NewItems!.Count);
					if (_pendingReplacementIndices is not null)
						UpdateReplacementIndices(_pendingReplacementIndices, change, 1);
				}
			}
			else
				ClearIndexedSuffix();

			_pending.Enqueue((action, kind, change, snapshot));
			_indexedBacklog?.Enqueue(snapshot, change);
		}

		void ClearIndexedSuffix()
		{
			_indexedSuffixSnapshot = null;
			_indexedSuffixCount = 0;
			_orderedAddIndices?.Clear();
			_orderedRemovalCount = 0;
			_replacementMinStart = int.MaxValue;
			_replacementMaxEnd = 0;
			_pendingReplacementIndices = null;
		}

		static void UpdateReplacementIndices(Dictionary<int, int> indices, NotifyCollectionChangedEventArgs change, int delta)
		{
			var end = change.NewStartingIndex + change.NewItems!.Count;
			for (var i = change.NewStartingIndex; i < end; i++)
				UpdateIndexCount(indices, i, delta);
		}

		static bool UpdateIndexCount<TIndex>(Dictionary<TIndex, int> indices, TIndex index, int delta)
			where TIndex : notnull
		{
			indices.TryGetValue(index, out var count);
			if (count + delta == 0)
				return indices.Remove(index);
			indices[index] = count + delta;
			return count == 0;
		}

		bool CanDeliverAnchoredReplacementAheadOfMoves(MarshalingObservableCollection snapshot, NotifyCollectionChangedEventArgs change)
		{
			if (_deliveringBackgroundChange || _deliveringMainThreadChange || IsReorderingAhead ||
				_pendingMainThreadChangeCount != 0 || _pendingSelectionCount != 0 || _indexScroll is not null ||
				_pending.Count != _pendingChangeCount || _indexedSuffixCount == _pending.Count ||
				_collectionView is not
				{
					ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView,
					HeaderTemplate: null, FooterTemplate: null
				} view || !HasScrollAnchor(view) ||
				((view.Header is not null || view.Footer is not null) && view is not
				{
					IsGrouped: false, AnchorMode: ScrollAnchorMode.Start or ScrollAnchorMode.End
				}) ||
				snapshot.IsGroupedRoot || (view.IsGrouped && GroupedSource?.IsUniqueGroupSnapshot(snapshot) != true) ||
				snapshot.OriginalCollection is not IList || !IsSynchronousAppendEnabled() ||
				!GetIndexedBacklog().HasOnlyMovesAndReplacements(snapshot))
				return false;

			var start = change.NewStartingIndex;
			var end = start + change.NewItems!.Count;
			return end > start && end <= snapshot.Count && CanOvertake(snapshot, start, end, replaceAcrossMoves: true);
		}

		bool CanDeliverReplacementInline(MarshalingObservableCollection snapshot, NotifyCollectionChangedEventArgs change)
		{
			var start = change.NewStartingIndex;
			var end = start + change.NewItems!.Count;
			if (!_deliveringBackgroundChange && _carouselView is { Loop: true } carousel &&
				carousel.Position >= start && carousel.Position < end &&
				(_pendingSelectionCount != 0 || _indexScroll is not null))
				return false;

			if (end <= start || end > snapshot.Count)
				return false;

			if (!_deliveringBackgroundChange &&
				_carouselView is { Loop: false, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepLastItemInView } lastItemCarousel &&
				_orderedAddIndices is { Count: > 0 } && _orderedAddIndices.Peek() < snapshot.Count &&
				lastItemCarousel.Position >= start && lastItemCarousel.Position < end)
				return false;

			// Repeated group occurrences must all be safe before their notifications can overtake.
			if (!_deliveringBackgroundChange &&
				_collectionView is { IsGrouped: true, AnchorMode: ScrollAnchorMode.None,
					ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView } &&
				GroupedSource is { } grouped && !grouped.IsUniqueGroupSnapshot(snapshot))
				return _pending.Count == _pendingChangeCount && GetIndexedBacklog().CanReplaceInRepeatedGroup(snapshot, start, end);

			// A trailing insertion in this group leaves its replacement indices and flattened offset unchanged.
			var canOvertakeGroupInsertion = _collectionView is
				{ IsGrouped: true, AnchorMode: ScrollAnchorMode.None,
					ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView } &&
				_indexedSuffixCount == _pending.Count && ReferenceEquals(snapshot, _indexedSuffixSnapshot) &&
				_orderedRemovalCount == 0;
			// A count change in a later group cannot shift this replacement's adapter position.
			var groupIndex = _pending.Count != 0 && !_deliveringBackgroundChange && !IsReorderingAhead &&
				_collectionView is { IsGrouped: true, AnchorMode: ScrollAnchorMode.None, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset }
				? GroupedSource?.GetUniqueGroupIndex(snapshot) ?? -1 : -1;
			var replaceAcrossGroupedMoves = _pending.Count != 0 && !_deliveringBackgroundChange && !IsReorderingAhead &&
				_collectionView is { IsGrouped: true, AnchorMode: ScrollAnchorMode.None } &&
				snapshot.OriginalCollection is IList && GroupedSource?.IsUniqueGroupSnapshot(snapshot) == true;
			return CanOvertake(snapshot, start, end, allowOtherGroups: true,
				allowOtherGroupShifts: _deliveringBackgroundChange, groupIndex: groupIndex,
				replacementsOnly: !_deliveringBackgroundChange && !canOvertakeGroupInsertion &&
					_collectionView is { IsGrouped: true,
						ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepItemsInView or ItemsUpdatingScrollMode.KeepLastItemInView },
				replaceAcrossMoves: !_deliveringBackgroundChange && !IsReorderingAhead &&
					(IsUnanchoredListCollection(snapshot) || replaceAcrossGroupedMoves)) ||
				(!_deliveringBackgroundChange && !IsReorderingAhead &&
				 _collectionView is { IsGrouped: true, AnchorMode: ScrollAnchorMode.None, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset } &&
				 GroupedSource is { } offsetGrouped && !offsetGrouped.IsUniqueGroupSnapshot(snapshot) &&
				 _pending.Count == _pendingChangeCount && GetIndexedBacklog().CanReplaceInRepeatedGroup(snapshot, start, end));
		}

		bool CanOvertake(MarshalingObservableCollection snapshot, int start, int end, bool allowOtherGroups = false,
			bool allowOtherGroupShifts = true, int groupIndex = -1, bool replacementsOnly = false, bool reorder = false,
			bool replaceAcrossMoves = false)
		{
			if (_pending.Count != _pendingChangeCount)
				return false;
			if (_pending.Count == 0)
				return true;
			if (_indexedSuffixCount == _pending.Count)
			{
				if (replacementsOnly && (_orderedAddIndices is { Count: > 0 } || _orderedRemovalCount != 0))
					return false;
				if (!ReferenceEquals(snapshot, _indexedSuffixSnapshot))
					return CanOvertakeOtherGroup(_indexedSuffixSnapshot);
				if (_orderedAddIndices is { Count: > 0 } && _orderedAddIndices.Peek() < end)
					return false;
				if (_orderedRemovalCount > 0 && _lastOrderedRemovalIndex < end)
					return false;
				if (_replacementMinStart >= end || _replacementMaxEnd <= start)
					return true;

				// The bounds may still include delivered ranges. Build exact coverage only for a query inside them.
				if (_pendingReplacementIndices is null)
				{
					_pendingReplacementIndices = new();
					foreach (var pending in _pending)
						if (pending.Change!.Action == NotifyCollectionChangedAction.Replace)
							UpdateReplacementIndices(_pendingReplacementIndices, pending.Change, 1);
				}

				for (var i = start; i < end; i++)
					if (_pendingReplacementIndices.ContainsKey(i))
						return false;
				return true;
			}

			var backlog = GetIndexedBacklog();
			var disjointRootMoves = reorder && groupIndex >= 0 && backlog.HasUnsupportedChanges && GroupedSource is { } groupedSource
				? CountRootMovesAfter(groupedSource, groupIndex) : 0;
			if (!backlog.CanOvertake(allowOtherGroups && !snapshot.IsGroupedRoot ? GroupedSource : null, snapshot, start, end,
				allowOtherGroupShifts, groupIndex, replacementsOnly, reorder, replaceAcrossMoves, disjointRootMoves))
				return false;

			if (reorder && backlog.HasMoves)
			{
				// Each move must leave the entire drag interval untouched in its own queue position.
				foreach (var pending in _pending)
					if (pending.Change is { Action: NotifyCollectionChangedAction.Move } move &&
						ReferenceEquals(pending.Snapshot, snapshot) &&
						(pending.Kind != PendingKind.BackgroundChange ||
						 (Math.Min(move.OldStartingIndex, move.NewStartingIndex) < end &&
						  Math.Max(move.OldStartingIndex, move.NewStartingIndex) + move.NewItems!.Count > start)))
						return false;
			}
			return true;

			bool CanOvertakeOtherGroup(MarshalingObservableCollection? other) =>
				allowOtherGroups && GroupedSource is { } grouped && !snapshot.IsGroupedRoot &&
				other is { IsGroupedRoot: false } && !ReferenceEquals(snapshot.OriginalCollection, other.OriginalCollection) &&
				grouped.IsUniqueGroupSnapshot(snapshot) &&
				((groupIndex >= 0 && grouped.HasOnlyGroupOccurrencesAfter(other, groupIndex) &&
				  (_orderedAddIndices is { Count: > 0 } || _orderedRemovalCount != 0)) ||
				 (grouped.IsUniqueGroupSnapshot(other) &&
				  (allowOtherGroupShifts || (_orderedAddIndices is not { Count: > 0 } && _orderedRemovalCount == 0))));
		}

		IndexedBacklog GetIndexedBacklog()
		{
			if (_indexedBacklog is null)
			{
				_indexedBacklog = new IndexedBacklog();
				foreach (var pending in _pending)
					_indexedBacklog.Enqueue(pending.Snapshot, pending.Change);
			}
			return _indexedBacklog;
		}

		static bool IsIndexedMove(NotifyCollectionChangedEventArgs change) =>
			change is { Action: NotifyCollectionChangedAction.Move, OldStartingIndex: >= 0, NewStartingIndex: >= 0,
				NewItems.Count: > 0 } &&
			Math.Max(change.OldStartingIndex, change.NewStartingIndex) <= int.MaxValue - change.NewItems.Count;

		static bool IsIndexedReplacement(NotifyCollectionChangedEventArgs change) =>
			change.Action == NotifyCollectionChangedAction.Replace &&
			change.OldStartingIndex >= 0 && change.OldStartingIndex == change.NewStartingIndex &&
			change.OldItems!.Count == change.NewItems!.Count;

		void ScheduleDrain()
		{
			if (!_dispatcher.Dispatch(_drain))
				throw new InvalidOperationException("Unable to dispatch CollectionView collection changes.");
		}

		void ScheduleBackgroundDispatch(BackgroundDispatch backgroundDispatch)
		{
			if (!_dispatcher.Dispatch(() =>
			{
				lock (_pending)
					backgroundDispatch.Ready = true;
				if (!_layoutRetryPosted || _recyclerView?.IsComputingLayout != true)
					Drain();
			}))
				throw new InvalidOperationException("Unable to dispatch CollectionView collection changes.");
		}

		void Drain()
		{
			try
			{
				for (int remaining = MaxDrainBatchSize; remaining > 0; remaining--)
				{
					(Action Action, PendingKind Kind, NotifyCollectionChangedEventArgs? Change, MarshalingObservableCollection? Snapshot) pending;
					lock (_pending)
					{
						if (_pending.Count == 0)
						{
							_scheduled = false;
							return;
						}
						// A later background edit must wait for its own dispatcher turn.
						var backgroundDispatch = _backgroundDispatches is not null && _pending.Peek().Kind == PendingKind.BackgroundChange
							? _backgroundDispatches.Peek() : null;
						if (backgroundDispatch is { Ready: false })
							return;
						if (_recyclerView?.IsComputingLayout == true)
						{
							if (_layoutRetryPosted)
								return;
							_layoutRetryPosted = true;
							break;
						}

						pending = _pending.Dequeue();
						if (backgroundDispatch is not null)
							_backgroundDispatches!.Dequeue();
						_indexedBacklog?.Dequeue(pending.Snapshot, pending.Change);
						if (_pending.Count == 0)
							_indexedBacklog = null;
						if (_indexedSuffixCount == _pending.Count + 1)
						{
							if (--_indexedSuffixCount == 0)
								ClearIndexedSuffix();
							else if (pending.Change!.Action == NotifyCollectionChangedAction.Add)
								_orderedAddIndices!.Dequeue();
							else if (pending.Change.Action == NotifyCollectionChangedAction.Remove)
								_orderedRemovalCount--;
							else if (_pendingReplacementIndices is not null)
								UpdateReplacementIndices(_pendingReplacementIndices, pending.Change, -1);
						}
						if (pending.Kind == PendingKind.Selection)
							_pendingSelectionCount--;
						else if (pending.Kind != PendingKind.FollowUp)
							_pendingChangeCount--;
						if (pending.Kind is PendingKind.MainThreadChange or PendingKind.ReentrantReplacement)
							_pendingMainThreadChangeCount--;
						if (pending.Kind == PendingKind.ReentrantReplacement)
							_pendingReentrantReplacementCount--;
					}

					try
					{
						_deliveringBackgroundChange = pending.Kind == PendingKind.BackgroundChange;
						_deliveringBackgroundInsertion = _deliveringBackgroundChange && pending.Change?.Action == NotifyCollectionChangedAction.Add;
						if (_deliveringBackgroundChange && pending.Change is { } replacement && IsIndexedReplacement(replacement))
						{
							_backgroundReplacementSnapshot = pending.Snapshot;
							_backgroundReplacementEnd = replacement.NewStartingIndex + replacement.NewItems!.Count;
						}
						_deliveringMainThreadChange = pending.Kind is PendingKind.MainThreadChange or PendingKind.ReentrantReplacement;
						_deliveringSelection = pending.Kind == PendingKind.Selection;
						MapTrackedIndex(pending.Snapshot, pending.Change);
						pending.Action();
					}
					finally
					{
						_deliveringBackgroundChange = false;
						_deliveringBackgroundInsertion = false;
						_backgroundReplacementSnapshot = null;
						_deliveringMainThreadChange = false;
						_deliveringSelection = false;
					}
				}

				lock (_pending)
				{
					if (_pending.Count == 0)
					{
						_scheduled = false;
						return;
					}
				}
				// Let other UI work run before resuming the queue, even if producers are still adding changes.
				ScheduleDrain();
			}
			catch
			{
				Dispose();
				throw;
			}
		}

		void MapTrackedIndex(MarshalingObservableCollection? snapshot, NotifyCollectionChangedEventArgs? change)
		{
			if (_indexScroll is not { Index: >= 0 } scroll || change is null ||
				snapshot is null || !ReferenceEquals(scroll.Snapshot, snapshot))
				return;

			if ((_collectionView is not null || _carouselView is not null) &&
				change is MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs { OriginalChange: null } reset)
				scroll.Index = MapUniqueIndexAcrossReset(scroll.Index, scroll.Item, snapshot, reset.Items);
			else
				scroll.Index = MapIndex(scroll.Index, scroll.Item, change, snapshot);
			_indexScroll = scroll;
		}

		public bool DispatchDelayed(TimeSpan delay, Action action) => _dispatcher.DispatchDelayed(delay, action);

		public IDispatcherTimer CreateTimer() => _dispatcher.CreateTimer();

		public void Dispose()
		{
			Action? disposed;
			lock (_pending)
			{
				if (_disposed)
					return;

				_disposed = true;
				_pending.Clear();
				_backgroundDispatches?.Clear();
				_indexedBacklog = null;
				ClearIndexedSuffix();
				_indexScroll = null;
				_pendingChangeCount = 0;
				_pendingSelectionCount = 0;
				_pendingMainThreadChangeCount = 0;
				_pendingReentrantReplacementCount = 0;
				_recyclerView = null;
				GroupedSource = null;
				NotifyItemsInsertedWithReset = null;
				_scheduled = false;
				disposed = Disposed;
				Disposed = null;
			}
			disposed?.Invoke();
		}
	}
}
