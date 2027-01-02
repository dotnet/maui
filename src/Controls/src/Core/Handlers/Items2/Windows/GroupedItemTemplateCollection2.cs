using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Handlers.Items2;
/// <summary>
/// An observable collection that flattens grouped items into a single list with
/// header/footer contexts per group, keeping in sync with the source via INCC.
/// Holds its owner and source event subscriptions weakly so a long-lived group
/// or WinUI projection cannot retain a removed CollectionView.
/// </summary>
internal class GroupedItemTemplateCollection2 : ObservableCollection<object?>
{
	readonly IEnumerable _itemsSource;
	readonly DataTemplate? _itemTemplate;
	readonly DataTemplate? _groupHeaderTemplate;
	readonly DataTemplate? _groupFooterTemplate;
	readonly WeakReference<BindableObject> _container;
	readonly IMauiContext? _mauiContext;
	// The adapter, not the source, must keep the delegates behind the weak proxies alive.
	readonly Dictionary<object, (WeakNotifyCollectionChangedProxy Proxy, NotifyCollectionChangedEventHandler Handler, int Occurrences)> _groupSubscriptions = new(ReferenceEqualityComparer.Instance);
	readonly WeakNotifyCollectionChangedProxy _groupsProxy = new();
	readonly NotifyCollectionChangedEventHandler _groupsChanged;
	List<GroupEntry> _groupEntries = new();
	int _outerSourceCount;
	Dictionary<object, GroupEntry>? _materializedReferenceGroups;
	Dictionary<object, GroupEntry>? _materializedValueGroups;
	HashSet<object>? _changedDeferredGroups;
	Dictionary<object, (int Count, int Version, long LastChange)>? _queuedDeferredChanges;
	long _nextGroupChange;
	long _lastReconciledGroupChange;
	int[]? _inactiveSourcePositions;
	volatile bool _outerSnapshotChanged;
	int _queuedOuterChanges;
	bool _suppressNotifications;
	bool _isCleanedUp;
	bool _updatingGroupItems;
	bool _resetAfterGroupUpdate;
	volatile bool _hasObservedTaps;
	List<(NotifyCollectionChangedEventArgs? OuterChange, object? ChangedGroup)>? _pendingGroupChanges;
	List<(object Group, NotifyCollectionChangedEventArgs Change, long ChangeId)>? _pendingIndexedGroupChanges;
	List<object?>? _pendingOuterGroups;
	Dictionary<object, List<object>>? _pendingGroupRows;

	internal bool ObservesChanges { get; }
	internal int GroupCount => _groupEntries.Count;

	sealed class ItemIdentityComparer : IEqualityComparer<object>
	{
		public static readonly ItemIdentityComparer Instance = new();

		bool IEqualityComparer<object>.Equals(object? x, object? y) =>
			ReferenceEquals(x, y) || (x is ValueType && object.Equals(x, y));

		public int GetHashCode(object item) =>
			item is ValueType ? item.GetHashCode() : RuntimeHelpers.GetHashCode(item);
	}

	internal bool HasDisplayedGroup(object group)
	{
		if (group is not ICollection)
		{
			var materialized = group.GetType().IsValueType ? _materializedValueGroups : _materializedReferenceGroups;
			return materialized?.ContainsKey(group) == true;
		}

		foreach (var entry in _groupEntries)
		{
			if (IsSameGroup(entry.Group, group))
				return true;
		}

		return false;
	}

	internal sealed class GroupEntry(object group, int occurrence, int sourceIndex)
	{
		static readonly object NullItem = new();
		(int Occurrence, int CountOrFirstIndex)[]? _itemOccurrences;

		public object Group { get; } = group;
		public int Occurrence { get; } = occurrence;
		public int SourceIndex { get; } = sourceIndex;
		public int ItemCount { get; set; }
		internal long LastIncludedChange { get; set; }

		internal (int Occurrence, int Count) GetItemOccurrence(IList<object?> rows, int firstRow, int index)
		{
			// Only non-observable groups use this index. Rebuilding the projection replaces their entries.
			if (_itemOccurrences is null)
			{
				var firstIndexes = new Dictionary<object, int>(ItemIdentityComparer.Instance);
				var occurrences = new (int Occurrence, int CountOrFirstIndex)[ItemCount];
				for (int i = 0; i < occurrences.Length; i++)
				{
					var row = rows[firstRow + i];
					var key = (row is ItemTemplateContext2 context ? context.Item : row) ?? NullItem;
					if (firstIndexes.TryGetValue(key, out var firstIndex))
						occurrences[i] = (occurrences[firstIndex].CountOrFirstIndex++, firstIndex);
					else
					{
						firstIndexes.Add(key, i);
						occurrences[i] = (0, 1);
					}
				}

				_itemOccurrences = occurrences;
			}

			// The first row of each identity holds the count; duplicates point to that row.
			var (occurrence, countOrFirstIndex) = _itemOccurrences[index];
			return (occurrence, occurrence == 0 ? countOrFirstIndex : _itemOccurrences[countOrFirstIndex].CountOrFirstIndex);
		}
	}

	~GroupedItemTemplateCollection2() => CleanUp();

	public GroupedItemTemplateCollection2(IEnumerable itemsSource,
		DataTemplate? itemTemplate, DataTemplate? groupHeaderTemplate, DataTemplate? groupFooterTemplate,
		BindableObject container, IMauiContext? mauiContext = null, bool observeChanges = true,
		GroupedItemTemplateCollection2? previousUntemplatedRows = null)
	{
		_itemsSource = itemsSource;
		_itemTemplate = itemTemplate;
		_groupHeaderTemplate = groupHeaderTemplate;
		_groupFooterTemplate = groupFooterTemplate;
		_container = new(container);
		_mauiContext = mauiContext;
		_groupsChanged = OnGroupsChanged;
		ObservesChanges = observeChanges;
		_hasObservedTaps = container is SelectableItemsView { IsItemTapEnabled: true };

		var groups = RebuildFlatList(previousUntemplatedRows);
		UpdateGroupSubscriptions(groups);
		// Track invalidation of a deferred outer snapshot even when the displayed rows stay static.
		if (_itemsSource is INotifyCollectionChanged incc &&
			(observeChanges || _itemsSource is not IList ||
				(_itemTemplate is null && _groupEntries.Exists(static entry => entry.Group is not IList))))
		{
			_groupsProxy.Subscribe(incc, _groupsChanged);
		}
	}

	protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
	{
		if (!_suppressNotifications && !_resetAfterGroupUpdate)
		{
			base.OnCollectionChanged(e);
		}
	}

	object? CreateItemRow(object? item, GroupEntry group) =>
		_itemTemplate is null ? item :
			new ItemTemplateContext2(_itemTemplate, item, _container, mauiContext: _mauiContext) { GroupEntry = group };

	internal (int Occurrence, int Count) GetItemOccurrence(GroupEntry group, int firstRow, int index) =>
		group.GetItemOccurrence(Items, firstRow, index);

	internal bool TryGetUntemplatedGroupRow(int row, out GroupEntry? group, out int indexInGroup)
	{
		if (_itemTemplate is null)
		{
			foreach (var entry in _groupEntries)
			{
				if (row < entry.ItemCount)
				{
					group = entry;
					indexInGroup = row;
					return true;
				}

				row -= entry.ItemCount;
			}
		}

		group = null;
		indexInGroup = -1;
		return false;
	}

	internal int GetMaterializedGroupCount(object group, int groupIndex)
	{
		if ((uint)groupIndex < (uint)_groupEntries.Count &&
			CanMatchGroup(_groupEntries[groupIndex].Group, group) &&
			IsSameGroup(_groupEntries[groupIndex].Group, group))
			return _groupEntries[groupIndex].ItemCount;

		var groups = group.GetType().IsValueType ? _materializedValueGroups : _materializedReferenceGroups;
		return groups is not null && groups.TryGetValue(group, out var entry) ? entry.ItemCount : -1;
	}

	static bool CanMatchGroup(object displayed, object candidate)
	{
		if (ReferenceEquals(displayed, candidate))
			return true;

		return candidate.GetType().IsValueType &&
			displayed.GetType() == candidate.GetType() &&
			displayed.GetHashCode() == candidate.GetHashCode();
	}

	internal int GetDisplayedGroupCount(object candidate, int groupIndex, int sourceIndex)
	{
		if ((uint)groupIndex >= (uint)_groupEntries.Count)
			return -1;

		var entry = _groupEntries[groupIndex];
		return entry.SourceIndex == sourceIndex && entry.Group.GetType() == candidate.GetType() ? entry.ItemCount : -1;
	}

	internal static bool IsSameGroup(object? displayed, object candidate) =>
		ReferenceEquals(displayed, candidate) ||
		(candidate.GetType().IsValueType && displayed?.GetType() == candidate.GetType() && Equals(displayed, candidate));

	ItemTemplateContext2? CreateHeaderContext(object group) =>
		_groupHeaderTemplate is not null
			? new(_groupHeaderTemplate, group, _container, null, null, null, isHeader: true, isFooter: false, mauiContext: _mauiContext)
			: null;

	ItemTemplateContext2? CreateFooterContext(object group) =>
		_groupFooterTemplate is not null
			? new(_groupFooterTemplate, group, _container, null, null, null, isHeader: false, isFooter: true, mauiContext: _mauiContext)
			: null;

	void UpdateGroupSubscriptions(Dictionary<object, int> currentGroups)
	{
		foreach (var (group, subscription) in _groupSubscriptions)
		{
			if (!currentGroups.ContainsKey(group))
			{
				subscription.Proxy.Unsubscribe();
				_groupSubscriptions.Remove(group);
			}
		}

		foreach (var (group, occurrences) in currentGroups)
		{
			SubscribeToGroup(group, occurrences);
		}
	}

	void SubscribeToGroup(object group, int occurrences)
	{
		if (group is not INotifyCollectionChanged incc || (!ObservesChanges && group is IList))
			return;

		if (_groupSubscriptions.TryGetValue(group, out var subscription))
		{
			if (subscription.Occurrences != occurrences)
				_groupSubscriptions[group] = (subscription.Proxy, subscription.Handler, occurrences);
		}
		else
		{
			var handler = ObservesChanges ? CreateGroupItemsChangedHandler(group) : TrackDeferredGroupChanges(group);
			var proxy = new WeakNotifyCollectionChangedProxy(incc, handler);
			_groupSubscriptions[group] = (proxy, handler, occurrences);
		}
	}

	NotifyCollectionChangedEventHandler TrackDeferredGroupChanges(object group)
	{
		// The no-observer projection stays static. Remember which deferred groups need to be read again on opt-in.
		var changedGroups = _changedDeferredGroups ??= new(ReferenceEqualityComparer.Instance);
		return (_, _) =>
		{
			lock (changedGroups)
				changedGroups.Add(group);
		};
	}

	bool HasDeferredGroupChanged(object group)
	{
		if (HasQueuedDeferredChanges(group))
			return true;

		if (_changedDeferredGroups is not { } changedGroups)
			return false;

		lock (changedGroups)
			return changedGroups.Contains(group);
	}

	bool HasQueuedDeferredChanges(object group)
	{
		lock (_groupsProxy)
			return _queuedDeferredChanges?.ContainsKey(group) == true;
	}

	NotifyCollectionChangedEventHandler CreateGroupItemsChangedHandler(object group) =>
		(s, e) =>
		{
			if (_container.TryGetTarget(out var container))
			{
				var dispatcher = container.Dispatcher;
				var canUpdateProjectedRows = CanUpdateProjectedRows(group);
				var deferredChangePending = HasQueuedDeferredChanges(group);
				var outerChangePending = Volatile.Read(ref _queuedOuterChanges) != 0;
				if (!dispatcher.IsDispatchRequired && !deferredChangePending && !outerChangePending)
				{
					OnGroupItemsChanged(group, e, updateProjectedRows: canUpdateProjectedRows);
					return;
				}

				// Queue list edits too so a UI-thread add cannot overtake a worker-thread reset.
				if (canUpdateProjectedRows || deferredChangePending || outerChangePending ||
					(group is IList && ShouldPreserveDeferredRows()))
				{
					var (version, changeId) = UpdateQueuedDeferredChanges(group, 1);
					var dispatched = false;
					try
					{
						var canApply = CanApplyGroupItemsChange(e, updateProjectedRows: true, group);
						var captured = group is IList && canApply ? default :
							DeferredItemsSnapshot.CaptureChange((IEnumerable)group,
								canApply ? e : new(NotifyCollectionChangedAction.Reset));
						if (captured.Inserted is { } inserted)
							e = WithProjectedRows(e, inserted);
						dispatched = dispatcher.Dispatch(() =>
						{
							try
							{
								if (IsCurrentGroupChange(group, version))
									OnGroupItemsChanged(group, e, rowsCaptured: true,
										replacement: captured.Replacement, updateProjectedRows: true, changeId: changeId);
							}
							finally
							{
								UpdateQueuedDeferredChanges(group, -1, onlyWhileActive: true);
							}
						});
					}
					finally
					{
						if (!dispatched)
							UpdateQueuedDeferredChanges(group, -1, onlyWhileActive: true);
					}
				}
				else
					dispatcher.Dispatch(() => OnGroupItemsChanged(group, e));
			}
		};

	(int Version, long ChangeId) UpdateQueuedDeferredChanges(object group, int delta, bool onlyWhileActive = false)
	{
		lock (_groupsProxy)
		{
			if (onlyWhileActive && _isCleanedUp)
				return default;

			var changes = _queuedDeferredChanges ??= new(ReferenceEqualityComparer.Instance);
			changes.TryGetValue(group, out var pending);
			var lastChange = delta > 0 ? ++_nextGroupChange : pending.LastChange;
			if (pending.Count + delta > 0)
				changes[group] = (pending.Count + delta, pending.Version, lastChange);
			else
				changes.Remove(group);
			return (pending.Version, lastChange);
		}
	}

	bool IsCurrentGroupChange(object group, int version)
	{
		lock (_groupsProxy)
			return _queuedDeferredChanges?.TryGetValue(group, out var pending) == true && pending.Version == version;
	}

	void InvalidateQueuedGroupChanges(object group)
	{
		lock (_groupsProxy)
		{
			if (_queuedDeferredChanges?.TryGetValue(group, out var pending) == true)
				_queuedDeferredChanges[group] = (pending.Count, pending.Version + 1, pending.LastChange);
		}
	}

	long GetLastQueuedGroupChange(object group)
	{
		lock (_groupsProxy)
			return _queuedDeferredChanges?.TryGetValue(group, out var pending) == true ? pending.LastChange : 0;
	}

	void UnsubscribeFromAllGroups()
	{
		foreach (var kvp in _groupSubscriptions)
		{
			kvp.Value.Proxy.Unsubscribe();
		}
		_groupSubscriptions.Clear();
	}

	internal bool CanReuseOuterSnapshot(IEnumerable source) =>
		ReferenceEquals(source, _itemsSource) && source is not IList &&
		!_outerSnapshotChanged && Volatile.Read(ref _queuedOuterChanges) == 0 &&
		(source is not ICollection collection || collection.Count == _outerSourceCount);

	internal void TrackTapObservation() => _hasObservedTaps = true;

	static IEnumerable GetDisplayedGroups(List<GroupEntry> entries)
	{
		foreach (var entry in entries)
			yield return entry.Group;
	}

	Dictionary<int, (GroupEntry Entry, object?[] Items)>? CaptureDeferredRows(
		NotifyCollectionChangedEventArgs? change, object? changedGroup,
		List<(NotifyCollectionChangedEventArgs? OuterChange, object? ChangedGroup)>? pendingChanges)
	{
		var preserveAll = ShouldPreserveDeferredRows();
		SelectableItemsView? selection = null;
		if (!preserveAll && (!_hasObservedTaps || _itemTemplate is null || !_container.TryGetTarget(out var container) ||
			(selection = container as SelectableItemsView) is not
				({ SelectionMode: SelectionMode.Single, SelectedItem: not null } or
				 { SelectionMode: SelectionMode.Multiple, SelectedItems.Count: > 0 })))
			return null;

		var selectedItem = selection?.SelectedItem;
		var selectedItems = selection is { SelectionMode: SelectionMode.Multiple }
			? new HashSet<object>(selection.SelectedItems) : null;
		Dictionary<int, (GroupEntry Entry, object?[] Items)>? snapshots = null;
		var rowIndex = 0;
		foreach (var entry in _groupEntries)
		{
			if (_groupHeaderTemplate is not null)
				rowIndex++;

			if ((entry.Group is not IList || (_itemTemplate is null && HasQueuedDeferredChanges(entry.Group))) &&
				!ReferenceEquals(entry.Group, changedGroup) &&
				(entry.Group is not ICollection collection || collection.Count == entry.ItemCount ||
					HasDeferredGroupChanged(entry.Group)) &&
				(preserveAll || HasSelectedRow(selectedItem, selectedItems, rowIndex, entry.ItemCount)))
			{
				var newPosition = MapSourceIndex(entry.SourceIndex, change);
				if (pendingChanges is not null)
				{
					foreach (var (outerChange, group) in pendingChanges)
					{
						if (newPosition < 0 || ReferenceEquals(entry.Group, group))
						{
							newPosition = -1;
							break;
						}

						newPosition = MapSourceIndex(newPosition, outerChange);
					}
				}

				if (newPosition >= 0)
				{
					var snapshot = new object?[entry.ItemCount];
					for (var i = 0; i < snapshot.Length; i++)
						snapshot[i] = Items[rowIndex + i];

					(snapshots ??= new()).Add(newPosition, (entry, snapshot));
				}
			}

			rowIndex += entry.ItemCount;
			if (_groupFooterTemplate is not null)
				rowIndex++;
		}

		return snapshots;
	}

	bool HasSelectedRow(object? selectedItem, HashSet<object>? selectedItems, int firstRow, int count)
	{
		for (var i = 0; i < count; i++)
		{
			if (Items[firstRow + i] is ItemTemplateContext2 { Item: { } item } &&
				(selectedItems?.Contains(item) ?? Equals(selectedItem, item)))
				return true;
		}

		return false;
	}

	static int MapSourceIndex(int index, NotifyCollectionChangedEventArgs? change)
	{
		if (change is null || index < 0)
			return index;

		var oldCount = change.OldItems?.Count ?? 0;
		var newCount = change.NewItems?.Count ?? 0;
		var oldIndex = change.OldStartingIndex;
		var newIndex = change.NewStartingIndex;
		if (change.Action == NotifyCollectionChangedAction.Reset ||
			(oldCount > 0 && oldIndex < 0) || (newCount > 0 && newIndex < 0))
			return -1;

		// Shift actual source positions, not group ordinals: duplicate group references
		// can materialize distinct rows, and non-group entries can be skipped.
		if (oldCount > 0 && index >= oldIndex)
		{
			if (index - oldIndex < oldCount)
				return change.Action == NotifyCollectionChangedAction.Move ? newIndex + index - oldIndex : -1;

			index -= oldCount;
		}

		return newCount > 0 && index >= newIndex ? index + newCount : index;
	}

	Dictionary<int, (GroupEntry Entry, int FirstRow)>? GetShiftedUntemplatedPositions()
	{
		lock (_groupsProxy)
		{
			if (_inactiveSourcePositions is not { } positions)
				return null;

			var shifted = new Dictionary<int, (GroupEntry, int)>();
			var row = 0;
			for (var i = 0; i < positions.Length; i++)
			{
				var entry = _groupEntries[i];
				if (positions[i] >= 0 && entry.Group is not IList)
					shifted.Add(positions[i], (entry, row));
				row += entry.ItemCount;
			}

			return shifted;
		}
	}

	bool ShouldPreserveDeferredRows() =>
		_container.TryGetTarget(out var container) &&
		container is SelectableItemsView { IsItemTapEnabled: true };

	Dictionary<object, int> RebuildFlatList(GroupedItemTemplateCollection2? previousUntemplatedRows = null,
		Dictionary<int, (GroupEntry Entry, object?[] Items)>? previousDeferredRows = null,
		bool reuseOuterSnapshot = false, List<object?>? outerGroups = null,
		Dictionary<object, List<object>>? replacementGroupRows = null, bool reconcileQueuedGroupChanges = false,
		bool reconcilePartialGroupChanges = false)
	{
		var displayedGroups = reuseOuterSnapshot ? _groupEntries :
			previousUntemplatedRows?.CanReuseOuterSnapshot(_itemsSource) == true
				? previousUntemplatedRows._groupEntries : null;
		if (!reuseOuterSnapshot && displayedGroups is not null && _itemsSource is not INotifyCollectionChanged &&
			(_itemsSource is ICollection || displayedGroups.Exists(entry => entry.Group is INotifyCollectionChanged)))
		{
			// A silent outer edit can retire a group even though its child still sends notifications.
			// Keep the cached projection for non-countable sources with no observable children.
			outerGroups = previousUntemplatedRows!.CaptureStableOuterEdit(
				(_itemsSource as ICollection)?.Count ?? previousUntemplatedRows._outerSourceCount);
			if (outerGroups is not null)
				displayedGroups = null;
		}
		if (displayedGroups is null)
			_outerSnapshotChanged = false;
		Items.Clear();
		_groupEntries = new();
		_materializedReferenceGroups = null;
		_materializedValueGroups = null;
		var referenceOccurrences = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
		Dictionary<object, int>? valueOccurrences = null;
		var previousRow = 0;
		var sourceIndex = -1;
		var shiftedPositions = previousUntemplatedRows?.GetShiftedUntemplatedPositions();

		// A child-only change or observer switch must not regenerate displayed deferred outer groups.
		var groups = displayedGroups is not null ? GetDisplayedGroups(displayedGroups) : outerGroups ?? _itemsSource;
		foreach (var candidate in groups)
		{
			sourceIndex++;
			if (candidate is string || candidate is not IEnumerable itemsList)
				continue;

			var groupIndex = _groupEntries.Count;
			if (displayedGroups is not null)
				sourceIndex = displayedGroups[groupIndex].SourceIndex;
			var group = candidate;
			object?[]? retainedRows = null;
			long retainedChange = 0;
			if (previousDeferredRows is not null && previousDeferredRows.TryGetValue(sourceIndex, out var snapshot) &&
				IsSameGroup(snapshot.Entry.Group, candidate))
			{
				retainedRows = snapshot.Items;
				retainedChange = snapshot.Entry.LastIncludedChange;
				// A retained snapshot can still have notifications queued against its original box.
				if (candidate is ValueType and INotifyCollectionChanged)
					group = snapshot.Entry.Group;
			}

			GroupEntry? previousGroup = null;
			var firstPreviousRow = previousRow;
			if (shiftedPositions is not null)
			{
				if (shiftedPositions.TryGetValue(sourceIndex, out var previous))
					(previousGroup, firstPreviousRow) = previous;
			}
			else if (previousUntemplatedRows is not null && groupIndex < previousUntemplatedRows._groupEntries.Count)
			{
				previousGroup = previousUntemplatedRows._groupEntries[groupIndex];
				previousRow += previousGroup.ItemCount;
			}

			// Reuse displayed rows unless a notification or count change makes the snapshot stale on opt-in.
			var reusePreviousRows = previousGroup is not null && itemsList is not IList &&
				IsSameGroup(previousGroup.Group, group) &&
				(!ObservesChanges || ((itemsList is not ICollection collection || collection.Count == previousGroup.ItemCount) &&
					!previousUntemplatedRows!.HasDeferredGroupChanged(previousGroup.Group)));
			if (reusePreviousRows && group is ValueType and INotifyCollectionChanged)
				group = previousGroup!.Group;

			int occurrence;
			if (group.GetType().IsValueType)
			{
				valueOccurrences ??= new();
				valueOccurrences.TryGetValue(group, out occurrence);
				valueOccurrences[group] = occurrence + 1;
				// A boxed observable group still needs a subscription keyed by its reference.
				if (group is INotifyCollectionChanged)
				{
					referenceOccurrences.TryGetValue(group, out var referenceCount);
					referenceOccurrences[group] = referenceCount + 1;
				}
			}
			else
			{
				referenceOccurrences.TryGetValue(group, out occurrence);
				referenceOccurrences[group] = occurrence + 1;
			}

			var groupEntry = new GroupEntry(group, occurrence, sourceIndex);
			_groupEntries.Add(groupEntry);

			if (itemsList is not ICollection)
			{
				var materializedGroups = group.GetType().IsValueType
					? _materializedValueGroups ??= new()
					: _materializedReferenceGroups ??= new(ReferenceEqualityComparer.Instance);
				materializedGroups.TryAdd(group, groupEntry);
			}

			var header = CreateHeaderContext(group);
			if (header is not null)
			{
				Items.Add(header);
			}

			// A deferred group may generate new instances each time. The observer switch must not
			// replace displayed rows; refresh notifying groups on opt-in only if their snapshot is no longer current.
			if (retainedRows is not null)
			{
				groupEntry.LastIncludedChange = retainedChange;
				groupEntry.ItemCount = retainedRows.Length;
				foreach (var row in retainedRows)
				{
					if (_itemTemplate is not null && row is ItemTemplateContext2 context)
						context.GroupEntry = groupEntry;
					Items.Add(row);
				}
			}
			else if (reusePreviousRows)
			{
				if (!ObservesChanges && previousUntemplatedRows!.HasDeferredGroupChanged(previousGroup!.Group))
					(_changedDeferredGroups ??= new(ReferenceEqualityComparer.Instance)).Add(group);

				groupEntry.ItemCount = previousGroup!.ItemCount;
				for (int i = 0; i < groupEntry.ItemCount; i++)
					Items.Add(previousUntemplatedRows![firstPreviousRow + i]);
			}
			else
			{
				var rows = itemsList;
				if (replacementGroupRows is not null && replacementGroupRows.TryGetValue(group, out var replacement))
					rows = replacement;
				else if (reconcileQueuedGroupChanges && group is INotifyCollectionChanged)
				{
					// The live read includes child edits whose dispatcher callbacks haven't run yet.
					InvalidateQueuedGroupChanges(group);
				}
				else if (reconcilePartialGroupChanges && group is INotifyCollectionChanged)
				{
					// Other occurrences can still have retained rows that need these callbacks.
					groupEntry.LastIncludedChange = GetLastQueuedGroupChange(group);
					_lastReconciledGroupChange = Math.Max(_lastReconciledGroupChange, groupEntry.LastIncludedChange);
				}
				foreach (var item in rows)
				{
					Items.Add(CreateItemRow(item, groupEntry));
					groupEntry.ItemCount++;
				}
			}

			var footer = CreateFooterContext(group);
			if (footer is not null)
			{
				Items.Add(footer);
			}
		}

		if (!reuseOuterSnapshot)
			_outerSourceCount = displayedGroups is null ? sourceIndex + 1 : previousUntemplatedRows!._outerSourceCount;

		return referenceOccurrences;
	}

	List<object?>? CaptureStableOuterEdit(int capacity)
	{
		var current = new List<object?>(capacity);
		var groupIndex = 0;
		var matchesDisplayed = true;
		foreach (var candidate in _itemsSource)
		{
			if (candidate is IEnumerable and not string)
			{
				matchesDisplayed &= groupIndex < _groupEntries.Count &&
					_groupEntries[groupIndex].SourceIndex == current.Count &&
					IsSameGroup(_groupEntries[groupIndex].Group, candidate);
				groupIndex++;
			}
			current.Add(candidate);
		}

		if (matchesDisplayed && groupIndex == _groupEntries.Count)
			return null;

		// The outer source can project fresh groups on each enumeration. Only
		// replace displayed groups when a repeat read confirms a stable edit.
		var index = 0;
		foreach (var candidate in _itemsSource)
		{
			if (index >= current.Count)
				return null;
			var previous = current[index++];
			if (candidate is IEnumerable and not string ? !IsSameGroup(previous, candidate) : previous is IEnumerable and not string)
				return null;
		}

		return index == current.Count ? current : null;
	}

	Dictionary<int, (GroupEntry Entry, object?[] Items)> RemapDeferredRows(
		Dictionary<int, (GroupEntry Entry, object?[] Items)> deferredRows, List<object?> outerGroups)
	{
		var positions = new Dictionary<object, Queue<int>>(ItemIdentityComparer.Instance);
		for (var i = 0; i < outerGroups.Count; i++)
		{
			if (outerGroups[i] is not IEnumerable group || group is IList or string)
				continue;

			if (!positions.TryGetValue(group, out var groupPositions))
				positions[group] = groupPositions = new();
			groupPositions.Enqueue(i);
		}

		// Track occurrences even for groups whose rows were not retained.
		var remapped = new Dictionary<int, (GroupEntry Entry, object?[] Items)>(deferredRows.Count);
		foreach (var entry in _groupEntries)
		{
			if (positions.TryGetValue(entry.Group, out var groupPositions) && groupPositions.TryDequeue(out var position) &&
				deferredRows.TryGetValue(entry.SourceIndex, out var snapshot))
				remapped.Add(position, snapshot);
		}
		return remapped;
	}

	void OnGroupsChanged(object? sender, NotifyCollectionChangedEventArgs args)
	{
		if (!ObservesChanges && _itemTemplate is null)
		{
			lock (_groupsProxy)
			{
				// Track only the surviving positions, not the history of edits while the projection is static.
				var previous = _inactiveSourcePositions;
				var positions = _inactiveSourcePositions ??= new int[_groupEntries.Count];
				for (var i = 0; i < positions.Length; i++)
					positions[i] = MapSourceIndex(previous is null ? _groupEntries[i].SourceIndex : previous[i], args);
				_outerSnapshotChanged = true;
			}
			return;
		}

		_outerSnapshotChanged = true;
		if (ObservesChanges && _container.TryGetTarget(out var container))
		{
			var dispatcher = container.Dispatcher;
			if (Volatile.Read(ref _queuedOuterChanges) != 0 ||
				(dispatcher.IsDispatchRequired && ShouldPreserveDeferredRows()))
			{
				DispatchGroupsChanged(dispatcher, args);
			}
			else
				dispatcher.DispatchIfRequired((Collection: this, Args: args), static state => state.Collection.Reset(state.Args));
		}
	}

	void DispatchGroupsChanged(IDispatcher dispatcher, NotifyCollectionChangedEventArgs args)
	{
		// The change indices describe this notification, not a later enumeration of the outer source.
		var groups = new List<object?>();
		foreach (var group in _itemsSource)
			groups.Add(group);
		Interlocked.Increment(ref _queuedOuterChanges);
		var dispatched = false;
		try
		{
			dispatched = dispatcher.Dispatch(() =>
			{
				try
				{
					Reset(args, outerGroups: groups);
				}
				finally
				{
					Interlocked.Decrement(ref _queuedOuterChanges);
				}
			});
		}
		finally
		{
			if (!dispatched)
				Interlocked.Decrement(ref _queuedOuterChanges);
		}
	}

	internal int FindGroupHeaderIndex(int? groupIndex, object? group) =>
		_groupHeaderTemplate is null ? -1 : FindItemIndex(groupIndex, null, group, null);

	internal int FindItemIndex(int? groupIndex, int? itemIndex, object? group, object? item)
	{
		int start = 0;
		int headerCount = _groupHeaderTemplate is null ? 0 : 1;
		int footerCount = _groupFooterTemplate is null ? 0 : 1;
		foreach (var entry in _groupEntries)
		{
			int itemStart = start + headerCount;
			int itemEnd = itemStart + entry.ItemCount;
			if (groupIndex is int index ? index == entry.SourceIndex : Equals(entry.Group, group))
			{
				if (itemIndex is int position)
					return (uint)position < (uint)entry.ItemCount ? itemStart + position : -1;

				if (item is null)
					return headerCount != 0 || entry.ItemCount > 0 ? start : -1;

				for (int i = itemStart; i < itemEnd; i++)
				{
					var row = Items[i];
					if (Equals(_itemTemplate is not null && row is ItemTemplateContext2 context ? context.Item : row, item))
						return i;
				}

				return -1;
			}

			start = itemEnd + footerCount;
		}

		return -1;
	}

	void OnGroupItemsChanged(object group, NotifyCollectionChangedEventArgs e, bool rowsCaptured = false,
		List<object>? replacement = null, bool updateProjectedRows = false, long changeId = 0)
	{
		if (!_groupSubscriptions.TryGetValue(group, out var subscription))
			return;

		if (changeId != 0 && changeId <= _lastReconciledGroupChange)
		{
			var hasUnappliedOccurrence = false;
			foreach (var entry in _groupEntries)
			{
				if (ReferenceEquals(entry.Group, group) && changeId > entry.LastIncludedChange)
				{
					hasUnappliedOccurrence = true;
					break;
				}
			}
			if (!hasUnappliedOccurrence)
				return;
		}

		if (_updatingGroupItems && replacement is null && group is not IList && updateProjectedRows &&
			CanApplyGroupItemsChange(e, updateProjectedRows, group) &&
			(rowsCaptured || TryCaptureProjectedRows((IEnumerable)group, ref e)))
		{
			// Finish the current edit across all occurrences before applying the nested indices.
			(_pendingIndexedGroupChanges ??= new()).Add((group, e, changeId));
			if (!_resetAfterGroupUpdate)
				_pendingGroupChanges = new();
			_resetAfterGroupUpdate = true;
			return;
		}

		if (_updatingGroupItems || replacement is not null ||
			(!CanApplyGroupItemsChange(e, updateProjectedRows, group) && !TryResolveTemplatedAppend(group, ref e) &&
				!TryResolveTemplatedFirstRemoval(group, ref e) && !TryResolveTemplatedFirstReplacement(group, ref e)) ||
			(group is not IList && !updateProjectedRows))
		{
			Reset(changedGroup: group, replacement: replacement);
			return;
		}

		_updatingGroupItems = true;
		bool resetAfterUpdate;
		List<(NotifyCollectionChangedEventArgs? OuterChange, object? ChangedGroup)>? pendingChanges;
		List<object?>? outerGroups;
		Dictionary<object, List<object>>? replacementGroupRows;
		try
		{
			if (group is not IList && (!CanApplyDeferredGroupChange(group, e, changeId) ||
				(!rowsCaptured && !TryCaptureProjectedRows((IEnumerable)group, ref e))))
				Reset(changedGroup: group);
			else if (IsUnequalReplacement(e))
				UpdateGroupedRows(() =>
				{
					try
					{
						_suppressNotifications = true;
						ApplyGroupItemsChange(group, subscription.Occurrences, e, changeId);
					}
					finally
					{
						_suppressNotifications = false;
					}
					OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
				});
			else if (e.Action == NotifyCollectionChangedAction.Move)
				UpdateGroupedRows(() => ApplyGroupItemsChange(group, subscription.Occurrences, e, changeId));
			else
				ApplyIndexedGroupItemsChange(group, subscription.Occurrences, e, changeId);

			ApplyPendingIndexedGroupChanges();
		}
		finally
		{
			_updatingGroupItems = false;
			_pendingIndexedGroupChanges = null;
			resetAfterUpdate = _resetAfterGroupUpdate;
			_resetAfterGroupUpdate = false;
			pendingChanges = _pendingGroupChanges;
			_pendingGroupChanges = null;
			outerGroups = _pendingOuterGroups;
			_pendingOuterGroups = null;
			replacementGroupRows = _pendingGroupRows;
			_pendingGroupRows = null;
		}

		if (resetAfterUpdate)
			Reset(pendingChanges: pendingChanges, outerGroups: outerGroups, replacementGroupRows: replacementGroupRows);
	}

	void ApplyPendingIndexedGroupChanges()
	{
		if (_pendingIndexedGroupChanges is not { } changes)
			return;

		for (var i = 0; i < changes.Count; i++)
		{
			if (_isCleanedUp)
				return;
			var (group, change, changeId) = changes[i];
			if (!CanRetainUpdatedOccurrences(group))
				continue;

			if (CanApplyDeferredGroupChange(group, change, changeId))
				ApplyIndexedGroupItemsChange(group, _groupSubscriptions[group].Occurrences, change, changeId);
			else
				Reset(changedGroup: group);
		}
	}

	void ApplyIndexedGroupItemsChange(object group, int occurrences, NotifyCollectionChangedEventArgs change, long changeId)
	{
		if (_itemTemplate is null && change.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace &&
			_container.TryGetTarget(out var container) && container is CollectionView
			{
				SelectionMode: SelectionMode.Single or SelectionMode.Multiple,
				Handler: CollectionViewHandler2 { PlatformView.IsLoaded: false } handler
			})
		{
			var edit = (group, occurrences, change, changeId);
			handler.UpdateGroupedRows(this, () => ApplyGroupItemsChange(edit.group, edit.occurrences, edit.change, edit.changeId));
		}
		else
		{
			ApplyGroupItemsChange(group, occurrences, change, changeId);
		}
	}

	bool CanRetainUpdatedOccurrences(object group)
	{
		if (group is IList || _pendingGroupChanges is null)
			return false;

		foreach (var (outerChange, changedGroup) in _pendingGroupChanges)
		{
			if (outerChange?.Action == NotifyCollectionChangedAction.Reset || ReferenceEquals(changedGroup, group))
				return false;
		}

		return true;
	}

	bool TryResolveTemplatedAppend(object group, ref NotifyCollectionChangedEventArgs change)
	{
		// Preserve the legacy scoped append for templated IList groups without guessing other edits.
		if (_itemTemplate is null || group is not IList list ||
			change.Action != NotifyCollectionChangedAction.Add || change.NewItems is not { Count: > 0 } added)
			return false;

		int index = list.Count - added.Count;
		if (index < 0)
			return false;

		foreach (var entry in _groupEntries)
		{
			if (ReferenceEquals(entry.Group, group) && entry.ItemCount != index)
				return false;
		}

		for (int i = 0; i < added.Count; i++)
		{
			var item = added[i];
			var tail = list[index + i];
			if (!HasSameItemIdentity(item, tail))
				return false;
		}

		change = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, added, index);
		return true;
	}

	bool TryResolveTemplatedFirstRemoval(object group, ref NotifyCollectionChangedEventArgs change)
	{
		if (_itemTemplate is null || group is not IList list ||
			change.Action != NotifyCollectionChangedAction.Remove || change.OldItems is not { Count: > 0 } removed)
			return false;

		// The legacy no-tap fallback removes the verified prefix; tap tracking needs an unambiguous occurrence.
		if (ShouldPreserveDeferredRows() && list.Count > 0 && HasSameItemIdentity(removed[0], list[0]))
			return false;

		int firstRow = 0;
		foreach (var entry in _groupEntries)
		{
			if (_groupHeaderTemplate is not null)
				firstRow++;

			if (ReferenceEquals(entry.Group, group))
			{
				if (entry.ItemCount - removed.Count != list.Count)
					return false;

				for (int i = 0; i < entry.ItemCount; i++)
				{
					var expected = i < removed.Count ? removed[i] : list[i - removed.Count];
					if (Items[firstRow + i] is not ItemTemplateContext2 row || !HasSameItemIdentity(expected, row.Item))
						return false;
				}
			}

			firstRow += entry.ItemCount + (_groupFooterTemplate is null ? 0 : 1);
		}

		change = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, 0);
		return true;
	}

	static bool HasSameItemIdentity(object? item, object? other) =>
		ReferenceEquals(item, other) || (item is ValueType && Equals(item, other));

	bool TryResolveTemplatedFirstReplacement(object group, ref NotifyCollectionChangedEventArgs change)
	{
		if (_itemTemplate is null || group is not IList list ||
			change.Action != NotifyCollectionChangedAction.Replace || change.OldItems is not { Count: > 0 } removed ||
			change.NewItems is not { } added || added.Count != removed.Count || added.Count > list.Count)
			return false;

		var firstRow = 0;
		foreach (var entry in _groupEntries)
		{
			if (_groupHeaderTemplate is not null)
				firstRow++;

			if (ReferenceEquals(entry.Group, group))
			{
				if (entry.ItemCount != list.Count)
					return false;

				for (var i = 0; i < list.Count; i++)
				{
					var item = list[i];
					var expected = i < removed.Count ? removed[i] : item;
					if (Items[firstRow + i] is not ItemTemplateContext2 row || !HasSameItemIdentity(expected, row.Item) ||
						(i < added.Count && !HasSameItemIdentity(added[i], item)))
						return false;
				}
			}

			firstRow += entry.ItemCount + (_groupFooterTemplate is null ? 0 : 1);
		}

		var prefixChanged = false;
		for (var i = 0; i < added.Count; i++)
			prefixChanged |= !HasSameItemIdentity(removed[i], added[i]);
		// Tap tracking cannot identify the refreshed occurrence if the same sequence appears elsewhere.
		if (!prefixChanged && ShouldPreserveDeferredRows() && HasRepeatedPrefix(list, added))
			return false;

		change = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, added, removed, 0);
		return true;
	}

	static bool HasRepeatedPrefix(IList list, IList prefix)
	{
		if (list.Count <= prefix.Count)
			return false;

		// Keep the longest matching prefix on a mismatch instead of restarting at each row.
		Span<int> borders = prefix.Count <= 64 ? stackalloc int[prefix.Count] : new int[prefix.Count];
		borders[0] = 0;
		for (int i = 1, matched = 0; i < prefix.Count; i++)
		{
			matched = MatchNext(prefix, borders, matched, prefix[i]);
			borders[i] = matched;
		}

		for (int i = 1, matched = 0; i < list.Count; i++)
		{
			matched = MatchNext(prefix, borders, matched, list[i]);
			if (matched == prefix.Count)
				return true;
		}

		return false;

		static int MatchNext(IList prefix, ReadOnlySpan<int> borders, int matched, object? item)
		{
			while (!HasSameItemIdentity(prefix[matched], item))
			{
				if (matched == 0)
					return 0;
				matched = borders[matched - 1];
			}

			return matched + 1;
		}
	}

	// Once observed, indexed edits must not replace selected rows even after tap opt-out.
	bool CanUpdateProjectedRows(object group) =>
		group is not IList &&
		((group is not ICollection && _itemTemplate is null) || ShouldPreserveDeferredRows() ||
		 (_itemTemplate is not null && _hasObservedTaps));

	bool CanApplyDeferredGroupChange(object group, NotifyCollectionChangedEventArgs change, long changeId)
	{
		var oldCount = change.OldItems?.Count ?? 0;
		foreach (var entry in _groupEntries)
		{
			if (!ReferenceEquals(entry.Group, group) || (changeId != 0 && changeId <= entry.LastIncludedChange))
				continue;

			var survivorCount = entry.ItemCount - oldCount;
			if (survivorCount < 0 || (oldCount > 0 && change.OldStartingIndex > survivorCount) ||
				change.NewStartingIndex > survivorCount)
				return false;
		}

		return true;
	}

	static bool TryCaptureProjectedRows(IEnumerable group, ref NotifyCollectionChangedEventArgs change)
	{
		if (change.Action is not (NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Replace))
			return true;

		var projectedItems = new object[change.NewItems!.Count];
		if (!DeferredItemsSnapshot.TryReadRange(group, change.NewStartingIndex, projectedItems))
			return false;

		change = WithProjectedRows(change, projectedItems);
		return true;
	}

	static NotifyCollectionChangedEventArgs WithProjectedRows(NotifyCollectionChangedEventArgs change, object[] projectedItems) =>
		change.Action == NotifyCollectionChangedAction.Add
			? new NotifyCollectionChangedEventArgs(change.Action, projectedItems, change.NewStartingIndex)
			: new NotifyCollectionChangedEventArgs(change.Action, projectedItems, change.OldItems!, change.NewStartingIndex);

	static bool IsUnequalReplacement(NotifyCollectionChangedEventArgs e) =>
		e.Action == NotifyCollectionChangedAction.Replace && e.OldItems!.Count != e.NewItems!.Count;

	bool CanApplyGroupItemsChange(NotifyCollectionChangedEventArgs e, bool updateProjectedRows, object group) => e.Action switch
	{
		NotifyCollectionChangedAction.Add => e.NewStartingIndex >= 0,
		NotifyCollectionChangedAction.Remove => e.OldStartingIndex >= 0,
		NotifyCollectionChangedAction.Replace => e.NewStartingIndex >= 0 && e.NewStartingIndex == e.OldStartingIndex &&
			(!IsUnequalReplacement(e) || (updateProjectedRows && group is not IList)),
		NotifyCollectionChangedAction.Move => e.NewStartingIndex >= 0 && e.OldStartingIndex >= 0 &&
			e.OldItems is { Count: > 0 } moved && (moved.Count == 1 || _itemTemplate is null || updateProjectedRows),
		_ => false
	};

	void ApplyGroupItemsChange(object group, int remainingOccurrences, NotifyCollectionChangedEventArgs e, long changeId)
	{
		int flatIndex = 0;

		foreach (var entry in _groupEntries)
		{
			if (_groupHeaderTemplate is not null)
				flatIndex++;

			if (ReferenceEquals(entry.Group, group) && (changeId == 0 || changeId > entry.LastIncludedChange))
			{
				switch (e.Action)
				{
					case NotifyCollectionChangedAction.Add:
						entry.ItemCount += e.NewItems?.Count ?? 0;
						HandleGroupItemsAdd(e, flatIndex, entry);
						break;
					case NotifyCollectionChangedAction.Remove:
						entry.ItemCount -= e.OldItems?.Count ?? 0;
						HandleGroupItemsRemove(e, flatIndex);
						break;
					case NotifyCollectionChangedAction.Replace:
						if (IsUnequalReplacement(e))
						{
							entry.ItemCount += e.NewItems!.Count - e.OldItems!.Count;
							HandleGroupItemsRemove(e, flatIndex);
							HandleGroupItemsAdd(e, flatIndex, entry);
						}
						else
							HandleGroupItemsReplace(e, flatIndex, entry);
						break;
					case NotifyCollectionChangedAction.Move:
						HandleGroupItemsMove(e, flatIndex, entry);
						break;
				}

				if (--remainingOccurrences == 0 || _isCleanedUp)
					return;

				// A pending reset still needs the captured child change applied to every
				// retained occurrence. The recovery reset replaces further scoped notifications.
				if (_resetAfterGroupUpdate && !CanRetainUpdatedOccurrences(group))
					return;
			}

			flatIndex += entry.ItemCount;
			if (_groupFooterTemplate is not null)
				flatIndex++;
		}
	}

	void HandleGroupItemsAdd(NotifyCollectionChangedEventArgs e, int flatIndex, GroupEntry group)
	{
		if (e.NewItems is null)
			return;

		int insertIndex = flatIndex + e.NewStartingIndex;

		if (insertIndex < 0 || insertIndex > Items.Count)
		{
			Reset();
			return;
		}
		var newItems = new List<object?>(e.NewItems.Count);

		for (int i = 0; i < e.NewItems.Count; i++)
			newItems.Add(CreateItemRow(e.NewItems[i], group));

		if (Items is List<object?> rows)
			rows.InsertRange(insertIndex, newItems);
		else
		{
			for (int i = 0; i < newItems.Count; i++)
				Items.Insert(insertIndex + i, newItems[i]);
		}

		OnCollectionChanged(new NotifyCollectionChangedEventArgs(
			NotifyCollectionChangedAction.Add, newItems, insertIndex));
	}

	internal void ReorderGroupWithRemoveAndInsert(IList group, int oldIndex, int newIndex)
	{
		var item = group[oldIndex];
		int flatStart = GetFlatIndexForGroupItems(group);
		int oldFlatIndex = flatStart + oldIndex;
		var context = flatStart >= 0 && oldFlatIndex < Items.Count ? Items[oldFlatIndex] : null;
		group.RemoveAt(oldIndex);
		int insertIndex = Math.Clamp(newIndex, 0, group.Count);

		// Only the adapter reuses the context; source subscribers still receive Remove and Add.
		var previousReorderedItem = _reorderedItem;
		_reorderedItem = context is not null ? (group, insertIndex, context) : null;
		try
		{
			group.Insert(insertIndex, item);
		}
		finally
		{
			_reorderedItem = previousReorderedItem;
		}
	}

	void HandleGroupItemsRemove(NotifyCollectionChangedEventArgs e, int flatIndex)
	{
		if (e.OldItems is null)
			return;

		int removeIndex = flatIndex + e.OldStartingIndex;
		if (removeIndex < 0 || removeIndex + e.OldItems.Count > Items.Count)
		{
			Reset();
			return;
		}
		var removedItems = new List<object?>(e.OldItems.Count);

		for (int i = 0; i < e.OldItems.Count; i++)
			removedItems.Add(Items[removeIndex + i]);

		if (Items is List<object?> rows)
			rows.RemoveRange(removeIndex, removedItems.Count);
		else
		{
			for (int i = 0; i < removedItems.Count; i++)
				Items.RemoveAt(removeIndex);
		}

		OnCollectionChanged(new NotifyCollectionChangedEventArgs(
			NotifyCollectionChangedAction.Remove, removedItems, removeIndex));
	}

	void HandleGroupItemsReplace(NotifyCollectionChangedEventArgs e, int flatIndex, GroupEntry group)
	{
		if (e.NewItems is null || e.OldItems is null)
			return;

		int replaceIndex = flatIndex + e.NewStartingIndex;
		if (replaceIndex < 0 || replaceIndex + e.NewItems.Count - 1 >= Items.Count)
		{
			Reset();
			return;
		}
		var oldItems = new List<object?>(e.NewItems.Count);
		var newItems = new List<object?>(e.NewItems.Count);

		_suppressNotifications = true;
		for (int i = 0; i < e.NewItems.Count; i++)
		{
			oldItems.Add(Items[replaceIndex + i]);
			var item = e.NewItems[i];
			var newItem = CreateItemRow(item, group);
			newItems.Add(newItem);
			Items[replaceIndex + i] = newItem;
		}
		_suppressNotifications = false;

		OnCollectionChanged(new NotifyCollectionChangedEventArgs(
			NotifyCollectionChangedAction.Replace, newItems, oldItems, replaceIndex));
	}

	void HandleGroupItemsMove(NotifyCollectionChangedEventArgs e, int flatIndex, GroupEntry group)
	{
		if (e.OldItems is null)
			return;

		var count = e.OldItems.Count;
		var lastStart = group.ItemCount - count;
		if (lastStart < 0 || (uint)e.OldStartingIndex > (uint)lastStart || (uint)e.NewStartingIndex > (uint)lastStart)
		{
			Reset();
			return;
		}

		var oldIndex = flatIndex + e.OldStartingIndex;
		var newIndex = flatIndex + e.NewStartingIndex;
		List<object?> movedItems;
		_suppressNotifications = true;
		if (Items is List<object?> rows)
		{
			movedItems = rows.GetRange(oldIndex, count);
			rows.RemoveRange(oldIndex, count);
			rows.InsertRange(newIndex, movedItems);
		}
		else
		{
			movedItems = new(count);
			for (int i = 0; i < count; i++)
			{
				movedItems.Add(Items[oldIndex]);
				Items.RemoveAt(oldIndex);
			}
			for (int i = 0; i < count; i++)
				Items.Insert(newIndex + i, movedItems[i]);
		}
		_suppressNotifications = false;

		// Fire Remove + Add instead of Move.
		// CsWinRT translates CollectionChanged(Move) -> VectorChanged(Reset), which causes
		// ItemsRepeater to discard all realized containers and reset the scroll position.
		// Remove + Add translates to VectorChanged(ItemRemoved) + VectorChanged(ItemInserted),
		// which ItemsRepeater handles by repositioning only the affected containers while
		// preserving the ScrollViewer offset. This matches the flat-list fix in
		// ObservableItemTemplateCollection2.MoveItem.
		OnCollectionChanged(new NotifyCollectionChangedEventArgs(
			NotifyCollectionChangedAction.Remove, movedItems, oldIndex));
		if (_resetAfterGroupUpdate || _isCleanedUp)
			return;

		OnCollectionChanged(new NotifyCollectionChangedEventArgs(
			NotifyCollectionChangedAction.Add, movedItems, newIndex));
	}

	void Reset(NotifyCollectionChangedEventArgs? outerChange = null, object? changedGroup = null,
		List<(NotifyCollectionChangedEventArgs? OuterChange, object? ChangedGroup)>? pendingChanges = null,
		List<object?>? outerGroups = null, List<object>? replacement = null,
		Dictionary<object, List<object>>? replacementGroupRows = null)
	{
		if (_isCleanedUp)
			return;

		if (_updatingGroupItems)
		{
			// A recovery reset with no change information cannot reuse row positions.
			if (outerChange is null && changedGroup is null)
				_pendingGroupChanges = null;
			else if (!_resetAfterGroupUpdate || _pendingGroupChanges is not null)
				(_pendingGroupChanges ??= new()).Add((outerChange, changedGroup));

			if (outerChange is not null || changedGroup is null)
				_pendingOuterGroups = outerGroups;
			if (replacement is not null)
				(_pendingGroupRows ??= new(ReferenceEqualityComparer.Instance))[changedGroup!] = replacement;
			else if (changedGroup is not null)
				_pendingGroupRows?.Remove(changedGroup);
			else if (outerChange is null || outerChange.Action == NotifyCollectionChangedAction.Reset)
				_pendingGroupRows = null;

			_resetAfterGroupUpdate = true;
			return;
		}

		if (replacement is not null)
			(replacementGroupRows ??= new(ReferenceEqualityComparer.Instance))[changedGroup!] = replacement;

		var deferredRows = outerChange is not null || changedGroup is not null || pendingChanges is not null
			? CaptureDeferredRows(outerChange, changedGroup, pendingChanges)
			: null;
		var reconcileQueuedGroupChanges = outerChange?.Action == NotifyCollectionChangedAction.Reset ||
			pendingChanges?.Exists(static change => change.OuterChange?.Action == NotifyCollectionChangedAction.Reset) == true;
		var reconcilePartialGroupChanges = outerChange?.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Replace ||
			pendingChanges?.Exists(static change => change.OuterChange?.Action is
				NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Replace) == true;
		UpdateGroupedRows(() =>
		{
			_suppressNotifications = true;
			var childOnly = outerChange is null &&
				(changedGroup is not null || pendingChanges is not null) &&
				(pendingChanges is null || pendingChanges.TrueForAll(change => change.OuterChange is null && change.ChangedGroup is not null));
			// Leave queued outer edits to their own reset, and retain deferred outer snapshots.
			var outerChangePending = Volatile.Read(ref _queuedOuterChanges) != 0;
			var reuseOuterSnapshot = childOnly && (outerChangePending ||
				(_itemsSource is not IList && ShouldPreserveDeferredRows() &&
				 (_itemsSource is not ICollection collection || collection.Count == _outerSourceCount)));
			if (reuseOuterSnapshot && !outerChangePending &&
				(_itemsSource is ICollection || _itemsSource is not INotifyCollectionChanged))
			{
				outerGroups = CaptureStableOuterEdit((_itemsSource as ICollection)?.Count ?? _outerSourceCount);
				reuseOuterSnapshot = outerGroups is null;
				if (_itemsSource is not ICollection && outerGroups is not null && deferredRows is not null)
					deferredRows = RemapDeferredRows(deferredRows, outerGroups);
			}
			var currentGroups = RebuildFlatList(previousDeferredRows: deferredRows,
				reuseOuterSnapshot: reuseOuterSnapshot,
				outerGroups: outerGroups, replacementGroupRows: replacementGroupRows,
				reconcileQueuedGroupChanges: reconcileQueuedGroupChanges, reconcilePartialGroupChanges: reconcilePartialGroupChanges);
			_suppressNotifications = false;

			UpdateGroupSubscriptions(currentGroups);
			OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
		});
	}

	void UpdateGroupedRows(Action notifyChange)
	{
		// A rebuild clears the native selection of templated and untemplated rows alike; the handler restores it.
		if (_container.TryGetTarget(out var container) &&
			container is CollectionView { Handler: CollectionViewHandler2 handler })
		{
			handler.UpdateGroupedRows(this, notifyChange);
		}
		else
		{
			notifyChange();
		}
	}

	/// <summary>
	/// Unsubscribes from all group and top-level collection changed events.
	/// Must be called when the collection is being replaced or the handler disconnects.
	/// </summary>
	internal void CleanUp()
	{
		lock (_groupsProxy)
			_isCleanedUp = true;
		UnsubscribeFromAllGroups();

		_groupsProxy.Unsubscribe();
	}
}
