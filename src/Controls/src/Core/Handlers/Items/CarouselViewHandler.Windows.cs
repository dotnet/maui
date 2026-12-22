#nullable disable
using System;
using System.Collections;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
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
		const int MaxStartupAlignmentAttempts = 4;

		LoopableCollectionView _loopableCollectionView;
		ScrollViewer _scrollViewer;
		bool _loopScrollBarsHidden;
		Microsoft.UI.Composition.InsetClip _loopViewportClip;
		Size _currentSize;
		bool _isCarouselViewReady;
		(CollectionViewSource Source, int Position, object Item, object Target, int? TargetIndex)? _initialVerticalLoopCenteredRedirect;
		bool _initialVerticalLoopScrollPending;
		bool _replacingStartupLoopSource;
		ScrollToRequestEventArgs _nonLoopStartupScrollRequest;
		bool _nonLoopStartupScrollQueued;
		int _nonLoopStartupScrollVersion;
		bool _initialVerticalLoopScrollAnimated;
		ScrollToRequestEventArgs _deferredInitialVerticalLoopScroll;
		int _initialVerticalLoopIndex = -1;
		bool _initialVerticalLoopScrollSettled;
		bool _initialVerticalLoopLayoutQueued;
		int _initialVerticalLoopAlignmentAttempts;
		(double? Offset, WSnapPointsType SnapPointsType)? _initialVerticalLoopCorrection;
		ScrollToPosition? _initialVerticalLoopExplicitAlignment;
		ItemsViewScrolledEventArgs _initialVerticalLoopScrollEvent;
		ScrollToRequestEventArgs _initialVerticalLoopScrollRequest;
		(CollectionViewSource Source, int Position, object Item) _initialVerticalLoopRequestSelection;
		(object Item, int Index) _lastInitialVerticalLoopRequest;
		object _initialVerticalLoopItemRedirect;
		bool _isSettingUnanimatedInitialCurrentItem;
		(int Index, int ExpectedPosition, object OriginalItem)? _initialVerticalLoopReplacementSelection;
		bool _isInternalPositionUpdate;
		bool _isPositionUpdateFromCollection;
		int _positionUpdateFromScroll = -1;
		bool _hasCurrentItemUpdateFromScroll;
		object _currentItemUpdateFromScroll;
		bool _hasInternalCurrentItemUpdate;
		object _internalCurrentItemUpdate;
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
		bool _isCollectionChanged;
		bool _isCollectionChangeScrollPending;
		int _collectionChangeVersion;
		NotifyCollectionChangedEventHandler _collectionChanged;
		bool _isPointerPressed;
		bool _reconcileSupersedingScroll;
		global::Microsoft.UI.Xaml.Input.PointerEventHandler _scrollViewerPointerPressed;
		global::Microsoft.UI.Xaml.Input.PointerEventHandler _scrollViewerPointerReleased;
		global::Microsoft.UI.Xaml.Input.PointerEventHandler _scrollViewerPointerWheelChanged;
		EventHandler<ScrollViewerViewChangingEventArgs> _scrollViewerViewChanging;
		EventHandler<ScrollViewerViewChangedEventArgs> _scrollViewerViewChanged;
		SizeChangedEventHandler _scrollViewerSizeChanged;
		int _scrollViewerSubscriptionVersion;
		readonly WeakNotifyCollectionChangedProxy _proxy = new();

		~CarouselViewHandler()
		{
			_proxy.Unsubscribe();
		}

		protected override IItemsLayout Layout { get; }

		LinearItemsLayout CarouselItemsLayout => ItemsView?.ItemsLayout;
		private protected override bool IsInitialScrollTargetPending =>
			_initialVerticalLoopScrollPending || _replacingStartupLoopSource || _nonLoopStartupScrollRequest is not null
			|| (!InitialPositionSet && ((IElementHandler)this).VirtualView is CarouselView
			{
				Loop: true,
				ItemsLayout.Orientation: ItemsLayoutOrientation.Vertical
			});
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
				platformView.LayoutUpdated -= OnInitialVerticalLoopLayoutUpdated;
				_proxy.Unsubscribe();
			}

			DetachScrollViewer();

			ResetScrollState(platformView);
			base.DisconnectHandler(platformView);
		}

		void ResetScrollState(ListViewBase platformView)
		{
			_loopableCollectionView?.CleanUp();
			_loopableCollectionView = null;
			_currentSize = default;
			_isCarouselViewReady = false;
			_initialVerticalLoopScrollPending = false;
			CancelNonLoopStartupScroll(platformView);
			_initialVerticalLoopIndex = -1;
			_initialVerticalLoopScrollSettled = false;
			_initialVerticalLoopLayoutQueued = false;
			_initialVerticalLoopAlignmentAttempts = 0;
			_initialVerticalLoopExplicitAlignment = null;
			_deferredInitialVerticalLoopScroll = null;
			_lastInitialVerticalLoopRequest = default;
			_initialVerticalLoopItemRedirect = null;
			_initialVerticalLoopReplacementSelection = null;
			_initialVerticalLoopCenteredRedirect = null;
			InitialPositionSet = false;
			_positionUpdateFromScroll = -1;
			_isPositionUpdateFromCollection = false;
			_hasCurrentItemUpdateFromScroll = false;
			_currentItemUpdateFromScroll = null;
			_hasInternalCurrentItemUpdate = false;
			_internalCurrentItemUpdate = null;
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
			_reconcileSupersedingScroll = false;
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
			var itemTemplate = ItemsView?.ItemTemplate;

			if (itemTemplate == null)
				return;

			CancelNonLoopStartupScroll();
			if (_initialVerticalLoopScrollPending && CollectionViewSource is not null && ListViewBase is { } list)
			{
				var itemsView = ItemsView;
				if (_initialVerticalLoopReplacementSelection is null)
				{
					var position = GetInitialVerticalLoopSelectedPosition(itemsView, out _);
					if (position < 0)
						position = itemsView.Position;
					if (IsValidPosition(position))
						_initialVerticalLoopReplacementSelection = (position, itemsView.Position, itemsView.CurrentItem);
				}

				RetargetInitialVerticalLoopScroll();

				// Keep WinUI from reading the old repeating projection while its backing view is cleared.
				var wasReplacing = _replacingStartupLoopSource;
				_replacingStartupLoopSource = true;
				try
				{
					_loopableCollectionView?.CleanUp();
					list.ItemsSource = null;
					if (ReferenceEquals(((IElementHandler)this).VirtualView, itemsView)
						&& ReferenceEquals(((IElementHandler)this).PlatformView, list))
						base.UpdateItemsSource();
				}
				finally
				{
					_replacingStartupLoopSource = wasReplacing;
				}
			}
			else
				base.UpdateItemsSource();

			if (!InitialPositionSet && _initialVerticalLoopScrollPending
				&& _initialVerticalLoopCenteredRedirect is { } redirect
				&& CollectionViewSource is { } source && !ReferenceEquals(redirect.Source, source)
				&& GetItemPositionInCarousel(redirect.Target) >= 0)
			{
				// The first layout rebuilds the source even when the redirected item is unchanged.
				_initialVerticalLoopCenteredRedirect = (source, redirect.Position, redirect.Item, redirect.Target, redirect.TargetIndex);
			}

			if (_isCarouselViewReady && !InitialPositionSet && _initialVerticalLoopScrollPending)
			{
				UpdateInitialPosition();
			}
			else if (_isCarouselViewReady && !InitialPositionSet
				&& ((IElementHandler)this).VirtualView is CarouselView { Loop: true } carousel
				&& carousel.ItemsLayout.Orientation == ItemsLayoutOrientation.Vertical)
			{
				if (carousel.CurrentItem is not null)
					UpdateCurrentItem();
				else if (_loopableCollectionView?.RealCount > 0)
				{
					// A binding can supply CurrentItem separately after setting the source.
					ListViewBase.DispatcherQueue.TryEnqueue(
						Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, StartVerticalLoopAfterSourceUpdate);
				}
			}
		}

		void StartVerticalLoopAfterSourceUpdate()
		{
			if (_isCarouselViewReady && !InitialPositionSet && _loopableCollectionView?.RealCount > 0
				&& ((IElementHandler)this).VirtualView is CarouselView
				{
					Loop: true,
					ItemsLayout.Orientation: ItemsLayoutOrientation.Vertical
				})
				UpdateInitialPosition();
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
			if (CarouselItemsLayout?.Orientation == ItemsLayoutOrientation.Vertical)
			{
				UpdateSnapPointsType();
				UpdateSnapPointsAlignment();
			}
			UpdateLoopViewportClip(_loopableCollectionView?.IsLoopingEnabled == true);
			// WinRT's sender wrapper need not be the same object as the subscribed viewer.
			var subscriptionVersion = ++_scrollViewerSubscriptionVersion;
			_initialVerticalLoopLayoutQueued = false;
			_scrollViewerViewChanging = (_, e) =>
			{
				if (subscriptionVersion == _scrollViewerSubscriptionVersion)
					OnScrollViewChanging(scrollViewer, e);
			};
			_scrollViewerViewChanged = (_, e) =>
			{
				if (subscriptionVersion == _scrollViewerSubscriptionVersion)
					OnScrollViewChanged(scrollViewer, e);
			};
			_scrollViewerSizeChanged = (_, e) =>
			{
				if (subscriptionVersion == _scrollViewerSubscriptionVersion)
					OnScrollViewSizeChanged(scrollViewer, e);
			};
			_scrollViewerPointerPressed = (_, e) =>
			{
				if (subscriptionVersion == _scrollViewerSubscriptionVersion)
					OnScrollViewerPointerPressed(scrollViewer, e);
			};
			_scrollViewerPointerReleased = (_, e) =>
			{
				if (subscriptionVersion == _scrollViewerSubscriptionVersion)
					OnScrollViewerPointerReleased(scrollViewer, e);
			};
			_scrollViewerPointerWheelChanged = (_, e) =>
			{
				if (subscriptionVersion == _scrollViewerSubscriptionVersion)
					OnScrollViewerPointerWheelChanged(scrollViewer, e);
			};
			_scrollViewer.ViewChanging += _scrollViewerViewChanging;
			_scrollViewer.ViewChanged += _scrollViewerViewChanged;
			_scrollViewer.SizeChanged += _scrollViewerSizeChanged;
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

			if (InitialPositionSet && _initialVerticalLoopScrollPending)
				OnInitialVerticalLoopLayoutUpdated(null, null);
		}

		void DetachScrollViewer()
		{
			if (_scrollViewer is null)
				return;

			_scrollViewerSubscriptionVersion++;
			_initialVerticalLoopLayoutQueued = false;
			_scrollViewer.ViewChanging -= _scrollViewerViewChanging;
			_scrollViewer.ViewChanged -= _scrollViewerViewChanged;
			_scrollViewer.SizeChanged -= _scrollViewerSizeChanged;
			_scrollViewer.RemoveHandler(UIElement.PointerPressedEvent, _scrollViewerPointerPressed);
			_scrollViewer.RemoveHandler(UIElement.PointerReleasedEvent, _scrollViewerPointerReleased);
			_scrollViewer.RemoveHandler(UIElement.PointerCanceledEvent, _scrollViewerPointerReleased);
			_scrollViewer.RemoveHandler(UIElement.PointerCaptureLostEvent, _scrollViewerPointerReleased);
			_scrollViewer.RemoveHandler(UIElement.PointerWheelChangedEvent, _scrollViewerPointerWheelChanged);
			RestoreInitialVerticalLoopSnapPoints();
			RestoreLoopScrollBars();
			_scrollViewerViewChanging = null;
			_scrollViewerViewChanged = null;
			_scrollViewerSizeChanged = null;
			_scrollViewerPointerPressed = null;
			_scrollViewerPointerReleased = null;
			_scrollViewerPointerWheelChanged = null;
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
			RetargetInitialVerticalLoopScroll();
			_loopableCollectionView?.CleanUp();
			_loopableCollectionView = new LoopableCollectionView(base.GetCollectionView(collectionViewSource));

			if (Element is CarouselView cv && cv.Loop)
			{
				_loopableCollectionView.IsLoopingEnabled = true;
				_loopableCollectionView.CenterMode = CarouselItemsLayout.Orientation == ItemsLayoutOrientation.Vertical;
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

		protected override async Task ScrollTo(ScrollToRequestEventArgs args)
		{
			if (((IElementHandler)this).VirtualView is not CarouselView itemsView)
				return;

			if (ReferenceEquals(args, _initialVerticalLoopScrollRequest))
			{
				// Keep selection notifications in the handler's turn in the request event.
				if (args.IsAnimated && !_isInternalPositionUpdate && _initialVerticalLoopCenteredRedirect is null
					&& IsInitialVerticalLoopSelectionActive(itemsView))
					PublishAnimatedInitialVerticalLoopPosition(itemsView, args.Index);
				return;
			}

			if (!_initialVerticalLoopScrollPending && !InitialPositionSet && _isCarouselViewReady && itemsView.Loop
				&& CarouselItemsLayout?.Orientation == ItemsLayoutOrientation.Vertical
				&& CollectionViewSource is not null && IsValidStartupScrollRequest(args))
			{
				// A source that arrived after the first layout has queued startup but has no native target yet.
				_deferredInitialVerticalLoopScroll = args;
				if (args.IsAnimated && args.Mode == ScrollToMode.Position)
					SetCarouselViewPosition(args.Index);
				return;
			}

			if (_nonLoopStartupScrollRequest is not null && !ReferenceEquals(args, _nonLoopStartupScrollRequest)
				&& CollectionViewSource is not null && IsValidStartupScrollRequest(args))
				CancelNonLoopStartupScroll();

			if (_collectionScrollTargetItem is not null
				&& (args.Mode != ScrollToMode.Position || args.Index != _collectionScrollTargetPosition))
			{
				ClearCollectionScrollTarget();
			}

			if (_initialVerticalLoopScrollPending && !itemsView.Loop
				&& CollectionViewSource is not null && IsValidStartupScrollRequest(args))
			{
				// Leave the repeating projection attached until the current notification returns.
				_deferredInitialVerticalLoopScroll = args;
				return;
			}

			if (_initialVerticalLoopScrollPending && _initialVerticalLoopScrollRequest is not null
				&& itemsView.Loop && !args.IsAnimated && args.ScrollToPosition == ScrollToPosition.Center
				&& (args.Mode != ScrollToMode.Position || IsValidPosition(args.Index))
				&& CollectionViewSource is { } source && FindBoundItem(args) is ItemTemplateContext context)
			{
				// Let the layout callback realize the requested middle copy before trying to center it.
				_deferredInitialVerticalLoopScroll = null;
				_initialVerticalLoopCenteredRedirect = (source, itemsView.Position, itemsView.CurrentItem, context.Item,
					args.Mode == ScrollToMode.Position ? args.Index : null);
				_initialVerticalLoopScrollAnimated = false;
				return;
			}

			var deferNativeScroll = false;
			if (_initialVerticalLoopScrollPending && CollectionViewSource is not null
				&& IsValidStartupScrollRequest(args))
			{
				if (_initialVerticalLoopIndex < 0
					|| (!args.IsAnimated && args.ScrollToPosition != ScrollToPosition.MakeVisible))
				{
					// Resolve against the sized source, not the template contexts from attachment.
					_deferredInitialVerticalLoopScroll = args;
					_initialVerticalLoopCenteredRedirect = null;
					deferNativeScroll = true;
					if (!args.IsAnimated)
					{
						RetargetInitialVerticalLoopScroll();
						return;
					}
				}
				else
				{
					// Requests made by a startup observer take over from native loop initialization.
					InitialPositionSet = true;
					CancelInitialVerticalLoopScroll();
				}
			}

			// Requests that leave startup in charge must not invalidate its queued settlement.
			if (!_initialVerticalLoopScrollPending)
			{
				_reconcileSupersedingScroll = false;
				_centerRequestVersion++;
			}

			var loopableCollectionView = _centerLoopedCollectionCurrentItemOverride
				? _loopableCollectionView
				: null;
			var previousCenterMode = loopableCollectionView?.CenterMode ?? false;

			try
			{
				if (args.IsAnimated && args.Mode == ScrollToMode.Position)
				{
					_gotoPosition = args.Index;

					// Commit position before animation so PreviousPosition/PreviousItem are correct immediately.
					SetCarouselViewPosition(_gotoPosition);
					if (!ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
						return;
				}

				if (deferNativeScroll)
					return;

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
			}
			finally
			{
				// Conditional reset guards against a concurrent ScrollTo replacing the target.
				if (_gotoPosition == args.Index)
					_gotoPosition = -1;
			}
		}

		bool IsValidStartupScrollRequest(ScrollToRequestEventArgs args) =>
			args.Mode == ScrollToMode.Position
				? IsValidPosition(args.Index)
				: ItemsView.ItemTemplate is not null && FindBoundItem(args) is not null;

		public static void MapPosition(CarouselViewHandler handler, CarouselView carouselView)
		{
			// Startup owns the native scroll, but application code can change its target.
			if ((handler.InitialPositionSet || handler._initialVerticalLoopScrollPending
					|| handler._deferredInitialVerticalLoopScroll is not null)
				&& !(handler._initialVerticalLoopScrollPending && handler._isInternalPositionUpdate))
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

		internal Func<ScrollViewer, global::Microsoft.UI.Xaml.Input.PointerRoutedEventArgs, (int Delta, bool IsHorizontal)> ScrollViewerWheelInputProvider { get; set; }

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
			var itemsView = ItemsView;
			var originalSource = itemsView.ItemsSource;
			var request = _nonLoopStartupScrollRequest;
			ListViewBase.Padding = WinUIHelpers.CreateThickness(itemsView.PeekAreaInsets.Left, itemsView.PeekAreaInsets.Top, itemsView.PeekAreaInsets.Right, itemsView.PeekAreaInsets.Bottom);
			UpdateItemsSource();
			if (request is not null && _nonLoopStartupScrollRequest is null
				&& ReferenceEquals(((IElementHandler)this).VirtualView, itemsView)
				&& ReferenceEquals(itemsView.ItemsSource, originalSource)
				&& CollectionViewSource is not null && IsValidStartupScrollRequest(request))
				QueueNonLoopStartupScroll(request);
		}

		void UpdateLoop()
		{
			UpdateScrollBarVisibilityForLoop();
			UpdateItemsSource();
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
				ItemsView.Position = position;
		}

		void SetCarouselViewCurrentItem(int carouselPosition, bool isInternalUpdate = false)
		{
			if (!IsValidPosition(carouselPosition))
				return;

			if (!(GetItemAtPosition(carouselPosition) is ItemTemplateContext itemTemplateContext))
				throw new InvalidOperationException("Visible item not found");

			var item = itemTemplateContext.Item;
			var isPositionUpdateFromScroll = _positionUpdateFromScroll == carouselPosition;
			// A handler-assigned item retargets the active request without dispatching another one.
			var isInternalCurrentItemUpdate = isInternalUpdate || _isInternalPositionUpdate || _initialVerticalLoopScrollRequest is not null;
			var hadCurrentItemUpdateFromScroll = _hasCurrentItemUpdateFromScroll;
			var previousCurrentItemUpdateFromScroll = _currentItemUpdateFromScroll;
			var hadInternalCurrentItemUpdate = _hasInternalCurrentItemUpdate;
			var previousInternalCurrentItemUpdate = _internalCurrentItemUpdate;
			if (isPositionUpdateFromScroll)
			{
				_hasCurrentItemUpdateFromScroll = true;
				_currentItemUpdateFromScroll = item;
			}

			if (isInternalCurrentItemUpdate)
			{
				_hasInternalCurrentItemUpdate = true;
				_internalCurrentItemUpdate = item;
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

				if (isInternalCurrentItemUpdate)
				{
					_hasInternalCurrentItemUpdate = hadInternalCurrentItemUpdate;
					_internalCurrentItemUpdate = previousInternalCurrentItemUpdate;
				}
			}
		}

		int GetItemPositionInCarousel(object item)
		{
			var itemCount = _collectionItemsSource?.Count ?? ItemCount;
			for (int n = 0; n < itemCount; n++)
			{
				if (GetItemAtPosition(n) is ItemTemplateContext pair)
				{
					if (pair.Item == item)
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
			if (ListViewBase == null || InitialPositionSet || _initialVerticalLoopScrollRequest is not null
				|| _isSettingUnanimatedInitialCurrentItem
				|| (_initialVerticalLoopScrollPending && _isInternalPositionUpdate))
			{
				return;
			}

			if (ListViewBase.Items.Count > 0)
			{
				if (Element.Loop || _initialVerticalLoopScrollPending)
				{
					if (CarouselItemsLayout.Orientation == ItemsLayoutOrientation.Vertical || _initialVerticalLoopScrollPending)
					{
						var itemsView = ItemsView;
						var wasPending = _initialVerticalLoopScrollPending;
						if (!wasPending)
						{
							BeginInitialVerticalLoopScroll(itemsView);
							if (!IsInitialVerticalLoopSelectionActive(itemsView))
								return;
						}

						if (itemsView.Loop
							&& CollectionViewSource is not null
							&& _deferredInitialVerticalLoopScroll is null
							&& itemsView.CurrentItem is { } currentItem)
						{
							var itemRedirected = _initialVerticalLoopCenteredRedirect is null
								&& ReferenceEquals(currentItem, _initialVerticalLoopItemRedirect);
							if (itemRedirected || (wasPending && ReferenceEquals(currentItem, _lastInitialVerticalLoopRequest.Item)))
							{
								var index = GetItemPositionInCarousel(currentItem);
								if (IsValidPosition(index) && (itemRedirected || index == _lastInitialVerticalLoopRequest.Index))
								{
									// A subscriber added after attachment can observe or redirect the live selection.
									SendInitialVerticalLoopScrollRequest(itemsView, index);
								}
							}
						}

						if (!IsInitialVerticalLoopSelectionActive(itemsView))
							return;

						if (!itemsView.Loop)
						{
							FinishStartupWithoutLoop(itemsView);
							return;
						}

						InitialPositionSet = true;
						ListViewBase.LayoutUpdated -= OnInitialVerticalLoopLayoutUpdated;
						ListViewBase.LayoutUpdated += OnInitialVerticalLoopLayoutUpdated;
						OnInitialVerticalLoopLayoutUpdated(null, null);
						return;
					}

					var item = ItemsView.CurrentItem ?? ListViewBase.Items.FirstOrDefault();
					_loopableCollectionView.CenterMode = true;
					ListViewBase.ScrollIntoView(item);
					_loopableCollectionView.CenterMode = false;
				}

				if (ItemsView.CurrentItem != null)
					UpdateCurrentItem();
				else
					UpdatePosition();

				InitialPositionSet = true;
			}
		}

		void FinishStartupWithoutLoop(CarouselView itemsView, int? positionOverride = null)
		{
			var request = _deferredInitialVerticalLoopScroll;
			var selectedItem = itemsView.CurrentItem;
			var reconcileCurrentItem = positionOverride.HasValue;
			var position = positionOverride ?? GetInitialVerticalLoopSelectedPosition(itemsView, out selectedItem);
			if (position < 0 && _initialVerticalLoopReplacementSelection is { } selection
				&& ReferenceEquals(selectedItem, selection.OriginalItem)
				&& itemsView.Position == selection.ExpectedPosition)
			{
				position = selection.Index;
				reconcileCurrentItem = true;
			}

			CancelInitialVerticalLoopScroll();
			RebuildFiniteStartupSource();

			if (!ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
				return;

			InitialPositionSet = true;
			if (CollectionViewSource is null)
				return;

			if (request is not null && IsValidStartupScrollRequest(request))
			{
				QueueNonLoopStartupScroll(request);
				return;
			}

			if (ItemCount == 0)
				return;

			if (!IsValidPosition(position))
			{
				position = Math.Clamp(position < 0 ? itemsView.Position : position, 0, ItemCount - 1);
				reconcileCurrentItem = true;
			}

			// A scroll to an unchanged Position won't run its mapper.
			if (reconcileCurrentItem && position == itemsView.Position)
			{
				var source = CollectionViewSource;
				var requestVersion = _centerRequestVersion;
				var previousPositionUpdateFromScroll = _positionUpdateFromScroll;
				_positionUpdateFromScroll = position;
				try
				{
					SetCarouselViewCurrentItem(position);
				}
				finally
				{
					_positionUpdateFromScroll = previousPositionUpdateFromScroll;
				}

				if (!ReferenceEquals(((IElementHandler)this).VirtualView, itemsView)
					|| !ReferenceEquals(CollectionViewSource, source)
					|| _centerRequestVersion != requestVersion || itemsView.Position != position)
					return;
			}

			QueueNonLoopStartupScroll(new ScrollToRequestEventArgs(
				position, -1, ScrollToPosition.Center, itemsView.AnimateCurrentItemChanges));
		}

		void RebuildFiniteStartupSource()
		{
			// Windows doesn't map Loop changes, so replace the looping source before scrolling.
			if (_loopableCollectionView?.IsLoopingEnabled != true
				|| ((IElementHandler)this).PlatformView is not ListViewBase list
				|| ((IElementHandler)this).VirtualView is not CarouselView itemsView)
				return;

			_replacingStartupLoopSource = true;
			try
			{
				_loopableCollectionView.CleanUp();
				// Detach the repeating projection before its backing view is cleared.
				list.ItemsSource = null;
				if (ReferenceEquals(((IElementHandler)this).PlatformView, list)
					&& ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
					UpdateLoop();
			}
			finally
			{
				_replacingStartupLoopSource = false;
			}
		}

		void QueueNonLoopStartupScroll(ScrollToRequestEventArgs args)
		{
			CancelNonLoopStartupScroll();
			var list = ListViewBase;
			_nonLoopStartupScrollRequest = args;
			var version = _nonLoopStartupScrollVersion;

			// A ViewChanged observer can replace the source while WinUI is still committing the old view.
			list.LayoutUpdated += OnNonLoopStartupLayoutUpdated;
			list.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
				() =>
				{
					if (version == _nonLoopStartupScrollVersion)
						OnNonLoopStartupLayoutUpdated(null, null);
				});
		}

		void OnNonLoopStartupLayoutUpdated(object sender, object args)
		{
			if (_nonLoopStartupScrollQueued || _nonLoopStartupScrollRequest is not { } request
				|| ((IElementHandler)this).PlatformView is not ListViewBase { IsLoaded: true } list
				|| _scrollViewer?.ViewportHeight is not > 0
				|| list.ItemsPanelRoot is not ItemsStackPanel { FirstVisibleIndex: >= 0 } panel
				|| list.ContainerFromIndex(panel.FirstVisibleIndex) is not FrameworkElement { ActualHeight: > 0 })
				return;

			list.LayoutUpdated -= OnNonLoopStartupLayoutUpdated;
			_nonLoopStartupScrollQueued = true;
			var version = _nonLoopStartupScrollVersion;
			// A realized container can be reported from inside the layout pass that created it.
			// Scroll only after that pass has committed the new extent and anchor.
			if (!list.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
			{
				if (version == _nonLoopStartupScrollVersion)
					ScrollToNonLoopStartupTarget(request, version).FireAndForget(this);
			}))
			{
				CancelNonLoopStartupScroll(list);
			}
		}

		void CancelNonLoopStartupScroll(ListViewBase list = null)
		{
			if (_nonLoopStartupScrollRequest is null)
				return;

			_nonLoopStartupScrollRequest = null;
			_nonLoopStartupScrollQueued = false;
			_nonLoopStartupScrollVersion++;
			RestoreInitialVerticalLoopSnapPoints();
			list ??= ((IElementHandler)this).PlatformView as ListViewBase;
			if (list is not null)
				list.LayoutUpdated -= OnNonLoopStartupLayoutUpdated;
		}

		async Task ScrollToNonLoopStartupTarget(ScrollToRequestEventArgs args, int version)
		{
			try
			{
				if (CollectionViewSource is not null && !args.IsAnimated && args.ScrollToPosition != ScrollToPosition.MakeVisible
					&& _scrollViewer is { } viewer
					&& FindBoundItem(args) is ItemTemplateContext item
					&& _loopableCollectionView is { IsLoopingEnabled: false } source)
				{
					var index = source.IndexOf(item);
					SuppressInitialVerticalLoopSnapPoints();
					if (ListViewBase.ItemsPanelRoot is ItemsStackPanel panel
						&& TryGetVerticalStartupOffset(panel, index, args.ScrollToPosition, out var offset))
					{
						await ScrollHelpers.JumpToOffsetAsync(viewer, viewer.HorizontalOffset, offset);
						if (version != _nonLoopStartupScrollVersion || !ReferenceEquals(_scrollViewer, viewer))
							return;
						if (Math.Abs(viewer.VerticalOffset - offset) <= CenteringTolerance)
						{
							SetPositionFromScroll(index);
							return;
						}
					}

					// Cached containers outside the viewport can still carry the repeating source's anchor.
					await ScrollHelpers.JumpToItemAsync(ListViewBase, item, args.ScrollToPosition, realizeBeforeAligning: true);
					return;
				}

				await ScrollTo(args);
			}
			finally
			{
				if (version == _nonLoopStartupScrollVersion)
					CancelNonLoopStartupScroll();
			}
		}

		bool TryGetVerticalStartupOffset(ItemsStackPanel panel, int index, ScrollToPosition alignment, out double offset)
		{
			offset = 0;
			if (index < 0 || _scrollViewer.Content is not UIElement content)
				return false;

			var anchorIndex = index;
			var anchor = ListViewBase.ContainerFromIndex(index) as FrameworkElement;
			if (index < panel.FirstVisibleIndex || index > panel.LastVisibleIndex || anchor is not { ActualHeight: > 0 })
			{
				if (panel.FirstVisibleIndex < 0 || panel.LastVisibleIndex < panel.FirstVisibleIndex)
					return false;

				// For fixed-size templates, extrapolate from the nearest realized slot rather than
				// the estimated loop extent. Let WinUI realize a distant loop target itself.
				anchorIndex = Math.Clamp(index, panel.FirstVisibleIndex, panel.LastVisibleIndex);
				var distance = Math.Abs(index - anchorIndex);
				var realCount = _loopableCollectionView.RealCount;
				if ((_loopableCollectionView.IsLoopingEnabled && distance > 2
						&& (anchorIndex < realCount || distance > realCount))
					|| ListViewBase.ContainerFromIndex(anchorIndex) is not FrameworkElement { ActualHeight: > 0 } visible
					|| Math.Abs(visible.ActualHeight - GetItemHeight()) > CenteringTolerance)
					return false;

				anchor = visible;
			}

			var leading = anchor.TransformToVisual(content).TransformPoint(new Point()).Y;
			if (index != anchorIndex)
				leading += (index - anchorIndex) * (anchor.ActualHeight + anchor.Margin.Top + anchor.Margin.Bottom);
			offset = GetVerticalStartupOffset(leading, anchor.ActualHeight, alignment);
			return true;
		}

		double GetVerticalStartupOffset(double leading, double height, ScrollToPosition alignment)
		{
			var remaining = _scrollViewer.ViewportHeight - height;
			var adjustment = alignment switch
			{
				ScrollToPosition.Center => remaining / 2,
				ScrollToPosition.End => remaining,
				_ => 0
			};
			return Math.Clamp(leading - adjustment, 0, _scrollViewer.ScrollableHeight);
		}

		void BeginInitialVerticalLoopScroll(CarouselView itemsView)
		{
			_initialVerticalLoopScrollPending = true;
			_initialVerticalLoopScrollAnimated = false;
			var wasInternalPositionUpdate = _isInternalPositionUpdate;
			if (itemsView.CurrentItem is null)
			{
				// Let each unanimated CurrentItem change notify observers as its setter is applied.
				var wasSettingUnanimatedInitialCurrentItem = _isSettingUnanimatedInitialCurrentItem;
				_isSettingUnanimatedInitialCurrentItem = !wasInternalPositionUpdate && !itemsView.AnimateCurrentItemChanges;
				_isInternalPositionUpdate = !_isSettingUnanimatedInitialCurrentItem;
				try
				{
					// The default item must not overwrite an explicit scroll queued before startup.
					SetCarouselViewCurrentItem(itemsView.Position, isInternalUpdate: _deferredInitialVerticalLoopScroll is not null);
				}
				finally
				{
					_isInternalPositionUpdate = wasInternalPositionUpdate;
					_isSettingUnanimatedInitialCurrentItem = wasSettingUnanimatedInitialCurrentItem;
				}
			}

			if (IsInitialVerticalLoopSelectionActive(itemsView) && !wasInternalPositionUpdate
				&& CollectionViewSource is not null && _gotoPosition == -1 && _deferredInitialVerticalLoopScroll is null
				&& itemsView.CurrentItem is { } currentItem)
			{
				var position = GetItemPositionInCarousel(currentItem);
				if (IsValidPosition(position)
					&& (!ReferenceEquals(currentItem, _lastInitialVerticalLoopRequest.Item) || position != _lastInitialVerticalLoopRequest.Index))
					SendInitialVerticalLoopScrollRequest(itemsView, position);
			}
		}

		bool IsInitialVerticalLoopSelectionActive(CarouselView itemsView) =>
			_initialVerticalLoopScrollPending && ReferenceEquals(((IElementHandler)this).VirtualView, itemsView)
				&& ((IElementHandler)this).PlatformView is ListViewBase;

		int GetInitialVerticalLoopSelectedPosition(CarouselView itemsView, out object item)
		{
			item = itemsView.CurrentItem;
			if (_initialVerticalLoopCenteredRedirect is { } redirect
				&& ReferenceEquals(redirect.Source, CollectionViewSource)
				&& redirect.Position == itemsView.Position && ReferenceEquals(redirect.Item, item))
			{
				item = redirect.Target;
				// The requested slot disambiguates duplicate items if it still holds the target.
				if (redirect.TargetIndex is int index && IsValidPosition(index)
					&& GetItemAtPosition(index) is ItemTemplateContext context && ReferenceEquals(context.Item, item))
					return index;
			}

			return CollectionViewSource is not null && item is not null ? GetItemPositionInCarousel(item) : -1;
		}

		void SendInitialVerticalLoopScrollRequest(CarouselView itemsView, int position)
		{
			// Notify app code now, but let startup own the native middle-copy scroll.
			var request = new ScrollToRequestEventArgs(position, -1, ScrollToPosition.Center, itemsView.AnimateCurrentItemChanges);
			_initialVerticalLoopScrollAnimated = request.IsAnimated && _initialVerticalLoopCenteredRedirect is null;
			var source = CollectionViewSource;
			var originalItem = itemsView.CurrentItem;
			var originalPosition = itemsView.Position;
			_lastInitialVerticalLoopRequest = (originalItem, position);
			_initialVerticalLoopItemRedirect = null;
			var previousRequest = _initialVerticalLoopScrollRequest;
			var previousSelection = _initialVerticalLoopRequestSelection;
			_initialVerticalLoopScrollRequest = request;
			_initialVerticalLoopRequestSelection = (source, originalPosition, originalItem);
			try
			{
				itemsView.SendScrollToRequested(request);
				if (IsInitialVerticalLoopSelectionActive(itemsView)
					&& !ReferenceEquals(CollectionViewSource, source)
					&& ReferenceEquals(itemsView.CurrentItem, originalItem)
					&& (itemsView.Position == originalPosition || itemsView.Position == position))
				{
					// Keep the captured index even if the animated request already published its position.
					var replacementIndex = _initialVerticalLoopReplacementSelection is { } selection
						&& (selection.ExpectedPosition == originalPosition || selection.ExpectedPosition == position)
						&& ReferenceEquals(selection.OriginalItem, originalItem)
						? selection.Index
						: position;
					_initialVerticalLoopReplacementSelection = (replacementIndex, itemsView.Position, originalItem);
				}
			}
			finally
			{
				_initialVerticalLoopScrollRequest = previousRequest;
				_initialVerticalLoopRequestSelection = previousSelection;
			}
		}

		void PublishAnimatedInitialVerticalLoopPosition(CarouselView itemsView, int requestedPosition)
		{
			var source = CollectionViewSource;
			if (source is null)
				return;

			var item = itemsView.CurrentItem;
			var position = GetItemPositionInCarousel(item);
			var original = _initialVerticalLoopRequestSelection;
			if (position < 0 && !ReferenceEquals(source, original.Source)
				&& ReferenceEquals(item, original.Item) && itemsView.Position == original.Position)
				position = requestedPosition;

			if (!IsValidPosition(position) || itemsView.Position == position)
				return;

			var collectionChangeVersion = _collectionChangeVersion;

			// Publish the explicit selection now, but leave native scrolling to the layout callback.
			var wasInternalPositionUpdate = _isInternalPositionUpdate;
			_isInternalPositionUpdate = true;
			try
			{
				SetCarouselViewPosition(position);
				if (!IsInitialVerticalLoopSelectionActive(itemsView))
					return;

				if (!InitialPositionSet && !ReferenceEquals(itemsView.CurrentItem, item))
				{
					// A CurrentItem change in PositionChanged could not run its mapper during this request.
					_initialVerticalLoopItemRedirect = itemsView.CurrentItem;
				}
				else if (ReferenceEquals(CollectionViewSource, source) && collectionChangeVersion == _collectionChangeVersion
					&& itemsView.Position != position && ReferenceEquals(itemsView.CurrentItem, item))
				{
					SetCarouselViewCurrentItem(itemsView.Position);
				}
			}
			finally
			{
				_isInternalPositionUpdate = wasInternalPositionUpdate;
			}
		}

		void CancelInitialVerticalLoopScroll()
		{
			_initialVerticalLoopScrollPending = false;
			_initialVerticalLoopIndex = -1;
			_initialVerticalLoopScrollSettled = false;
			_initialVerticalLoopAlignmentAttempts = 0;
			_initialVerticalLoopExplicitAlignment = null;
			_deferredInitialVerticalLoopScroll = null;
			_lastInitialVerticalLoopRequest = default;
			_initialVerticalLoopItemRedirect = null;
			_initialVerticalLoopReplacementSelection = null;
			_initialVerticalLoopCenteredRedirect = null;
			if (ListViewBase is { } list)
				list.LayoutUpdated -= OnInitialVerticalLoopLayoutUpdated;
			RestoreInitialVerticalLoopSnapPoints();
		}

		void SuppressInitialVerticalLoopSnapPoints(double? offset = null)
		{
			var viewer = _scrollViewer;
			_initialVerticalLoopCorrection = (offset, _initialVerticalLoopCorrection?.SnapPointsType ?? viewer.VerticalSnapPointsType);
			viewer.VerticalSnapPointsType = WSnapPointsType.None;
		}

		void RestoreInitialVerticalLoopSnapPoints()
		{
			if (_initialVerticalLoopCorrection is not { } correction)
				return;

			_initialVerticalLoopCorrection = null;
			_scrollViewer.VerticalSnapPointsType = correction.SnapPointsType;
		}

		void RetargetInitialVerticalLoopScroll()
		{
			if (!_initialVerticalLoopScrollPending || _initialVerticalLoopIndex < 0)
				return;

			_initialVerticalLoopIndex = -1;
			_initialVerticalLoopScrollSettled = false;
			_initialVerticalLoopAlignmentAttempts = 0;
			_initialVerticalLoopExplicitAlignment = null;
			RestoreInitialVerticalLoopSnapPoints();
			OnInitialVerticalLoopLayoutUpdated(null, null);
		}

		void OnInitialVerticalLoopLayoutUpdated(object sender, object args)
		{
			if (!_initialVerticalLoopScrollPending || _initialVerticalLoopLayoutQueued || _scrollViewer is null
				|| ((IElementHandler)this).PlatformView is not ListViewBase list
				|| ((IElementHandler)this).VirtualView is not CarouselView itemsView
				|| (itemsView.Loop && _initialVerticalLoopIndex >= 0 && !_initialVerticalLoopScrollSettled
					&& itemsView.IsScrolling))
				return;

			// A native jump issued by LayoutUpdated can be overwritten by the same layout's anchor.
			var subscriptionVersion = _scrollViewerSubscriptionVersion;
			_initialVerticalLoopLayoutQueued = true;
			if (!list.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
			{
				if (subscriptionVersion != _scrollViewerSubscriptionVersion)
					return;

				_initialVerticalLoopLayoutQueued = false;
				if (ReferenceEquals(((IElementHandler)this).PlatformView, list)
					&& IsInitialVerticalLoopSelectionActive(itemsView))
					ApplyInitialVerticalLoopLayout();
			}))
				_initialVerticalLoopLayoutQueued = false;
		}

		void ApplyInitialVerticalLoopLayout()
		{
			if (!_initialVerticalLoopScrollPending || _isInternalPositionUpdate || _replacingStartupLoopSource
				|| ((IElementHandler)this).VirtualView is not CarouselView itemsView)
				return;

			if (!itemsView.Loop)
			{
				FinishStartupWithoutLoop(itemsView);
				return;
			}

			if (itemsView.ItemsLayout is not { } layout)
			{
				CancelInitialVerticalLoopScroll();
				return;
			}

			if (!InitialPositionSet
				|| CollectionViewSource is null || _collectionItemsSource is not null
				|| _loopableCollectionView?.RealCount is not > 0
				|| _scrollViewer?.ViewportHeight is not > 0
				|| ListViewBase?.IsLoaded != true
				|| ListViewBase.ItemsPanelRoot is not ItemsStackPanel panel
				|| panel.FirstVisibleIndex < 0
				|| ListViewBase.ContainerFromIndex(panel.FirstVisibleIndex) is not FrameworkElement { ActualHeight: > 0 })
				return;

			var position = -1;
			if (_initialVerticalLoopIndex < 0 && _deferredInitialVerticalLoopScroll is { } request)
			{
				var requestedPosition = request.Mode == ScrollToMode.Position
					? request.Index
					: FindBoundItem(request) is { } boundItem
						? _loopableCollectionView.IndexOf(boundItem) % _loopableCollectionView.RealCount
						: -1;
				if (IsValidPosition(requestedPosition))
				{
					if (request.IsAnimated || request.ScrollToPosition == ScrollToPosition.MakeVisible)
					{
						_loopableCollectionView.CenterMode = true;
						CancelInitialVerticalLoopScroll();
						ScrollTo(request).FireAndForget(this);
						return;
					}

					position = requestedPosition;
					_initialVerticalLoopExplicitAlignment = request.ScrollToPosition;
					_initialVerticalLoopScrollAnimated = false;
				}
				else
					_deferredInitialVerticalLoopScroll = null;
			}

			if (_initialVerticalLoopIndex >= 0)
			{
				if (_initialVerticalLoopScrollSettled || !itemsView.IsScrolling)
					AlignInitialVerticalLoopTarget(panel, layout);
				return;
			}

			if (position < 0)
			{
				position = GetInitialVerticalLoopSelectedPosition(itemsView, out var item);
				if (position < 0)
				{
					var currentPosition = itemsView.Position;
					position = _initialVerticalLoopReplacementSelection is { } selection
						&& currentPosition == selection.ExpectedPosition
						&& ReferenceEquals(item, selection.OriginalItem) && IsValidPosition(selection.Index)
						? selection.Index
						: currentPosition;
				}
			}
			if (!IsValidPosition(position))
			{
				// The selected index can disappear when the startup callback shrinks the source.
				position = Math.Clamp(position, 0, _loopableCollectionView.RealCount - 1);
			}

			// Keep the middle-copy lookup active for vertical loops so subsequent
			// WinUI layout anchoring cannot move the current item back to the first copy.
			_loopableCollectionView.CenterMode = true;
			UpdateSnapPointsType();
			UpdateSnapPointsAlignment();
			var target = GetItemAtPosition(position);
			_initialVerticalLoopIndex = _loopableCollectionView.IndexOf(target);
			AlignInitialVerticalLoopTarget(panel, layout);
		}

		void AlignInitialVerticalLoopTarget(ItemsStackPanel panel, LinearItemsLayout layout)
		{
			var index = _initialVerticalLoopIndex;
			if (index < 0 || index >= ListViewBase.Items.Count)
				return;

			var hasOffset = TryGetVerticalStartupOffset(panel, index, GetInitialVerticalLoopAlignment(layout), out var offset);
			var offsetMatches = hasOffset && Math.Abs(_scrollViewer.VerticalOffset - offset) <= CenteringTolerance;
			if (offsetMatches && panel.FirstVisibleIndex <= index && index <= panel.LastVisibleIndex
				&& ListViewBase.ContainerFromIndex(index) is FrameworkElement { ActualHeight: > 0 })
			{
				CompleteInitialVerticalLoopScroll();
				return;
			}

			if (_initialVerticalLoopAlignmentAttempts >= MaxStartupAlignmentAttempts)
			{
				// Don't leave the handler suppressing all native scroll events if WinUI never
				// realizes the requested copy. Reconcile with the viewport that actually settled.
				var itemsView = ItemsView;
				MauiContext?.CreateLogger<CarouselViewHandler>()?.LogWarning("WinUI could not align the initial CarouselView loop item.");
				CancelInitialVerticalLoopScroll();
				QueueNativeLoopScrollReconciliation(itemsView);
				return;
			}

			_initialVerticalLoopAlignmentAttempts++;
			_initialVerticalLoopScrollSettled = false;
			// WinUI's snap table is based on the estimated extent until the jump is realized.
			// Suppress it for both the jump and subsequent measured corrections.
			SuppressInitialVerticalLoopSnapPoints(hasOffset && !offsetMatches ? offset : null);
			if (hasOffset && !offsetMatches && _scrollViewer.ChangeView(null, offset, null, true))
				return;

			ListViewBase.ScrollIntoView(ListViewBase.Items[index], ScrollIntoViewAlignment.Leading);
		}

		ScrollToPosition GetInitialVerticalLoopAlignment(LinearItemsLayout layout) =>
			_initialVerticalLoopExplicitAlignment ?? (layout.SnapPointsType == SnapPointsType.None
				? ScrollToPosition.Center
				: layout.SnapPointsAlignment switch
				{
					SnapPointsAlignment.Center => ScrollToPosition.Center,
					SnapPointsAlignment.End => ScrollToPosition.End,
					_ => ScrollToPosition.Start,
				});

		void CompleteInitialVerticalLoopScroll(int? scrolledPosition = null)
		{
			var itemsView = ((IElementHandler)this).VirtualView as CarouselView;
			var source = CollectionViewSource;
			var targetIndex = _initialVerticalLoopIndex;
			if (_isInternalPositionUpdate || itemsView?.Loop != true || source is null
				|| _loopableCollectionView?.RealCount is not > 0
				|| targetIndex < 0
				|| _scrollViewer is null
				|| ListViewBase.ItemsPanelRoot is not ItemsStackPanel panel
				|| targetIndex < panel.FirstVisibleIndex || targetIndex > panel.LastVisibleIndex
				|| ListViewBase.ContainerFromIndex(targetIndex) is not FrameworkElement { ActualHeight: > 0 })
				return;

			var position = targetIndex % _loopableCollectionView.RealCount;
			if (scrolledPosition is int reportedPosition && reportedPosition != position)
				return;

			var expectedItem = itemsView.CurrentItem;
			var collectionChangeVersion = _collectionChangeVersion;

			// PositionChanged runs before the Position mapper. Preserve any selection
			// made by that callback before allowing a mapper to scroll again.
			var wasInternalPositionUpdate = _isInternalPositionUpdate;
			_isInternalPositionUpdate = true;
			try
			{
				SetPositionFromScroll(position);
				// A replacement source can change the selected item without changing Position.
				if (IsInitialVerticalLoopSelectionActive(itemsView)
					&& ReferenceEquals(CollectionViewSource, source)
					&& collectionChangeVersion == _collectionChangeVersion && targetIndex == _initialVerticalLoopIndex
					&& itemsView.Position == position && ReferenceEquals(itemsView.CurrentItem, expectedItem)
					&& GetItemAtPosition(position) is ItemTemplateContext { Item: var targetItem }
					&& !ReferenceEquals(expectedItem, targetItem))
				{
					expectedItem = targetItem;
					SetCarouselViewCurrentItem(position);
				}
			}
			finally
			{
				_isInternalPositionUpdate = wasInternalPositionUpdate;
			}
			if (!IsInitialVerticalLoopSelectionActive(itemsView))
				return;

			if (!itemsView.Loop)
			{
				// The Position mapper was suppressed while the startup selection was published.
				var positionOverride = ReferenceEquals(CollectionViewSource, source)
					&& collectionChangeVersion == _collectionChangeVersion
					&& ReferenceEquals(itemsView.CurrentItem, expectedItem)
					&& itemsView.Position != position && IsValidPosition(itemsView.Position)
					? itemsView.Position : (int?)null;
				if (scrolledPosition.HasValue)
				{
					if (positionOverride is int overrideIndex && _deferredInitialVerticalLoopScroll is null)
						_deferredInitialVerticalLoopScroll = new ScrollToRequestEventArgs(
							overrideIndex, -1, ScrollToPosition.Center, itemsView.AnimateCurrentItemChanges);
					OnInitialVerticalLoopLayoutUpdated(null, null);
				}
				else
					FinishStartupWithoutLoop(itemsView, positionOverride);
				return;
			}

			// Keep the layout callback registered when a mutation or replacement invalidates the target.
			if (!ReferenceEquals(CollectionViewSource, source)
				|| collectionChangeVersion != _collectionChangeVersion || targetIndex != _initialVerticalLoopIndex)
			{
				RetargetInitialVerticalLoopScroll();
				return;
			}

			var itemOverridden = !ReferenceEquals(itemsView.CurrentItem, expectedItem)
				&& GetItemPositionInCarousel(itemsView.CurrentItem) >= 0;
			var positionOverridden = itemsView.Position != position && IsValidPosition(itemsView.Position);
			// Publish before Scrolled, but let the layout pass finish aligning the viewport.
			if (scrolledPosition.HasValue && !itemOverridden && !positionOverridden)
				return;

			if (itemOverridden || positionOverridden)
			{
				// An override still needs the middle-copy layout path; ordinary
				// programmatic scrolling may start while the initial jump is settling.
				_deferredInitialVerticalLoopScroll = null;
				if (!itemOverridden)
					UpdatePosition();
				if (IsInitialVerticalLoopSelectionActive(itemsView))
					RetargetInitialVerticalLoopScroll();
				return;
			}

			// Startup already reconciled the latest collection against its middle copy.
			_isCollectionChanged = false;
			CancelInitialVerticalLoopScroll();
		}

		void UpdateCurrentItem()
		{
			if (_lastInitialVerticalLoopRequest.Item is not null
				&& ((IElementHandler)this).VirtualView is CarouselView { CurrentItem: null })
				_lastInitialVerticalLoopRequest = default;

			if (_initialVerticalLoopReplacementSelection is { } selection
				&& !ReferenceEquals(ItemsView?.CurrentItem, selection.OriginalItem))
				_initialVerticalLoopReplacementSelection = null;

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

			if (_hasInternalCurrentItemUpdate
				&& ReferenceEquals(_internalCurrentItemUpdate, ItemsView.CurrentItem))
			{
				return;
			}

			if (_isInternalPositionUpdate)
			{
				return;
			}

			var itemsView = ItemsView;
			var isBeforeInitialVerticalLoopLayout = !InitialPositionSet
				&& itemsView.Loop && CarouselItemsLayout?.Orientation == ItemsLayoutOrientation.Vertical;
			if (_initialVerticalLoopScrollPending)
				RetargetInitialVerticalLoopScroll();

			var currentItem = itemsView.CurrentItem;
			var currentItemPosition = GetItemPositionInCarousel(currentItem);

			if (!IsValidPosition(currentItemPosition))
			{
				return;
			}

			if (_gotoPosition != -1)
			{
				return;
			}

			if (isBeforeInitialVerticalLoopLayout)
			{
				if (_isCarouselViewReady && _initialVerticalLoopScrollRequest is null && !_isSettingUnanimatedInitialCurrentItem)
				{
					// The first layout had no items; the current source can now start in the middle copy.
					UpdateInitialPosition();
				}
				else
				{
					// Dispatch the managed request during mapping; first layout owns the native scroll.
					if (_initialVerticalLoopScrollPending)
					{
						if (ReferenceEquals(_lastInitialVerticalLoopRequest.Item, currentItem)
							&& _lastInitialVerticalLoopRequest.Index == currentItemPosition)
							return;

						_initialVerticalLoopCenteredRedirect = null;
						_deferredInitialVerticalLoopScroll = null;
						SendInitialVerticalLoopScrollRequest(itemsView, currentItemPosition);
					}
					else
						BeginInitialVerticalLoopScroll(itemsView);
					if (IsInitialVerticalLoopSelectionActive(itemsView) && _isCarouselViewReady)
						UpdateInitialPosition();
				}

				return;
			}

			if (_initialVerticalLoopScrollPending)
			{
				if (ReferenceEquals(_lastInitialVerticalLoopRequest.Item, currentItem)
					&& _lastInitialVerticalLoopRequest.Index == currentItemPosition)
					return;

				_initialVerticalLoopCenteredRedirect = null;
				_deferredInitialVerticalLoopScroll = null;
				SendInitialVerticalLoopScrollRequest(itemsView, currentItemPosition);
				return;
			}

			// Disable animation during collection changes to prevent cascading scroll events
			var animate = itemsView.AnimateCurrentItemChanges && !_isInternalPositionUpdate;
			itemsView.ScrollTo(currentItemPosition, position: ScrollToPosition.Center, animate: animate);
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

			if (!InitialPositionSet && !_initialVerticalLoopScrollPending && _deferredInitialVerticalLoopScroll is { } request)
			{
				// Publishing the queued index is not a redirect; a newer selection replaces the native target.
				if (request.Mode != ScrollToMode.Position || request.Index != carouselPosition)
					_deferredInitialVerticalLoopScroll = new ScrollToRequestEventArgs(
						carouselPosition, -1, ScrollToPosition.Center, ItemsView.AnimateCurrentItemChanges);
				return;
			}

			if (_initialVerticalLoopScrollPending && !_isInternalPositionUpdate && _positionUpdateFromScroll < 0)
			{
				_deferredInitialVerticalLoopScroll = null;
				_initialVerticalLoopCenteredRedirect = null;
			}

			SetCarouselViewCurrentItem(carouselPosition);
			RetargetInitialVerticalLoopScroll();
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
			{
				var snapPointsType = GetWindowsSnapPointsType(CarouselItemsLayout.SnapPointsType);
				if (_initialVerticalLoopCorrection is { } correction)
					_initialVerticalLoopCorrection = (correction.Offset, snapPointsType);
				else
					_scrollViewer.VerticalSnapPointsType = snapPointsType;
			}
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
				_loopScrollBarsHidden = true;
				_scrollViewer.HorizontalScrollBarVisibility = WScrollBarVisibility.Hidden;
				_scrollViewer.VerticalScrollBarVisibility = WScrollBarVisibility.Hidden;
			}
			else
				RestoreLoopScrollBars();
		}

		void RestoreLoopScrollBars()
		{
			if (!_loopScrollBarsHidden)
				return;

			_loopScrollBarsHidden = false;
			// Clearing the local override lets the ListView's current template-bound values win.
			_scrollViewer.ClearValue(ScrollViewer.HorizontalScrollBarVisibilityProperty);
			_scrollViewer.ClearValue(ScrollViewer.VerticalScrollBarVisibilityProperty);
		}

		private protected override void SendScrolled(CarouselView itemsView, ItemsViewScrolledEventArgs args)
		{
			if (!InitialPositionSet || !_initialVerticalLoopScrollPending || !_initialVerticalLoopScrollAnimated
				|| itemsView.Position == args.CenterItemIndex || CarouselItemsLayout?.SnapPointsType != SnapPointsType.None)
			{
				base.SendScrolled(itemsView, args);
				return;
			}

			// Publish the selection before app subscribers, including those attached before the handler.
			var previousScrollEvent = _initialVerticalLoopScrollEvent;
			_initialVerticalLoopScrollEvent = args;
			try
			{
				CompleteInitialVerticalLoopScroll(args.CenterItemIndex);
				if (ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
					base.SendScrolled(itemsView, args);
			}
			finally
			{
				_initialVerticalLoopScrollEvent = previousScrollEvent;
			}
		}

		void CarouselScrolled(object sender, ItemsViewScrolledEventArgs e)
		{
			// Ignore ViewChanged events fired before the initial position is established.
			if (!InitialPositionSet || _replacingStartupLoopSource || ReferenceEquals(e, _initialVerticalLoopScrollEvent))
			{
				return;
			}

			if (_initialVerticalLoopScrollPending)
			{
				// Noncentered layouts publish selection before the virtual OnScrolled.
				if (!_initialVerticalLoopScrollAnimated && !ShouldCenterCarouselItem())
					CompleteInitialVerticalLoopScroll(e.CenterItemIndex);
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
			if (physicalPosition == -1)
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
			if (_replacingStartupLoopSource || !ReferenceEquals(sender, _scrollViewer)
				|| ((IElementHandler)this).VirtualView is not CarouselView { ItemsSource: not null } itemsView)
				return;

			if (IsReplacingInitialVerticalLoopScroll(e)
				|| (_isPointerPressed && (!_initialVerticalLoopScrollPending || _initialVerticalLoopIndex < 0)))
				OnUserScrollStarting();

			if (_initialVerticalLoopScrollPending)
				_initialVerticalLoopScrollSettled = false;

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

			itemsView.SetIsDragging(true);
			if (ReferenceEquals(sender, _scrollViewer) && ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
				itemsView.IsScrolling = true;
		}

		bool IsReplacingInitialVerticalLoopScroll(ScrollViewerViewChangingEventArgs args)
		{
			// WinUI can move the anchor during its own jump. After a terminal event, a new
			// native scroll can displace the target even when no pointer is held.
			if (!_initialVerticalLoopScrollPending || _initialVerticalLoopIndex < 0
				|| CarouselItemsLayout is not { } layout
				|| (!_isPointerPressed && !_initialVerticalLoopScrollSettled)
				|| (_initialVerticalLoopCorrection?.Offset is double offset
					&& Math.Abs(args.FinalView.VerticalOffset - offset) <= CenteringTolerance)
				|| _scrollViewer.Content is not UIElement content
				|| ListViewBase.ContainerFromIndex(_initialVerticalLoopIndex) is not FrameworkElement { ActualHeight: > 0 } container)
				return false;

			var top = container.TransformToVisual(content).TransformPoint(new Point()).Y;
			var bottom = top + container.ActualHeight;
			var viewport = _scrollViewer.ViewportHeight;
			var currentOffset = _scrollViewer.VerticalOffset;
			var nextOffset = args.FinalView.VerticalOffset;
			if (top >= currentOffset + viewport || bottom <= currentOffset)
				return false;

			var snappedOffset = layout.SnapPointsType == SnapPointsType.None
				? top
				: layout.SnapPointsAlignment switch
				{
					SnapPointsAlignment.Center => top - (viewport - container.ActualHeight) / 2,
					SnapPointsAlignment.End => bottom - viewport,
					_ => top,
				};
			// Before the target is aligned, WinUI can move away as it corrects its layout anchor.
			if (!_isPointerPressed
				&& Math.Abs(currentOffset - top) > CenteringTolerance
				&& Math.Abs(currentOffset - snappedOffset) > CenteringTolerance
				&& Math.Abs(currentOffset - (top - (viewport - container.ActualHeight) / 2)) > CenteringTolerance)
				return false;

			if (top >= nextOffset + viewport - CenteringTolerance || bottom <= nextOffset + CenteringTolerance)
				return true;

			if (!_isPointerPressed || Math.Abs(currentOffset - nextOffset) <= CenteringTolerance)
				return false;

			// A drag can take over without moving the target entirely out of view.
			return Math.Abs(top - nextOffset) > CenteringTolerance
				&& Math.Abs(snappedOffset - nextOffset) > CenteringTolerance;
		}

		void OnScrollViewerPointerPressed(object sender, global::Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args) =>
			_isPointerPressed = true;

		void OnScrollViewerPointerReleased(object sender, global::Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args) =>
			_isPointerPressed = false;

		void OnScrollViewerPointerWheelChanged(object sender, global::Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
		{
			if (sender is not ScrollViewer scrollViewer || !ReferenceEquals(scrollViewer, _scrollViewer))
				return;

			var delta = 0;
			if (_initialVerticalLoopScrollPending && scrollViewer.VerticalScrollMode != WScrollMode.Disabled)
			{
				var input = ScrollViewerWheelInputProvider?.Invoke(scrollViewer, args) ?? GetScrollViewerWheelInput(scrollViewer, args);
				if (!input.IsHorizontal)
					delta = input.Delta;
			}
			OnUserScrollStarting(delta);
		}

		static (int Delta, bool IsHorizontal) GetScrollViewerWheelInput(ScrollViewer scrollViewer, global::Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
		{
			var properties = args?.GetCurrentPoint(scrollViewer).Properties;
			return properties is null ? default : (properties.MouseWheelDelta, properties.IsHorizontalMouseWheel);
		}

		void OnUserScrollStarting(int? verticalWheelDelta = null)
		{
			// Until a middle-copy target is issued, native input can leave the viewport in the first copy.
			if (InitialPositionSet && _initialVerticalLoopScrollPending && _initialVerticalLoopIndex >= 0 && CollectionViewSource is not null)
			{
				// A wheel gesture at the physical boundary may not produce a replacement scroll.
				var supersedesStartup = verticalWheelDelta switch
				{
					null => true,
					> 0 => _scrollViewer.VerticalOffset > 0,
					< 0 => _scrollViewer.VerticalOffset < _scrollViewer.ScrollableHeight,
					_ => false,
				};
				if (supersedesStartup)
				{
					CancelInitialVerticalLoopScroll();
					_reconcileSupersedingScroll = true;
				}
			}

			_isCollectionChanged = false;
			_isCollectionChangeScrollPending = false;
			_centerItemIndexFromScroll = -1;
			ClearCollectionCurrentItemOverride();
			ClearCollectionScrollTarget();
		}

		void OnScrollViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
		{
			// A Scrolled or PositionChanged callback can disconnect before this listener runs.
			if (_replacingStartupLoopSource || !ReferenceEquals(sender, _scrollViewer)
				|| ((IElementHandler)this).VirtualView is not CarouselView itemsView)
				return;

			if (!_isRecentering)
			{
				itemsView.SetIsDragging(e.IsIntermediate);
				if (!ReferenceEquals(sender, _scrollViewer) || !ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
					return;
				itemsView.IsScrolling = e.IsIntermediate;
				if (!ReferenceEquals(sender, _scrollViewer) || !ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
					return;
			}

			if (e.IsIntermediate)
				return;

			if (_initialVerticalLoopScrollPending)
			{
				if (_initialVerticalLoopIndex >= 0)
					OnInitialVerticalLoopScrollSettled(itemsView);
				return;
			}

			if (_reconcileSupersedingScroll)
			{
				if (!ShouldCenterCarouselItem())
				{
					QueueNativeLoopScrollReconciliation(itemsView);
					return;
				}

				_reconcileSupersedingScroll = false;
			}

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

			if (itemsView.Loop && _gotoPosition == -1
				&& CarouselItemsLayout is { Orientation: ItemsLayoutOrientation.Vertical, SnapPointsType: SnapPointsType.None })
				QueueNativeLoopScrollReconciliation(itemsView);
			else
				QueueCenterCarouselItem(centerItemIndexFromScroll, preferCenterItemIndexFromScroll);
		}

		void QueueNativeLoopScrollReconciliation(CarouselView itemsView)
		{
			// A terminal ViewChanged can precede realization of the final viewport.
			var requestVersion = ++_centerRequestVersion;
			if (!_scrollViewer.DispatcherQueue.TryEnqueue(
				Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Reconcile))
				Reconcile();

			void Reconcile()
			{
				if (requestVersion != _centerRequestVersion
					|| !ReferenceEquals(((IElementHandler)this).VirtualView, itemsView)
					|| _initialVerticalLoopScrollPending || _gotoPosition != -1)
					return;

				_reconcileSupersedingScroll = false;
				if (itemsView.ItemsSource is not null && CollectionViewSource is not null
					&& TryGetClosestVisibleItem(-1, out var index, out _, out _, out _))
					SetPositionFromScroll(index);
			}
		}

		void OnInitialVerticalLoopScrollSettled(CarouselView itemsView)
		{
			_initialVerticalLoopScrollSettled = true;
			if (!_initialVerticalLoopScrollAnimated && ShouldCenterCarouselItem())
			{
				// Match centered scroll reconciliation: later native listeners run before PositionChanged.
				var scrollViewer = _scrollViewer;
				var targetIndex = _initialVerticalLoopIndex;
				var requestVersion = ++_centerRequestVersion;
				if (scrollViewer.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
				{
					if (requestVersion != _centerRequestVersion || !ReferenceEquals(scrollViewer, _scrollViewer)
						|| !IsInitialVerticalLoopSelectionActive(itemsView))
						return;

					if (!itemsView.Loop)
					{
						FinishStartupWithoutLoop(itemsView);
						return;
					}

					if (targetIndex == _initialVerticalLoopIndex && _initialVerticalLoopScrollSettled)
						ApplyInitialVerticalLoopLayout();
				}))
					return;
			}

			OnInitialVerticalLoopLayoutUpdated(null, null);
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
		/// Moves a collection current-item override's scroll toward its item when the scroll landed elsewhere.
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

			RetargetInitialVerticalLoopScroll();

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
			}

			if (!InitialPositionSet && ReferenceEquals(((IElementHandler)this).VirtualView, itemsView)
				&& itemsView.Loop && CarouselItemsLayout.Orientation == ItemsLayoutOrientation.Vertical
				&& _loopableCollectionView?.RealCount > 0)
				ListViewBase.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, StartVerticalLoopAfterSourceUpdate);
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
			if (!ReferenceEquals(sender, _scrollViewer)
				|| ((IElementHandler)this).PlatformView is not ListViewBase list)
				return;

			//If there's a scroll viewer, it's enough to resize based on its size changed event, so we can avoid two event handlers doing the same
			list.SizeChanged -= OnListViewSizeChanged;
			Resize(e.NewSize);
		}

		void Resize(Size newSize)
		{
			if (newSize != _currentSize && newSize.Width > 0 && newSize.Height > 0)
			{
				_currentSize = newSize;

				if (_isCarouselViewReady)
					InvalidateItemSize();
				else
				{
					var itemsView = ItemsView;
					InitialSetup();
					if (!ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
						return;
				}

				_isCarouselViewReady = true;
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
			if (CarouselItemsLayout is null)
				return;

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
