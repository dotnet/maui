using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Platform;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using WItemsView = Microsoft.UI.Xaml.Controls.ItemsView;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;
using WThickness = Microsoft.UI.Xaml.Thickness;

namespace Microsoft.Maui.Controls.Handlers.Items2;

public partial class CollectionViewHandler2
{
	public CollectionViewHandler2() : base(Mapper)
	{
	}


	public CollectionViewHandler2(PropertyMapper? mapper = null) : base(mapper ?? Mapper)
	{
	}

	public static PropertyMapper<CollectionView, CollectionViewHandler2> Mapper = new(ReorderableItemsViewMapper)
	{
		[GroupableItemsView.IsGroupedProperty.PropertyName] = MapIsGrouped,
		[GroupableItemsView.GroupHeaderTemplateProperty.PropertyName] = MapGroupHeaderTemplate,
		[GroupableItemsView.GroupFooterTemplateProperty.PropertyName] = MapGroupFooterTemplate,
		[SelectableItemsView.SelectedItemProperty.PropertyName] = MapSelectedItem,
		[SelectableItemsView.SelectedItemsProperty.PropertyName] = MapSelectedItems,
		[SelectableItemsView.SelectionModeProperty.PropertyName] = MapSelectionMode,
		[SelectableItemsView.IsItemTapEnabledMapperKey] = MapIsItemTapEnabled,
		[StructuredItemsView.ItemSizingStrategyProperty.PropertyName] = MapItemSizingStrategy,

	};
}

public partial class CollectionViewHandler2 : ReorderableItemsViewHandler2<ReorderableItemsView>, IScrollToEdgeHandler, IGroupHeaderScrollHandler
{
	bool IScrollToEdgeHandler.ScrollToStart(bool animate) => ScrollToEdgeItem(end: false, animate);

	bool IScrollToEdgeHandler.ScrollToEnd(bool animate) => ScrollToEdgeItem(end: true, animate);

	bool _ignorePlatformSelectionChange;
	bool _selectionDirty;
	bool _selectionUpdateQueued;
	bool _platformSelectionUpdateQueued;
	bool _platformSelectionUpdateFromNative;
	IEqualityComparer<object>? _pendingNativeSelectionComparer;
	(HashSet<object> Aliases, HashSet<object> Rows)? _pendingGroupedContainsOnlySelection;
	int _managedSelectionVersion;
	int _itemTapConnection;
	ItemActivationOverride _itemInvokedOverride;
	Action<int>? _containerPreparedHandler;
	UI.Xaml.Input.KeyEventHandler? _keyDownHandler;


	internal override bool PreventGestureBubbling => VirtualView.SelectionMode is not SelectionMode.None;

	bool IGroupHeaderScrollHandler.TryScrollToGroupHeader(int? groupIndex, object? group, bool animate) =>
		TryScrollToProjectedGroupHeader(groupIndex, group, animate);

	// Cache for MeasureFirstItem optimization
	global::Windows.Foundation.Size _firstItemMeasuredSize = global::Windows.Foundation.Size.Empty;

	public static void MapIsGrouped(CollectionViewHandler2 handler, GroupableItemsView itemsView)
	{
		// When IsGrouped changes with GridItemsLayout, we need to recreate the layout
		// because grouped grids use GroupableUniformGridLayout while ungrouped use UniformGridLayout
		if (handler.Layout is GridItemsLayout)
		{
			handler.UpdateItemsLayout();
		}

		handler.UpdateItemsSource();
	}

	public static void MapGroupHeaderTemplate(CollectionViewHandler2 handler, GroupableItemsView itemsView)
	{
		handler.UpdateItemsSource();
	}

	public static void MapGroupFooterTemplate(CollectionViewHandler2 handler, GroupableItemsView itemsView)
	{
		handler.UpdateItemsSource();
	}

	public static void MapItemSizingStrategy(CollectionViewHandler2 handler, ItemsView itemsView)
	{
		handler.InvalidateFirstItemSize();
		handler.UpdateItemsSource();
	}

	public static void MapItemsSource(CollectionViewHandler2 handler, SelectableItemsView itemsView)
	{
		ItemsViewHandler2<ReorderableItemsView>.MapItemsSource(handler, itemsView);
	}

	public static void MapSelectedItem(CollectionViewHandler2 handler, SelectableItemsView itemsView)
	{
		handler.ApplyManagedSelection();
	}

	public static void MapSelectedItems(CollectionViewHandler2 handler, SelectableItemsView itemsView)
	{
		handler.ApplyManagedSelection();
	}

	/// <summary>
	/// Left margin applied to item content when in multi-select mode to avoid overlapping
	/// the WinUI ItemContainer checkbox. Matches WinUI's ListViewItemMultiselectCheckBoxMargin.
	/// </summary>
	internal static readonly WThickness MultiSelectContentMargin = new WThickness(32, 0, 0, 0);
	static readonly WThickness ZeroMargin = new WThickness(0);

	internal static void MapIsItemTapEnabled(CollectionViewHandler2 handler, SelectableItemsView itemsView)
	{
		if (((IElementHandler)handler).PlatformView is null)
			return;

		if (handler.GroupedRows is { } rows)
		{
			if (handler.HasUntemplatedGroupedRows && rows.ObservesChanges != itemsView.IsItemTapEnabled)
				handler.UpdateItemsSourcePreservingViewport();
			else if (itemsView.IsItemTapEnabled)
				rows.TrackTapObservation();
		}

		handler.UpdateItemInvokedEnabled();
		if (handler.PlatformView is MauiItemsView { ItemsRepeaterControl: ItemsRepeater repeater })
		{
			var childCount = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(repeater);
			for (var i = 0; i < childCount; i++)
			{
				if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(repeater, i) is ItemContainer { Child: ElementWrapper wrapper } container)
					wrapper.UpdateSupplementaryAccessibility(container, itemsView.IsItemTapEnabled);
			}
		}
	}

	public static void MapSelectionMode(CollectionViewHandler2 handler, SelectableItemsView itemsView)
	{
		handler.ApplyManagedSelection();
		handler.UpdateMultiSelectContentMargin();
		// The margin change affects item sizes, so invalidate the MeasureFirstItem cache
		// to avoid stale sizes being applied to items realized after the mode switch.
		handler.InvalidateFirstItemSize();
	}

	static ItemsViewSelectionMode ToPlatformSelectionMode(SelectionMode mode) => mode switch
	{
		SelectionMode.Single => ItemsViewSelectionMode.Single,
		SelectionMode.Multiple => ItemsViewSelectionMode.Multiple,
		_ => ItemsViewSelectionMode.None
	};

	bool OwnsSelectionMode(WItemsView platformView) =>
		_selectionModeSource is not null &&
		ReferenceEquals(platformView.GetBindingExpression(WItemsView.SelectionModeProperty)?.ParentBinding.Source,
			_selectionModeSource);

	/// <summary>
	/// WinUI raises ItemInvoked for the Enter key and UI Automation invoke in every mode; for taps and the Space key
	/// only in <see cref="SelectionMode.None"/>; and for double taps only when selection is enabled. The remaining
	/// cases are reported by <see cref="PlatformTapped"/>, <see cref="PlatformDoubleTapped"/> and
	/// <see cref="PlatformKeyDown"/>. Taps that a control inside the item handled are not reported.
	/// </summary>
	void UpdateItemInvokedEnabled()
	{
		if (((IElementHandler)this).PlatformView is not WItemsView platformView || ItemsView is null)
			return;

		_itemInvokedOverride.Update(platformView, WItemsView.IsItemInvokedEnabledProperty, ItemsView.IsItemTapEnabled);
	}

	// The rows shown by the platform view, indexed like its item containers (see UpdatePlatformSelection)
	ICollectionView? PlatformRows => PlatformView?.ItemsSource as ICollectionView;

	void PlatformItemInvoked(WItemsView sender, ItemsViewItemInvokedEventArgs args)
	{
		if (ItemsView is null || !ItemsView.IsItemTapEnabled || PlatformRows is not ICollectionView rows)
			return;

		var index = -1;

		// WinUI sends the item, not its container. Prefer the current row when it matches;
		// templated rows have unique contexts even when the items repeat.
		var current = sender.CurrentItemIndex;
		if (current >= 0 && current < rows.Count && IsSameRow(rows[current], args.InvokedItem))
		{
			index = current;
		}
		else
		{
			for (var row = 0; row < rows.Count; row++)
			{
				if (IsSameRow(rows[row], args.InvokedItem))
				{
					index = row;
					break;
				}
			}
		}

		ReportItemTapped(index);

		static bool IsSameRow(object row, object invokedItem) =>
			row is ItemTemplateContext2 ? ReferenceEquals(row, invokedItem) : Equals(row, invokedItem);
	}

	void PlatformTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
	{
		// In None mode ItemInvoked reports single taps
		if (ItemsView?.SelectionMode != SelectionMode.None)
		{
			ReportSyntheticItemTapped(e.OriginalSource);
		}
	}

	void PlatformDoubleTapped(object sender, Microsoft.UI.Xaml.Input.DoubleTappedRoutedEventArgs e)
	{
		// The second tap of a double tap raises DoubleTapped instead of Tapped. ItemInvoked reports it when
		// selection is enabled, but not in None mode.
		if (ItemsView?.SelectionMode == SelectionMode.None)
		{
			ReportSyntheticItemTapped(e.OriginalSource);
		}
	}

	void PlatformKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
	{
		// With selection enabled, Space selects the focused item without raising ItemInvoked; the item container
		// has already handled the key, so this handler also runs for handled events
		if (e.Key == global::Windows.System.VirtualKey.Space && !e.KeyStatus.WasKeyDown && e.OriginalSource is ItemContainer &&
			ItemsView is not null && ItemsView.SelectionMode != SelectionMode.None)
		{
			ReportSyntheticItemTapped(e.OriginalSource);
		}
	}

	internal void ReportSyntheticItemTapped(object? originalSource, Func<ItemContainer, bool>? canInvokeRow = null)
	{
		if (ItemsView is null || !ItemsView.IsItemTapEnabled ||
			PlatformView is not MauiItemsView { IsItemInvokedEnabled: true } platformView ||
			platformView.ItemsRepeaterControl is not ItemsRepeater repeater)
		{
			return;
		}

		// Only items count, not the header, footer or empty view
		for (var current = originalSource as Microsoft.UI.Xaml.DependencyObject;
			current is not null && !ReferenceEquals(current, platformView);
			current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
		{
			if (current is ItemContainer container)
			{
				var index = repeater.GetElementIndex(container);
				// WinUI exposes the effective row invocation policy through its Invoke pattern.
				if (index >= 0 && (canInvokeRow?.Invoke(container) ??
					(FrameworkElementAutomationPeer.CreatePeerForElement(container)?.GetPattern(PatternInterface.Invoke) is not null)))
				{
					ReportItemTapped(index);
				}
				return;
			}
		}
	}

	internal void ReportItemTapped(int index)
	{
		if (ItemsView is not SelectableItemsView { IsItemTapEnabled: true } itemsView || PlatformView is not { } platformView ||
			PlatformRows is not ICollectionView rows ||
			index < 0 || index >= rows.Count)
		{
			return;
		}

		var connection = _itemTapConnection;
		var entry = rows[index];

		if (entry is ItemTemplateContext2 { IsHeader: true } or ItemTemplateContext2 { IsFooter: true })
		{
			return;
		}

		var item = entry is ItemTemplateContext2 context ? context.Item : entry;
		ItemTappedEventArgs tap;
		if (entry is ItemTemplateContext2 { GroupEntry: { } groupEntry })
		{
			var indexInProjection = GetIndexInProjectedGroup(rows, index, groupEntry);
			tap = CreateGroupedTap(groupEntry, indexInProjection);
		}
		else if (GroupedRows is { } groupedRows &&
			groupedRows.TryGetUntemplatedGroupRow(index, out var group, out var indexInProjection) && group is not null)
		{
			tap = CreateGroupedTap(group, indexInProjection);
		}
		else
		{
			tap = TryGetItemPosition(itemsView, index, out var groupIndex, out var indexInGroup)
				? itemsView.CreateItemTappedEventArgs(item, null, groupIndex, indexInGroup)
				: itemsView.CreateItemTappedEventArgs(item, null, -1, -1);
		}

		// The platform selection is synced to the MAUI selection on the dispatcher; report the tap after that
		var dispatcherQueue = platformView.DispatcherQueue;
		if (dispatcherQueue is null || !dispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, SendIfConnected))
		{
			SendIfConnected();
		}

		void SendIfConnected()
		{
			if (_itemTapConnection == connection && ReferenceEquals(itemsView.Handler, this) && ReferenceEquals(PlatformView, platformView))
				itemsView.SendItemTapped(tap);
		}

		ItemTappedEventArgs CreateGroupedTap(GroupedItemTemplateCollection2.GroupEntry group, int projectedIndex)
		{
			var itemIndex = GetGroupedItemIndex(itemsView.ItemsSource, GroupedRows, group, item, projectedIndex, index);
			return new(group.Group, item, itemIndex);
		}
	}

	static int GetIndexInProjectedGroup(ICollectionView rows, int index, GroupedItemTemplateCollection2.GroupEntry group)
	{
		// The rows with this occurrence token are contiguous; find their first item without walking the whole group.
		var start = 0;
		var end = index;
		while (start < end)
		{
			var middle = start + (end - start) / 2;
			if (rows[middle] is ItemTemplateContext2 row && ReferenceEquals(row.GroupEntry, group))
				end = middle;
			else
				start = middle + 1;
		}

		return index - start;
	}

	static int GetGroupedItemIndex(IEnumerable? groups, GroupedItemTemplateCollection2? projection,
		GroupedItemTemplateCollection2.GroupEntry group, object? item, int snapshotIndex, int rowIndex)
	{
		if (groups is null)
			return -1;

		object? groupAtSourceIndex = null;
		var groupCount = 0;
		var offset = 0;
		var offsetAtSourceIndex = 0;
		var uncountedBeforeSourceIndex = 0;
		List<(IEnumerable Items, int SourceIndex, int DisplayedCount)>? uncountedGroups = null;
		var sourceIndex = -1;
		var occurrence = group.Occurrence;
		foreach (var candidate in groups)
		{
			sourceIndex++;
			if (candidate is not IEnumerable items || candidate is string)
				continue;

			// Match ListView's flattened index, including one header row per group.
			offset++;
			var groupIndex = groupCount++;
			if (sourceIndex == group.SourceIndex)
			{
				groupAtSourceIndex = candidate;
				offsetAtSourceIndex = offset;
				uncountedBeforeSourceIndex = uncountedGroups?.Count ?? 0;
			}

			// Value-type groups are boxed again when the source is enumerated.
			if (!GroupedItemTemplateCollection2.IsSameGroup(group.Group, candidate) || occurrence-- > 0)
			{
				var count = items is ICollection precedingCollection ? precedingCollection.Count : projection?.GetMaterializedGroupCount(candidate, groupIndex) ?? -1;
				if (count < 0)
					(uncountedGroups ??= new()).Add((items, sourceIndex,
						projection?.GetDisplayedGroupCount(candidate, groupIndex, sourceIndex) ?? -1));
				else
					offset += count;
				continue;
			}

			if (uncountedGroups is not null)
				offset += CountUnmatchedGroups(groups, projection, uncountedGroups, uncountedGroups.Count);

			// Non-countable groups have already been materialized for display.
			if (items is not ICollection collection)
				return offset + snapshotIndex;

			var isValueType = item?.GetType().IsValueType == true;
			if (items is not INotifyCollectionChanged)
			{
				if (projection is null)
					return -1;

				var (projectedOccurrence, projectedMatches) =
					projection.GetItemOccurrence(group, rowIndex - snapshotIndex, snapshotIndex);

				var liveMatches = 0;
				var resolvedIndex = -1;
				object? liveSnapshotItem = null;
				if (items is IList list)
				{
					for (var i = 0; i < list.Count; i++)
						MatchOccurrence(list[i], i);
				}
				else
				{
					var i = 0;
					foreach (var current in items)
					{
						if (i == snapshotIndex)
							liveSnapshotItem = current;
						MatchOccurrence(current, i++);
					}

					if (liveMatches == 0 && IsRegeneratedRow(collection, group, snapshotIndex, liveSnapshotItem))
						return offset + snapshotIndex;
				}

				// A silent insertion or removal of indistinguishable rows makes their identity unknown.
				return liveMatches == projectedMatches && resolvedIndex >= 0 ? offset + resolvedIndex : -1;

				void MatchOccurrence(object? current, int index)
				{
					if (IsSameItem(current, item, isValueType) && liveMatches++ == projectedOccurrence)
						resolvedIndex = index;
				}
			}

			if (items is IList notifyingList && (uint)snapshotIndex < (uint)notifyingList.Count &&
				IsSameItem(notifyingList[snapshotIndex], item, isValueType))
				return offset + snapshotIndex;

			var index = 0;
			var firstMatch = -1;
			object? liveItemAtSnapshotIndex = null;
			foreach (var current in items)
			{
				if (index == snapshotIndex)
					liveItemAtSnapshotIndex = current;

				if (IsSameItem(current, item, isValueType))
				{
					if (index == snapshotIndex)
						return offset + index;

					if (firstMatch < 0)
						firstMatch = offset + index;
				}

				index++;
			}

			return firstMatch < 0 && items is not IList &&
				IsRegeneratedRow(collection, group, snapshotIndex, liveItemAtSnapshotIndex)
				? offset + snapshotIndex : firstMatch;
		}

		// A deferred source can materialize a new group at the displayed slot on every read.
		// Use the displayed index within that group, but the live offset of the slot.
		if (groups is not IList && projection is not null && groupCount == projection.GroupCount &&
			groupAtSourceIndex is not null && groupAtSourceIndex.GetType() == group.Group.GetType() &&
			!projection.HasDisplayedGroup(groupAtSourceIndex))
		{
			var precedingCount = CountUnmatchedGroups(groups, projection, uncountedGroups, uncountedBeforeSourceIndex,
				(groupAtSourceIndex, group.SourceIndex));
			if (precedingCount >= 0)
				return offsetAtSourceIndex + precedingCount + snapshotIndex;
		}

		return -1;

		// Don't mistake an equal replacement object for the row that was tapped.
		static bool IsSameItem(object? current, object? item, bool isValueType) =>
			ReferenceEquals(current, item) || (isValueType && Equals(current, item));

		static bool IsRegeneratedRow(ICollection collection, GroupedItemTemplateCollection2.GroupEntry group,
			int index, object? firstRead)
		{
			// A countable non-list group can still manufacture fresh references on each read.
			// Keep live identity/occurrence matching for stable collections such as LinkedList.
			if (collection.Count != group.ItemCount || firstRead is null or ValueType)
				return false;

			foreach (var candidate in collection)
			{
				if (index-- == 0)
					return candidate?.GetType() == firstRead.GetType() && !ReferenceEquals(candidate, firstRead);
			}

			return false;
		}
	}

	static bool IsRegeneratedGroup(GroupedItemTemplateCollection2 projection, object firstRead, object? candidate) =>
		candidate is not null && candidate.GetType() == firstRead.GetType() &&
		!GroupedItemTemplateCollection2.IsSameGroup(firstRead, candidate) && !projection.HasDisplayedGroup(candidate);

	static int CountUnmatchedGroups(IEnumerable groups, GroupedItemTemplateCollection2? projection,
		List<(IEnumerable Items, int SourceIndex, int DisplayedCount)>? unmatched, int length,
		(object Group, int Index)? target = null)
	{
		IEnumerator? repeatedRead = null;
		var sourceIndex = -1;
		var count = 0;
		List<IEnumerable>? pendingLiveCounts = null;
		try
		{
			for (var i = 0; unmatched is not null && i < length; i++)
			{
				var (items, index, displayedCount) = unmatched[i];
				// Prefer a displayed count only when a second read confirms the group is regenerated.
				if (displayedCount >= 0 && ConfirmsRegeneration(items, index))
				{
					count += displayedCount;
					continue;
				}

				if (target is not null)
					(pendingLiveCounts ??= new()).Add(items);
				else
					count += CountItems(items);
			}

			// The preceding slots and tapped slot can be checked on the same forward-only pass.
			if (target is { } slot && !ConfirmsRegeneration(slot.Group, slot.Index))
				return -1;

			// Don't enumerate replacement groups for a tap that failed identity validation.
			if (pendingLiveCounts is not null)
			{
				foreach (var items in pendingLiveCounts)
					count += CountItems(items);
			}

			return count;
		}
		finally
		{
			(repeatedRead as IDisposable)?.Dispose();
		}

		bool ConfirmsRegeneration(object firstRead, int index)
		{
			if (projection is null)
				return false;

			repeatedRead ??= groups.GetEnumerator();
			while (sourceIndex < index)
			{
				if (!repeatedRead.MoveNext())
				{
					sourceIndex = int.MaxValue;
					return false;
				}

				sourceIndex++;
			}

			return sourceIndex == index && IsRegeneratedGroup(projection, firstRead, repeatedRead.Current);
		}

		static int CountItems(IEnumerable items)
		{
			var count = 0;
			foreach (var _ in items)
				count++;
			return count;
		}
	}

	/// <summary>
	/// Maps a row of the flattened platform list to the item's position in the items source. When grouped,
	/// the list holds each group's header (if there is a header template), its items and its footer (if there is a
	/// footer template). Rows carrying grouped projection metadata are resolved separately.
	/// </summary>
	static bool TryGetItemPosition(SelectableItemsView itemsView, int flatIndex, out int groupIndex, out int indexInGroup)
	{
		groupIndex = -1;
		indexInGroup = flatIndex;

		if (itemsView is not GroupableItemsView { IsGrouped: true } groupable)
		{
			return true;
		}

		indexInGroup = -1;

		if (groupable.ItemsSource is not IEnumerable groups)
		{
			return false;
		}

		var templated = groupable.ItemTemplate is not null;
		var hasHeader = templated && groupable.GroupHeaderTemplate is not null;
		var hasFooter = templated && groupable.GroupFooterTemplate is not null;
		var position = 0;
		var currentGroup = 0;

		foreach (var group in groups)
		{
			if (group is string || group is not IEnumerable groupItems)
			{
				continue;
			}

			if (hasHeader)
			{
				position++;
			}

			var count = groupItems is ICollection collection ? collection.Count : CountItems(groupItems);

			if (flatIndex >= position && flatIndex < position + count)
			{
				groupIndex = currentGroup;
				indexInGroup = flatIndex - position;
				return true;
			}

			position += count + (hasFooter ? 1 : 0);
			currentGroup++;
		}

		return false;
	}

	static int CountItems(IEnumerable items)
	{
		var count = 0;
		foreach (var _ in items)
			count++;
		return count;
	}

	/// <summary>
	/// When in multi-select mode the WinUI ItemContainer renders a checkbox overlay
	/// on the left. Add left margin to the content (ElementWrapper) so that user
	/// content is not hidden behind the checkbox.
	/// </summary>
	void UpdateMultiSelectContentMargin()
	{
		if (PlatformView is null || ItemsView is null)
			return;

		var margin = PlatformView.SelectionMode == ItemsViewSelectionMode.Multiple
			? MultiSelectContentMargin
			: ZeroMargin;

		foreach (var container in PlatformView.GetChildren<ItemContainer>())
		{
			if (container?.Child is ElementWrapper wrapper && !wrapper.IsHeaderOrFooter)
			{
				wrapper.Margin = margin;
			}
		}
	}

	/// <summary>
	/// Gets the cached first item measured size for MeasureFirstItem optimization.
	/// Returns Size.Empty if not cached or not using MeasureFirstItem strategy.
	/// </summary>
	internal global::Windows.Foundation.Size GetCachedFirstItemSize()
	{
		if (VirtualView is CollectionView cv && cv.ItemSizingStrategy == ItemSizingStrategy.MeasureFirstItem)
		{
			return _firstItemMeasuredSize;
		}
		return global::Windows.Foundation.Size.Empty;
	}

	/// <summary>
	/// Sets the cached first item measured size for MeasureFirstItem optimization.
	/// </summary>
	internal void SetCachedFirstItemSize(global::Windows.Foundation.Size size)
	{
		if (VirtualView is CollectionView cv && cv.ItemSizingStrategy == ItemSizingStrategy.MeasureFirstItem)
		{
			_firstItemMeasuredSize = size;
		}
	}

	/// <summary>
	/// Invalidates the cached first item size.
	/// </summary>
	internal void InvalidateFirstItemSize()
	{
		_firstItemMeasuredSize = global::Windows.Foundation.Size.Empty;
	}

	protected override void ConnectHandler(WItemsView platformView)
	{
		base.ConnectHandler(platformView);

		ItemsView.SelectionChanged += VirtualSelectionChanged;

		if (PlatformView is not null)
		{
			PlatformView.IsTabStop = false;
			var selectionModeProperty = WItemsView.SelectionModeProperty;
			if (PlatformView.GetBindingExpression(selectionModeProperty) is null &&
				PlatformView.ReadLocalValue(selectionModeProperty) == UI.Xaml.DependencyProperty.UnsetValue)
			{
				_selectionModeSource = new() { Value = ToPlatformSelectionMode(ItemsView.SelectionMode) };
				PlatformView.SetBinding(selectionModeProperty, new UI.Xaml.Data.Binding
				{
					Source = _selectionModeSource,
					Path = new UI.Xaml.PropertyPath(nameof(CollectionViewSelectionModeSource.Value)),
					Mode = UI.Xaml.Data.BindingMode.TwoWay
				});
			}
			_selectionModeChangedToken = PlatformView.RegisterPropertyChangedCallback(
				selectionModeProperty, OnPlatformSelectionModeChanged);

			PlatformView.SelectionChanged += PlatformSelectionChanged;
			PlatformView.ItemInvoked += PlatformItemInvoked;
			PlatformView.Tapped += PlatformTapped;
			PlatformView.DoubleTapped += PlatformDoubleTapped;
			PlatformView.AddHandler(UI.Xaml.UIElement.KeyDownEvent, _keyDownHandler ??= new UI.Xaml.Input.KeyEventHandler(PlatformKeyDown), true);
			PlatformView.Loaded += OnPlatformViewLoaded;

			if (PlatformView is MauiItemsView mauiItemsViewConnect)
			{
				mauiItemsViewConnect.ReattachAccessibilityHelper();
			}
		}
	}

	void OnPlatformSelectionModeChanged(UI.Xaml.DependencyObject sender, UI.Xaml.DependencyProperty property)
	{
		if (((IElementHandler)this).VirtualView is null || !ReferenceEquals(sender, PlatformView))
			return;

		if (!OwnsSelectionMode(PlatformView))
		{
			// A native override owns the mode, but layout still follows it.
			UpdateMultiSelectContentMargin();
			InvalidateFirstItemSize();
			return;
		}

		var selectionMode = PlatformView.SelectionMode switch
		{
			ItemsViewSelectionMode.Single => SelectionMode.Single,
			ItemsViewSelectionMode.Multiple => SelectionMode.Multiple,
			_ => SelectionMode.None
		};
		if (ItemsView.SelectionMode != selectionMode)
			((IElementController)ItemsView).SetValueFromRenderer(SelectableItemsView.SelectionModeProperty, selectionMode);
	}

	void OnPlatformViewLoaded(object? sender, UI.Xaml.RoutedEventArgs e)
	{
		if (sender is not MauiItemsView platformView || _selectionUpdateQueued)
			return;

		_selectionUpdateQueued = true;

		void OnReady()
		{
			if (!_selectionUpdateQueued || !ReferenceEquals(PlatformView, platformView))
			{
				return;
			}

			_selectionUpdateQueued = false;
			if (_containerPreparedHandler is not null)
			{
				platformView.ContainerPrepared -= _containerPreparedHandler;
				_containerPreparedHandler = null;
			}

			PlatformView.IsTabStop = true;
			if (_selectionDirty)
			{
				_selectionDirty = false;
				UpdatePlatformSelection();
			}
		}

		_containerPreparedHandler = _ => OnReady();
		platformView.ContainerPrepared += _containerPreparedHandler;
		if (!platformView.DispatcherQueue.TryEnqueue(OnReady))
		{
			OnReady();
		}
	}


	protected override void DisconnectHandler(WItemsView platformView)
	{
		_itemTapConnection++;
		if (platformView is null)
		{
			return;
		}

		platformView.SelectionChanged -= PlatformSelectionChanged;
		platformView.ItemInvoked -= PlatformItemInvoked;
		_itemInvokedOverride.Update(platformView, WItemsView.IsItemInvokedEnabledProperty, false);
		platformView.Tapped -= PlatformTapped;
		platformView.DoubleTapped -= PlatformDoubleTapped;
		if (_keyDownHandler is not null)
		{
			platformView.RemoveHandler(UI.Xaml.UIElement.KeyDownEvent, _keyDownHandler);
		}
		platformView.Loaded -= OnPlatformViewLoaded;
		platformView.UnregisterPropertyChangedCallback(WItemsView.SelectionModeProperty, _selectionModeChangedToken);
		if (OwnsSelectionMode(platformView))
			platformView.ClearValue(WItemsView.SelectionModeProperty);
		_selectionModeSource = null;
		if (platformView is MauiItemsView mauiItemsView)
		{
			if (_containerPreparedHandler is not null)
			{
				mauiItemsView.ContainerPrepared -= _containerPreparedHandler;
				_containerPreparedHandler = null;
			}

			mauiItemsView.CleanUpAccessibilityHelper();
			mauiItemsView.CleanUpAutomationEvents();
		}
		_selectionUpdateQueued = false;
		_platformSelectionUpdateQueued = false;
		_platformSelectionUpdateFromNative = false;
		_pendingNativeSelectionComparer = null;
		_pendingGroupedContainsOnlySelection = null;

		if (ItemsView is not null)
		{
			ItemsView.SelectionChanged -= VirtualSelectionChanged;
		}


		base.DisconnectHandler(platformView);
	}

	protected override void UpdateItemsSource()
	{
		var managedSelectionVersion = _managedSelectionVersion;
		var pendingSelection = IsPreservingViewportOnSourceUpdate && _platformSelectionUpdateQueued &&
			PlatformView is { IsLoaded: true }
			? CapturePendingPlatformSelection()
			: null;
		var pendingFromNative = _platformSelectionUpdateFromNative;

		if (PlatformView is not null && PlatformView is MauiItemsView mauiItemsView)
		{
			mauiItemsView.CancelPendingAccessibilityFocus();
		}

		_ignorePlatformSelectionChange = true;
		try
		{
			base.UpdateItemsSource();
			UpdatePlatformSelection(
				pendingSelection: managedSelectionVersion == _managedSelectionVersion ? pendingSelection : null,
				pendingFromNative: pendingFromNative);
		}
		finally
		{
			_ignorePlatformSelectionChange = false;
		}
	}

	/// <summary>
	/// Handles changes to the virtual (MAUI) selection and synchronizes them to the platform.
	/// </summary>
	void VirtualSelectionChanged(object? sender, SelectionChangedEventArgs? e)
	{
		ApplyManagedSelection();
	}

	void ApplyManagedSelection()
	{
		_managedSelectionVersion++;
		_platformSelectionUpdateFromNative = false;
		_pendingNativeSelectionComparer = null;
		_pendingGroupedContainsOnlySelection = null;
		UpdatePlatformSelection();
	}

	internal void RestoreSelectionAfterGroupedReorder() => UpdatePlatformSelection();

	void OnPlatformGettingFocus(UI.Xaml.UIElement sender, UI.Xaml.Input.GettingFocusEventArgs args)
	{
		// GettingFocus can be canceled, in which case GotFocus won't clear the target.
		_previousFocusedElement = sender is WItemsView { SelectionMode: not ItemsViewSelectionMode.None } &&
			args.OldFocusedElement is { } previousFocusedElement
			? new(previousFocusedElement)
			: null;
	}

	void OnPlatformGotFocus(object sender, UI.Xaml.RoutedEventArgs args)
	{
		_previousFocusedElement = null;
	}

	/// <summary>
	/// Handles changes to the platform (WinUI) selection and synchronizes them to the virtual view.
	/// </summary>
	void PlatformSelectionChanged(WItemsView sender, ItemsViewSelectionChangedEventArgs args)
	{
		if (_ignorePlatformSelectionChange ||
			!ReferenceEquals(((IElementHandler)this).PlatformView, sender))
			return;

		_platformSelectionUpdateFromNative = true;
		// The tap observer can be removed before this native selection is synchronized.
		_pendingNativeSelectionComparer ??= GetGroupedSelectionComparer();
		_pendingGroupedContainsOnlySelection = null;
		QueuePlatformSelectionUpdate(sender);
	}

	void QueuePlatformSelectionUpdate(WItemsView sender)
	{
		if (_platformSelectionUpdateQueued)
			return;

		UI.Xaml.DependencyObject? previousFocusedElement = null;
		_previousFocusedElement?.TryGetTarget(out previousFocusedElement);
		_previousFocusedElement = null;

		_platformSelectionUpdateQueued = true;
		if (!sender.DispatcherQueue.TryEnqueue(() =>
		{
			_platformSelectionUpdateQueued = false;
			_platformSelectionUpdateFromNative = false;
			var comparer = _pendingNativeSelectionComparer;
			_pendingNativeSelectionComparer = null;
			var containsOnly = _pendingGroupedContainsOnlySelection;
			_pendingGroupedContainsOnlySelection = null;
			if (ReferenceEquals(((IElementHandler)this).PlatformView, sender))
			{
				UpdateVirtualSelection(sender, containsOnly, comparer);
			}
		}))
		{
			_platformSelectionUpdateQueued = false;
			_platformSelectionUpdateFromNative = false;
			_pendingNativeSelectionComparer = null;
			_pendingGroupedContainsOnlySelection = null;
		}
	}

	internal void UpdateGroupedRows(GroupedItemTemplateCollection2 rows, Action notifyChange)
	{
		if (!ReferenceEquals(GroupedRows, rows) || _ignorePlatformSelectionChange ||
			((IElementHandler)this).PlatformView is not WItemsView platformView ||
			((IElementHandler)this).VirtualView is not SelectableItemsView
			{ SelectionMode: SelectionMode.Single or SelectionMode.Multiple } itemsView)
		{
			notifyChange();
			return;
		}

		// Native selection may be newer than the managed selection until the dispatcher runs.
		var managedSelectionVersion = _managedSelectionVersion;
		var pendingSelection = platformView.IsLoaded && _platformSelectionUpdateQueued
			? CapturePendingPlatformSelection()
			: null;
		(HashSet<object> Aliases, HashSet<object> Rows)? containsOnly = null;
		var selectionAliases = HasUntemplatedGroupedRows &&
			itemsView.SelectionMode == SelectionMode.Multiple &&
			itemsView.SelectedItems is { Count: > 0 } selection &&
			selection is not SelectionList { UsesDefaultContains: true } &&
			(!platformView.IsLoaded || (itemsView.IsItemTapEnabled && selection.Count > 1 &&
				!_platformSelectionUpdateQueued && !_platformSelectionUpdateFromNative))
				? FindSelectionAliases(selection, rows, out containsOnly)
				: null;
		var pendingFromNative = _platformSelectionUpdateFromNative;
		_ignorePlatformSelectionChange = true;
		try
		{
			notifyChange();
		}
		finally
		{
			_ignorePlatformSelectionChange = false;
		}

		if (ReferenceEquals(GroupedRows, rows) && ReferenceEquals(((IElementHandler)this).PlatformView, platformView) &&
			ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
		{
			// Publish only the restored selection, excluding any rows removed by the change.
			if (platformView.IsLoaded)
			{
				// A Reset subscriber may have applied a newer managed selection during notification.
				UpdatePlatformSelection(useSelectionSet: true,
					pendingSelection: managedSelectionVersion == _managedSelectionVersion ? pendingSelection : null,
					pendingFromNative: pendingFromNative);
				if (managedSelectionVersion == _managedSelectionVersion && !_platformSelectionUpdateFromNative && containsOnly is not null)
					_pendingGroupedContainsOnlySelection = containsOnly;
				QueuePlatformSelectionUpdate(platformView);
			}
			else
			{
				_selectionDirty = true;
				if (HasUntemplatedGroupedRows)
					PruneUnloadedGroupedSelection(itemsView, rows,
						managedSelectionVersion == _managedSelectionVersion ? selectionAliases : null,
						managedSelectionVersion == _managedSelectionVersion ? containsOnly : null);
			}
		}
	}

	static HashSet<object> FindSelectionAliases(IList<object> selection, GroupedItemTemplateCollection2 rows,
		out (HashSet<object> Aliases, HashSet<object> Rows)? containsOnly)
	{
		// Distinguish application-supplied aliases from selected row instances that the edit might remove.
		var aliases = new HashSet<object>(PendingRowComparer.Instance);
		for (var i = 0; i < selection.Count; i++)
			aliases.Add(selection[i]);
		for (var i = 0; i < rows.Count && aliases.Count > 0; i++)
			aliases.Remove(rows[i]!);

		containsOnly = null;
		if (aliases.Count > 0 && selection.Count > 1)
		{
			var candidates = new HashSet<object>(aliases, PendingRowComparer.Instance);
			var selected = new HashSet<object>(selection, PendingRowComparer.Instance);
			var unmatchedRows = new HashSet<object>(PendingRowComparer.Instance);
			var aliasValues = new HashSet<object>(aliases);
			HashSet<object>? matchedAliasValues = null;
			for (var i = 0; i < rows.Count; i++)
			{
				if (rows[i] is not { } row || selected.Contains(row) || !selection.Contains(row))
					continue;

				if (aliasValues.Contains(row))
				{
					(matchedAliasValues ??= new()).Add(row);
					continue;
				}

				var index = selection.IndexOf(row);
				if (index >= 0)
					candidates.Remove(selection[index]);
				else
					unmatchedRows.Add(row);
			}
			if (matchedAliasValues is not null)
				candidates.RemoveWhere(matchedAliasValues.Contains);
			// Multiple displayed rows can match the same selected key.
			if (candidates.Count > 0 && unmatchedRows.Count >= candidates.Count)
				containsOnly = (candidates, unmatchedRows);
		}
		return aliases;
	}

	static void PruneUnloadedGroupedSelection(SelectableItemsView itemsView, GroupedItemTemplateCollection2 rows,
		HashSet<object>? selectionAliases, (HashSet<object> Aliases, HashSet<object> Rows)? containsOnly)
	{
		// Native selection cannot be applied until Loaded; remove stale managed items now.
		switch (itemsView.SelectionMode)
		{
			case SelectionMode.Single when itemsView.SelectedItem is { } selected && !rows.Contains(selected):
				itemsView.SelectedItem = null;
				break;
			case SelectionMode.Multiple:
				var selectedItems = itemsView.SelectedItems;
				if (selectedItems.Count == 0)
					break;

				List<object> survivingItems;
				if (selectedItems is SelectionList { UsesDefaultContains: true })
				{
					survivingItems = selectedItems.Count == 1
						? selectedItems.Where(rows.Contains).ToList()
						: selectedItems.Where(rows.ToHashSet().Contains).ToList();
				}
				else
				{
					var survivingRows = new HashSet<object>(PendingRowComparer.Instance);
					var aliasValues = selectionAliases is { Count: > 0 } ? new HashSet<object>(selectionAliases) : null;
					HashSet<object>? survivingAliasValues = null;
					HashSet<object>? survivingKeyAliases = null;
					HashSet<object>? selectedRows = null;
					for (var i = 0; i < rows.Count; i++)
					{
						var row = rows[i]!;
						if (selectedItems.Contains(row))
						{
							if (aliasValues?.Contains(row) == true)
							{
								(survivingAliasValues ??= new()).Add(row);
							}
							else if (selectionAliases is { Count: > 0 })
							{
								var index = selectedItems.Count == 1 ? 0 : selectedItems.IndexOf(row);
								if (index >= 0 && selectionAliases.Contains(selectedItems[index]) &&
									!(selectedRows ??= new(selectedItems, PendingRowComparer.Instance)).Contains(row))
								{
									(survivingKeyAliases ??= new(PendingRowComparer.Instance)).Add(selectedItems[index]);
									continue;
								}
							}
							survivingRows.Add(row);
						}
					}

					// Contains alone cannot pair individual aliases with rows, but can preserve
					// the whole unresolved set when all its previous matches still survive.
					if (containsOnly is { } matches && matches.Rows.IsSubsetOf(survivingRows) &&
						(survivingKeyAliases is null || !matches.Aliases.Overlaps(survivingKeyAliases)) &&
						(survivingAliasValues is null || !matches.Aliases.Overlaps(survivingAliasValues)))
					{
						(survivingKeyAliases ??= new(PendingRowComparer.Instance)).UnionWith(matches.Aliases);
						survivingRows.ExceptWith(matches.Rows);
					}

					survivingItems = new List<object>(selectedItems.Count);
					for (var i = 0; i < selectedItems.Count; i++)
					{
						var item = selectedItems[i];
						if (survivingRows.Remove(item) ||
							(selectionAliases?.Contains(item) == true && survivingAliasValues?.Contains(item) == true) ||
							survivingKeyAliases?.Contains(item) == true)
							survivingItems.Add(item);
					}

					if (survivingItems.Count == selectedItems.Count)
						break;

					// A custom list can also accept a surviving row by key rather than by reference.
					foreach (var row in survivingRows)
					{
						if (survivingAliasValues?.Contains(row) != true)
							survivingItems.Add(row);
					}
					itemsView.UpdateSelectedItems(survivingItems);
					break;
				}
				if (survivingItems.Count != selectedItems.Count)
					itemsView.UpdateSelectedItems(survivingItems);
				break;
		}
	}

	/// <summary>
	/// Reads the current platform selection state and updates the virtual (MAUI) selection accordingly.
	/// </summary>
	void UpdateVirtualSelection(WItemsView platformView,
		(HashSet<object> Aliases, HashSet<object> Rows)? containsOnly, IEqualityComparer<object>? pendingComparer)
	{
		if (_ignorePlatformSelectionChange ||
			!ReferenceEquals(((IElementHandler)this).PlatformView, platformView) ||
			((IElementHandler)this).VirtualView is null)
		{
			return;
		}

		switch (platformView.SelectionMode)
		{
			case ItemsViewSelectionMode.Single:
				UpdateVirtualSingleSelection();
				break;
			case ItemsViewSelectionMode.Multiple:
				UpdateVirtualMultipleSelection(containsOnly, pendingComparer ?? GetGroupedSelectionComparer());
				break;
			case ItemsViewSelectionMode.None:
			default:
				break;
		}

		if (ReferenceEquals(((IElementHandler)this).PlatformView, platformView))
		{
			UpdateVisualStates();
		}
	}

	void UpdateVisualStates()
	{
		if (PlatformView is null || ItemsView is null)
			return;

		var transparent = new WSolidColorBrush(Microsoft.UI.Colors.Transparent);

		foreach (var itemContainer in PlatformView.GetChildren<ItemContainer>())
		{
			if (itemContainer?.Child is ElementWrapper wrapper && wrapper.VirtualView is VisualElement visualElement)
			{
				var actualItem = visualElement.BindingContext;
				bool isSelected = object.Equals(ItemsView.SelectedItem, actualItem) || ItemsView.SelectedItems.Contains(actualItem);
				// Use IsItemSelected instead of GoToState directly so that ChangeVisualState()
				// has the correct selected state when a pointer-enter/leave or IsEnabled change
				// fires later. IsElementInSelectedState() reads IsItemSelected, so bypassing it
				// here (as was done before PR #35421) caused PointerOver-exit and re-enable
				// events to incorrectly transition the item to Normal instead of Selected.
				visualElement.IsItemSelected = isSelected;

				// When the item template defines a "Selected" visual state, MAUI
				// handles the selection appearance. Suppress the native WinUI
				// selection border (PART_SelectionVisual) and selected background
				// fill on that container so the two don't overlap. Items without
				// a Selected visual state keep the default WinUI selection visuals.
				if (visualElement.HasVisualState(VisualStateManager.CommonStates.Selected))
				{
					itemContainer.Resources["ItemContainerSelectedBorderBrush"] = transparent;
					itemContainer.Resources["ItemContainerSelectedPointerOverBorderBrush"] = transparent;
					itemContainer.Resources["ItemContainerSelectedPressedBorderBrush"] = transparent;
					itemContainer.Resources["ItemContainerSelectionVisualBackground"] = transparent;
					itemContainer.Resources["ItemContainerSelectionVisualPointerOverBackground"] = transparent;
					itemContainer.Resources["ItemContainerSelectionVisualPressedBackground"] = transparent;
					itemContainer.Resources["ItemContainerSelectedInnerBorderBrush"] = transparent;
					// Also suppress the selected background fill so MAUI's VSM
					// is the only thing painting the selection appearance.
					itemContainer.Resources["ItemContainerSelectedBackground"] = transparent;
					itemContainer.Resources["ItemContainerSelectedPointerOverBackground"] = transparent;
					itemContainer.Resources["ItemContainerSelectedPressedBackground"] = transparent;
				}
			}
		}
	}

	void UpdateVirtualSingleSelection()
	{
		if (PlatformView is null || ItemsView is null)
			return;

		var selectedItem = PlatformView.SelectedItem is ItemTemplateContext2 itemPair
			? itemPair.Item
			: PlatformView.SelectedItem;

		ItemsView.SelectionChanged -= VirtualSelectionChanged;
		ItemsView.SelectedItem = selectedItem;

		if (((IElementHandler)this).PlatformView is not null &&
			((IElementHandler)this).VirtualView is not null)
		{
			ItemsView.SelectionChanged += VirtualSelectionChanged;
		}
	}

	void UpdateVirtualMultipleSelection((HashSet<object> Aliases, HashSet<object> Rows)? containsOnly,
		IEqualityComparer<object>? comparer)
	{
		if (PlatformView is null || ItemsView is null)
			return;

		ItemsView.SelectionChanged -= VirtualSelectionChanged;

		var newSelection = ComputeNewMultipleSelection(comparer, containsOnly);
		if (!SelectionListsAreEqual(newSelection, ItemsView.SelectedItems, comparer))
		{
			ItemsView.UpdateSelectedItems(newSelection);
		}

		if (((IElementHandler)this).PlatformView is not null &&
			((IElementHandler)this).VirtualView is not null)
		{
			ItemsView.SelectionChanged += VirtualSelectionChanged;
		}
	}

	static bool SelectionListsAreEqual(IList<object> list1, IList<object> list2, IEqualityComparer<object>? comparer)
	{
		if (list1.Count != list2.Count)
			return false;

		var set2 = new HashSet<object>(list2, comparer);
		for (int i = 0; i < list1.Count; i++)
		{
			if (!set2.Contains(list1[i]))
				return false;
		}
		return true;
	}

	/// <summary>
	/// Computes the new multiple selection list by merging the current platform selection
	/// with the existing virtual selection, preserving the order of previously selected items
	/// and appending newly selected items at the end.
	/// </summary>
	List<object> ComputeNewMultipleSelection(IEqualityComparer<object>? comparer,
		(HashSet<object> Aliases, HashSet<object> Rows)? containsOnly)
	{
		// Extract actual items from platform selection (unwrapping ItemTemplateContext2)
		var selectedItems = ItemsView.SelectedItems;
		var currentPlatformSelection = ExtractPlatformSelectedItems(comparer);
		var previousSelection = new HashSet<object>(selectedItems, comparer);
		var newSelection = new List<object>();
		var addedToSelection = new HashSet<object>(comparer);

		HashSet<object>? equalSelectedRows = null;
		HashSet<object>? retainedEqualRows = null;
		HashSet<object>? keyedSelectionAliases = null;
		HashSet<object>? keyedSelectedRows = null;
		var matchingContainsOnlyRows = 0;
		if (comparer is not null)
		{
			foreach (var item in currentPlatformSelection)
			{
				// The list can consider a different displayed instance selected even when the
				// native snapshot needs reference identity to distinguish equal rows.
				if (previousSelection.Contains(item) || !selectedItems.Contains(item))
					continue;

				// A Contains-only custom list identifies the alias only when it has a single member.
				var index = selectedItems.Count == 1 ? 0 : selectedItems.IndexOf(item);
				if (index >= 0)
				{
					(keyedSelectionAliases ??= new(comparer)).Add(selectedItems[index]);
					(keyedSelectedRows ??= new(comparer)).Add(item);
				}
				else
				{
					(equalSelectedRows ??= new()).Add(item);
					if (containsOnly?.Rows.Contains(item) == true)
						matchingContainsOnlyRows++;
				}
			}
		}

		// These aliases were not displayed rows before the edit. Keep them as a set
		// only if none of the selected rows with an opaque key match was lost.
		var retainedContainsOnly = containsOnly is { } matches &&
			matchingContainsOnlyRows == matches.Rows.Count &&
			(keyedSelectionAliases is null || !matches.Aliases.Overlaps(keyedSelectionAliases))
				? containsOnly : null;

		// Keep existing items that are still selected (maintains their order)
		foreach (var existingItem in selectedItems)
		{
			var matchesEqualRow = equalSelectedRows?.Contains(existingItem) == true;
			if (currentPlatformSelection.Contains(existingItem) || matchesEqualRow ||
				keyedSelectionAliases?.Contains(existingItem) == true ||
				retainedContainsOnly?.Aliases.Contains(existingItem) == true)
			{
				newSelection.Add(existingItem);
				addedToSelection.Add(existingItem);
				if (matchesEqualRow)
					(retainedEqualRows ??= new()).Add(existingItem);
			}
		}

		// Append newly selected items (in platform but not in previous virtual selection)
		foreach (var item in currentPlatformSelection)
		{
			if (!previousSelection.Contains(item) && !addedToSelection.Contains(item) &&
				keyedSelectedRows?.Contains(item) != true &&
				retainedContainsOnly?.Rows.Contains(item) != true &&
				(retainedEqualRows?.Contains(item) != true || !selectedItems.Contains(item)))
			{
				newSelection.Add(item);
			}
		}

		return newSelection;
	}

	/// <summary>
	/// Extracts the actual data items from the platform's selected items,
	/// unwrapping <see cref="ItemTemplateContext2"/> wrappers when present.
	/// </summary>
	HashSet<object> ExtractPlatformSelectedItems(IEqualityComparer<object>? comparer = null)
	{
		var result = new HashSet<object>(comparer);
		foreach (var item in PlatformView.SelectedItems)
		{
			var selectedItem = item is ItemTemplateContext2 itc ? itc.Item : item;
			if (selectedItem is not null)
				result.Add(selectedItem);
		}
		return result;
	}

	HashSet<object> CapturePendingPlatformSelection()
	{
		return ExtractPlatformSelectedItems(_platformSelectionUpdateFromNative &&
			PlatformView.SelectionMode == ItemsViewSelectionMode.Multiple
				? _pendingNativeSelectionComparer ?? GetGroupedSelectionComparer()
				: null);
	}

	IEqualityComparer<object>? GetGroupedSelectionComparer() =>
		// Keep legacy value equality without tap opt-in; a custom list can distinguish equal row references.
		ItemsView.IsItemTapEnabled && GroupedRows is not null &&
		ItemsView.SelectedItems is not SelectionList { UsesDefaultContains: true }
			? PendingRowComparer.Instance
			: null;

	static class PendingRowComparer
	{
		// WinUI can return a new box for the same value.
		public static readonly IEqualityComparer<object> Instance = EqualityComparer<object>.Create(
			static (item, other) => ReferenceEquals(item, other) || (item is ValueType && object.Equals(item, other)),
			static item => item is ValueType ? item.GetHashCode() : ReferenceEqualityComparer.Instance.GetHashCode(item));
	}

	/// <summary>
	/// Reads the current virtual (MAUI) selection state and updates the platform (WinUI) selection accordingly.
	/// </summary>
	void UpdatePlatformSelection(bool useSelectionSet = false, HashSet<object>? pendingSelection = null, bool pendingFromNative = false)
	{
		if (((IElementHandler)this).PlatformView is null || ((IElementHandler)this).VirtualView is null)
		{
			return;
		}

		// When the WinUI ItemsView is not loaded (e.g. the page is hidden during navigation),
		// Select(index) calls silently fail because item containers are not realized.
		// Defer the selection update until the view is loaded again.
		if (!PlatformView.IsLoaded)
		{
			_selectionDirty = true;
			return;
		}

		var itemList = PlatformView.ItemsSource as ICollectionView;

		if (itemList is null)
		{
			return;
		}

		var wasIgnoringPlatformSelectionChange = _ignorePlatformSelectionChange;
		_ignorePlatformSelectionChange = true;

		switch (PlatformView.SelectionMode)
		{
			case ItemsViewSelectionMode.Single:
				var selectedItem = pendingSelection is null ? ItemsView.SelectedItem : pendingSelection.FirstOrDefault();
				if (selectedItem is null)
				{
					PlatformView.DeselectAll();
				}
				else
				{
					var selectedIndex = FindItemIndexInSource(itemList, selectedItem);
					if (selectedIndex >= 0)
					{
						PlatformView.Select(selectedIndex);
					}
				}

				break;
			case ItemsViewSelectionMode.Multiple:
				PlatformView.DeselectAll();

				var selectedItems = ItemsView.SelectedItems;
				var usesDefaultContains = selectedItems is SelectionList { UsesDefaultContains: true };
				HashSet<object?>? selection = null;
				if (pendingSelection is null && useSelectionSet &&
					usesDefaultContains && selectedItems.Count > 1)
				{
					selection = new HashSet<object?>(selectedItems.Count);
					for (var index = 0; index < selectedItems.Count; index++)
						selection.Add(selectedItems[index]);
				}

				// Use index-based access to avoid issues while the collection is updating.
				for (int index = 0; index < itemList.Count; index++)
				{
					var nativeItem = itemList[index];
					if ((nativeItem is ItemTemplateContext2 itemPair && IsSelected(itemPair.Item!)) || IsSelected(nativeItem))
					{
						PlatformView.Select(index);
					}
				}

				bool IsSelected(object item)
				{
					if (pendingSelection is null)
						return selection?.Contains(item) ?? selectedItems.Contains(item);

					// A queued reset reconciliation can prune the selection, but must not broaden custom membership.
					return pendingSelection.Contains(item) &&
						(pendingFromNative || usesDefaultContains || selectedItems.Contains(item));
				}

				break;
			case ItemsViewSelectionMode.None:
			case ItemsViewSelectionMode.Extended:
			default:
				break;
		}

		_ignorePlatformSelectionChange = wasIgnoringPlatformSelectionChange;
		UpdateVisualStates();
	}

	/// <summary>
	/// Finds the index without enumerating the projected <see cref="ICollectionView"/>. Returns -1 if the item is not found.
	/// </summary>
	static int FindItemIndexInSource(ICollectionView itemList, object targetItem)
	{
		for (int index = 0; index < itemList.Count; index++)
		{
			var nativeItem = itemList[index];
			var actualItem = nativeItem is ItemTemplateContext2 itc ? itc.Item : nativeItem;
			if (object.Equals(actualItem, targetItem))
			{
				return index;
			}
		}
		return -1;
	}
}

[WinRT.GeneratedBindableCustomProperty]
internal sealed partial class CollectionViewSelectionModeSource : INotifyPropertyChanged
{
	static readonly PropertyChangedEventArgs s_valueChanged = new(nameof(Value));
	ItemsViewSelectionMode _value;

	public ItemsViewSelectionMode Value
	{
		get => _value;
		set
		{
			if (_value == value)
				return;

			_value = value;
			PropertyChanged?.Invoke(this, s_valueChanged);
		}
	}

	public event PropertyChangedEventHandler? PropertyChanged;
}
