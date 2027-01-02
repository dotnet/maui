#nullable disable
using System;
using System.Collections;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Hosting;
using Windows.Foundation;
using WApp = Microsoft.UI.Xaml.Application;
using WDataTemplate = Microsoft.UI.Xaml.DataTemplate;
using WScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility;
using WScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode;
using WSetter = Microsoft.UI.Xaml.Setter;
using WSnapPointsAlignment = Microsoft.UI.Xaml.Controls.Primitives.SnapPointsAlignment;
using WSnapPointsType = Microsoft.UI.Xaml.Controls.SnapPointsType;
using WStyle = Microsoft.UI.Xaml.Style;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public partial class CarouselViewHandler : ItemsViewHandler<CarouselView>
	{
		const double CenteringTolerance = 1;
		const int MaxCollectionCurrentItemOverrideRetries = 10;
		const int MaxCollectionScrollTargetAttempts = 3;

		LoopableCollectionView _loopableCollectionView;
		(object Previous, object Rebuilt) _loopRebuiltSelection;
		bool _needsLoopCentering;
		bool _loopCenteringQueued;
		bool _finitePositionRestorePending;
		(ScrollToRequestEventArgs Request, int Position, object CurrentItem) _scrollAfterLoopReset;
		ScrollViewer _scrollViewer;
		WScrollBarVisibility? _horizontalScrollBarVisibilityWithoutLoop;
		WScrollBarVisibility? _verticalScrollBarVisibilityWithoutLoop;
		Microsoft.UI.Composition.InsetClip _loopViewportClip;
		Size _currentSize;
		bool _isCarouselViewReady;
		bool _isInternalPositionUpdate;
		bool _isPositionUpdateFromCollection;
		int _positionUpdateFromScroll = -1;
		bool _hasCurrentItemUpdateFromScroll;
		object _currentItemUpdateFromScroll;
		bool _hasCurrentItemUpdateFromCollection;
		object _currentItemUpdateFromCollection;
		object _collectionCurrentItemOverride;
		global::Windows.Foundation.Collections.IObservableVector<object> _collectionCurrentItemOverrideItems;
		int _collectionCurrentItemOverridePosition = -1;
		int _collectionCurrentItemOverrideVersion = -1;
		int _collectionCurrentItemOverrideQueueVersion;
		int _collectionCurrentItemOverrideRetryCount;
		bool _centerLoopedCollectionCurrentItemOverride;
		object _collectionScrollTargetItem;
		int _collectionScrollTargetPosition = -1;
		int _collectionScrollTargetAttempts;
		global::Microsoft.UI.Dispatching.DispatcherQueueTimer _collectionCurrentItemOverrideRetryTimer;
		global::Windows.Foundation.Collections.VectorChangedEventHandler<object> _collectionCurrentItemOverrideItemsChanged;
		readonly WeakVectorChangedProxy _collectionCurrentItemOverrideProxy = new();
		IList _collectionItemsSource;
		bool _isRecentering;
		double _recenteringHorizontalOffset;
		double _recenteringVerticalOffset;
		Point? _failedRecenteringOffset;
		Point? _failedRecenteringTarget;
		int _recenteringAttemptCount;
		bool _isScrollingForward;
		int _centerItemIndexFromScroll = -1;
		int _centerRequestVersion;
		int _gotoPosition = -1;
		int _userScrollVersion;
		bool _isCollectionChanged;
		bool _isCollectionChangeScrollPending;
		int _collectionChangeVersion;
		NotifyCollectionChangedEventHandler _collectionChanged;
		bool _isPointerPressed;
		global::Microsoft.UI.Xaml.Input.PointerEventHandler _scrollViewerPointerPressed;
		global::Microsoft.UI.Xaml.Input.PointerEventHandler _scrollViewerPointerReleased;
		global::Microsoft.UI.Xaml.Input.PointerEventHandler _scrollViewerPointerWheelChanged;
		readonly WeakNotifyCollectionChangedProxy _proxy = new();

		~CarouselViewHandler()
		{
			_proxy.Unsubscribe();
		}

		protected override IItemsLayout Layout { get; }

		LinearItemsLayout CarouselItemsLayout => ItemsView?.ItemsLayout;
		WDataTemplate CarouselItemsViewTemplate => (WDataTemplate)WApp.Current.Resources["CarouselItemsViewDefaultTemplate"];

		protected override void ConnectHandler(ListViewBase platformView)
		{
			ItemsView.Scrolled += CarouselScrolled;
			platformView.SizeChanged += OnListViewSizeChanged;

			UpdateScrollBarVisibilityForLoop();

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(ListViewBase platformView)
		{
			ItemsView?.Scrolled -= CarouselScrolled;

			if (platformView != null)
			{
				platformView.SizeChanged -= OnListViewSizeChanged;
				_proxy.Unsubscribe();
			}

			DetachScrollViewer();

			ResetScrollState();
			base.DisconnectHandler(platformView);
		}

		void ResetScrollState()
		{
			_loopableCollectionView?.CleanUp();
			_loopableCollectionView = null;
			_loopRebuiltSelection = default;
			_needsLoopCentering = false;
			_loopCenteringQueued = false;
			_finitePositionRestorePending = false;
			_scrollAfterLoopReset = default;
			_currentSize = default;
			_isCarouselViewReady = false;
			InitialPositionSet = false;
			_positionUpdateFromScroll = -1;
			_isPositionUpdateFromCollection = false;
			_hasCurrentItemUpdateFromScroll = false;
			_currentItemUpdateFromScroll = null;
			_hasCurrentItemUpdateFromCollection = false;
			_currentItemUpdateFromCollection = null;
			ClearCollectionCurrentItemOverride();
			ClearCollectionScrollTarget();
			DisposeCollectionCurrentItemOverrideRetryTimer();
			_collectionItemsSource = null;
			ResetRecenteringState();
			_isScrollingForward = false;
			_centerItemIndexFromScroll = -1;
			_centerRequestVersion++;
			_gotoPosition = -1;
			_isCollectionChanged = false;
			_isCollectionChangeScrollPending = false;
			_collectionChangeVersion++;
			_isPointerPressed = false;
		}

		void ResetRecenteringState()
		{
			_isRecentering = false;
			_recenteringHorizontalOffset = 0;
			_recenteringVerticalOffset = 0;
			_failedRecenteringOffset = null;
			_failedRecenteringTarget = null;
			_recenteringAttemptCount = 0;
		}

		protected override void UpdateItemsSource()
		{
			var carousel = ItemsView;
			if (carousel?.ItemTemplate is null)
				return;

			object currentItem = null;
			var selectedIndex = -1;
			var itemsSource = carousel.ItemsSource;
			if (_needsLoopCentering
				&& CollectionViewSource?.Source is ObservableItemTemplateCollection previous
				&& ReferenceEquals(previous.ItemsSource, itemsSource)
				&& carousel.CurrentItem is { } selectedItem && selectedItem.GetType().IsValueType)
			{
				currentItem = selectedItem;
				selectedIndex = GetItemPositionInCarousel(selectedItem);
			}

			_finitePositionRestorePending = false;
			base.UpdateItemsSource();

			// Keep matching the same logical item if a collection edit arrives before the queued scroll.
			if (selectedIndex >= 0 && _needsLoopCentering
				&& ReferenceEquals(ItemsView, carousel) && ReferenceEquals(carousel.CurrentItem, currentItem)
				&& CollectionViewSource?.Source is ObservableItemTemplateCollection rebuilt
				&& ReferenceEquals(rebuilt.ItemsSource, itemsSource)
				&& selectedIndex < rebuilt.Count && rebuilt[selectedIndex].Item is { } rebuiltItem
				&& !ReferenceEquals(currentItem, rebuiltItem) && Equals(currentItem, rebuiltItem))
			{
				_loopRebuiltSelection = (currentItem, rebuiltItem);
			}

			QueueLoopCentering();
		}

		protected override void UpdateItemTemplate()
		{
			if (Element == null || ListViewBase == null)
				return;

			ListViewBase.ItemTemplate = CarouselItemsViewTemplate;
			UpdateItemsSource();
		}

		protected override void OnScrollViewerFound(ScrollViewer scrollViewer)
		{
			if (ReferenceEquals(_scrollViewer, scrollViewer))
				return;

			DetachScrollViewer();
			base.OnScrollViewerFound(scrollViewer);

			_scrollViewer = scrollViewer;
			UpdateLoopViewportClip(_loopableCollectionView?.IsLoopingEnabled == true);
			_scrollViewer.ViewChanging += OnScrollViewChanging;
			_scrollViewer.ViewChanged += OnScrollViewChanged;
			_scrollViewer.SizeChanged += OnScrollViewSizeChanged;
			_scrollViewerPointerPressed ??= OnScrollViewerPointerPressed;
			_scrollViewerPointerReleased ??= OnScrollViewerPointerReleased;
			_scrollViewerPointerWheelChanged ??= OnScrollViewerPointerWheelChanged;
			_scrollViewer.AddHandler(UIElement.PointerPressedEvent, _scrollViewerPointerPressed, true);
			_scrollViewer.AddHandler(UIElement.PointerReleasedEvent, _scrollViewerPointerReleased, true);
			_scrollViewer.AddHandler(UIElement.PointerCanceledEvent, _scrollViewerPointerReleased, true);
			_scrollViewer.AddHandler(UIElement.PointerCaptureLostEvent, _scrollViewerPointerReleased, true);
			_scrollViewer.AddHandler(UIElement.PointerWheelChangedEvent, _scrollViewerPointerWheelChanged, true);

			if (Element.Loop)
			{
				UpdateScrollBarVisibilityForLoop();
			}
			else
			{
				UpdateScrollBarVisibility();
			}
		}

		void DetachScrollViewer()
		{
			if (_scrollViewer is null)
				return;

			_scrollViewer.ViewChanging -= OnScrollViewChanging;
			_scrollViewer.ViewChanged -= OnScrollViewChanged;
			_scrollViewer.SizeChanged -= OnScrollViewSizeChanged;
			_scrollViewer.RemoveHandler(UIElement.PointerPressedEvent, _scrollViewerPointerPressed);
			_scrollViewer.RemoveHandler(UIElement.PointerReleasedEvent, _scrollViewerPointerReleased);
			_scrollViewer.RemoveHandler(UIElement.PointerCanceledEvent, _scrollViewerPointerReleased);
			_scrollViewer.RemoveHandler(UIElement.PointerCaptureLostEvent, _scrollViewerPointerReleased);
			_scrollViewer.RemoveHandler(UIElement.PointerWheelChangedEvent, _scrollViewerPointerWheelChanged);
			UpdateLoopViewportClip(false);
			_scrollViewer = null;
		}

		// The looping facade makes the scrollable extent far larger than WinUI can clip with the
		// ScrollContentPresenter clip (beyond ~2^21 DIPs), so items outside the viewport (including
		// the PeekAreaInsets regions) would otherwise render past the CarouselView bounds.
		void UpdateLoopViewportClip(bool isLooping)
		{
			if (_scrollViewer is null || (!isLooping && _loopViewportClip is null))
				return;

			var visual = ElementCompositionPreview.GetElementVisual(_scrollViewer);
			if (isLooping)
			{
				if (visual.Clip is null)
					visual.Clip = _loopViewportClip = visual.Compositor.CreateInsetClip();
			}
			else
			{
				// Only remove our own clip; leave any clip that replaced it untouched.
				if (ReferenceEquals(visual.Clip, _loopViewportClip))
					visual.Clip = null;

				_loopViewportClip = null;
			}
		}

		protected override ICollectionView GetCollectionView(CollectionViewSource collectionViewSource)
		{
			_loopableCollectionView?.CleanUp();
			_loopRebuiltSelection = default;
			_loopCenteringQueued = false;
			_loopableCollectionView = new LoopableCollectionView(base.GetCollectionView(collectionViewSource));

			if (Element is CarouselView cv && cv.Loop)
			{
				_loopableCollectionView.IsLoopingEnabled = true;
			}

			UpdateLoopViewportClip(_loopableCollectionView?.IsLoopingEnabled == true);
			return _loopableCollectionView;
		}

		protected override ListViewBase SelectListViewBase()
		{
			return CreateCarouselListLayout(CarouselItemsLayout.Orientation);
		}

		protected override CollectionViewSource CreateCollectionViewSource()
		{
			var collectionViewSource = TemplatedItemSourceFactory.Create(Element.ItemsSource, Element.ItemTemplate, Element,
				GetItemHeight(), GetItemWidth(), GetItemSpacing(), MauiContext);

			if (collectionViewSource is ObservableItemTemplateCollection observableItemsSource)
			{
				_collectionChanged ??= OnCollectionItemsSourceChanged;
				_proxy.Subscribe(observableItemsSource, _collectionChanged);
			}

			return new CollectionViewSource
			{
				Source = collectionViewSource,
				IsSourceGrouped = false
			};
		}

		protected override ItemsViewScrolledEventArgs ComputeVisibleIndexes(ItemsViewScrolledEventArgs args, ItemsLayoutOrientation orientation, bool advancing)
		{
			args = base.ComputeVisibleIndexes(args, orientation, advancing);

			if (ItemsView.Loop && ItemsView.ItemsSource is not null && ItemCount > 0)
			{
				args.FirstVisibleItemIndex %= ItemCount;
				args.CenterItemIndex %= ItemCount;
				args.LastVisibleItemIndex %= ItemCount;
			}

			return args;
		}

		protected override void UpdateEmptyViewVisibility()
		{
			if (ItemsView?.Loop == true)
			{
				bool isEmpty = (CollectionViewSource?.View?.Count ?? 0) == 0;
				var targetTemplate = isEmpty ? null : CarouselItemsViewTemplate;
				if (ListViewBase.ItemTemplate != targetTemplate)
				{
					ListViewBase.ItemTemplate = targetTemplate;
				}
			}

			base.UpdateEmptyViewVisibility();
		}

		ListViewBase CreateCarouselListLayout(ItemsLayoutOrientation layoutOrientation)
		{
			UI.Xaml.Controls.ListView listView;

			if (layoutOrientation == ItemsLayoutOrientation.Horizontal)
			{
				listView = new FormsListView()
				{
					Style = (UI.Xaml.Style)WApp.Current.Resources["HorizontalCarouselListStyle"],
					ItemsPanel = WinRT.CastExtensions.As<ItemsPanelTemplate>(WApp.Current.Resources["HorizontalListItemsPanel"]),
					ItemContainerStyle = GetItemContainerStyle(true)
				};

				ScrollViewer.SetHorizontalScrollBarVisibility(listView, WScrollBarVisibility.Auto);
				ScrollViewer.SetVerticalScrollBarVisibility(listView, WScrollBarVisibility.Disabled);
			}
			else
			{
				listView = new FormsListView()
				{
					Style = (UI.Xaml.Style)WApp.Current.Resources["VerticalCarouselListStyle"],
					ItemContainerStyle = GetItemContainerStyle(false)
				};

				ScrollViewer.SetHorizontalScrollBarVisibility(listView, WScrollBarVisibility.Disabled);
				ScrollViewer.SetVerticalScrollBarVisibility(listView, WScrollBarVisibility.Auto);
			}

			listView.Padding = WinUIHelpers.CreateThickness(ItemsView.PeekAreaInsets.Left, ItemsView.PeekAreaInsets.Top, ItemsView.PeekAreaInsets.Right, ItemsView.PeekAreaInsets.Bottom);

			return listView;
		}

		public static void MapCurrentItem(CarouselViewHandler handler, CarouselView carouselView)
		{
			handler.UpdateCurrentItem();
		}

		protected override Task ScrollTo(ScrollToRequestEventArgs args)
		{
			if (_finitePositionRestorePending && CollectionViewSource is not null
				&& _loopableCollectionView is { } finiteSource && HasScrollTarget(args, finiteSource))
			{
				_finitePositionRestorePending = false;
				CancelPendingResetScroll();
			}

			if (_needsLoopCentering && !_centerLoopedCollectionCurrentItemOverride
				&& CollectionViewSource is not null
				&& _loopableCollectionView is { IsLoopingEnabled: true, RealCount: > 0 } source
				&& HasScrollTarget(args, source))
			{
				_scrollAfterLoopReset = (args, ItemsView.Position, ItemsView.CurrentItem);
				QueueLoopCentering();
				return Task.CompletedTask;
			}

			return ScrollTo(args, _centerLoopedCollectionCurrentItemOverride ? _loopableCollectionView : null);
		}

		async Task ScrollTo(ScrollToRequestEventArgs args, LoopableCollectionView loopableCollectionView)
		{
			if (args.Mode != ScrollToMode.Position || args.Index != _collectionScrollTargetPosition)
				ClearCollectionScrollTarget();

			_centerRequestVersion++;
			var userScrollVersion = _userScrollVersion;
			var collectionChangeVersion = _collectionChangeVersion;
			var previousCenterMode = loopableCollectionView?.CenterMode ?? false;

			if (args.IsAnimated && args.Mode == ScrollToMode.Position)
			{
				_gotoPosition = args.Index;

				// Commit position before animation so PreviousPosition/PreviousItem are correct immediately.
				SetCarouselViewPosition(_gotoPosition);
			}

			try
			{
				Task scrollTask;
				try
				{
					loopableCollectionView?.CenterMode = true;

					scrollTask = base.ScrollTo(args);
				}
				finally
				{
					loopableCollectionView?.CenterMode = previousCenterMode;
				}

				await scrollTask;

				// The task can complete on a ViewChanged left over from an earlier scroll, before the list reaches
				// the item. Keep the item as the target until it is centered, so that reconciliation doesn't
				// select whichever item the scroll is passing or stopped at.
				if (userScrollVersion == _userScrollVersion
					&& collectionChangeVersion == _collectionChangeVersion
					&& ShouldKeepAnimatedScrollTarget(args))
				{
					_collectionScrollTargetItem = ItemsView.CurrentItem;
					_collectionScrollTargetPosition = args.Index;
					_collectionScrollTargetAttempts = 0;
					QueueCenterCarouselItem(args.Index);
				}
			}
			finally
			{
				// Conditional reset guards against a concurrent ScrollTo replacing the target.
				if (_gotoPosition == args.Index)
					_gotoPosition = -1;
			}
		}

		static bool HasScrollTarget(ScrollToRequestEventArgs args, LoopableCollectionView source)
		{
			if (args.Mode == ScrollToMode.Position)
				return args.Index >= 0 && args.Index < source.RealCount;

			for (int index = 0, count = source.RealCount; index < count; index++)
			{
				if (source[index] is ItemTemplateContext context && Equals(context.Item, args.Item))
					return true;
			}

			return false;
		}

		bool ShouldKeepAnimatedScrollTarget(ScrollToRequestEventArgs args) =>
			args.IsAnimated
				&& args.Mode == ScrollToMode.Position
				&& args.ScrollToPosition == ScrollToPosition.Center
				&& _gotoPosition == args.Index
				&& _scrollViewer is not null
				&& ShouldCenterCarouselItem()
				&& !ItemsView.Loop
				&& ItemsView.Position == args.Index
				&& ItemsView.CurrentItem is not null;

		public static void MapPosition(CarouselViewHandler handler, CarouselView carouselView)
		{
			// If the initial position hasn't been set, we have a UpdateInitialPosition call on CarouselViewHandler
			// that will handle this so we want to skip this mapper call. We need to wait for the LIstView to be ready
			if (handler.InitialPositionSet)
			{
				handler.UpdatePosition();
			}

		}

		public static void MapIsBounceEnabled(CarouselViewHandler handler, CarouselView carouselView)
		{
			handler.UpdateIsBounceEnabled();
		}

		public static void MapIsSwipeEnabled(CarouselViewHandler handler, CarouselView carouselView)
		{
			handler.UpdateIsSwipeEnabled();
		}

		public static void MapPeekAreaInsets(CarouselViewHandler handler, CarouselView carouselView)
		{
			handler.UpdatePeekAreaInsets();
		}

		public static void MapLoop(CarouselViewHandler handler, CarouselView carouselView)
		{
			handler.UpdateLoop();
		}

		internal bool InitialPositionSet { get; private set; }


		void UpdateIsBounceEnabled()
		{
			_scrollViewer?.IsScrollInertiaEnabled = ItemsView.IsBounceEnabled;
		}

		void UpdateIsSwipeEnabled()
		{
			ListViewBase.IsSwipeEnabled = ItemsView.IsSwipeEnabled;

			switch (CarouselItemsLayout.Orientation)
			{
				case ItemsLayoutOrientation.Horizontal:
					ScrollViewer.SetHorizontalScrollMode(ListViewBase, ItemsView.IsSwipeEnabled ? WScrollMode.Auto : WScrollMode.Disabled);
					ScrollViewer.SetHorizontalScrollBarVisibility(ListViewBase, ItemsView.IsSwipeEnabled ? WScrollBarVisibility.Auto : WScrollBarVisibility.Hidden);
					break;
				case ItemsLayoutOrientation.Vertical:
					ScrollViewer.SetVerticalScrollMode(ListViewBase, ItemsView.IsSwipeEnabled ? WScrollMode.Auto : WScrollMode.Disabled);
					ScrollViewer.SetVerticalScrollBarVisibility(ListViewBase, ItemsView.IsSwipeEnabled ? WScrollBarVisibility.Auto : WScrollBarVisibility.Hidden);
					break;
			}
		}

		void UpdatePeekAreaInsets()
		{
			ListViewBase.Padding = WinUIHelpers.CreateThickness(ItemsView.PeekAreaInsets.Left, ItemsView.PeekAreaInsets.Top, ItemsView.PeekAreaInsets.Right, ItemsView.PeekAreaInsets.Bottom);
			UpdateItemsSource();
		}

		void UpdateLoop()
		{
			if (!_isCarouselViewReady)
				return;

			// The underlying items are unchanged, but the rebuilt source has new wrappers and can rebox values.
			var carousel = ItemsView;
			var originalPosition = carousel.Position;
			var position = originalPosition;
			var currentItem = carousel.CurrentItem;
			if (_collectionItemsSource is not null && currentItem is not null)
			{
				// A collection notification can publish CurrentItem before committing its new Position.
				var collectionPosition = GetItemPositionInCarousel(currentItem);
				if (collectionPosition >= 0)
					position = collectionPosition;
			}

			UpdateScrollBarVisibilityForLoop();
			if (!carousel.Loop)
			{
				_needsLoopCentering = false;
				_scrollAfterLoopReset = default;
			}

			UpdateItemsSource();

			var source = _loopableCollectionView;
			var list = ListViewBase;
			if (!ItemsView.Loop && list.ItemTemplate is null && ItemsView.ItemTemplate is not null)
				list.ItemTemplate = CarouselItemsViewTemplate;

			if (source is null || CollectionViewSource is null)
			{
				_needsLoopCentering = carousel.Loop;
				return;
			}

			var item = position >= 0 && position < source.RealCount ? GetItem(position) : null;
			_finitePositionRestorePending = !source.IsLoopingEnabled && item is not null;
			if (item is ItemTemplateContext { Item: { } rebuiltItem }
				&& !ReferenceEquals(rebuiltItem, currentItem)
				&& rebuiltItem.GetType().IsValueType
				&& Equals(rebuiltItem, currentItem)
				&& ReferenceEquals(((IElementHandler)this).VirtualView, carousel)
				&& (carousel.Position == originalPosition || carousel.Position == position)
				&& ReferenceEquals(carousel.CurrentItem, currentItem))
			{
				void RefreshCurrentItem()
				{
					if (!ReferenceEquals(source, _loopableCollectionView)
						|| CollectionViewSource is null
						|| !ReferenceEquals(((IElementHandler)this).VirtualView, carousel))
						return;

					_loopRebuiltSelection = default;
					if (!ReferenceEquals(carousel.CurrentItem, currentItem) || source.IndexOf(item) < 0)
						return;

					carousel.SetValueFromRenderer(CarouselView.CurrentItemProperty, rebuiltItem);
					currentItem = rebuiltItem;
				}

				// Don't enqueue a bindable-property write behind the app's own reentrant writes.
				if (carousel.GetContext(CarouselView.CurrentItemProperty) is { } context
					&& (context.Attributes & BindableObject.BindableContextAttributes.IsBeingSet) != 0)
				{
					_loopRebuiltSelection = (currentItem, rebuiltItem);
					if (!list.DispatcherQueue.TryEnqueue(RefreshCurrentItem))
						_loopRebuiltSelection = default;
				}
				else
				{
					RefreshCurrentItem();
				}
			}

			if (source.IsLoopingEnabled)
			{
				_needsLoopCentering = true;
				QueueLoopCentering();
				return;
			}

			if (item is null)
				return;

			// Restore after any first-item scroll queued by the native source reset.
			if (!list.DispatcherQueue.TryEnqueue(() => RestorePosition()))
				RestorePosition();

			void RestorePosition()
			{
				if (!ReferenceEquals(source, _loopableCollectionView)
					|| !ReferenceEquals(((IElementHandler)this).VirtualView, carousel))
					return;

				_loopRebuiltSelection = default;
				if (!_finitePositionRestorePending)
					return;

				_finitePositionRestorePending = false;
				if (carousel.Position != position
					|| !ReferenceEquals(carousel.CurrentItem, currentItem)
					|| position >= source.RealCount
					|| !ReferenceEquals(source[position], item))
					return;

				list.ScrollIntoView(item, ScrollIntoViewAlignment.Leading);
				InitialPositionSet = true;
			}
		}

		void QueueLoopCentering()
		{
			if (!_needsLoopCentering || _loopCenteringQueued || CollectionViewSource is null
				|| _loopableCollectionView is not { IsLoopingEnabled: true } source)
				return;

			var carousel = ItemsView;
			_loopCenteringQueued = true;
			if (!ListViewBase.DispatcherQueue.TryEnqueue(() => CenterLoopAfterSourceReset(source, carousel)))
				CenterLoopAfterSourceReset(source, carousel);
		}

		async void CenterLoopAfterSourceReset(LoopableCollectionView source, CarouselView carousel)
		{
			if (!ReferenceEquals(source, _loopableCollectionView)
				|| !ReferenceEquals(((IElementHandler)this).VirtualView, carousel))
				return;

			_loopCenteringQueued = false;
			var scrollRequest = _scrollAfterLoopReset.Request;
			_scrollAfterLoopReset = default;
			if (!_needsLoopCentering || CollectionViewSource is null)
				return;

			var count = source.RealCount;
			if (count == 0)
				return;

			// Replay the newer request in the middle cycle, retaining its alignment and animation.
			if (scrollRequest is not null && HasScrollTarget(scrollRequest, source))
			{
				_needsLoopCentering = false;
				InitialPositionSet = true;
				await ScrollTo(scrollRequest, source);
				return;
			}

			// Selection may have changed after the toggle but before the dispatcher runs.
			var position = carousel.Position;
			if (carousel.CurrentItem is { } currentItem
				&& (position < 0 || position >= count
					|| source[position] is not ItemTemplateContext context
					|| !ReferenceEquals(context.Item, currentItem)))
			{
				var currentItemPosition = GetItemPositionInCarousel(currentItem);
				if (currentItemPosition >= 0)
					position = currentItemPosition;
			}
			if (position < 0 || position >= count)
				return;

			_needsLoopCentering = false;
			var previousCenterMode = source.CenterMode;
			try
			{
				source.CenterMode = true;
				ListViewBase.ScrollIntoView(source[position], ScrollIntoViewAlignment.Default);
				InitialPositionSet = true;
			}
			finally
			{
				source.CenterMode = previousCenterMode;
			}
		}

		double GetItemWidth()
		{
			var itemWidth = ListViewBase.ActualWidth;

			if (CarouselItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal)
			{
				itemWidth = ListViewBase.ActualWidth - ItemsView.PeekAreaInsets.Left - ItemsView.PeekAreaInsets.Right - ItemsView.ItemsLayout.ItemSpacing;
			}

			return Math.Max(itemWidth, 0);
		}

		double GetItemHeight()
		{
			var itemHeight = ListViewBase.ActualHeight;

			if (CarouselItemsLayout.Orientation == ItemsLayoutOrientation.Vertical)
			{
				itemHeight = ListViewBase.ActualHeight - ItemsView.PeekAreaInsets.Top - ItemsView.PeekAreaInsets.Bottom - ItemsView.ItemsLayout.ItemSpacing;
			}

			return Math.Max(itemHeight, 0);
		}

		Thickness? GetItemSpacing()
		{
			var itemSpacing = CarouselItemsLayout.ItemSpacing;

			if (CarouselItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal)
				return new Thickness(itemSpacing, 0, 0, 0);

			if (CarouselItemsLayout.Orientation == ItemsLayoutOrientation.Vertical)
				return new Thickness(0, itemSpacing, 0, 0);

			return new Thickness(0);
		}

		bool IsValidPosition(int position)
		{
			var itemCount = GetItemsSourceCount();
			if (itemCount == 0)
				return false;

			if (position < 0 || position >= itemCount)
				return false;

			return true;
		}

		int GetItemsSourceCount()
		{
			if (_collectionItemsSource is not null)
				return _collectionItemsSource.Count;

			return ItemCount;
		}

		void SetCarouselViewPosition(int position)
		{
			if (!IsValidPosition(position))
				return;

			var currentPosition = ItemsView.Position;

			if (currentPosition != position)
			{
				// Track the collection's move so an app write back to the old index supersedes the request.
				if (_isPositionUpdateFromCollection && _scrollAfterLoopReset.Request is not null)
					_scrollAfterLoopReset.Position = position;

				ItemsView.Position = position;
			}
		}

		void SetCarouselViewCurrentItem(int carouselPosition, bool fromPositionMapper = false)
		{
			if (!IsValidPosition(carouselPosition))
				return;

			if (!(GetItemAtPosition(carouselPosition) is ItemTemplateContext itemTemplateContext))
				throw new InvalidOperationException("Visible item not found");

			var item = itemTemplateContext.Item;
			if (fromPositionMapper && _scrollAfterLoopReset.Request is not null
				&& _scrollAfterLoopReset.Position == carouselPosition)
			{
				// PositionChanged already ran. Its scroll request also supersedes this mapper's CurrentItem update.
				_scrollAfterLoopReset.CurrentItem = item;
			}

			var isPositionUpdateFromScroll = _positionUpdateFromScroll == carouselPosition;
			var isCurrentItemUpdateFromCollection = _isInternalPositionUpdate;
			var hadCurrentItemUpdateFromScroll = _hasCurrentItemUpdateFromScroll;
			var previousCurrentItemUpdateFromScroll = _currentItemUpdateFromScroll;
			var hadCurrentItemUpdateFromCollection = _hasCurrentItemUpdateFromCollection;
			var previousCurrentItemUpdateFromCollection = _currentItemUpdateFromCollection;
			if (isPositionUpdateFromScroll)
			{
				_hasCurrentItemUpdateFromScroll = true;
				_currentItemUpdateFromScroll = item;
			}

			if (isCurrentItemUpdateFromCollection)
			{
				_hasCurrentItemUpdateFromCollection = true;
				_currentItemUpdateFromCollection = item;
			}

			try
			{
				ItemsView.CurrentItem = item;
			}
			finally
			{
				if (isPositionUpdateFromScroll)
				{
					_hasCurrentItemUpdateFromScroll = hadCurrentItemUpdateFromScroll;
					_currentItemUpdateFromScroll = previousCurrentItemUpdateFromScroll;
				}

				if (isCurrentItemUpdateFromCollection)
				{
					_hasCurrentItemUpdateFromCollection = hadCurrentItemUpdateFromCollection;
					_currentItemUpdateFromCollection = previousCurrentItemUpdateFromCollection;
				}
			}
		}

		int GetItemPositionInCarousel(object item)
		{
			var rebuiltItem = ReferenceEquals(item, _loopRebuiltSelection.Previous)
				? _loopRebuiltSelection.Rebuilt
				: null;
			var itemCount = _collectionItemsSource?.Count ?? ItemCount;
			for (int n = 0; n < itemCount; n++)
			{
				if (GetItemAtPosition(n) is ItemTemplateContext pair)
				{
					if (pair.Item == item || (rebuiltItem is not null && pair.Item == rebuiltItem))
					{
						return n;
					}
				}
			}

			return -1;
		}

		object GetItemAtPosition(int position) =>
			_collectionItemsSource is null ? GetItem(position) : _collectionItemsSource[position];

		void UpdateInitialPosition()
		{
			if (ListViewBase == null)
			{
				return;
			}

			if (ListViewBase.Items.Count > 0)
			{
				if (Element.Loop && _loopableCollectionView is { RealCount: > 0 } source)
				{
					var position = ItemsView.CurrentItem is { } currentItem ? GetItemPositionInCarousel(currentItem) : 0;
					var item = GetItem(Math.Max(0, position));
					source.CenterMode = true;
					ListViewBase.ScrollIntoView(item);
					source.CenterMode = false;
				}

				if (ItemsView.CurrentItem != null)
					UpdateCurrentItem();
				else
					UpdatePosition();

				InitialPositionSet = true;
			}
		}

		void UpdateCurrentItem()
		{
			if (CollectionViewSource == null)
				return;

			if (_collectionCurrentItemOverride is not null)
			{
				if (ReferenceEquals(_collectionCurrentItemOverride, ItemsView.CurrentItem))
					return;

				if (_hasCurrentItemUpdateFromScroll)
					return;

				ClearCollectionCurrentItemOverride();
			}

			if (_hasCurrentItemUpdateFromScroll
				&& _positionUpdateFromScroll == ItemsView.Position
				&& ReferenceEquals(_currentItemUpdateFromScroll, ItemsView.CurrentItem))
			{
				return;
			}

			if (_hasCurrentItemUpdateFromCollection
				&& ReferenceEquals(_currentItemUpdateFromCollection, ItemsView.CurrentItem))
			{
				return;
			}

			if (_isInternalPositionUpdate)
			{
				// The collection's own CurrentItem writes returned above, so this one came from the app
				// (for example from PositionChanged or CurrentItemChanged) and supersedes a deferred loop scroll.
				if (_needsLoopCentering && _scrollAfterLoopReset.Request is not null
					&& !ReferenceEquals(_scrollAfterLoopReset.CurrentItem, ItemsView.CurrentItem))
					_scrollAfterLoopReset = default;

				return;
			}

			if (_needsLoopCentering && !ReferenceEquals(_scrollAfterLoopReset.CurrentItem, ItemsView.CurrentItem))
				_scrollAfterLoopReset = default;

			var currentItemPosition = GetItemPositionInCarousel(ItemsView.CurrentItem);

			if (!IsValidPosition(currentItemPosition))
			{
				return;
			}

			if (_gotoPosition != -1)
			{
				return;
			}

			if (_needsLoopCentering)
			{
				QueueLoopCentering();
				return;
			}

			// Disable animation during collection changes to prevent cascading scroll events
			var animate = ItemsView.AnimateCurrentItemChanges && !_isInternalPositionUpdate;
			ItemsView.ScrollTo(currentItemPosition, position: ScrollToPosition.Center, animate: animate);
		}

		void UpdatePosition()
		{
			if (CollectionViewSource == null)
				return;

			if (_isPositionUpdateFromCollection)
				return;

			var carouselPosition = ItemsView.Position;

			if (carouselPosition < 0 || carouselPosition >= ItemCount)
				return;

			if (_needsLoopCentering && !_isInternalPositionUpdate && _positionUpdateFromScroll != carouselPosition
				&& _scrollAfterLoopReset.Position != carouselPosition)
				_scrollAfterLoopReset = default;

			SetCarouselViewCurrentItem(carouselPosition, fromPositionMapper: true);
			QueueLoopCentering();
		}

		WSnapPointsType GetWindowsSnapPointsType(SnapPointsType snapPointsType)
		{
			switch (snapPointsType)
			{
				case SnapPointsType.Mandatory:
					return WSnapPointsType.Mandatory;
				case SnapPointsType.MandatorySingle:
					return WSnapPointsType.MandatorySingle;
				case SnapPointsType.None:
					return WSnapPointsType.None;
			}

			return WSnapPointsType.None;
		}

		WSnapPointsAlignment GetWindowsSnapPointsAlignment(SnapPointsAlignment snapPointsAlignment)
		{
			switch (snapPointsAlignment)
			{
				case SnapPointsAlignment.Center:
					return WSnapPointsAlignment.Center;
				case SnapPointsAlignment.End:
					return WSnapPointsAlignment.Far;
				case SnapPointsAlignment.Start:
					return WSnapPointsAlignment.Near;
			}

			return WSnapPointsAlignment.Center;
		}

		void UpdateSnapPointsType()
		{
			if (_scrollViewer == null || CarouselItemsLayout == null)
				return;

			if (CarouselItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal)
				_scrollViewer.HorizontalSnapPointsType = GetWindowsSnapPointsType(CarouselItemsLayout.SnapPointsType);

			if (CarouselItemsLayout.Orientation == ItemsLayoutOrientation.Vertical)
				_scrollViewer.VerticalSnapPointsType = GetWindowsSnapPointsType(CarouselItemsLayout.SnapPointsType);
		}

		void UpdateSnapPointsAlignment()
		{
			if (_scrollViewer == null || CarouselItemsLayout == null)
				return;

			if (CarouselItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal)
				_scrollViewer.HorizontalSnapPointsAlignment = GetWindowsSnapPointsAlignment(CarouselItemsLayout.SnapPointsAlignment);

			if (CarouselItemsLayout.Orientation == ItemsLayoutOrientation.Vertical)
				_scrollViewer.VerticalSnapPointsAlignment = GetWindowsSnapPointsAlignment(CarouselItemsLayout.SnapPointsAlignment);
		}

		void UpdateScrollBarVisibilityForLoop()
		{
			if (_scrollViewer == null)
			{
				return;
			}

			if (Element.Loop)
			{
				// Track the current scrollbar settings
				_horizontalScrollBarVisibilityWithoutLoop = _scrollViewer.HorizontalScrollBarVisibility;
				_verticalScrollBarVisibilityWithoutLoop = _scrollViewer.VerticalScrollBarVisibility;

				// Disable the scroll bars, they don't make sense when looping
				_scrollViewer.HorizontalScrollBarVisibility = WScrollBarVisibility.Hidden;
				_scrollViewer.VerticalScrollBarVisibility = WScrollBarVisibility.Hidden;
			}
			else
			{
				// Restore the previous visibility (if any was recorded)
				if (_horizontalScrollBarVisibilityWithoutLoop.HasValue)
				{
					_scrollViewer.HorizontalScrollBarVisibility = _horizontalScrollBarVisibilityWithoutLoop.Value;
				}

				if (_verticalScrollBarVisibilityWithoutLoop.HasValue)
				{
					_scrollViewer.VerticalScrollBarVisibility = _verticalScrollBarVisibilityWithoutLoop.Value;
				}
			}
		}

		void CarouselScrolled(object sender, ItemsViewScrolledEventArgs e)
		{
			// Ignore ViewChanged events fired before the initial position is established.
			if (!InitialPositionSet)
			{
				return;
			}

			var itemsLayout = CarouselItemsLayout;
			if (itemsLayout is not null)
			{
				var scrollDelta = itemsLayout.Orientation == ItemsLayoutOrientation.Horizontal
					? e.HorizontalDelta
					: e.VerticalDelta;
				if (!_isRecentering && scrollDelta != 0)
					_isScrollingForward = scrollDelta > 0;
			}

			var position = e.CenterItemIndex;
			bool collectionChangeScroll = false;
			if (_isCollectionChanged && ItemsView.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepScrollOffset)
			{
				position = ItemsView.Position;
				_isCollectionChanged = false;
				_isCollectionChangeScrollPending = true;
				collectionChangeScroll = true;
			}

			// Suppress intermediate scroll events during a programmatic animated scroll, but
			// preserve collection reconciliation consumed by the same native event.
			if (_gotoPosition != -1)
			{
				if (collectionChangeScroll && ShouldCenterCarouselItem())
					_centerItemIndexFromScroll = position;

				return;
			}

			// Centered mandatory layouts are reconciled geometrically after the native scroll settles.
			if (ShouldCenterCarouselItem())
			{
				if (!_isCollectionChangeScrollPending || collectionChangeScroll)
					_centerItemIndexFromScroll = position;

				return;
			}

			SetPositionFromScroll(position);
		}

		internal void SetPositionFromScroll(int physicalPosition)
		{
			// Don't promote the native reset scroll to a logical selection while centering is queued.
			if (physicalPosition == -1 || _loopCenteringQueued)
			{
				return;
			}

			var position = physicalPosition;
			if (ItemsView.Loop && _loopableCollectionView?.RealCount > 0)
				position %= _loopableCollectionView.RealCount;

			if (_collectionCurrentItemOverride is not null
				&& _collectionCurrentItemOverridePosition == ItemsView.Position
				&& ReferenceEquals(_collectionCurrentItemOverride, ItemsView.CurrentItem))
			{
				return;
			}

			if (_collectionScrollTargetItem is not null)
			{
				if (ShouldCenterCarouselItem()
					&& _collectionScrollTargetPosition == ItemsView.Position
					&& ReferenceEquals(_collectionScrollTargetItem, ItemsView.CurrentItem))
				{
					return;
				}

				ClearCollectionScrollTarget();
			}

			if (position == Element.Position)
			{
				ClearCollectionCurrentItemOverride();
				return;
			}

			var previousPositionUpdateFromScroll = _positionUpdateFromScroll;
			_positionUpdateFromScroll = position;
			try
			{
				SetCarouselViewPosition(position);
				var itemsView = ((IElementHandler)this).VirtualView as CarouselView;
				if (itemsView is not null
					&& _collectionCurrentItemOverride is not null
					&& !ReferenceEquals(_collectionCurrentItemOverride, itemsView.CurrentItem))
				{
					ClearCollectionCurrentItemOverride();
				}
			}
			finally
			{
				_positionUpdateFromScroll = previousPositionUpdateFromScroll;
			}
		}

		void OnScrollViewChanging(object sender, ScrollViewerViewChangingEventArgs e)
		{
			if (ItemsView.ItemsSource is null)
				return;

			if (_isPointerPressed)
				OnUserScrollStarting();

			_centerRequestVersion++;
			if (_isRecentering)
			{
				var nextView = new Point(e.NextView.HorizontalOffset, e.NextView.VerticalOffset);
				var recenteringTarget = new Point(_recenteringHorizontalOffset, _recenteringVerticalOffset);
				if (AreClose(nextView, recenteringTarget))
					return;

				// A newer native input supersedes the active recenter request.
				_isRecentering = false;
				_recenteringHorizontalOffset = 0;
				_recenteringVerticalOffset = 0;
			}
			else
			{
				_recenteringAttemptCount = 0;
			}

			ItemsView.SetIsDragging(true);
			ItemsView.IsScrolling = true;
		}

		void OnScrollViewerPointerPressed(object sender, global::Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
		{
			_isPointerPressed = true;
			_userScrollVersion++;
		}

		void OnScrollViewerPointerReleased(object sender, global::Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args) =>
			_isPointerPressed = false;

		void OnScrollViewerPointerWheelChanged(object sender, global::Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args) =>
			OnUserScrollStarting();

		void OnUserScrollStarting()
		{
			_userScrollVersion++;
			_isCollectionChanged = false;
			_isCollectionChangeScrollPending = false;
			_centerItemIndexFromScroll = -1;
			ClearCollectionCurrentItemOverride();
			ClearCollectionScrollTarget();
		}

		void OnScrollViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
		{
			if (!_isRecentering)
			{
				ItemsView.SetIsDragging(e.IsIntermediate);
				ItemsView.IsScrolling = e.IsIntermediate;
			}

			if (e.IsIntermediate)
				return;

			if (_collectionScrollTargetItem is not null
				&& TryGetClosestVisibleItem(_collectionScrollTargetPosition, out _, out _, out _, out var targetDistance)
				&& targetDistance <= CenteringTolerance)
			{
				ClearCollectionScrollTarget();
			}

			var centerItemIndexFromScroll = _centerItemIndexFromScroll;
			_centerItemIndexFromScroll = -1;
			bool preferCenterItemIndexFromScroll = false;

			if (_isCollectionChangeScrollPending)
			{
				_isCollectionChangeScrollPending = false;
				ResetRecenteringState();
				preferCenterItemIndexFromScroll = true;
			}
			else if (_isRecentering)
			{
				_isRecentering = false;
				var currentOffset = new Point(_scrollViewer.HorizontalOffset, _scrollViewer.VerticalOffset);
				var recenteringTarget = new Point(_recenteringHorizontalOffset, _recenteringVerticalOffset);
				if (AreClose(currentOffset, recenteringTarget))
				{
					_failedRecenteringOffset = null;
					_failedRecenteringTarget = null;
					_recenteringAttemptCount = 0;
					return;
				}

				if (_failedRecenteringOffset is Point failedOffset
					&& _failedRecenteringTarget is Point failedTarget
					&& AreClose(currentOffset, failedOffset)
					&& AreClose(recenteringTarget, failedTarget))
				{
					return;
				}

				_failedRecenteringOffset = currentOffset;
				_failedRecenteringTarget = recenteringTarget;
			}
			else
			{
				_failedRecenteringOffset = null;
				_failedRecenteringTarget = null;
			}

			QueueCenterCarouselItem(centerItemIndexFromScroll, preferCenterItemIndexFromScroll);
		}

		static bool AreClose(Point first, Point second) =>
			Math.Abs(first.X - second.X) <= CenteringTolerance
				&& Math.Abs(first.Y - second.Y) <= CenteringTolerance;

		void QueueCenterCarouselItem(
			int centerItemIndexFromScroll,
			bool preferCenterItemIndexFromScroll = false)
		{
			if (!ShouldCenterCarouselItem())
				return;

			var dispatcherQueue = ListViewBase?.DispatcherQueue;
			if (dispatcherQueue is null)
			{
				CenterCarouselItem(centerItemIndexFromScroll, preferCenterItemIndexFromScroll);
				return;
			}

			var centerRequestVersion = ++_centerRequestVersion;
			if (!dispatcherQueue.TryEnqueue(
				Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
				() =>
				{
					if (centerRequestVersion == _centerRequestVersion)
						CenterCarouselItem(centerItemIndexFromScroll, preferCenterItemIndexFromScroll);
				}))
			{
				CenterCarouselItem(centerItemIndexFromScroll, preferCenterItemIndexFromScroll);
			}
		}

		internal void CenterCarouselItem(int centerItemIndexFromScroll) =>
			CenterCarouselItem(centerItemIndexFromScroll, preferCenterItemIndexFromScroll: false);

		void CenterCarouselItem(
			int centerItemIndexFromScroll,
			bool preferCenterItemIndexFromScroll)
		{
			if (!InitialPositionSet
				|| _gotoPosition != -1
				|| !ShouldCenterCarouselItem())
			{
				return;
			}

			if (_collectionScrollTargetItem is not null && TryAdvanceCollectionScrollTarget())
				return;

			var preferredPosition = preferCenterItemIndexFromScroll ? centerItemIndexFromScroll : -1;
			if (!TryGetClosestVisibleItem(
				preferredPosition,
				out var closestVisibleIndex,
				out var horizontalOffset,
				out var verticalOffset,
				out var distance))
			{
				SetPositionFromScroll(centerItemIndexFromScroll);
				return;
			}

			var itemsView = ((IElementHandler)this).VirtualView as CarouselView;
			if (itemsView is null)
				return;

			var closestPosition = closestVisibleIndex;
			if (itemsView.Loop && _loopableCollectionView?.RealCount > 0)
				closestPosition %= _loopableCollectionView.RealCount;

			SetPositionFromScroll(closestVisibleIndex);

			// A nested application update may have selected another item while Position changed.
			if (!ReferenceEquals(((IElementHandler)this).VirtualView, itemsView)
				|| _gotoPosition != -1
				|| itemsView.Position != closestPosition)
				return;

			if (distance > CenteringTolerance && _recenteringAttemptCount < 2)
			{
				_recenteringAttemptCount++;
				_isRecentering = true;
				_recenteringHorizontalOffset = horizontalOffset;
				_recenteringVerticalOffset = verticalOffset;
				if (!_scrollViewer.ChangeView(horizontalOffset, verticalOffset, null, true))
				{
					_isRecentering = false;
					_recenteringAttemptCount = 0;
				}
			}
		}

		/// <summary>
		/// Moves a collection current-item override's or animated scroll toward its item when the scroll landed elsewhere.
		/// Returns false when the target no longer applies and normal reconciliation should run.
		/// </summary>
		bool TryAdvanceCollectionScrollTarget()
		{
			var itemsView = ((IElementHandler)this).VirtualView as CarouselView;
			if (itemsView is null
				|| itemsView.Position != _collectionScrollTargetPosition
				|| !ReferenceEquals(itemsView.CurrentItem, _collectionScrollTargetItem)
				|| _collectionScrollTargetAttempts >= MaxCollectionScrollTargetAttempts)
			{
				ClearCollectionScrollTarget();
				return false;
			}

			_collectionScrollTargetAttempts++;
			if (TryGetClosestVisibleItem(
				_collectionScrollTargetPosition,
				out _,
				out var horizontalOffset,
				out var verticalOffset,
				out var distance))
			{
				// Once the item is laid out in view, ordinary recentering keeps it selected.
				ClearCollectionScrollTarget();
				if (distance > CenteringTolerance)
				{
					_isRecentering = true;
					_recenteringHorizontalOffset = horizontalOffset;
					_recenteringVerticalOffset = verticalOffset;
					if (!_scrollViewer.ChangeView(horizontalOffset, verticalOffset, null, true))
						_isRecentering = false;
				}

				return true;
			}

			if (ListViewBase is null
				|| _collectionScrollTargetPosition >= ItemCount
				|| GetItem(_collectionScrollTargetPosition) is not ItemTemplateContext itemTemplateContext)
			{
				ClearCollectionScrollTarget();
				return false;
			}

			var useLoopCenter = itemsView.Loop && _loopableCollectionView is not null;
			var previousCenterMode = useLoopCenter && _loopableCollectionView.CenterMode;
			try
			{
				if (useLoopCenter)
					_loopableCollectionView.CenterMode = true;

				ListViewBase.ScrollIntoView(itemTemplateContext, ScrollIntoViewAlignment.Leading);
			}
			finally
			{
				if (useLoopCenter)
					_loopableCollectionView.CenterMode = previousCenterMode;
			}

			return true;
		}

		void ClearCollectionScrollTarget()
		{
			_collectionScrollTargetItem = null;
			_collectionScrollTargetPosition = -1;
			_collectionScrollTargetAttempts = 0;
		}

		bool ShouldCenterCarouselItem()
		{
			var snapPointsType = CarouselItemsLayout?.SnapPointsType;
			return (snapPointsType == SnapPointsType.Mandatory || snapPointsType == SnapPointsType.MandatorySingle)
				&& CarouselItemsLayout.SnapPointsAlignment == SnapPointsAlignment.Center;
		}

		bool TryGetClosestVisibleItem(
			int preferredPosition,
			out int closestVisibleIndex,
			out double horizontalOffset,
			out double verticalOffset,
			out double distance)
		{
			closestVisibleIndex = -1;
			horizontalOffset = 0;
			verticalOffset = 0;
			distance = double.MaxValue;

			if (_scrollViewer?.Content is not UIElement content
				|| ListViewBase?.ItemsPanelRoot is not ItemsStackPanel itemsPanel)
			{
				return false;
			}

			var firstVisibleIndex = itemsPanel.FirstVisibleIndex;
			var lastVisibleIndex = itemsPanel.LastVisibleIndex;
			if (firstVisibleIndex < 0 || lastVisibleIndex < firstVisibleIndex)
				return false;

			var currentHorizontalOffset = _scrollViewer.HorizontalOffset;
			var currentVerticalOffset = _scrollViewer.VerticalOffset;
			var orientation = CarouselItemsLayout.Orientation;
			horizontalOffset = currentHorizontalOffset;
			verticalOffset = currentVerticalOffset;
			var closestDistance = double.MaxValue;

			for (int index = firstVisibleIndex; index <= lastVisibleIndex; index++)
			{
				var positionInCarousel = index;
				if (ItemsView.Loop && _loopableCollectionView?.RealCount > 0)
					positionInCarousel %= _loopableCollectionView.RealCount;

				if (preferredPosition >= 0 && positionInCarousel != preferredPosition)
					continue;

				if (ListViewBase.ContainerFromIndex(index) is not FrameworkElement container
					|| (orientation == ItemsLayoutOrientation.Horizontal
						? container.ActualWidth <= 0
						: container.ActualHeight <= 0))
					continue;

				var position = container.TransformToVisual(content).TransformPoint(new Point());
				var candidateHorizontalOffset = currentHorizontalOffset;
				var candidateVerticalOffset = currentVerticalOffset;
				if (orientation == ItemsLayoutOrientation.Horizontal)
					candidateHorizontalOffset = position.X - ((_scrollViewer.ViewportWidth - container.ActualWidth) / 2);
				else
					candidateVerticalOffset = position.Y - ((_scrollViewer.ViewportHeight - container.ActualHeight) / 2);

				candidateHorizontalOffset = Math.Clamp(candidateHorizontalOffset, 0, _scrollViewer.ScrollableWidth);
				candidateVerticalOffset = Math.Clamp(candidateVerticalOffset, 0, _scrollViewer.ScrollableHeight);
				var candidateDistance = Math.Abs(currentHorizontalOffset - candidateHorizontalOffset)
					+ Math.Abs(currentVerticalOffset - candidateVerticalOffset);
				if (TrySelectCandidate(candidateDistance, ref closestDistance, _isScrollingForward))
				{
					closestVisibleIndex = index;
					horizontalOffset = candidateHorizontalOffset;
					verticalOffset = candidateVerticalOffset;
					distance = candidateDistance;
				}
			}

			return closestVisibleIndex != -1;
		}

		internal static bool TrySelectCandidate(double candidateDistance, ref double closestDistance, bool isScrollingForward)
		{
			if (candidateDistance >= closestDistance - CenteringTolerance
				&& (!isScrollingForward || Math.Abs(candidateDistance - closestDistance) > CenteringTolerance))
			{
				return false;
			}

			closestDistance = Math.Min(closestDistance, candidateDistance);
			return true;
		}

		void OnCollectionItemsSourceChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			_centerRequestVersion++;
			ClearCollectionScrollTarget();

			var itemsView = ((IElementHandler)this).VirtualView as CarouselView;
			if (itemsView is null)
				return;

			// Set flag to disable animation during collection changes
			var wasInternalPositionUpdate = _isInternalPositionUpdate;
			var previousCollectionItemsSource = _collectionItemsSource;
			_isInternalPositionUpdate = true;
			_collectionItemsSource = (IList)sender;
			var collectionChangeVersion = ++_collectionChangeVersion;

			try
			{
				var carouselPosition = itemsView.Position;
				var currentItemPosition = GetItemPositionInCarousel(itemsView.CurrentItem);
				var count = _collectionItemsSource.Count;
				bool currentItemOverridden = false;

				bool removingCurrentElement = currentItemPosition == -1;
				bool removingLastElement = e.OldStartingIndex == count;
				bool removingFirstElement = e.OldStartingIndex == 0;
				bool removingCurrentElementButNotFirst = removingCurrentElement && removingLastElement && itemsView.Position > 0;

				if (removingCurrentElementButNotFirst)
				{
					carouselPosition = itemsView.Position - 1;
				}
				else if (removingFirstElement && !removingCurrentElement)
				{
					carouselPosition = currentItemPosition;
				}

				// If we are adding a new item make sure to maintain the CurrentItemPosition
				else if (e.Action == NotifyCollectionChangedAction.Add
					&& currentItemPosition != -1)
				{
					carouselPosition = currentItemPosition;
					_isCollectionChanged = true;
				}

				if (e.Action == NotifyCollectionChangedAction.Remove)
				{
					_isCollectionChanged = true;
				}

				if (itemsView.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView)
				{
					carouselPosition = count == 0 ? 0 : count - 1;
				}
				else if (itemsView.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepItemsInView)
				{
					carouselPosition = 0;
				}

				object collectionCurrentItem = null;
				if (IsValidPosition(carouselPosition)
					&& GetItemAtPosition(carouselPosition) is ItemTemplateContext itemTemplateContext)
				{
					collectionCurrentItem = itemTemplateContext.Item;
				}

				SetCarouselViewCurrentItem(carouselPosition);
				if (!ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
					return;

				if (!ReferenceEquals(collectionCurrentItem, itemsView.CurrentItem))
				{
					var overriddenCurrentItemPosition = GetItemPositionInCarousel(itemsView.CurrentItem);
					if (overriddenCurrentItemPosition != -1)
					{
						carouselPosition = overriddenCurrentItemPosition;
						currentItemOverridden = true;
					}
				}

				var currentItemBeforePositionUpdate = itemsView.CurrentItem;
				var wasPositionUpdateFromCollection = _isPositionUpdateFromCollection;
				_isPositionUpdateFromCollection = true;
				try
				{
					SetCarouselViewPosition(carouselPosition);
				}
				finally
				{
					_isPositionUpdateFromCollection = wasPositionUpdateFromCollection;
				}

				if (!ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
					return;

				var overriddenPosition = itemsView.Position;
				if (overriddenPosition != carouselPosition && IsValidPosition(overriddenPosition))
				{
					carouselPosition = overriddenPosition;
					currentItemOverridden = true;
					SetCarouselViewCurrentItem(carouselPosition);

					if (!ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
						return;
				}

				if (!ReferenceEquals(currentItemBeforePositionUpdate, itemsView.CurrentItem))
				{
					var overriddenCurrentItemPosition = GetItemPositionInCarousel(itemsView.CurrentItem);
					if (overriddenCurrentItemPosition != -1)
					{
						carouselPosition = overriddenCurrentItemPosition;
						currentItemOverridden = true;
						wasPositionUpdateFromCollection = _isPositionUpdateFromCollection;
						_isPositionUpdateFromCollection = true;
						try
						{
							SetCarouselViewPosition(carouselPosition);
						}
						finally
						{
							_isPositionUpdateFromCollection = wasPositionUpdateFromCollection;
						}

						if (!ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
							return;
					}
				}

				if (collectionChangeVersion != _collectionChangeVersion)
					return;

				if (currentItemOverridden)
				{
					_collectionCurrentItemOverride = itemsView.CurrentItem;
					QueueCollectionCurrentItemOverrideScroll(
						_collectionCurrentItemOverride,
						carouselPosition,
						collectionChangeVersion);
				}
				else
				{
					ClearCollectionCurrentItemOverride();
				}
			}
			finally
			{
				// Reset flag after collection operations complete
				_collectionItemsSource = previousCollectionItemsSource;
				_isInternalPositionUpdate = wasInternalPositionUpdate;
				// The first items may have arrived after Loop was enabled on an empty source.
				QueueLoopCentering();
			}
		}

		void QueueCollectionCurrentItemOverrideScroll(
			object currentItem,
			int position,
			int collectionChangeVersion)
		{
			StopCollectionCurrentItemOverrideRetryTimer();
			_collectionCurrentItemOverrideRetryCount = 0;
			QueueCollectionCurrentItemOverrideScrollCore(currentItem, position, collectionChangeVersion);
		}

		void QueueCollectionCurrentItemOverrideScrollCore(
			object currentItem,
			int position,
			int collectionChangeVersion)
		{
			_collectionCurrentItemOverridePosition = position;
			_collectionCurrentItemOverrideVersion = collectionChangeVersion;

			var nativeItems = ListViewBase?.Items;
			if (!ReferenceEquals(_collectionCurrentItemOverrideItems, nativeItems))
			{
				StopWaitingForCollectionCurrentItemOverride();
				_collectionCurrentItemOverrideItems = nativeItems;
				if (_collectionCurrentItemOverrideItems is not null)
				{
					_collectionCurrentItemOverrideItemsChanged ??= OnCollectionCurrentItemOverrideItemsChanged;
					_collectionCurrentItemOverrideProxy.Subscribe(
						_collectionCurrentItemOverrideItems,
						_collectionCurrentItemOverrideItemsChanged);
				}
			}

			var queueVersion = ++_collectionCurrentItemOverrideQueueVersion;
			var dispatcherQueue = ListViewBase?.DispatcherQueue;
			if (dispatcherQueue is null
				|| !dispatcherQueue.TryEnqueue(
					Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
					() => CompleteCollectionCurrentItemOverrideScroll(
						currentItem,
						position,
						collectionChangeVersion,
						queueVersion)))
			{
				CompleteCollectionCurrentItemOverrideScroll(
					currentItem,
					position,
					collectionChangeVersion,
					queueVersion);
			}
		}

		void CompleteCollectionCurrentItemOverrideScroll(
			object currentItem,
			int position,
			int collectionChangeVersion,
			int queueVersion)
		{
			if (queueVersion != _collectionCurrentItemOverrideQueueVersion
				|| collectionChangeVersion != _collectionChangeVersion
				|| !ReferenceEquals(_collectionCurrentItemOverride, currentItem))
			{
				return;
			}

			var itemsView = ((IElementHandler)this).VirtualView as CarouselView;
			if (itemsView is null
				|| !ReferenceEquals(itemsView.CurrentItem, currentItem)
				|| itemsView.Position != position)
			{
				ClearCollectionCurrentItemOverride();
				return;
			}

			if (position < 0
				|| ListViewBase is null
				|| position >= ItemCount
				|| GetItem(position) is not ItemTemplateContext itemTemplateContext
				|| !ReferenceEquals(itemTemplateContext.Item, currentItem)
				|| position >= ListViewBase.Items.Count
				|| !ReferenceEquals(ListViewBase.Items[position], itemTemplateContext))
			{
				ScheduleCollectionCurrentItemOverrideRetry();
				return;
			}

			if (ListViewBase.ItemsPanelRoot is not ItemsStackPanel itemsPanel
				|| !IsCollectionCurrentItemOverrideVisible(itemsView, position, itemsPanel))
			{
				var useLoopCenter = itemsView.Loop && _loopableCollectionView is not null;
				var previousCenterMode = useLoopCenter && _loopableCollectionView.CenterMode;
				try
				{
					if (useLoopCenter)
						_loopableCollectionView.CenterMode = true;

					ListViewBase.ScrollIntoView(itemTemplateContext, ScrollIntoViewAlignment.Leading);
					ListViewBase.UpdateLayout();
				}
				finally
				{
					if (useLoopCenter)
						_loopableCollectionView.CenterMode = previousCenterMode;
				}

				ScheduleCollectionCurrentItemOverrideRetry();
				return;
			}

			ClearCollectionCurrentItemOverride();

			// After a collection change the panel can still be correcting estimated item positions, so this
			// centered ScrollTo can land between items. Until the item is centered, keep that landing from
			// being reconciled as a native scroll that selects another item.
			if (ShouldCenterCarouselItem()
				&& (!TryGetClosestVisibleItem(position, out _, out _, out _, out var distance)
					|| distance > CenteringTolerance))
			{
				_collectionScrollTargetItem = currentItem;
				_collectionScrollTargetPosition = position;
				_collectionScrollTargetAttempts = 0;
			}

			_centerLoopedCollectionCurrentItemOverride = itemsView.Loop;
			try
			{
				itemsView.ScrollTo(position, position: ScrollToPosition.Center, animate: false);
			}
			finally
			{
				_centerLoopedCollectionCurrentItemOverride = false;
			}
		}

		bool IsCollectionCurrentItemOverrideVisible(
			CarouselView itemsView,
			int position,
			ItemsStackPanel itemsPanel)
		{
			var firstVisibleIndex = itemsPanel.FirstVisibleIndex;
			var lastVisibleIndex = itemsPanel.LastVisibleIndex;
			if (firstVisibleIndex < 0 || lastVisibleIndex < firstVisibleIndex)
				return false;

			if (!itemsView.Loop || _loopableCollectionView?.RealCount is not int realCount || realCount <= 0)
				return position >= firstVisibleIndex && position <= lastVisibleIndex;

			for (int index = firstVisibleIndex; index <= lastVisibleIndex; index++)
			{
				if (index % realCount == position)
					return true;
			}

			return false;
		}

		void ScheduleCollectionCurrentItemOverrideRetry()
		{
			if (_collectionCurrentItemOverrideRetryCount >= MaxCollectionCurrentItemOverrideRetries)
			{
				ClearCollectionCurrentItemOverride();
				return;
			}

			var dispatcherQueue = ListViewBase?.DispatcherQueue;
			if (dispatcherQueue is null)
			{
				ClearCollectionCurrentItemOverride();
				return;
			}

			_collectionCurrentItemOverrideRetryCount++;
			if (_collectionCurrentItemOverrideRetryTimer is null)
			{
				_collectionCurrentItemOverrideRetryTimer = dispatcherQueue.CreateTimer();
				_collectionCurrentItemOverrideRetryTimer.Interval = TimeSpan.FromMilliseconds(50);
				_collectionCurrentItemOverrideRetryTimer.IsRepeating = false;
				_collectionCurrentItemOverrideRetryTimer.Tick += OnCollectionCurrentItemOverrideRetryTimerTick;
			}
			else
			{
				_collectionCurrentItemOverrideRetryTimer.Stop();
			}

			_collectionCurrentItemOverrideRetryTimer.Start();
		}

		void OnCollectionCurrentItemOverrideRetryTimerTick(
			global::Microsoft.UI.Dispatching.DispatcherQueueTimer sender,
			object args)
		{
			StopCollectionCurrentItemOverrideRetryTimer();
			if (_collectionCurrentItemOverride is not null)
			{
				QueueCollectionCurrentItemOverrideScrollCore(
					_collectionCurrentItemOverride,
					_collectionCurrentItemOverridePosition,
					_collectionCurrentItemOverrideVersion);
			}
		}

		void StopCollectionCurrentItemOverrideRetryTimer()
		{
			if (_collectionCurrentItemOverrideRetryTimer is null)
				return;

			_collectionCurrentItemOverrideRetryTimer.Stop();
		}

		void DisposeCollectionCurrentItemOverrideRetryTimer()
		{
			if (_collectionCurrentItemOverrideRetryTimer is null)
				return;

			_collectionCurrentItemOverrideRetryTimer.Stop();
			_collectionCurrentItemOverrideRetryTimer.Tick -= OnCollectionCurrentItemOverrideRetryTimerTick;
			_collectionCurrentItemOverrideRetryTimer = null;
		}

		void OnCollectionCurrentItemOverrideItemsChanged(
			global::Windows.Foundation.Collections.IObservableVector<object> sender,
			global::Windows.Foundation.Collections.IVectorChangedEventArgs args)
		{
			if (ReferenceEquals(sender, _collectionCurrentItemOverrideItems)
				&& _collectionCurrentItemOverride is not null)
			{
				QueueCollectionCurrentItemOverrideScrollCore(
					_collectionCurrentItemOverride,
					_collectionCurrentItemOverridePosition,
					_collectionCurrentItemOverrideVersion);
			}
		}

		void ClearCollectionCurrentItemOverride()
		{
			_collectionCurrentItemOverride = null;
			_collectionCurrentItemOverridePosition = -1;
			_collectionCurrentItemOverrideVersion = -1;
			_collectionCurrentItemOverrideQueueVersion++;
			_collectionCurrentItemOverrideRetryCount = 0;
			StopWaitingForCollectionCurrentItemOverride();
		}

		void StopWaitingForCollectionCurrentItemOverride()
		{
			StopCollectionCurrentItemOverrideRetryTimer();
			if (_collectionCurrentItemOverrideItems is not null)
			{
				_collectionCurrentItemOverrideProxy.Unsubscribe();
				_collectionCurrentItemOverrideItems = null;
			}
		}

		void OnListViewSizeChanged(object sender, SizeChangedEventArgs e) => Resize(e.NewSize);

		void OnScrollViewSizeChanged(object sender, SizeChangedEventArgs e)
		{
			//If there's a scroll viewer, it's enough to resize based on its size changed event, so we can avoid two event handlers doing the same
			ListViewBase.SizeChanged -= OnListViewSizeChanged;
			Resize(e.NewSize);
		}

		void Resize(Size newSize)
		{
			if (newSize != _currentSize && newSize.Width > 0 && newSize.Height > 0)
			{
				_currentSize = newSize;

				if (_isCarouselViewReady)
				{
					InvalidateItemSize();
					return;
				}

				InitialSetup();
				if (((IElementHandler)this).VirtualView is not CarouselView carousel)
					return;

				_isCarouselViewReady = true;
				// The initial CurrentItemChanged callback can change Loop after the source is built.
				if (_loopableCollectionView is { } source && source.IsLoopingEnabled != carousel.Loop)
					UpdateLoop();
			}
		}

		void InitialSetup()
		{
			UpdateItemsSource();
			UpdateSnapPointsType();
			UpdateSnapPointsAlignment();
			UpdateInitialPosition();
		}

		void InvalidateItemSize()
		{
			var itemHeight = GetItemHeight();
			var itemWidth = GetItemWidth();

			foreach (var item in ListViewBase.GetChildren<ItemContentControl>())
			{
				item.ItemHeight = itemHeight;
				item.ItemWidth = itemWidth;
			}
		}

		WStyle GetItemContainerStyle(bool isHorizontalLayout)
		{
			var h = CarouselItemsLayout?.ItemSpacing > 0 ? (CarouselItemsLayout.ItemSpacing) / 2 : 0;
			var padding = isHorizontalLayout ? WinUIHelpers.CreateThickness(h, 0, h, 0) : WinUIHelpers.CreateThickness(0, h, 0, h);

			var style = new WStyle(typeof(ListViewItem));
			style.Setters.Add(new WSetter(Control.PaddingProperty, padding));
			return style;
		}

		sealed class WeakVectorChangedProxy : WeakEventProxy<
			global::Windows.Foundation.Collections.IObservableVector<object>,
			global::Windows.Foundation.Collections.VectorChangedEventHandler<object>>
		{
			void OnVectorChanged(
				global::Windows.Foundation.Collections.IObservableVector<object> sender,
				global::Windows.Foundation.Collections.IVectorChangedEventArgs args)
			{
				if (TryGetHandler(out var handler))
					handler(sender, args);
				else
					Unsubscribe();
			}

			public override void Subscribe(
				global::Windows.Foundation.Collections.IObservableVector<object> source,
				global::Windows.Foundation.Collections.VectorChangedEventHandler<object> handler)
			{
				if (TryGetSource(out var previousSource))
					previousSource.VectorChanged -= OnVectorChanged;

				source.VectorChanged += OnVectorChanged;
				base.Subscribe(source, handler);
			}

			public override void Unsubscribe()
			{
				if (TryGetSource(out var source))
					source.VectorChanged -= OnVectorChanged;

				base.Unsubscribe();
			}
		}
	}
}
