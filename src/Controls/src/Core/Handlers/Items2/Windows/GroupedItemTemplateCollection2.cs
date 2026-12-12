using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;

namespace Microsoft.Maui.Controls.Handlers.Items2;
/// <summary>
/// An observable collection that flattens grouped items into a single list with
/// header/footer contexts per group, keeping in sync with the source via INCC.
/// Holds its owner and source event subscriptions weakly so a long-lived group
/// or WinUI projection cannot retain a removed CollectionView.
/// </summary>
internal class GroupedItemTemplateCollection2 : ObservableCollection<ItemTemplateContext2>
{
	readonly IEnumerable _itemsSource;
	readonly DataTemplate _itemTemplate;
	readonly DataTemplate? _groupHeaderTemplate;
	readonly DataTemplate? _groupFooterTemplate;
	readonly WeakReference<BindableObject> _container;
	readonly IMauiContext? _mauiContext;
	// The adapter, not the source, must keep the delegates behind the weak proxies alive.
	readonly Dictionary<object, (WeakNotifyCollectionChangedProxy Proxy, NotifyCollectionChangedEventHandler Handler)> _groupSubscriptions = new();
	readonly WeakNotifyCollectionChangedProxy _groupsProxy = new();
	readonly NotifyCollectionChangedEventHandler _groupsChanged;
	readonly List<(object Group, int SourceIndex, int ItemCount)> _groupRanges = new();
	bool _suppressNotifications;

	~GroupedItemTemplateCollection2() => CleanUp();

	public GroupedItemTemplateCollection2(IEnumerable itemsSource,
		DataTemplate itemTemplate, DataTemplate groupHeaderTemplate, DataTemplate groupFooterTemplate,
		BindableObject container, IMauiContext? mauiContext = null)
	{
		_itemsSource = itemsSource;
		_itemTemplate = itemTemplate;
		_groupHeaderTemplate = groupHeaderTemplate;
		_groupFooterTemplate = groupFooterTemplate;
		_container = new(container);
		_mauiContext = mauiContext;
		_groupsChanged = OnGroupsChanged;

		RebuildFlatList();
		SubscribeToGroups(_itemsSource);

		if (_itemsSource is INotifyCollectionChanged incc)
		{
			_groupsProxy.Subscribe(incc, _groupsChanged);
		}
	}

	protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
	{
		if (!_suppressNotifications)
		{
			base.OnCollectionChanged(e);
		}
	}

	ItemTemplateContext2 CreateItemContext(object item) =>
		new(_itemTemplate, item, _container, mauiContext: _mauiContext);

	ItemTemplateContext2? CreateHeaderContext(object group) =>
		_groupHeaderTemplate is not null
			? new(_groupHeaderTemplate, group, _container, null, null, null, isHeader: true, isFooter: false, mauiContext: _mauiContext)
			: null;

	ItemTemplateContext2? CreateFooterContext(object group) =>
		_groupFooterTemplate is not null
			? new(_groupFooterTemplate, group, _container, null, null, null, isHeader: false, isFooter: true, mauiContext: _mauiContext)
			: null;

	void SubscribeToGroups(IEnumerable? groups)
	{
		if (groups is null)
			return;

		foreach (var group in groups)
		{
			SubscribeToGroup(group);
		}
	}

	void SubscribeToGroup(object group)
	{
		if (group is INotifyCollectionChanged incc && !_groupSubscriptions.ContainsKey(group))
		{
			var handler = CreateGroupItemsChangedHandler(group);
			var proxy = new WeakNotifyCollectionChangedProxy(incc, handler);
			_groupSubscriptions[group] = (proxy, handler);
		}
	}

	NotifyCollectionChangedEventHandler CreateGroupItemsChangedHandler(object group) =>
		(s, e) =>
		{
			if (_container.TryGetTarget(out var container))
			{
				container.Dispatcher.DispatchIfRequired(() => OnGroupItemsChanged(group, e));
			}
		};

	void UnsubscribeFromGroups(IEnumerable? groups)
	{
		if (groups is null)
			return;

		foreach (var group in groups)
		{
			UnsubscribeFromGroup(group);
		}
	}

	void UnsubscribeFromGroup(object group)
	{
		if (_groupSubscriptions.TryGetValue(group, out var subscription))
		{
			subscription.Proxy.Unsubscribe();
			_groupSubscriptions.Remove(group);
		}
	}

	void UnsubscribeFromAllGroups()
	{
		foreach (var kvp in _groupSubscriptions)
		{
			kvp.Value.Proxy.Unsubscribe();
		}
		_groupSubscriptions.Clear();
	}

	void RebuildFlatList()
	{
		Items.Clear();
		_groupRanges.Clear();

		int sourceIndex = -1;
		foreach (var group in _itemsSource)
		{
			sourceIndex++;
			if (group is string || group is not IEnumerable itemsList)
				continue;

			var header = CreateHeaderContext(group);
			if (header is not null)
			{
				Items.Add(header);
			}

			int itemStart = Items.Count;
			foreach (var item in itemsList)
			{
				Items.Add(CreateItemContext(item));
			}
			_groupRanges.Add((group, sourceIndex, Items.Count - itemStart));

			var footer = CreateFooterContext(group);
			if (footer is not null)
			{
				Items.Add(footer);
			}
		}
	}

	void OnGroupsChanged(object? sender, NotifyCollectionChangedEventArgs args)
	{
		if (_container.TryGetTarget(out var container))
		{
			container.Dispatcher.DispatchIfRequired(() => OnGroupsCollectionChanged(args));
		}
	}

	void OnGroupsCollectionChanged(NotifyCollectionChangedEventArgs args)
	{
		switch (args.Action)
		{
			case NotifyCollectionChangedAction.Add:
				SubscribeToGroups(args.NewItems);
				ResetWithoutResubscribe();
				break;
			case NotifyCollectionChangedAction.Move:
				ResetWithoutResubscribe();
				break;
			case NotifyCollectionChangedAction.Remove:
				if (args.OldItems is not null)
				{
					UnsubscribeFromGroups(args.OldItems);
					ResetWithoutResubscribe();
				}
				break;

			case NotifyCollectionChangedAction.Replace:
			case NotifyCollectionChangedAction.Reset:
				Reset();
				break;
		}
	}

	/// <summary>
	/// Gets the flat index for the first item in a group by iterating through the source collection.
	/// Returns the index after the group header (if present), pointing to where group items start.
	/// </summary>
	int GetFlatIndexForGroupItems(object targetGroup, out int rangeIndex)
	{
		int flatIndex = 0;
		for (rangeIndex = 0; rangeIndex < _groupRanges.Count; rangeIndex++)
		{
			var range = _groupRanges[rangeIndex];
			if (ReferenceEquals(range.Group, targetGroup))
			{
				return _groupHeaderTemplate is not null ? flatIndex + 1 : flatIndex;
			}

			flatIndex += range.ItemCount + GroupDecorationCount;
		}

		return -1;
	}

	int GroupDecorationCount => (_groupHeaderTemplate is null ? 0 : 1) + (_groupFooterTemplate is null ? 0 : 1);

	internal int FindGroupHeaderIndex(int? groupIndex, object? group) =>
		_groupHeaderTemplate is null ? -1 : FindItemIndex(groupIndex, null, group, null);

	internal int FindItemIndex(int? groupIndex, int? itemIndex, object? group, object? item)
	{
		int start = 0;
		foreach (var range in _groupRanges)
		{
			if (groupIndex is int index ? index == range.SourceIndex : Equals(range.Group, group))
			{
				int itemStart = start + (_groupHeaderTemplate is null ? 0 : 1);
				if (itemIndex is int position)
					return (uint)position < (uint)range.ItemCount ? itemStart + position : -1;

				if (item is null)
					return _groupHeaderTemplate is not null || range.ItemCount > 0 ? start : -1;

				for (int i = itemStart; i < itemStart + range.ItemCount; i++)
					if (Equals(Items[i].Item, item))
						return i;

				return -1;
			}

			start += range.ItemCount + GroupDecorationCount;
		}

		return -1;
	}

	void OnGroupItemsChanged(object group, NotifyCollectionChangedEventArgs e)
	{
		int flatIndex = GetFlatIndexForGroupItems(group, out int rangeIndex);
		if (flatIndex == -1)
			return;

		// For incremental updates (Add/Remove/Replace/Move), we need IList for indexed access.
		// For IEnumerable-only groups, fall back to a full Reset.
		if (group is not IList groupList)
		{
			ResetWithoutResubscribe();
			return;
		}

		switch (e.Action)
		{
			case NotifyCollectionChangedAction.Add:
				HandleGroupItemsAdd(e, flatIndex, groupList, rangeIndex);
				break;

			case NotifyCollectionChangedAction.Remove:
				HandleGroupItemsRemove(e, flatIndex, rangeIndex);
				break;

			case NotifyCollectionChangedAction.Replace:
				HandleGroupItemsReplace(e, flatIndex);
				break;

			case NotifyCollectionChangedAction.Move:
				HandleGroupItemsMove(e, flatIndex);
				break;

			case NotifyCollectionChangedAction.Reset:
				ResetWithoutResubscribe();
				break;
		}
	}

	void HandleGroupItemsAdd(NotifyCollectionChangedEventArgs e, int flatIndex, IList groupList, int rangeIndex)
	{
		if (e.NewItems is null)
			return;

		int insertIndex = flatIndex + (e.NewStartingIndex >= 0 ? e.NewStartingIndex : groupList.Count - e.NewItems.Count);

		if (insertIndex < 0 || insertIndex > Items.Count)
		{
			ResetWithoutResubscribe();
			return;
		}
		var newItems = new List<ItemTemplateContext2>(e.NewItems.Count);

		_suppressNotifications = true;
		foreach (var item in e.NewItems)
		{
			var newItem = CreateItemContext(item);
			newItems.Add(newItem);
			Items.Insert(insertIndex++, newItem);
		}
		_suppressNotifications = false;
		UpdateGroupItemCount(rangeIndex, newItems.Count);

		OnCollectionChanged(new NotifyCollectionChangedEventArgs(
			NotifyCollectionChangedAction.Add, newItems, insertIndex - newItems.Count));
	}

	void HandleGroupItemsRemove(NotifyCollectionChangedEventArgs e, int flatIndex, int rangeIndex)
	{
		if (e.OldItems is null)
			return;

		int removeIndex = flatIndex + (e.OldStartingIndex >= 0 ? e.OldStartingIndex : 0);
		if (removeIndex < 0 || removeIndex + e.OldItems.Count > Items.Count)
		{
			ResetWithoutResubscribe();
			return;
		}
		var removedItems = new List<ItemTemplateContext2>(e.OldItems.Count);

		_suppressNotifications = true;
		for (int i = 0; i < e.OldItems.Count; i++)
		{
			removedItems.Add(Items[removeIndex]);
			Items.RemoveAt(removeIndex);
		}
		_suppressNotifications = false;
		UpdateGroupItemCount(rangeIndex, -removedItems.Count);

		OnCollectionChanged(new NotifyCollectionChangedEventArgs(
			NotifyCollectionChangedAction.Remove, removedItems, removeIndex));
	}

	void UpdateGroupItemCount(int rangeIndex, int delta)
	{
		var range = _groupRanges[rangeIndex];
		_groupRanges[rangeIndex] = (range.Group, range.SourceIndex, range.ItemCount + delta);
	}

	void HandleGroupItemsReplace(NotifyCollectionChangedEventArgs e, int flatIndex)
	{
		if (e.NewItems is null || e.OldItems is null)
			return;

		int replaceIndex = flatIndex + (e.NewStartingIndex >= 0 ? e.NewStartingIndex : 0);
		if (replaceIndex < 0 || replaceIndex + e.NewItems.Count - 1 >= Items.Count)
		{
			ResetWithoutResubscribe();
			return;
		}
		var oldItems = new List<ItemTemplateContext2>(e.NewItems.Count);
		var newItems = new List<ItemTemplateContext2>(e.NewItems.Count);

		_suppressNotifications = true;
		for (int i = 0; i < e.NewItems.Count; i++)
		{
			oldItems.Add(Items[replaceIndex + i]);
			var item = e.NewItems[i];
			if (item is null)
				continue;

			var newItem = CreateItemContext(e.NewItems[i]!);
			newItems.Add(newItem);
			Items[replaceIndex + i] = newItem;
		}
		_suppressNotifications = false;

		OnCollectionChanged(new NotifyCollectionChangedEventArgs(
			NotifyCollectionChangedAction.Replace, newItems, oldItems, replaceIndex));
	}

	void HandleGroupItemsMove(NotifyCollectionChangedEventArgs e, int flatIndex)
	{
		if (e.OldItems is null)
			return;

		int oldIndex = flatIndex + (e.OldStartingIndex >= 0 ? e.OldStartingIndex : 0);
		int newIndex = flatIndex + (e.NewStartingIndex >= 0 ? e.NewStartingIndex : 0);
		if (oldIndex < 0 || oldIndex >= Items.Count || newIndex < 0 || newIndex > Items.Count)
		{
			ResetWithoutResubscribe();
			return;
		}
		var movedItems = new List<ItemTemplateContext2>(e.OldItems.Count);

		_suppressNotifications = true;
		for (int i = 0; i < e.OldItems.Count; i++)
		{
			var item = Items[oldIndex];
			Items.RemoveAt(oldIndex);
			Items.Insert(newIndex + i, item);
			movedItems.Add(item);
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
		OnCollectionChanged(new NotifyCollectionChangedEventArgs(
			NotifyCollectionChangedAction.Add, movedItems, newIndex));
	}

	void ResetWithoutResubscribe()
	{
		_suppressNotifications = true;
		RebuildFlatList();
		_suppressNotifications = false;

		OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
	}

	/// <summary>
	/// Full reset that also resubscribes to all groups.
	/// Used for Replace and Reset actions where group references may have changed.
	/// </summary>
	void Reset()
	{
		UnsubscribeFromAllGroups();

		_suppressNotifications = true;
		RebuildFlatList();
		_suppressNotifications = false;

		SubscribeToGroups(_itemsSource);
		OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
	}

	/// <summary>
	/// Unsubscribes from all group and top-level collection changed events.
	/// Must be called when the collection is being replaced or the handler disconnects.
	/// </summary>
	internal void CleanUp()
	{
		UnsubscribeFromAllGroups();

		_groupsProxy.Unsubscribe();
	}
}
