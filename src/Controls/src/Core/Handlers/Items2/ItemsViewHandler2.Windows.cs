using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WASDKScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility;
using WItemsView = Microsoft.UI.Xaml.Controls.ItemsView;
using WScrollPresenter = Microsoft.UI.Xaml.Controls.Primitives.ScrollPresenter;
using WRect = Windows.Foundation.Rect;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.Controls.Handlers.Items2;
/// <summary>
/// Base handler for ItemsView controls on Windows, providing item source management,
/// layout, scrolling, snap points, empty views, headers, and footers.
/// </summary>
public abstract class ItemsViewHandler2<TItemsView> : ViewHandler<TItemsView, WItemsView> where TItemsView : ItemsView
{
	internal override bool IsFrameworkHandlerType => FrameworkHandlerTypes.IsDeclaredInControls(this);

	/// <summary>
	/// Alignment ratio that positions the item at the start (top/left) of the viewport.
	/// </summary>
	const double AlignToStart = 0.0;

	/// <summary>
	/// Alignment ratio that positions the item at the center of the viewport.
	/// </summary>
	const double AlignToCenter = 0.5;

	/// <summary>
	/// Alignment ratio that positions the item at the end (bottom/right) of the viewport.
	/// </summary>
	const double AlignToEnd = 1.0;

	CollectionViewSource? _collectionViewSource;
	IList? _itemsSource;
	ItemFactory? _itemFactory;
	bool _preserveViewportOnSourceUpdate;

	FrameworkElement? _emptyView;
	View? _mauiEmptyView;
	bool _emptyViewDisplayed;
	double _previousHorizontalOffset;
	double _previousVerticalOffset;

	FrameworkElement? _footer;
	View? _mauiFooter;
	bool _footerDisplayed;

	FrameworkElement? _header;
	View? _mauiHeader;
	bool _headerDisplayed;

	ScrollViewer? _scrollViewer;
	(int Index, object Row, double Ratio, int Attempts)? _pendingHorizontalAlignment;
	const int HorizontalAlignmentAttempts = 3;
	int _headerScrollRequest;
	PointerEventHandler? _cancelHeaderAlignmentOnPointer;
	bool _isGroupHeaderScrolling;
	bool _isScrollInProgress;
	bool _isRaisingViewChanged;

	int _lastRemainingItemsThresholdIndex = -1;

	WeakNotifyPropertyChangedProxy? _layoutPropertyChangedProxy;
	PropertyChangedEventHandler? _layoutPropertyChanged;
	WeakNotifyCollectionChangedProxy? _itemsChangedProxy;
	NotifyCollectionChangedEventHandler? _itemsChanged;
	bool _isScrollingForItemsUpdate;
	SnapPointsType _snapPointsType;
	SnapPointsAlignment _snapPointsAlignment;
	bool _isSnapping; // guard against re-entrant snap from our own ChangeView
	int _pendingScrollToIndex = -1;
	int _itemsUpdateScrollGeneration;
	RoutedEventHandler? _pendingLoadedHandler;
	protected TItemsView ItemsView => VirtualView;
	protected TItemsView Element => VirtualView;

	protected abstract IItemsLayout Layout { get; }

	bool IsLayoutHorizontal => Layout switch
	{
		LinearItemsLayout linearLayout => linearLayout.Orientation == ItemsLayoutOrientation.Horizontal,
		GridItemsLayout gridLayout => gridLayout.Orientation == ItemsLayoutOrientation.Horizontal,
		_ => false
	};

	public ItemsViewHandler2() : base(ItemsViewMapper)
	{

	}

	public ItemsViewHandler2(PropertyMapper? mapper = null) : base(mapper ?? ItemsViewMapper)
	{

	}

	public static PropertyMapper<TItemsView, ItemsViewHandler2<TItemsView>> ItemsViewMapper = new(ViewMapper)
	{
		[Controls.ItemsView.ItemsSourceProperty.PropertyName] = MapItemsSource,
		[Controls.ItemsView.HorizontalScrollBarVisibilityProperty.PropertyName] = MapHorizontalScrollBarVisibility,
		[Controls.ItemsView.VerticalScrollBarVisibilityProperty.PropertyName] = MapVerticalScrollBarVisibility,
		[Controls.ItemsView.ItemTemplateProperty.PropertyName] = MapItemTemplate,
		[Controls.ItemsView.EmptyViewProperty.PropertyName] = MapEmptyView,
		[Controls.ItemsView.EmptyViewTemplateProperty.PropertyName] = MapEmptyViewTemplate,
		[Controls.ItemsView.FlowDirectionProperty.PropertyName] = MapFlowDirection,
		[Controls.ItemsView.IsVisibleProperty.PropertyName] = MapIsVisible,
		[Controls.ItemsView.ItemsUpdatingScrollModeProperty.PropertyName] = MapItemsUpdatingScrollMode,
		[Controls.StructuredItemsView.ItemsLayoutProperty.PropertyName] = MapItemsLayout,
		[Controls.StructuredItemsView.HeaderProperty.PropertyName] = MapHeader,
		[Controls.StructuredItemsView.HeaderTemplateProperty.PropertyName] = MapHeaderTemplate,
		[Controls.StructuredItemsView.FooterProperty.PropertyName] = MapFooter,
		[Controls.StructuredItemsView.FooterTemplateProperty.PropertyName] = MapFooterTemplate,
		[nameof(IView.IsEnabled)] = MapIsEnabled,
	};

	bool _scrollUpdatePending;

	public static void MapItemsSource(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.UpdateItemsSource();
	}

	// Whole-list fade for the directly-disabled case (CollectionView.IsEnabled = false),
	// matching CV1's behavior on Windows. The per-ItemContainer Disabled VisualState fade
	// is suppressed app-wide via the ItemContainerDisabledOpacity = 1.0 override in
	// ItemsViewStyles.xaml so a parent-cascade disable (e.g. RefreshView.IsEnabled = false)
	// does NOT fade items — that scenario doesn't invoke this mapper because MAUI's
	// VirtualView.IsEnabled remains true. Here we only fade when the user explicitly
	// disables the CollectionView itself, by applying the fade to MauiItemsView as a whole.
	// The default ViewHandler.MapIsEnabled is still invoked first to preserve WinUI's
	// IsEnabled = false semantics (input blocking, focus, automation).
	// Declared as 'static new' to suppress CS0108 (this hides the inherited public
	// ViewHandler.MapIsEnabled); kept private so it does not appear in the public API
	// surface (no PublicAPI.Unshipped.txt entry needed).
	// Fixes: https://github.com/dotnet/maui/issues/28343
	static new void MapIsEnabled(IViewHandler handler, IView view)
	{
		ViewHandler.MapIsEnabled(handler, view);

		if (handler.PlatformView is MauiItemsView miv)
			miv.Opacity = view.IsEnabled ? 1.0 : 0.3;
	}

	// Intentionally empty: ItemsUpdatingScrollMode is handled during scroll events
	// via ApplyItemsUpdatingScrollMode, not as a direct property map.
	public static void MapItemsUpdatingScrollMode(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
	}

	public static void MapHorizontalScrollBarVisibility(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.UpdateHorizontalScrollBarVisibility();
	}

	public static void MapVerticalScrollBarVisibility(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.UpdateVerticalScrollBarVisibility();
	}

	public static void MapItemTemplate(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		// Only invalidate cache if:
		// 1. ItemSizingStrategy is MeasureFirstItem
		// 2. Control is already loaded (runtime template change, not initial load)
		if (handler is CollectionViewHandler2 cvHandler && itemsView is CollectionView cv &&
		cv.ItemSizingStrategy == ItemSizingStrategy.MeasureFirstItem && itemsView.IsLoadedOnPlatform())
		{
			cvHandler.InvalidateFirstItemSize();
		}

		handler.UpdateItemsSource();
	}

	public static void MapEmptyView(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.UpdateEmptyView();
	}

	public static void MapEmptyViewTemplate(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.UpdateEmptyView();
	}

	public static void MapFlowDirection(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.PlatformView.UpdateFlowDirection(itemsView);
	}

	public static void MapIsVisible(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.PlatformView.UpdateVisibility(itemsView);
		handler.UpdateEmptyViewVisibility();
	}

	public static void MapItemsLayout(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.UpdateItemsLayout();
	}

	public static void MapHeader(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.UpdateHeader();
	}

	public static void MapHeaderTemplate(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.UpdateHeader();
	}

	public static void MapFooter(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.UpdateFooter();
	}

	public static void MapFooterTemplate(ItemsViewHandler2<TItemsView> handler, ItemsView itemsView)
	{
		handler.UpdateFooter();
	}

	protected override WItemsView CreatePlatformView()
	{
		var itemsView = SelectListViewBase();

		return itemsView;
	}

	protected override void ConnectHandler(WItemsView platformView)
	{
		platformView.PreviewKeyDown += OnHeaderScrollPreviewKeyDown;
		base.ConnectHandler(platformView);

		if (Layout is not null)
		{
			_layoutPropertyChanged ??= LayoutPropertyChanged;
			_layoutPropertyChangedProxy = new WeakNotifyPropertyChangedProxy(Layout, _layoutPropertyChanged);
		}
		else
		{
			_layoutPropertyChangedProxy?.Unsubscribe();
			_layoutPropertyChangedProxy = null;
		}

		VirtualView.ScrollToRequested += ScrollToRequested;
		FindScrollViewer();
	}


	protected override void DisconnectHandler(WItemsView platformView)
	{
		platformView.PreviewKeyDown -= OnHeaderScrollPreviewKeyDown;
		CancelHeaderAlignment();
		// Phase 1: Unsubscribe ALL events first to prevent callbacks during cleanup
		if (platformView is MauiItemsView mauiItemsView)
		{
			mauiItemsView.CleanUpAutomationEvents();
		}

		_itemsChangedProxy?.Unsubscribe();
		_itemsChangedProxy = null;

		if (_scrollViewer is not null)
		{
			_scrollViewer.ViewChanged -= ScrollViewChanged;
			_scrollViewer.ViewChanging -= OnScrollViewerViewChanging;
			RemoveHeaderAlignmentHandlers(_scrollViewer);
			_scrollViewer = null;
		}

		// Unsubscribe pending Loaded handler if ScrollView wasn't found yet
		if (_pendingLoadedHandler is not null)
		{
			platformView.Loaded -= _pendingLoadedHandler;
			_pendingLoadedHandler = null;
		}

		if (_scrollUpdatePending)
		{
			platformView.LayoutUpdated -= OnLayoutUpdated;
			_scrollUpdatePending = false;
		}

		_layoutPropertyChangedProxy?.Unsubscribe();
		_layoutPropertyChangedProxy = null;

		if (VirtualView is not null)
		{
			VirtualView.ScrollToRequested -= ScrollToRequested;
		}

		// Safe subscription cleanup only — do NOT call CleanUpCollectionViewSource() here.
		//
		// CleanUpCollectionViewSource() performs two operations that trigger WinUI side effects
		// during teardown:
		//   1. Sets _collectionViewSource.Source = null → causes WinUI to recycle/release elements
		//   2. Calls PlatformView.GetChildren<ItemContentControl>() → triggers element enumeration
		//      while the ItemsRepeater is tearing down, leading to collection change notifications
		//      and potential InvalidOperationException.
		//
		// The CleanUp() methods below are safe because they ONLY unsubscribe event handlers
		// (CollectionChanged, group change notifications) without touching WinUI state.
		if (_collectionViewSource?.Source is ObservableItemTemplateCollection2 observableCollection)
		{
			observableCollection.CleanUp();
		}
		else if (_collectionViewSource?.Source is GroupedItemTemplateCollection2 groupedCollection)
		{
			groupedCollection.CleanUp();

		}

		_itemFactory?.CleanUp();
		_itemFactory = null;
		_nativeItemTemplate = null;

		if (platformView is MauiItemsView supplementaryHost)
		{
			supplementaryHost.SetEmptyView(null, null);
			supplementaryHost.SetHeader(null);
			supplementaryHost.SetFooter(null);
		}

		// Clean up logical children for empty view, header, and footer to prevent memory leaks
		if (_mauiEmptyView is not null && _emptyViewDisplayed)
		{
			ItemsView?.RemoveLogicalChild(_mauiEmptyView);
		}
		_mauiEmptyView?.Handler?.DisconnectHandler();
		_mauiEmptyView = null;
		_emptyView = null;
		_emptyViewDisplayed = false;

		if (_mauiHeader is not null && _headerDisplayed)
		{
			ItemsView?.RemoveLogicalChild(_mauiHeader);
		}
		_mauiHeader = null;
		_header = null;
		_headerDisplayed = false;

		if (_mauiFooter is not null && _footerDisplayed)
		{
			ItemsView?.RemoveLogicalChild(_mauiFooter);
		}
		_mauiFooter = null;
		_footer = null;
		_footerDisplayed = false;

		base.DisconnectHandler(platformView);
	}

	CollectionViewSource CreateCollectionViewSource(GroupedItemTemplateCollection2? previousUntemplatedRows)
	{
		var itemsSource = Element.ItemsSource;
		var itemTemplate = Element.ItemTemplate;

		if (itemTemplate is not null && itemsSource is not null)
		{
			if (ItemsView is GroupableItemsView groupableItemsView && groupableItemsView.IsGrouped
				&& IsItemsSourceGrouped(itemsSource))
			{
				return new CollectionViewSource
				{
					Source = TemplatedItemSourceFactory2.CreateGrouped(itemsSource, itemTemplate,
						groupableItemsView.GroupHeaderTemplate, groupableItemsView.GroupFooterTemplate,
						Element, mauiContext: MauiContext)
						,
					IsSourceGrouped = false
				};
			}

			else
			{
				var flattenedSource = itemsSource;
				if (itemsSource is not null && IsItemsSourceGrouped(itemsSource))
				{
					flattenedSource = FlattenGroupedItemsSource(itemsSource);
				}
				return new CollectionViewSource
				{
					Source = TemplatedItemSourceFactory2.Create(flattenedSource, itemTemplate, Element, mauiContext: MauiContext),
					IsSourceGrouped = false
				};
			}
		}

		// When IsGrouped=true but no ItemTemplate, flatten the grouped source so that
		// the WinUI ItemsView (which doesn't support native grouping) can display the
		// individual items. Without this, the raw grouped collections are set as the source
		// but ItemsView cannot render them, resulting in an empty list.
		if (itemsSource is not null &&
			ItemsView is GroupableItemsView groupable && groupable.IsGrouped &&
			(previousUntemplatedRows?.CanReuseOuterSnapshot(itemsSource) == true || IsItemsSourceGrouped(itemsSource)))
		{
			HasUntemplatedGroupedRows = true;
			return new CollectionViewSource
			{
				Source = new GroupedItemTemplateCollection2(itemsSource, null, null, null, Element,
					observeChanges: groupable.IsItemTapEnabled, previousUntemplatedRows: previousUntemplatedRows),
				IsSourceGrouped = false
			};
		}

		return new CollectionViewSource
		{
			Source = itemsSource is null or IList ? itemsSource : new ListProxy(itemsSource, dispatcher: Element.Dispatcher),
			IsSourceGrouped = false
		};
	}

	bool IsItemsSourceGrouped(object itemsSource)
	{
		if (itemsSource is IEnumerable enumerable)
		{
			foreach (var item in enumerable)
			{
				if (item is IEnumerable && item is not string)
				{
					return true;
				}
				break;
			}
		}
		return false;
	}

	IEnumerable FlattenGroupedItemsSource(IEnumerable groupedSource)
	{
		return groupedSource.Cast<object>().
			Where(group => group is IEnumerable && group is not string).
			SelectMany(group => ((IEnumerable)group).Cast<object>()).
			ToList();
	}

	internal GroupedItemTemplateCollection2? GroupedRows =>
		_collectionViewSource?.Source as GroupedItemTemplateCollection2;

	internal bool HasUntemplatedGroupedRows { get; private set; }

	private protected bool IsPreservingViewportOnSourceUpdate => _preserveViewportOnSourceUpdate;

	internal void UpdateItemsSourcePreservingViewport()
	{
		_preserveViewportOnSourceUpdate = true;
		try
		{
			UpdateValue(nameof(Controls.ItemsView.ItemsSource));
		}
		finally
		{
			_preserveViewportOnSourceUpdate = false;
		}
	}

	protected virtual void UpdateItemsSource()
	{
		// Consume the request before rebuilding so a reentrant source change still resets the viewport.
		var preserveViewport = _preserveViewportOnSourceUpdate;
		_preserveViewportOnSourceUpdate = false;
		CancelHeaderAlignment();
		if (PlatformView is not { } platformView)
		{
			return;
		}

		var scrollViewer = preserveViewport ? _scrollViewer : null;
		var horizontalOffset = scrollViewer?.HorizontalOffset ?? 0;
		var verticalOffset = scrollViewer?.VerticalOffset ?? 0;

		var previousUntemplatedRows = preserveViewport && HasUntemplatedGroupedRows ? GroupedRows : null;

		// Save reference before cleanup nulls the field
		var oldCollectionViewSource = _collectionViewSource;

		// Safe cleanup: unsubscribe events, clean up collections and factory.
		CleanUpCollectionViewSource();

		// Create the new CollectionViewSource
		_collectionViewSource = CreateCollectionViewSource(previousUntemplatedRows);
		_itemsSource = _collectionViewSource?.Source as IList;

		if (_collectionViewSource?.Source is INotifyCollectionChanged incc and not GroupedItemTemplateCollection2 { ObservesChanges: false })
		{
			_itemsChanged ??= ItemsChanged;
			_itemsChangedProxy = new WeakNotifyCollectionChangedProxy(incc, _itemsChanged);
		}

		// Set up the new ItemTemplate
		if (VirtualView.ItemTemplate is not null)
		{
			var platformTemplate = PlatformView.ItemTemplate;
			if (platformTemplate is not (ItemFactory or DefaultItemFactory))
			{
				_nativeItemTemplate = platformTemplate;
			}

			_itemFactory = new ItemFactory(Element);
			PlatformView.ItemTemplate = _itemFactory;
		}
		else if (PlatformView.ItemTemplate is ItemFactory)
		{
			// Without a native template to restore, leave it unset only before the repeater exists.
			PlatformView.ItemTemplate = _nativeItemTemplate ?? (PlatformView is MauiItemsView { ItemsRepeaterControl: null }
				? null
				: new DefaultItemFactory(Element));
		}

		// A CollectionViewSource with no Source does not provide a usable WinUI view.
		PlatformView.ItemsSource = _collectionViewSource?.Source is null ? null : _collectionViewSource.View;
		(PlatformView as MauiItemsView)?.InvalidateAutomationSetProperties();

		if (PlatformView is MauiItemsView mauiItemsViewFlat)
		{
			// The 'as ObservableItemTemplateCollection2' cast intentionally returns null for
			// grouped sources (which use GroupedItemTemplateCollection2, not
			// ObservableItemTemplateCollection2). Null is the correct sentinel for
			// PerformReorder to skip the MoveItemAndSyncSource fast path for grouped lists.
			mauiItemsViewFlat.FlatTemplateCollection =
				_collectionViewSource?.Source as ObservableItemTemplateCollection2;
			mauiItemsViewFlat.GroupedTemplateCollection =
				_collectionViewSource?.Source as GroupedItemTemplateCollection2;
		}

		// Now safely null the old Source — PlatformView no longer references it,
		// so the CollectionChanged(Reset) it fires won't cause WinUI side effects.
		if (oldCollectionViewSource is not null)
		{
			oldCollectionViewSource.Source = null;
		}

		if (!preserveViewport)
		{
			_scrollViewer?.ChangeView(0, 0, null, disableAnimation: true);
			_previousHorizontalOffset = 0;
			_previousVerticalOffset = 0;
		}

		var source = _collectionViewSource;
		UpdateEmptyViewVisibility();

		if (scrollViewer is not null && (horizontalOffset != 0 || verticalOffset != 0) &&
			ReferenceEquals(_collectionViewSource, source) && ReferenceEquals(_scrollViewer, scrollViewer))
		{
			// Restore against the replacement projection's extent, not the old layout.
			platformView.UpdateLayout();
			if (ReferenceEquals(_collectionViewSource, source) && ReferenceEquals(_scrollViewer, scrollViewer))
				scrollViewer.ChangeView(horizontalOffset, verticalOffset, null, disableAnimation: true);
		}
	}

	void CleanUpCollectionViewSource()
	{
		HasUntemplatedGroupedRows = false;

		if (PlatformView is MauiItemsView mauiItemsViewClean)
		{
			mauiItemsViewClean.FlatTemplateCollection = null;
			mauiItemsViewClean.GroupedTemplateCollection = null;
		}

		// Clean up the recycle pool in the old ItemFactory to release pooled elements
		_itemFactory?.CleanUp();
		_itemFactory = null;

		if (_collectionViewSource is not null)
		{
			if (_collectionViewSource.Source is ObservableItemTemplateCollection2 observableItemTemplateCollection)
			{
				observableItemTemplateCollection.CleanUp();
			}
			else if (_collectionViewSource.Source is GroupedItemTemplateCollection2 groupedItemTemplateCollection)
			{
				groupedItemTemplateCollection.CleanUp();
			}

			_itemsChangedProxy?.Unsubscribe();
			_itemsChangedProxy = null;

			_collectionViewSource.Source = null;
			_collectionViewSource = null;
		}

		// Remove all children inside the ItemsSource
		if (VirtualView is not null && PlatformView is not null)
		{
			var itemsView = PlatformView;
			DependencyObject? itemsHost = itemsView is MauiItemsView mauiItemsView
				? mauiItemsView.ItemsRepeaterControl
				: itemsView;

			if (itemsHost is not null)
			{
				foreach (var itemContainer in itemsHost.GetChildren<ItemContainer>())
				{
					if (itemContainer?.Child is ElementWrapper wrapper && wrapper.VirtualView is View mauiView &&
						(!ReferenceEquals(itemsHost, itemsView) || IsOwnedByItemsView(itemContainer, itemsView)))
					{
						// An unloaded items view (e.g. a cached Shell page whose ItemsSource is
						// reset in OnAppearing) reuses these realized wrappers when it loads again,
						// so keep their views recreatable there (#40414). While loaded, fully
						// release them so measurement cannot recreate retired content (#40655).
						if (wrapper.IsLoaded)
						{
							wrapper.ReleaseContent();
						}
						else
						{
							wrapper.DetachContent();
						}

						mauiView.DisconnectHandlers();
						VirtualView.RemoveLogicalChild(mauiView);
					}
				}
			}

			foreach (var item in PlatformView.GetChildren<ItemContentControl>())
			{
				if (item is not null)
				{
					var element = item.GetVisualElement();
					VirtualView.RemoveLogicalChild(element);
				}
			}
		}
	}

	static bool IsOwnedByItemsView(ItemContainer container, WItemsView itemsView)
	{
		// A custom template can host another ItemsView alongside its own repeater.
		for (var parent = VisualTreeHelper.GetParent(container); parent is not null; parent = VisualTreeHelper.GetParent(parent))
		{
			if (parent is WItemsView owner)
				return ReferenceEquals(owner, itemsView);
		}

		return false;
	}

	void ItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		CancelHeaderAlignment();
		// Skip if handler is disconnected
		if (PlatformView is null || VirtualView is null)
		{
			return;
		}

		// During drag-drop reorder, MoveItemAndSyncSource fires CollectionChanged(Remove) then
		// CollectionChanged(Add) on the template collection. Without this guard those events would
		// trigger ApplyItemsUpdatingScrollMode → StartBringItemIntoView(0), scrolling the list
		// to the top (KeepItemsInView is the default mode = 0). IsReordering is set synchronously
		// before any collection mutation, so this check reliably catches those spurious events.
		if (PlatformView is MauiItemsView { IsReordering: true })
		{
			return;
		}

		UpdateEmptyViewVisibility();
		(PlatformView as MauiItemsView)?.InvalidateAutomationSetProperties();

		if (e.Action == NotifyCollectionChangedAction.Add || e.Action == NotifyCollectionChangedAction.Reset)
		{
			_lastRemainingItemsThresholdIndex = -1;
		}

		if (!_scrollUpdatePending && PlatformView is not null)
		{
			_scrollUpdatePending = true;

			PlatformView.LayoutUpdated += OnLayoutUpdated;
		}
	}
	void OnLayoutUpdated(object? s, object args)
	{
		if (!_scrollUpdatePending)
		{
			return;
		}

		if (PlatformView is null)
		{
			_scrollUpdatePending = false;
			return;
		}

		PlatformView.LayoutUpdated -= OnLayoutUpdated;
		_scrollUpdatePending = false;
		ApplyItemsUpdatingScrollMode();
	}

	void ApplyItemsUpdatingScrollMode()
	{
		if (PlatformView is null || VirtualView is null)
		{
			return;
		}

		if (VirtualView.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepScrollOffset)
		{
			return;
		}

		// Collapsed views can be loaded without an ItemsRepeater; WinUI cannot scroll them.
		if (!PlatformView.IsLoaded || PlatformView.Visibility != WVisibility.Visible)
		{
			return;
		}

		if (_itemsSource is null || _itemsSource.Count == 0)
		{
			return;
		}

		// Get the actual count from the CollectionView's view
		var viewCount = _collectionViewSource?.View?.Count ?? 0;
		if (viewCount == 0)
		{
			return;
		}

		// Capture before forcing layout: layout can run app callbacks (e.g. SizeChanged) that call
		// ScrollTo, and that explicit scroll must not be overridden by this older collection update.
		var generation = _itemsUpdateScrollGeneration;

		// Force layout update to ensure items are properly positioned
		PlatformView.UpdateLayout();

		if (generation != _itemsUpdateScrollGeneration ||
			((IElementHandler)this).PlatformView is null ||
			((IElementHandler)this).VirtualView is null)
		{
			return;
		}

		// With no overflow, bringing an item into view only scrolls ancestor ScrollViewers.
		if (_scrollViewer is null ||
			(IsLayoutHorizontal ? _scrollViewer.ScrollableWidth : _scrollViewer.ScrollableHeight) <= 0)
		{
			return;
		}

		if (VirtualView.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepItemsInView)
		{
			_isScrollingForItemsUpdate = true;

			// Use dispatcher to ensure the scroll happens after layout is fully complete
			VirtualView.Dispatcher.Dispatch(() =>
			{
				if (PlatformView is null || !PlatformView.IsLoaded || generation != _itemsUpdateScrollGeneration)
				{
					return;
				}

				// Keeps the first item in the list displayed when new items are added.
				BringItemIntoView(PlatformView, 0, new BringIntoViewOptions()
				{
					AnimationDesired = false,
					VerticalAlignmentRatio = AlignToStart,
					HorizontalAlignmentRatio = AlignToStart
				});
			});
		}
		else if (VirtualView.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView)
		{
			_isScrollingForItemsUpdate = true;

			// Use the view count to ensure we're scrolling to the correct last item
			var lastIndex = viewCount - 1;
			if (lastIndex >= 0)
			{
				_pendingScrollToIndex = lastIndex;

				// Use dispatcher to ensure the scroll happens after layout is fully complete
				VirtualView.Dispatcher.Dispatch(() =>
				{
					if (generation != _itemsUpdateScrollGeneration)
					{
						return;
					}

					if (PlatformView is null || !PlatformView.IsLoaded || _pendingScrollToIndex < 0)
					{
						_pendingScrollToIndex = -1;
						return;
					}

					var currentViewCount = _collectionViewSource?.View?.Count ?? 0;
					var scrollIndex = Math.Min(_pendingScrollToIndex, currentViewCount - 1);

					if (scrollIndex >= 0)
					{
						BringItemIntoView(PlatformView, scrollIndex, new BringIntoViewOptions()
						{
							AnimationDesired = false,
							VerticalAlignmentRatio = AlignToEnd,
							HorizontalAlignmentRatio = AlignToEnd
						});
					}

					_pendingScrollToIndex = -1;
				});
			}
		}
	}

	MauiItemsView SelectListViewBase()
	{
		var itemsView = new MauiItemsView()
		{
			Layout = CreateItemsLayout()
		};

		if (IsLayoutHorizontal)
		{
			ScrollViewer.SetHorizontalScrollMode(itemsView, UI.Xaml.Controls.ScrollMode.Enabled);
			ScrollViewer.SetHorizontalScrollBarVisibility(itemsView, WASDKScrollBarVisibility.Visible);

			ScrollViewer.SetVerticalScrollMode(itemsView, UI.Xaml.Controls.ScrollMode.Disabled);
			ScrollViewer.SetVerticalScrollBarVisibility(itemsView, WASDKScrollBarVisibility.Disabled);

		}
		else
		{
			ScrollViewer.SetHorizontalScrollMode(itemsView, UI.Xaml.Controls.ScrollMode.Disabled);
			ScrollViewer.SetHorizontalScrollBarVisibility(itemsView, WASDKScrollBarVisibility.Disabled);

			ScrollViewer.SetVerticalScrollMode(itemsView, UI.Xaml.Controls.ScrollMode.Enabled);
			ScrollViewer.SetVerticalScrollBarVisibility(itemsView, WASDKScrollBarVisibility.Visible);
		}

		itemsView.SetLayoutOrientation(IsLayoutHorizontal);
		return itemsView;
	}

	protected void UpdateItemsLayout()
	{
		CancelHeaderAlignment();
		FindScrollViewer();

		// Unsubscribe from the old layout's property changes and subscribe to the new layout
		_layoutPropertyChangedProxy?.Unsubscribe();
		_layoutPropertyChangedProxy = null;

		if (Layout is not null)
		{
			_layoutPropertyChanged ??= LayoutPropertyChanged;
			_layoutPropertyChangedProxy = new WeakNotifyPropertyChangedProxy(Layout, _layoutPropertyChanged);
		}

		PlatformView.Layout = CreateItemsLayout();

		// Update header/footer orientation
		if (PlatformView is MauiItemsView mauiItemsView)
		{
			if (IsLayoutHorizontal)
			{
				ScrollViewer.SetHorizontalScrollMode(mauiItemsView, UI.Xaml.Controls.ScrollMode.Enabled);
				ScrollViewer.SetVerticalScrollMode(mauiItemsView, UI.Xaml.Controls.ScrollMode.Disabled);
			}
			else
			{
				ScrollViewer.SetHorizontalScrollMode(mauiItemsView, UI.Xaml.Controls.ScrollMode.Disabled);
				ScrollViewer.SetVerticalScrollMode(mauiItemsView, UI.Xaml.Controls.ScrollMode.Enabled);
			}

			mauiItemsView.SetLayoutOrientation(IsLayoutHorizontal);
		}

		UpdateVerticalScrollBarVisibility();
		UpdateHorizontalScrollBarVisibility();
		UpdateEmptyView();
		UpdateSnapPoints();
	}

	UI.Xaml.Controls.Layout CreateItemsLayout()
	{
		switch (Layout)
		{
			case GridItemsLayout gridItemsLayout:
				return CreateGridView(gridItemsLayout);
			case LinearItemsLayout listItemsLayout:
				return CreateStackLayout(listItemsLayout);
			default:
				break;
		}

		throw new NotImplementedException("The layout is not implemented");
	}

	static UI.Xaml.Controls.StackLayout CreateStackLayout(LinearItemsLayout listItemsLayout)
	{
		return new UI.Xaml.Controls.StackLayout()
		{
			Orientation = listItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal
					? Orientation.Horizontal : Orientation.Vertical,
			Spacing = listItemsLayout.ItemSpacing
		};
	}

	UniformGridLayout CreateGridView(GridItemsLayout gridItemsLayout)
	{
		// Use custom layout for grouped items to handle headers/footers spanning full width
		bool isGrouped = ItemsView is GroupableItemsView groupableItemsView && groupableItemsView.IsGrouped;

		UniformGridLayout layout = isGrouped
			? new GroupableUniformGridLayout()
			: new UniformGridLayout();

		layout.Orientation = gridItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal
			? Orientation.Vertical : Orientation.Horizontal;
		layout.MaximumRowsOrColumns = gridItemsLayout.Span;
		layout.MinColumnSpacing = gridItemsLayout.HorizontalItemSpacing;
		layout.MinRowSpacing = gridItemsLayout.VerticalItemSpacing;
		bool noTemplate = ItemsView.ItemTemplate is null;
		bool isMeasureAllItems = ItemsView is CollectionView cv && cv.ItemSizingStrategy == ItemSizingStrategy.MeasureAllItems;

		bool isHorizontalLayout = gridItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal;
		// Uniform stretching gives an untemplated horizontal grid enough width to scroll,
		// but on a vertical grid it also inflates row height and creates large blank gaps.
		layout.ItemsStretch = (isHorizontalLayout && noTemplate && isMeasureAllItems)
			? UniformGridLayoutItemsStretch.Uniform
			: UniformGridLayoutItemsStretch.Fill;
		layout.ItemsJustification = UniformGridLayoutItemsJustification.Start;


		ApplyMinItemSizeForSpan(layout, gridItemsLayout);
		return layout;
	}

	/// <summary>
	/// Computes and applies MinItemWidth/MinItemHeight to work around a WinUI UniformGridLayout bug
	/// where two internal formulas disagree on items-per-line when ItemsStretch=Fill:
	///   - GetItemsPerLine uses: floor((available + spacing) / (minWidth + spacing))
	///   - CalculateExtraPixelsInLine uses: floor(available / (minWidth + spacing))
	/// The more restrictive formula sees fewer items and inflates the effective width, causing
	/// fewer columns than requested. By using floor(crossAxisSize / span) - spacing as MinItemWidth,
	/// both formulas agree on the correct number of columns.
	/// See: https://github.com/microsoft/microsoft-ui-xaml/blob/main/src/controls/dev/Repeater/UniformGridLayout.cpp
	/// </summary>
	void ApplyMinItemSizeForSpan(UniformGridLayout layout, GridItemsLayout gridItemsLayout)
	{
		// Only apply when an explicit cross-axis size is set on the CollectionView
		bool isHorizontal = gridItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal;
		double crossAxisSize = isHorizontal
			? VirtualView.HeightRequest
			: VirtualView.WidthRequest;

		if (crossAxisSize <= 0 || double.IsNaN(crossAxisSize))
			return;

		int span = gridItemsLayout.Span;
		double spacing = isHorizontal
			? gridItemsLayout.VerticalItemSpacing
			: gridItemsLayout.HorizontalItemSpacing;

		// Formula: floor(crossAxisSize / span) - spacing
		// This ensures both WinUI internal formulas agree on the correct number of columns.
		double minItemSize = Math.Floor(crossAxisSize / span) - spacing;
		if (minItemSize <= 0)
			return;

		if (isHorizontal)
			layout.MinItemHeight = minItemSize;
		else
			layout.MinItemWidth = minItemSize;
	}

	void FindScrollViewer()
	{
		if (PlatformView is null)
		{
			return;
		}

		var scrollViewer = PlatformView.GetFirstDescendant<ScrollViewer>();
		if (scrollViewer is not null)
		{
			OnScrollViewerFound(scrollViewer);
			return;
		}

		// Unsubscribe any previous pending Loaded handler
		if (_pendingLoadedHandler is not null)
		{
			PlatformView.Loaded -= _pendingLoadedHandler;
		}

		_pendingLoadedHandler = (sender, e) =>
		{
			var lv = (WItemsView)sender;
			lv.Loaded -= _pendingLoadedHandler;
			_pendingLoadedHandler = null;
			FindScrollViewer();
		};

		PlatformView.Loaded += _pendingLoadedHandler;
	}

	void OnScrollViewerFound(ScrollViewer scrollViewer)
	{
		if (_scrollViewer == scrollViewer)
		{
			return;
		}

		if (_scrollViewer is not null)
		{
			_scrollViewer.ViewChanged -= ScrollViewChanged;
			_scrollViewer.ViewChanging -= OnScrollViewerViewChanging;
			RemoveHeaderAlignmentHandlers(_scrollViewer);
		}

		CancelHeaderAlignment();
		_isScrollInProgress = false;
		_scrollViewer = scrollViewer;
		_scrollViewer.ViewChanged += ScrollViewChanged;
		_scrollViewer.ViewChanging += OnScrollViewerViewChanging;
		_cancelHeaderAlignmentOnPointer ??= (_, _) => CancelHeaderAlignment();
		scrollViewer.AddHandler(UIElement.PointerPressedEvent, _cancelHeaderAlignmentOnPointer, true);
		scrollViewer.AddHandler(UIElement.PointerWheelChangedEvent, _cancelHeaderAlignmentOnPointer, true);

		UpdateVerticalScrollBarVisibility();
		UpdateHorizontalScrollBarVisibility();
		UpdateSnapPoints();
	}

	void LayoutPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == GridItemsLayout.SpanProperty.PropertyName)
		{
			UpdateItemsLayoutSpan();
		}
		else if (e.PropertyName == GridItemsLayout.HorizontalItemSpacingProperty.PropertyName || e.PropertyName == GridItemsLayout.VerticalItemSpacingProperty.PropertyName)
		{
			UpdateItemsLayoutItemSpacing();
		}
		else if (e.PropertyName == LinearItemsLayout.ItemSpacingProperty.PropertyName)
		{
			UpdateItemsLayoutItemSpacing();
		}
		else if (e.PropertyName == nameof(ItemsLayout.SnapPointsType) ||
				 e.PropertyName == nameof(ItemsLayout.SnapPointsAlignment))
		{
			UpdateSnapPoints();
		}
	}

	void UpdateItemsLayoutSpan()
	{
		if (PlatformView.Layout is UniformGridLayout listViewLayout &&
			Layout is GridItemsLayout gridItemsLayout)
		{
			listViewLayout.MaximumRowsOrColumns = gridItemsLayout.Span;
			ApplyMinItemSizeForSpan(listViewLayout, gridItemsLayout);
		}
	}

	void UpdateItemsLayoutItemSpacing()
	{
		if (PlatformView.Layout is UniformGridLayout listViewLayout &&
			Layout is GridItemsLayout gridItemsLayout)
		{
			listViewLayout.MinColumnSpacing = gridItemsLayout.HorizontalItemSpacing;
			listViewLayout.MinRowSpacing = gridItemsLayout.VerticalItemSpacing;
			ApplyMinItemSizeForSpan(listViewLayout, gridItemsLayout);
		}
		else if (PlatformView.Layout is UI.Xaml.Controls.StackLayout stackLayout &&
			Layout is LinearItemsLayout linearItemsLayout)
		{
			stackLayout.Spacing = linearItemsLayout.ItemSpacing;
		}
	}

	void UpdateSnapPoints()
	{
		if (_scrollViewer is null || Layout is not ItemsLayout itemsLayout)
		{
			return;
		}

		_snapPointsType = itemsLayout.SnapPointsType;
		_snapPointsAlignment = itemsLayout.SnapPointsAlignment;

		// Do NOT set native SnapPointsType on the ScrollViewer.
		// The StackPanel's built-in IScrollSnapPointsInfo provides snap points
		// at its direct children (Header, ItemsRepeater, EmptyView, Footer),
		// not at individual items. Instead, we handle snapping manually in
		// OnScrollViewerViewChanging, similar to how iOS/Mac uses TargetContentOffset.
		_scrollViewer.HorizontalSnapPointsType = Microsoft.UI.Xaml.Controls.SnapPointsType.None;
		_scrollViewer.VerticalSnapPointsType = Microsoft.UI.Xaml.Controls.SnapPointsType.None;
	}

	/// <summary>
	/// Handles the ScrollViewer's ViewChanging event, which fires DURING deceleration
	/// before the scroll settles. This is the Windows equivalent of iOS's
	/// <c>TargetContentOffset(proposedContentOffset, scrollingVelocity)</c>.
	///
	/// We compute the nearest item to the proposed scroll destination and redirect
	/// the scroll to snap to that item's boundary using ChangeView.
	/// </summary>
	void OnScrollViewerViewChanging(object? sender, ScrollViewerViewChangingEventArgs e)
	{
		if (_scrollViewer is null || !ReferenceEquals(sender, _scrollViewer))
			return;

		_isScrollInProgress = true;
		if (PlatformView is null ||
			_snapPointsType == SnapPointsType.None || _isSnapping || _isGroupHeaderScrolling)
		{
			return;
		}

		// e.NextView is where the ScrollViewer is headed.
		// e.FinalView is where it will end up if we don't intervene.
		// We use FinalView as the "proposed content offset" (like Mac's proposedContentOffset).
		var finalView = e.FinalView;
		bool isHorizontal = IsLayoutHorizontal;
		double proposedOffset = isHorizontal ? finalView.HorizontalOffset : finalView.VerticalOffset;
		double currentOffset = isHorizontal ? _scrollViewer.HorizontalOffset : _scrollViewer.VerticalOffset;
		double viewportSize = isHorizontal ? _scrollViewer.ViewportWidth : _scrollViewer.ViewportHeight;
		double maxOffset = isHorizontal ? _scrollViewer.ScrollableWidth : _scrollViewer.ScrollableHeight;

		// Determine scroll direction (like Mac's scrollingVelocity)
		double scrollDelta = proposedOffset - currentOffset;

		// Find the best snap target among visible item containers
		// This mirrors Mac's SnapHelpers.FindBestSnapCandidate + AdjustContentOffset
		double? snapTarget = null;

		if (_snapPointsType == SnapPointsType.MandatorySingle)
		{
			// MandatorySingle: like Mac's ScrollSingle — advance exactly one item
			// from the CURRENT position, based on scroll direction
			snapTarget = FindSingleSnapTarget(isHorizontal, currentOffset, viewportSize, maxOffset, scrollDelta);
		}
		else
		{
			// Mandatory: like Mac's standard TargetContentOffset —
			// find the nearest item to the PROPOSED destination
			snapTarget = FindNearestSnapTarget(isHorizontal, proposedOffset, viewportSize, maxOffset);
		}

		if (snapTarget.HasValue)
		{
			double distance = Math.Abs(snapTarget.Value - proposedOffset);
			if (distance > 1.0) // Only intervene if snap target differs by more than 1px
			{
				_isSnapping = true;
				if (isHorizontal)
				{
					_scrollViewer.ChangeView(snapTarget.Value, null, null, disableAnimation: false);
				}
				else
				{
					_scrollViewer.ChangeView(null, snapTarget.Value, null, disableAnimation: false);
				}
			}
		}
	}

	/// <summary>
	/// Finds the item nearest to the proposed offset and returns the scroll offset
	/// that would align it per the current SnapPointsAlignment.
	/// Equivalent to Mac's <c>SnapHelpers.FindBestSnapCandidate + AdjustContentOffset</c>.
	/// </summary>
	double? FindNearestSnapTarget(bool isHorizontal, double proposedOffset, double viewportSize, double maxOffset)
	{
		double? bestTarget = null;
		double bestDistance = double.MaxValue;

		foreach (var container in PlatformView.GetChildren<ItemContainer>())
		{
			if (container is null || container.Visibility != WVisibility.Visible)
				continue;

			var target = ComputeSnapTarget(container, isHorizontal, proposedOffset, viewportSize, maxOffset);
			if (target is null)
				continue;

			double distance = Math.Abs(target.Value - proposedOffset);
			if (distance < bestDistance)
			{
				bestDistance = distance;
				bestTarget = target;
			}
		}

		return bestTarget;
	}

	/// <summary>
	/// Finds the next item in the scroll direction from the current position.
	/// Equivalent to Mac's <c>ScrollSingle</c> — only advances one item per gesture.
	/// </summary>
	double? FindSingleSnapTarget(bool isHorizontal, double currentOffset, double viewportSize, double maxOffset, double scrollDelta)
	{
		// First, find the item currently aligned to the snap position
		double? currentAligned = FindNearestSnapTarget(isHorizontal, currentOffset, viewportSize, maxOffset);

		if (currentAligned is null)
			return null;

		if (Math.Abs(scrollDelta) < 1.0)
			return currentAligned; // No meaningful scroll, stay put

		// Collect all snap targets sorted by offset
		var allTargets = new List<double>();
		foreach (var container in PlatformView.GetChildren<ItemContainer>())
		{
			if (container is null || container.Visibility != WVisibility.Visible)
				continue;

			var target = ComputeSnapTarget(container, isHorizontal, currentOffset, viewportSize, maxOffset);
			if (target.HasValue)
				allTargets.Add(target.Value);
		}

		allTargets.Sort();

		if (allTargets.Count == 0)
			return null;

		// Find current index in sorted targets
		int currentIndex = 0;
		double minDist = double.MaxValue;
		for (int i = 0; i < allTargets.Count; i++)
		{
			double d = Math.Abs(allTargets[i] - currentAligned.Value);
			if (d < minDist)
			{
				minDist = d;
				currentIndex = i;
			}
		}

		// Advance exactly one step based on scroll direction (like Mac's FindNextItem)
		int span = 1;
		if (Layout is GridItemsLayout gridLayout)
			span = gridLayout.Span;

		int nextIndex;
		if (scrollDelta > 0)
			nextIndex = Math.Min(currentIndex + span, allTargets.Count - 1);
		else
			nextIndex = Math.Max(currentIndex - span, 0);

		return allTargets[nextIndex];
	}

	/// <summary>
	/// Computes the scroll offset that would align the given container
	/// per the current SnapPointsAlignment. Returns null if the container
	/// position cannot be determined.
	///
	/// This mirrors Mac's <c>SnapHelpers.GetViewportOffset</c> logic:
	/// - Start: item's leading edge aligns with viewport's leading edge
	/// - Center: item's center aligns with viewport's center
	/// - End: item's trailing edge aligns with viewport's trailing edge
	/// </summary>
	double? ComputeSnapTarget(ItemContainer container, bool isHorizontal, double referenceOffset, double viewportSize, double maxOffset)
	{
		// TransformToVisual requires the element to be in the visual tree and have a valid layout.
		// Without these checks, TransformToVisual throws — guard instead of catching.
		if (!container.IsLoaded || _scrollViewer is null)
			return null;

		double itemSize = isHorizontal ? container.ActualWidth : container.ActualHeight;
		if (itemSize <= 0)
			return null;

		var transform = container.TransformToVisual(_scrollViewer);
		var point = transform.TransformPoint(new global::Windows.Foundation.Point(0, 0));

		// Container position relative to viewport
		double itemStart = isHorizontal ? point.X : point.Y;

		// Convert viewport-relative position to absolute content offset,
		// then compute the target scroll offset per alignment.
		// currentScrollOffset + itemStart = absolute position of item's leading edge.
		double currentScrollOffset = isHorizontal
			? _scrollViewer.HorizontalOffset
			: _scrollViewer.VerticalOffset;

		double absoluteItemStart = currentScrollOffset + itemStart;

		double snapTarget = _snapPointsAlignment switch
		{
			// Mac: viewport.Left - itemFrame.Left (delta), applied to proposed offset
			SnapPointsAlignment.Start => absoluteItemStart,
			// Mac: center(viewport) - center(itemFrame)
			SnapPointsAlignment.Center => absoluteItemStart + itemSize / 2 - viewportSize / 2,
			// Mac: viewport.Right - itemFrame.Right
			SnapPointsAlignment.End => absoluteItemStart + itemSize - viewportSize,
			_ => absoluteItemStart,
		};

		// Clamp to valid scroll range
		return Math.Max(0, Math.Min(snapTarget, maxOffset));
	}

	void UpdateEmptyView()
	{
		if (Element is null || PlatformView is null)
		{
			return;
		}

		var emptyView = Element.EmptyView;
		var emptyViewTemplate = Element.EmptyViewTemplate;

		// Clear empty view
		if (emptyView is null && emptyViewTemplate is null)
		{
			if (_emptyViewDisplayed)
			{
				if (_emptyView != null && PlatformView is IEmptyView ev)
					ev.EmptyViewVisibility = WVisibility.Collapsed;

				if (_mauiEmptyView != null)
					ItemsView.RemoveLogicalChild(_mauiEmptyView);

				_emptyViewDisplayed = false;
			}

			_emptyView = null;
			_mauiEmptyView = null;
			(PlatformView as IEmptyView)?.SetEmptyView(null, null);
			return;
		}

		if (emptyViewTemplate is DataTemplateSelector && emptyView is null)
		{
			_emptyView = null;
			_mauiEmptyView = null;
			(PlatformView as IEmptyView)?.SetEmptyView(null, null);
			return;
		}

		// Resolve empty view
		var oldMauiEmptyView = _mauiEmptyView;
		var oldEmptyView = _emptyView;
		_emptyView = emptyViewTemplate != null
			? ItemsViewExtensions.RealizeEmptyViewTemplate(emptyView, emptyViewTemplate, MauiContext!, ref _mauiEmptyView, ItemsView)
			: emptyView switch
			{
				string text => new TextBlock
				{
					HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Center,
					VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center,
					Text = text
				},
				View view => ItemsViewExtensions.RealizeEmptyView(view, MauiContext!, ref _mauiEmptyView),
				_ => ItemsViewExtensions.RealizeEmptyViewTemplate(emptyView, null, MauiContext!, ref _mauiEmptyView, ItemsView)
			};

		if (_mauiEmptyView is not null && _emptyView is not null)
		{
			_emptyView = ElementWrapper.CreateViewHost(_mauiEmptyView, _emptyView, isSupplementary: true, previousHost: oldEmptyView);
		}

		// Remove old logical child before adding the new one to prevent leak
		if (oldMauiEmptyView is not null && _emptyViewDisplayed)
		{
			ItemsView.RemoveLogicalChild(oldMauiEmptyView);
			_emptyViewDisplayed = false;
		}

		// Apply MAUI margin/layout options to the platform EmptyView element.
		// The MAUI layout system does not handle these when the view is hosted
		// outside a MAUI layout (i.e. inside a WinUI ContentControl), so we
		// must transfer them manually — same as we do for Header and Footer.
		ItemsViewExtensions.ApplyMauiLayoutProperties(_mauiEmptyView, _emptyView as Microsoft.UI.Xaml.FrameworkElement);

		(PlatformView as IEmptyView)?.SetEmptyView(_emptyView, _mauiEmptyView);
		UpdateEmptyViewVisibility();
	}

	void UpdateEmptyViewVisibility()
	{
		if (PlatformView is null || VirtualView is null)
		{
			return;
		}

		// Check both CollectionViewSource.View and the underlying _itemsSource
		// After a Reset action, CollectionViewSource.View.Count might not be immediately updated
		bool isEmpty = (_collectionViewSource?.View?.Count ?? 0) == 0 && (_itemsSource?.Count ?? 0) == 0;

		if (isEmpty)
		{
			if (_mauiEmptyView is not null && !_emptyViewDisplayed)
			{
				if (ItemsView.EmptyViewTemplate is null)
				{
					ItemsView.AddLogicalChild(_mauiEmptyView);
				}
			}

			if (_emptyView is not null && PlatformView is IEmptyView emptyView)
			{
				emptyView.EmptyViewVisibility = WVisibility.Visible;
			}

			_emptyViewDisplayed = true;
		}
		else
		{
			// Always set EmptyViewVisibility to Collapsed when items exist,
			// regardless of _emptyViewDisplayed state. This handles the case
			// where the empty view was made visible on the platform but
			// _emptyViewDisplayed got out of sync (e.g., during Collapsed→Visible
			// transitions where the template wasn't yet applied when the flag was set).
			if (_emptyView is not null && PlatformView is IEmptyView emptyView)
			{
				emptyView.EmptyViewVisibility = WVisibility.Collapsed;
			}

			if (_emptyViewDisplayed)
			{
				ItemsView.RemoveLogicalChild(_mauiEmptyView);
			}

			_emptyViewDisplayed = false;
		}
	}

	void UpdateHeader()
	{
		if (Element is not StructuredItemsView structuredItemsView || PlatformView is null)
		{
			return;
		}

		var header = structuredItemsView.Header;
		var headerTemplate = structuredItemsView.HeaderTemplate;

		// Hide header only if both Header and HeaderTemplate are null
		if (header is null && headerTemplate is null)
		{
			if (_headerDisplayed)
			{
				if (PlatformView is MauiItemsView mauiItemsView)
				{
					mauiItemsView.HeaderVisibility = WVisibility.Collapsed;
					mauiItemsView.SetHeader(null);
				}

				if (_mauiHeader is not null)
				{
					ItemsView.RemoveLogicalChild(_mauiHeader);
				}
				_mauiHeader = null;
				_header = null;
				_headerDisplayed = false;
			}
			return;
		}

		// Save old logical child reference before realization overwrites _mauiHeader via ref
		var oldMauiHeader = _mauiHeader;
		var oldHeader = _header;

		// If HeaderTemplate is set, use it regardless of header value
		if (headerTemplate is not null)
		{
			var bindingContext = header ?? (object)string.Empty;
			_header = ItemsViewExtensions.RealizeHeaderFooterTemplate(bindingContext, headerTemplate, MauiContext!, ref _mauiHeader, ItemsView);
		}
		else if (header is not null)
		{
			_header = header switch
			{
				string text => new TextBlock
				{
					Text = text,
					Margin = new Microsoft.UI.Xaml.Thickness(0, 0, 0, 10),
					TextAlignment = Microsoft.UI.Xaml.TextAlignment.Start,
				},
				View view => ItemsViewExtensions.RealizeHeaderFooterView(view, MauiContext!, ref _mauiHeader),
				_ => new TextBlock
				{
					Text = header.ToString(),
					Margin = new Microsoft.UI.Xaml.Thickness(0, 0, 0, 10),
					TextAlignment = Microsoft.UI.Xaml.TextAlignment.Start,
				}
			};
		}
		else
		{
			// This shouldn't happen due to null check above, but handle it safely
			return;
		}

		if (_mauiHeader is not null && _header is not null)
		{
			_header = ElementWrapper.CreateViewHost(_mauiHeader, _header, isSupplementary: true, previousHost: oldHeader);
		}

		ItemsViewExtensions.ApplyMauiLayoutProperties(_mauiHeader, _header);

		if (PlatformView is MauiItemsView platformItemsView && _header is not null)
		{
			platformItemsView.SetHeader(_header);
			platformItemsView.HeaderVisibility = WVisibility.Visible;
		}

		// Remove old logical child before adding the new one to prevent leak
		if (oldMauiHeader is not null && _headerDisplayed)
		{
			ItemsView.RemoveLogicalChild(oldMauiHeader);
		}

		if (_mauiHeader is not null)
		{
			ItemsView.AddLogicalChild(_mauiHeader);
		}

		_headerDisplayed = true;
	}

	void UpdateFooter()
	{
		if (Element is not StructuredItemsView structuredItemsView || PlatformView is null)
		{
			return;
		}

		var footer = structuredItemsView.Footer;
		var footerTemplate = structuredItemsView.FooterTemplate;

		// Hide footer only if both Footer and FooterTemplate are null
		if (footer is null && footerTemplate is null)
		{
			if (_footerDisplayed)
			{
				if (PlatformView is MauiItemsView mauiItemsView)
				{
					mauiItemsView.FooterVisibility = WVisibility.Collapsed;
					mauiItemsView.SetFooter(null);
				}

				if (_mauiFooter is not null)
				{
					ItemsView.RemoveLogicalChild(_mauiFooter);
				}
				_mauiFooter = null;
				_footer = null;
				_footerDisplayed = false;
			}
			return;
		}

		// Save old logical child reference before realization overwrites _mauiFooter via ref
		var oldMauiFooter = _mauiFooter;
		var oldFooter = _footer;

		// If FooterTemplate is set, use it regardless of footer value
		if (footerTemplate is not null)
		{
			var bindingContext = footer ?? (object)string.Empty;
			_footer = ItemsViewExtensions.RealizeHeaderFooterTemplate(bindingContext, footerTemplate, MauiContext!, ref _mauiFooter, ItemsView);
		}
		else if (footer is not null)
		{
			_footer = footer switch
			{
				string text => new TextBlock
				{
					Text = text,
					Margin = new Microsoft.UI.Xaml.Thickness(0, 10, 0, 0),
					TextAlignment = Microsoft.UI.Xaml.TextAlignment.Start,
				},
				View view => ItemsViewExtensions.RealizeHeaderFooterView(view, MauiContext!, ref _mauiFooter),
				_ => new TextBlock
				{
					Text = footer.ToString(),
					Margin = new Microsoft.UI.Xaml.Thickness(0, 10, 0, 0),
					TextAlignment = Microsoft.UI.Xaml.TextAlignment.Start,
				}
			};
		}
		else
		{
			// This shouldn't happen due to null check above, but handle it safely
			return;
		}

		if (_mauiFooter is not null && _footer is not null)
		{
			_footer = ElementWrapper.CreateViewHost(_mauiFooter, _footer, isSupplementary: true, previousHost: oldFooter);
		}

		ItemsViewExtensions.ApplyMauiLayoutProperties(_mauiFooter, _footer);

		if (PlatformView is MauiItemsView platformItemsView && _footer is not null)
		{
			platformItemsView.SetFooter(_footer);
			platformItemsView.FooterVisibility = WVisibility.Visible;
		}

		// Remove old logical child before adding the new one to prevent leak
		if (oldMauiFooter is not null && _footerDisplayed)
		{
			ItemsView.RemoveLogicalChild(oldMauiFooter);
		}

		if (_mauiFooter is not null)
		{
			ItemsView.AddLogicalChild(_mauiFooter);
		}

		_footerDisplayed = true;
	}

	void UpdateVerticalScrollBarVisibility()
	{
		if (_scrollViewer is null)
			return;

		// For horizontal layout, vertical is the cross-axis — must stay Disabled
		// so ScrollContentPresenter constrains content height to viewport
		if (IsLayoutHorizontal)
		{
			_scrollViewer.VerticalScrollBarVisibility = WASDKScrollBarVisibility.Disabled;
			return;
		}

		// Vertical is the scroll axis — respect the user's MAUI setting
		_scrollViewer.VerticalScrollBarVisibility = Element.VerticalScrollBarVisibility switch
		{
			ScrollBarVisibility.Always => WASDKScrollBarVisibility.Visible,
			ScrollBarVisibility.Never => WASDKScrollBarVisibility.Hidden,
			_ => WASDKScrollBarVisibility.Auto,
		};
	}

	void UpdateHorizontalScrollBarVisibility()
	{
		if (_scrollViewer is null)
			return;

		// For vertical layout, horizontal is the cross-axis — must stay Disabled
		// so ScrollContentPresenter constrains content width to viewport
		if (!IsLayoutHorizontal)
		{
			_scrollViewer.HorizontalScrollBarVisibility = WASDKScrollBarVisibility.Disabled;
			return;
		}

		// Horizontal is the scroll axis — respect the user's MAUI setting
		_scrollViewer.HorizontalScrollBarVisibility = Element.HorizontalScrollBarVisibility switch
		{
			ScrollBarVisibility.Always => WASDKScrollBarVisibility.Visible,
			ScrollBarVisibility.Never => WASDKScrollBarVisibility.Hidden,
			_ => WASDKScrollBarVisibility.Auto,
		};
	}

	void ScrollViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
	{
		if (_scrollViewer is null || !ReferenceEquals(sender, _scrollViewer))
			return;

		// Other ViewChanged listeners run after this one, until the dispatcher next runs.
		if (!_isRaisingViewChanged && _scrollViewer.DispatcherQueue.TryEnqueue(() => _isRaisingViewChanged = false))
			_isRaisingViewChanged = true;

		// Reset the snapping guard when the scroll animation (including our ChangeView)
		// fully settles. This prevents re-entrant snap during our own snap animation.
		if (!e.IsIntermediate)
		{
			_isSnapping = false;
			_isScrollInProgress = false;
			_isGroupHeaderScrolling = false;
			FinishHorizontalHeaderAlignment(_scrollViewer);
		}

		HandleScroll(_scrollViewer);
	}

	void RemoveHeaderAlignmentHandlers(ScrollViewer scrollViewer)
	{
		if (_cancelHeaderAlignmentOnPointer is { } handler)
		{
			scrollViewer.RemoveHandler(UIElement.PointerPressedEvent, handler);
			scrollViewer.RemoveHandler(UIElement.PointerWheelChangedEvent, handler);
		}
	}

	void CancelHeaderAlignment()
	{
		_pendingHorizontalAlignment = null;
		_isGroupHeaderScrolling = false;
		_headerScrollRequest++;
	}

	void OnHeaderScrollPreviewKeyDown(object sender, KeyRoutedEventArgs e)
		=> CancelHeaderAlignmentForNavigationKey(e.Key);

	internal void CancelHeaderAlignmentForNavigationKey(global::Windows.System.VirtualKey key)
	{
		if (key is global::Windows.System.VirtualKey.Left or global::Windows.System.VirtualKey.Right or
			global::Windows.System.VirtualKey.Up or global::Windows.System.VirtualKey.Down or
			global::Windows.System.VirtualKey.PageUp or global::Windows.System.VirtualKey.PageDown or
			global::Windows.System.VirtualKey.Home or global::Windows.System.VirtualKey.End or
			global::Windows.System.VirtualKey.Tab)
		{
			CancelHeaderAlignment();
		}
	}

	void FinishHorizontalHeaderAlignment(ScrollViewer scrollViewer)
	{
		if (_pendingHorizontalAlignment is not { } target)
			return;

		_pendingHorizontalAlignment = null;
		QueueHorizontalHeaderAlignment(scrollViewer, target, _headerScrollRequest);
	}

	void QueueHorizontalHeaderAlignment(ScrollViewer scrollViewer, (int Index, object Row, double Ratio, int Attempts) target, int request)
	{
		// StackLayout can revise its estimated positions while the destination is being realized, including after
		// an alignment. Align against the final layout, without animation, until it holds or attempts run out.
		if (!scrollViewer.DispatcherQueue.TryEnqueue(() =>
		{
			if (request != _headerScrollRequest || _scrollViewer != scrollViewer)
				return;

			scrollViewer.UpdateLayout();
			if (request != _headerScrollRequest ||
				_collectionViewSource?.View is not { } view || target.Index >= view.Count ||
				!ReferenceEquals(view[target.Index], target.Row) ||
				base.PlatformView is not MauiItemsView { ItemsRepeaterControl: { } repeater } ||
				repeater.TryGetElement(target.Index) is not FrameworkElement { IsLoaded: true } element ||
				scrollViewer.Content is not UIElement content)
				return;

			double offset = GetHorizontalAlignmentOffset(scrollViewer, content, element, target.Ratio);
			if (Math.Abs(offset - scrollViewer.HorizontalOffset) > 0.5)
			{
				_isGroupHeaderScrolling = true;
				if (target.Attempts > 1)
					_pendingHorizontalAlignment = (target.Index, target.Row, target.Ratio, target.Attempts - 1);
				if (!scrollViewer.ChangeView(offset, null, null, disableAnimation: true) && request == _headerScrollRequest)
				{
					_isGroupHeaderScrolling = false;
					_pendingHorizontalAlignment = null;
				}
			}
		}))
		{
			Debug.WriteLine("Unable to schedule horizontal group header alignment.");
		}
	}

	static double GetHorizontalAlignmentOffset(ScrollViewer scrollViewer, UIElement content, FrameworkElement element, double ratio)
	{
		var origin = element.TransformToVisual(content).TransformPoint(default);
		return Math.Clamp(origin.X - ratio * (scrollViewer.ViewportWidth - element.ActualWidth), 0, scrollViewer.ScrollableWidth);
	}

	static double GetHeaderScrollOffset(ScrollViewer scrollViewer, UIElement content, FrameworkElement header, bool horizontal)
	{
		var origin = header.TransformToVisual(content).TransformPoint(default);
		return horizontal
			? Math.Clamp(origin.X, 0, scrollViewer.ScrollableWidth)
			: Math.Clamp(origin.Y, 0, scrollViewer.ScrollableHeight);
	}

	void HandleScroll(ScrollViewer scrollViewer)
	{
		if (_isScrollingForItemsUpdate)
		{
			_isScrollingForItemsUpdate = false;
			return;
		}

		var horizontalOffset = scrollViewer.HorizontalOffset;
		var verticalOffset = scrollViewer.VerticalOffset;
		var horizontalDelta = horizontalOffset - _previousHorizontalOffset;
		var verticalDelta = verticalOffset - _previousVerticalOffset;

		// Keep tracking the offsets so the deltas of the first Scrolled event after subscribing are correct.
		_previousHorizontalOffset = horizontalOffset;
		_previousVerticalOffset = verticalOffset;

		// Finding the visible items walks the visual tree, so skip it while nothing uses them.
		if (!Element.NeedsVisibleItemsOnScroll)
		{
			return;
		}

		var itemsViewScrolledEventArgs = new ItemsViewScrolledEventArgs
		{
			HorizontalOffset = horizontalOffset,
			HorizontalDelta = horizontalDelta,
			VerticalOffset = verticalOffset,
			VerticalDelta = verticalDelta,
		};

		bool advancing = true;
		switch (Layout)
		{
			case LinearItemsLayout linearItemsLayout:
				advancing = linearItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal
					? itemsViewScrolledEventArgs.HorizontalDelta > 0
					: itemsViewScrolledEventArgs.VerticalDelta > 0;
				break;
			case GridItemsLayout gridItemsLayout:
				advancing = gridItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal
					? itemsViewScrolledEventArgs.HorizontalDelta > 0
					: itemsViewScrolledEventArgs.VerticalDelta > 0;
				break;
			default:
				break;
		}

		itemsViewScrolledEventArgs = ComputeVisibleIndexes(itemsViewScrolledEventArgs, advancing);

		Element.SendScrolled(itemsViewScrolledEventArgs);

		var remainingItemsThreshold = Element.RemainingItemsThreshold;
		if (_collectionViewSource != null && remainingItemsThreshold > -1)
		{
			var itemsRemaining = _collectionViewSource.View.Count - 1 - itemsViewScrolledEventArgs.LastVisibleItemIndex;

			if (itemsRemaining <= remainingItemsThreshold)
			{
				if (itemsViewScrolledEventArgs.LastVisibleItemIndex > _lastRemainingItemsThresholdIndex)
				{
					_lastRemainingItemsThresholdIndex = itemsViewScrolledEventArgs.LastVisibleItemIndex;
					Element.SendRemainingItemsThresholdReached();
				}
				// When scrolling backward within the threshold zone, keep the
				// high-water mark — don't reset, to avoid duplicate event fires.
				// The reset happens in the outer else (when leaving the zone entirely)
				// or in ItemsChanged (when new items are added).
			}
			else
			{
				// Reset when scrolling away from the threshold zone so the
				// event can re-fire when the user scrolls back.
				_lastRemainingItemsThresholdIndex = -1;
			}
		}
	}

	ItemsViewScrolledEventArgs ComputeVisibleIndexes(ItemsViewScrolledEventArgs args, bool advancing)
	{
		var (firstVisibleItemIndex, lastVisibleItemIndex, centerItemIndex) = GetVisibleIndexes(advancing);

		args.FirstVisibleItemIndex = firstVisibleItemIndex;
		args.CenterItemIndex = centerItemIndex;
		args.LastVisibleItemIndex = lastVisibleItemIndex;

		return args;
	}

	(int firstVisibleItemIndex, int lastVisibleItemIndex, int centerItemIndex) GetVisibleIndexes(bool advancing)
	{
		int firstVisibleItemIndex = -1;
		int lastVisibleItemIndex = -1;

		if (PlatformView is null || _scrollViewer is null)
		{
			return (firstVisibleItemIndex, lastVisibleItemIndex, -1);
		}

		// MauiItemsView uses a custom ControlTemplate with a ScrollViewer wrapping
		// a StackPanel > ItemsRepeater (not the default ItemsView template with ScrollView).
		// Snap points are handled manually in OnScrollViewerViewChanging (like iOS TargetContentOffset).
		// WinUI's TryGetItemIndex relies on its internal ScrollView part (PART_ScrollView),
		// which doesn't exist in our template — so it always returns -1.
		// Instead, walk the realized ItemContainer children and check which ones
		// are visible within the ScrollViewer viewport, similar to CV1's fallback approach.
		bool isHorizontal = IsLayoutHorizontal;

		// Use ItemsRepeater.GetElementIndex to map each realized container back to its
		// source-collection index. A naive per-container counter starting at 0 reports
		// the position within the realized window (e.g., 0..20) instead of the actual
		// source index (e.g., 4500..4520) once virtualization scrolls deep into a large
		// list, which breaks Scrolled args and RemainingItemsThreshold math.
		// GetElementIndex returns -1 for unrealized elements; those are skipped.
		var repeater = (PlatformView as MauiItemsView)?.ItemsRepeaterControl;

		var visible = (Handler: this, Repeater: repeater, Horizontal: isHorizontal, First: -1, Last: -1);
		PlatformView.VisitChildren<ItemContainer, (ItemsViewHandler2<TItemsView> Handler, ItemsRepeater? Repeater, bool Horizontal, int First, int Last)>(
			ref visible, static (container, ref state) =>
			{
				int index = state.Repeater?.GetElementIndex(container) ?? -1;
				if (index < 0)
				{
					return;
				}

				if (IsElementVisibleInScrollViewer(container, state.Handler._scrollViewer!, state.Horizontal))
				{
					if (state.First == -1 || index < state.First)
					{
						state.First = index;
					}

					if (index > state.Last)
					{
						state.Last = index;
					}
				}
			});
		firstVisibleItemIndex = visible.First;
		lastVisibleItemIndex = visible.Last;

		double center = (lastVisibleItemIndex + firstVisibleItemIndex) / 2.0;
		int centerItemIndex = advancing ? (int)Math.Ceiling(center) : (int)Math.Floor(center);

		return (firstVisibleItemIndex, lastVisibleItemIndex, centerItemIndex);
	}

	/// <summary>
	/// Checks whether a UI element is visible within the scroll viewer's viewport.
	/// Uses coordinate transformation to compare element bounds against the viewport.
	/// </summary>
	static bool IsElementVisibleInScrollViewer(FrameworkElement element, ScrollViewer scrollViewer, bool isHorizontal)
	{
		if (element.Visibility != WVisibility.Visible)
		{
			return false;
		}

		try
		{
			var transform = element.TransformToVisual(scrollViewer);
			var elementBounds = transform.TransformBounds(
				new WRect(0, 0, element.ActualWidth, element.ActualHeight));
			var viewportBounds = new WRect(
				0, 0, scrollViewer.ActualWidth, scrollViewer.ActualHeight);

			if (isHorizontal)
			{
				return elementBounds.Left < viewportBounds.Right && elementBounds.Right > viewportBounds.Left;
			}
			else
			{
				return elementBounds.Top < viewportBounds.Bottom && elementBounds.Bottom > viewportBounds.Top;
			}
		}
		catch
		{
			// TransformToVisual can throw if the element is not in the visual tree
			return false;
		}
	}

	void ScrollToRequested(object? sender, ScrollToRequestEventArgs args)
	{
		CancelHeaderAlignment();
		// Use base.PlatformView to avoid InvalidOperationException
		if (base.PlatformView is not WItemsView platformView)
		{
			return;
		}

		int index;

		// Handle grouped scrolling by position
		if (args.Mode == ScrollToMode.Position &&
			ItemsView is GroupableItemsView groupableItemsView &&
			groupableItemsView.IsGrouped &&
			args.GroupIndex >= 0)
		{
			index = FindGroupedItemIndex(args.GroupIndex, args.Index);
		}
		else if (args.Mode == ScrollToMode.Element && args.Group is not null)
		{
			index = FindGroupedItemByElement(args.Item, args.Group);
		}
		else if (args.Mode == ScrollToMode.Element)
		{
			index = FindItemIndex(args.Item);
		}
		else
		{
			// Non-grouped position-based scroll
			index = args.Index;
		}

		// Validate index is within bounds
		var itemCount = _collectionViewSource?.View?.Count ?? 0;
		if (index < 0 || index >= itemCount)
		{
			Debug.WriteLine("Unable to resolve the requested item scroll target.");
			return;
		}

		CancelPendingItemsUpdateScroll();

		double offset = double.NaN;
		switch (args.ScrollToPosition)
		{
			case ScrollToPosition.Start:
				offset = AlignToStart;
				break;
			case ScrollToPosition.Center:
				offset = AlignToCenter;
				break;
			case ScrollToPosition.End:
				offset = AlignToEnd;
				break;
		}

		if (platformView.IsLoaded)
		{
			QueueHorizontalItemAlignment(platformView, index, offset);
			PerformScrollTo(platformView, index, offset, args.IsAnimated);
		}
		else
		{
			platformView.Loaded -= OnPlatformViewLoaded;

			void OnPlatformViewLoaded(object sender, RoutedEventArgs e)
			{
				platformView.Loaded -= OnPlatformViewLoaded;
				PerformScrollTo(platformView, index, offset, args.IsAnimated);
			}
			platformView.Loaded += OnPlatformViewLoaded;
		}

	}

	// Scrolls to the first or last item the view shows, for StructuredItemsView.ScrollToStart and ScrollToEnd: from the view's
	// own list, which an items source that can be read only once doesn't give again, and whose groups needn't be lists.
	internal bool ScrollToEdgeItem(bool end, bool animate)
	{
		if (_collectionViewSource?.View is not { } view)
		{
			return true;
		}

		var count = view.Count;
		for (var step = 0; step < count; step++)
		{
			var index = end ? count - 1 - step : step;
			if (view[index] is not ItemTemplateContext2 { IsHeader: true } and not ItemTemplateContext2 { IsFooter: true })
			{
				// A position in no group is an index into the view's own list, group headers and footers included.
				var position = end ? ScrollToPosition.End : ScrollToPosition.Start;
				ScrollToRequested(this, new ScrollToRequestEventArgs(index, -1, position, animate));
				break;
			}
		}

		return true;
	}

	// The bring-into-view target is positioned from StackLayout's estimates, which can change as items of
	// differing sizes are realized on the way to it, so realign once that scroll completes.
	void QueueHorizontalItemAlignment(WItemsView platformView, int index, double ratio)
	{
		if (double.IsNaN(ratio) || !IsLayoutHorizontal ||
			_scrollViewer is not { Content: UIElement content } scrollViewer ||
			_collectionViewSource?.View is not { } view || index >= view.Count || view[index] is not { } row)
			return;

		// Without a scroll there is no completion to align on.
		if (platformView is MauiItemsView { ItemsRepeaterControl: { } repeater } &&
			repeater.TryGetElement(index) is FrameworkElement { IsLoaded: true, ActualWidth: > 0 } element &&
			Math.Abs(GetHorizontalAlignmentOffset(scrollViewer, content, element, ratio) - scrollViewer.HorizontalOffset) <= 0.5)
			return;

		_pendingHorizontalAlignment = (index, row, ratio, HorizontalAlignmentAttempts);
	}

	void PerformScrollTo(WItemsView platformView, int index, double offset, bool animated)
	{
		// While ViewChanged is being raised, the layout has not positioned the realized items yet, and
		// bringing one into view scrolls to the wrong place. A newer request or user input supersedes this one.
		if (_isRaisingViewChanged)
		{
			var request = _headerScrollRequest;
			if (platformView.DispatcherQueue.TryEnqueue(() =>
			{
				if (request == _headerScrollRequest && ReferenceEquals(base.PlatformView, platformView))
					PerformScrollTo(platformView, index, offset, animated);
			}))
			{
				return;
			}
		}

		BringItemIntoView(platformView, index, new BringIntoViewOptions()
		{
			AnimationDesired = animated,
			VerticalAlignmentRatio = offset,
			HorizontalAlignmentRatio = offset
		});
	}

	static void BringItemIntoView(WItemsView platformView, int index, BringIntoViewOptions options)
	{
		if (platformView is MauiItemsView mauiItemsView)
			mauiItemsView.BringItemIntoView(index, options);
		else
			platformView.StartBringItemIntoView(index, options);
	}

	private protected bool TryScrollToProjectedGroupHeader(int? groupIndex, object? group, bool animate)
	{
		if (base.PlatformView is not WItemsView { IsLoaded: true } platformView ||
			_collectionViewSource is not { Source: GroupedItemTemplateCollection2 projection, View: { } view })
			return false;

		int index = projection.FindGroupHeaderIndex(groupIndex, group);
		if (index < 0 || index >= view.Count || view[index] is not ItemTemplateContext2 { IsHeader: true } header)
			return false;

		CancelHeaderAlignment();
		if (_scrollViewer is { Content: UIElement content } scrollViewer)
		{
			bool horizontal = IsLayoutHorizontal;
			if (!_isScrollInProgress &&
				platformView is MauiItemsView { ItemsRepeaterControl: { } repeater } &&
				repeater.TryGetElement(index) is FrameworkElement { IsLoaded: true, ActualWidth: > 0, ActualHeight: > 0 } realizedHeader &&
				Math.Abs(GetHeaderScrollOffset(scrollViewer, content, realizedHeader, horizontal) -
					(horizontal ? scrollViewer.HorizontalOffset : scrollViewer.VerticalOffset)) <= 0.5)
				return true;

			_isGroupHeaderScrolling = true;
			if (horizontal)
				_pendingHorizontalAlignment = (index, header, AlignToStart, HorizontalAlignmentAttempts);
		}
		PerformScrollTo(platformView, index, AlignToStart, animate);
		return true;
	}

	/// <summary>
	/// Finds the flat index in the flattened grouped collection for the specified group and item index.
	/// </summary>
	int FindGroupedItemIndex(int groupIndex, int itemIndex)
	{
		if (_collectionViewSource?.Source is GroupedItemTemplateCollection2 projection)
			return projection.FindItemIndex(groupIndex, itemIndex, null, null);

		if (_collectionViewSource is null)
		{
			return -1;
		}

		if (ItemsView is not GroupableItemsView groupableItemsView)
		{
			return -1;
		}

		var itemsSource = groupableItemsView.ItemsSource;
		if (itemsSource is null)
		{
			return -1;
		}

		var hasGroupHeader = groupableItemsView.GroupHeaderTemplate is not null;
		var hasGroupFooter = groupableItemsView.GroupFooterTemplate is not null;

		int flatIndex = 0;
		int currentGroupIndex = 0;

		foreach (var group in itemsSource)
		{
			if (group is IList groupList)
			{
				if (currentGroupIndex == groupIndex)
				{
					// Found the target group
					if (hasGroupHeader)
					{
						flatIndex++; // Skip group header
					}

					// Check if itemIndex is within bounds of this group
					if (itemIndex < 0 || itemIndex >= groupList.Count)
					{
						return -1;
					}

					// Return the calculated flat index
					return flatIndex + itemIndex;
				}

				// Count items in this group to move to next group
				if (hasGroupHeader)
				{
					flatIndex++;
				}
				flatIndex += groupList.Count;
				if (hasGroupFooter)
				{
					flatIndex++;
				}
			}

			currentGroupIndex++;
		}

		// Group index not found
		return -1;
	}

	/// <summary>
	/// Finds the index of an item in the collection view by searching through the flattened list.
	/// Used for non-grouped ScrollToMode.Element requests.
	/// </summary>
	int FindItemIndex(object item)
	{
		if (_collectionViewSource is null)
		{
			return -1;
		}

		for (int index = 0; index < _collectionViewSource.View.Count; index++)
		{
			var viewItem = _collectionViewSource.View[index];

			// Check for ItemTemplateContext (non-grouped templated items)
			if (viewItem is ItemTemplateContext pair)
			{
				if (Equals(pair.Item, item))
				{
					return index;
				}
			}
			// Check for ItemTemplateContext2 (grouped templated items)
			else if (viewItem is ItemTemplateContext2 pair2)
			{
				// Skip headers and footers, only match actual items
				if (!pair2.IsHeader && !pair2.IsFooter && Equals(pair2.Item, item))
				{
					return index;
				}
			}
			// Check for non-templated items (direct equality)
			else if (Equals(viewItem, item))
			{
				return index;
			}
		}

		return -1;
	}

	/// <summary>
	/// Finds the flat index in the flattened grouped collection for a ScrollToMode.Element request
	/// where a group is specified. If item is null, returns the index of the group header.
	/// If item is non-null, returns the index of that item within the specified group.
	/// </summary>
	int FindGroupedItemByElement(object? item, object group)
	{
		if (_collectionViewSource?.Source is GroupedItemTemplateCollection2 projection)
			return projection.FindItemIndex(null, null, group, item);

		if (_collectionViewSource is null)
		{
			return -1;
		}

		if (ItemsView is not GroupableItemsView groupableItemsView)
		{
			return -1;
		}

		var itemsSource = groupableItemsView.ItemsSource;
		if (itemsSource is null)
		{
			return -1;
		}

		var hasGroupHeader = groupableItemsView.GroupHeaderTemplate is not null;
		var hasGroupFooter = groupableItemsView.GroupFooterTemplate is not null;

		// Find the target group and its items by matching the group object
		IList? targetGroupItems = null;
		int flatIndexOfGroup = 0;
		int currentFlatIndex = 0;

		foreach (var g in itemsSource)
		{
			if (g is not IList groupList)
			{
				continue;
			}

			if (Equals(g, group))
			{
				targetGroupItems = groupList;
				flatIndexOfGroup = currentFlatIndex;
				break;
			}

			// Advance past this group's entries in the flat list
			if (hasGroupHeader)
			{
				currentFlatIndex++;
			}

			currentFlatIndex += groupList.Count;

			if (hasGroupFooter)
			{
				currentFlatIndex++;
			}
		}

		if (targetGroupItems is null)
		{
			return -1;
		}

		// If item is null, scroll to the group header (if it exists)
		if (item is null)
		{
			if (hasGroupHeader)
			{
				return flatIndexOfGroup;
			}

			// No header template — scroll to the first item in the group instead
			if (targetGroupItems.Count > 0)
			{
				return flatIndexOfGroup;
			}

			return -1;
		}

		// Find the item within the target group
		int itemStartIndex = flatIndexOfGroup;
		if (hasGroupHeader)
		{
			itemStartIndex++;
		}

		for (int i = 0; i < targetGroupItems.Count; i++)
		{
			if (Equals(targetGroupItems[i], item))
			{
				return itemStartIndex + i;
			}
		}

		return -1;
	}
}
