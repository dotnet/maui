#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using WASDKApp = Microsoft.UI.Xaml.Application;
using WASDKDataTemplate = Microsoft.UI.Xaml.DataTemplate;
using WASDKScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility;
using WRect = Windows.Foundation.Rect;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public abstract partial class ItemsViewHandler<TItemsView> : ViewHandler<TItemsView, ListViewBase> where TItemsView : ItemsView
	{
		protected CollectionViewSource CollectionViewSource;
		ScrollViewer _scrollViewer;
		EventHandler<ScrollViewerViewChangedEventArgs> _scrollViewerViewChanged;
		int _scrollViewerSubscriptionVersion;
		FrameworkElement _emptyView;
		WASDKScrollBarVisibility? _defaultHorizontalScrollVisibility;
		WASDKScrollBarVisibility? _defaultVerticalScrollVisibility;
		View _formsEmptyView;
		bool _emptyViewDisplayed;
		double _previousHorizontalOffset;
		double _previousVerticalOffset;
		protected ListViewBase ListViewBase => PlatformView;
		protected TItemsView ItemsView => VirtualView;
		protected TItemsView Element => VirtualView;
		protected WASDKDataTemplate ViewTemplate => (WASDKDataTemplate)WASDKApp.Current.Resources["View"];
		protected WASDKDataTemplate ItemsViewTemplate => (WASDKDataTemplate)WASDKApp.Current.Resources["ItemsViewDefaultTemplate"];

		UIElement Control => PlatformView;

		protected abstract IItemsLayout Layout { get; }

		protected override ListViewBase CreatePlatformView()
		{
			return SelectListViewBase();
		}

		protected override void ConnectHandler(ListViewBase platformView)
		{
			base.ConnectHandler(platformView);
			VirtualView.ScrollToRequested += ScrollToRequested;
			FindScrollViewer(ListViewBase);
		}

		protected override void DisconnectHandler(ListViewBase platformView)
		{
			VirtualView.ScrollToRequested -= ScrollToRequested;
			if (platformView.Items is { } items)
			{
				items.VectorChanged -= OnItemsVectorChanged;
			}
			if (_scrollViewer is not null)
			{
				_scrollViewerSubscriptionVersion++;
				_scrollViewer.ViewChanged -= _scrollViewerViewChanged;
				_scrollViewer = null;
				_scrollViewerViewChanged = null;
			}
			CleanUpCollectionViewSource(platformView, disconnecting: true);
			_formsEmptyView?.Handler?.DisconnectHandler();
			base.DisconnectHandler(platformView);
		}

		public static void MapItemsSource(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			if (itemsView is CollectionView && handler.PlatformView is { } platformView)
			{
				ItemContentControl.ClearEstimatedItemSize(platformView);
			}

			handler.UpdateItemsSource();
		}

		public static void MapHorizontalScrollBarVisibility(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			handler.UpdateHorizontalScrollBarVisibility();
		}

		public static void MapVerticalScrollBarVisibility(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			handler.UpdateVerticalScrollBarVisibility();
		}

		public static void MapItemTemplate(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			if (itemsView is CollectionView && handler.PlatformView is { } platformView)
			{
				ItemContentControl.ClearEstimatedItemSize(platformView);
			}

			handler.UpdateItemTemplate();
		}

		public static void MapEmptyView(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			handler.UpdateEmptyView();
		}

		public static void MapEmptyViewTemplate(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			handler.UpdateEmptyView();
		}

		public static void MapFlowDirection(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			handler.PlatformView.UpdateFlowDirection(itemsView);
		}

		public static void MapIsVisible(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			handler.PlatformView.UpdateVisibility(itemsView);
		}

		public static void MapItemsUpdatingScrollMode(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			handler.UpdateItemsUpdatingScrollMode();
		}

		void UpdateItemsUpdatingScrollMode()
		{
			if (PlatformView is null || PlatformView.Items is null)
				return;

			if (VirtualView.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepScrollOffset)
			{
				// The scroll position is maintained when new items are added as the default,
				// so we don't need to watch for data changes
				PlatformView.Items.VectorChanged -= OnItemsVectorChanged;
			}
			else
			{
				PlatformView.Items.VectorChanged -= OnItemsVectorChanged;
				PlatformView.Items.VectorChanged += OnItemsVectorChanged;
			}
		}

		void OnItemsVectorChanged(global::Windows.Foundation.Collections.IObservableVector<object> sender, global::Windows.Foundation.Collections.IVectorChangedEventArgs @event)
		{
			// The platform view is cleared before the virtual view when disconnecting.
			if (((IElementHandler)this).PlatformView is not ListViewBase platformView ||
				((IElementHandler)this).VirtualView is not TItemsView itemsView)
				return;

			var mode = itemsView.ItemsUpdatingScrollMode;

			if (mode != ItemsUpdatingScrollMode.KeepItemsInView && mode != ItemsUpdatingScrollMode.KeepLastItemInView)
			{
				return;
			}

			bool isReset = @event?.CollectionChange == global::Windows.Foundation.Collections.CollectionChange.Reset;
			bool isGrouped = CollectionViewSource?.IsSourceGrouped == true;

			// Skip the deferred ScrollIntoView on Reset except for CarouselView at Position 0.
			// For a plain CollectionView, the deferred ScrollIntoView(view[0]) races with a
			// user-initiated ScrollTo on the page-pop path and can pollute OnScrolled indices.
			// For a grouped CollectionView, the flattened projection backing the view may still
			// be rebuilding when VectorChanged fires, and indexing into it can raise
			// E_CHANGED_STATE / COMException (https://github.com/dotnet/maui/issues/17969).
			// CarouselView does not support grouping, so the not-CarouselView check below also
			// covers the grouped case. For a CarouselView at a non-zero Position, scrolling to
			// the first item would override the intended initial position and trigger cascading
			// PositionChanged / CurrentItemChanged events (https://github.com/dotnet/maui/issues/29529).
			if (isReset && (itemsView is not CarouselView carouselView || carouselView.Position != 0))
			{
				return;
			}

			// A CarouselView startup request owns the target even while Position is still zero.
			if (isReset && IsInitialScrollTargetPending)
				return;

			// Defer when WinUI may still be mutating the projection (grouped sources, or any
			// Reset notification) so the scroll runs against a settled state.
			bool shouldDefer = isGrouped || isReset;

			if (shouldDefer)
			{
				var dispatcherQueue = platformView.DispatcherQueue;

				if (dispatcherQueue is null)
				{
					return;
				}

				if (isReset)
				{
					var source = CollectionViewSource;
					dispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, () =>
					{
						if (ReferenceEquals(((IElementHandler)this).VirtualView, itemsView)
							&& ReferenceEquals(CollectionViewSource, source)
							&& !IsInitialScrollTargetPending
							&& itemsView is CarouselView { Position: 0 })
							ScrollIntoViewIfNeeded();
					});
				}
				else
					dispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, ScrollIntoViewIfNeeded);
			}
			else
			{
				ScrollIntoViewIfNeeded();
			}
		}

		private protected virtual bool IsInitialScrollTargetPending => false;

		void ScrollIntoViewIfNeeded()
		{
			// Handler may have been disconnected before deferred execution runs
			if (((IElementHandler)this).PlatformView is not ListViewBase platformView ||
				((IElementHandler)this).VirtualView is not TItemsView itemsView)
				return;

			var view = CollectionViewSource?.View;
			var itemsCount = view?.Count ?? 0;

			if (itemsCount == 0)
			{
				return;
			}

			// Re-read the mode here (rather than capturing it from the caller) so the
			// deferred path picks up the latest value if it changed between enqueue and
			// drain, and so this helper has no implicit dependency on caller state.
			var mode = itemsView.ItemsUpdatingScrollMode;

			if (mode == ItemsUpdatingScrollMode.KeepItemsInView)
			{
				// Keeps the first item visible when items are inserted
				platformView.ScrollIntoView(view[0]);
			}
			else if (mode == ItemsUpdatingScrollMode.KeepLastItemInView)
			{
				// Keeps the last item visible when items are appended
				platformView.ScrollIntoView(view[itemsCount - 1], ScrollIntoViewAlignment.Leading);
			}
		}

		protected abstract ListViewBase SelectListViewBase();

		protected virtual void CleanUpCollectionViewSource()
		{
			CleanUpCollectionViewSource(ListViewBase, disconnecting: false);
		}

		private void CleanUpCollectionViewSource(ListViewBase platformView, bool disconnecting)
		{
			if (!disconnecting)
				ClearCollectionViewSource();

			// Header and footer templates belong to the ListViewBase, not to the ItemsSource.
			if (VirtualView is not null)
			{
				foreach (var item in platformView.GetChildren<ItemContentControl>())
				{
					if (!disconnecting && item.IsHeaderOrFooter)
					{
						continue;
					}

					var element = item.GetVisualElement();

					if (element is not null)
					{
						element.DisconnectHandlers();
						VirtualView.RemoveLogicalChild(element);
					}
				}
			}

			if (disconnecting || VirtualView?.ItemsSource is null)
				platformView.ItemsSource = null;

			// WinUI can still read the projection while detaching it from the list.
			if (disconnecting)
				ClearCollectionViewSource();
		}

		void ClearCollectionViewSource()
		{
			if (CollectionViewSource is not { } source)
				return;

			if (source.Source is IDisposable disposableItemTemplateCollection)
				disposableItemTemplateCollection.Dispose();

			if (source.Source is INotifyCollectionChanged incc)
				incc.CollectionChanged -= ItemsChanged;

			source.Source = null;
			CollectionViewSource = null;
		}

		void ItemsChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			if (ListViewBase is FormsGridView formsGridView)
			{
				formsGridView.OnItemsChanged(sender, e);
			}

			UpdateEmptyViewVisibility();
		}

		protected virtual void UpdateEmptyViewVisibility()
		{
			bool isEmpty = (CollectionViewSource?.View?.Count ?? 0) == 0;

			if (isEmpty)
			{
				if (_formsEmptyView != null)
				{
					if (_emptyViewDisplayed)
						ItemsView.RemoveLogicalChild(_formsEmptyView);

					if (ItemsView.EmptyViewTemplate == null)
						ItemsView.AddLogicalChild(_formsEmptyView);
				}

				if (_emptyView != null && ListViewBase is IEmptyView emptyView)
				{
					emptyView.EmptyViewVisibility = WVisibility.Visible;

					if (PlatformView.ActualWidth >= 0 && PlatformView.ActualHeight >= 0)
						_formsEmptyView?.Arrange(new Rect(0, 0, PlatformView.ActualWidth, PlatformView.ActualHeight));
				}

				_emptyViewDisplayed = true;
			}
			else
			{
				RemoveEmptyView();
			}
		}

		protected virtual void UpdateItemsSource()
		{
			if (ListViewBase == null)
			{
				return;
			}

			CleanUpCollectionViewSource();

			if (Element.ItemsSource is null)
			{
				UpdateEmptyViewVisibility();
				return;
			}

			CollectionViewSource = CreateCollectionViewSource();

			if (CollectionViewSource?.Source is INotifyCollectionChanged incc)
			{
				incc.CollectionChanged += ItemsChanged;
			}

			ListViewBase.ItemsSource = GetCollectionView(CollectionViewSource);

			UpdateEmptyViewVisibility();
		}

		protected virtual void UpdateItemTemplate()
		{
			if (Element == null || ListViewBase == null)
			{
				return;
			}

			ListViewBase.ItemTemplate = Element.ItemTemplate == null ? null : ItemsViewTemplate;

			UpdateItemsSource();
		}

		protected virtual CollectionViewSource CreateCollectionViewSource()
		{
			var itemsSource = Element.ItemsSource;
			var itemTemplate = Element.ItemTemplate;

			if (itemTemplate != null)
			{
				return new CollectionViewSource
				{
					Source = TemplatedItemSourceFactory.Create(itemsSource, itemTemplate, Element, mauiContext: MauiContext),
					IsSourceGrouped = false
				};
			}

			return new CollectionViewSource
			{
				Source = itemsSource,
				IsSourceGrouped = false
			};
		}

		protected virtual ICollectionView GetCollectionView(CollectionViewSource collectionViewSource)
		{
			return collectionViewSource.View;
		}

		protected virtual void UpdateEmptyView()
		{
			if (Element == null || ListViewBase == null)
			{
				return;
			}

			var emptyView = Element.EmptyView;
			var emptyViewTemplate = Element.EmptyViewTemplate;

			if (emptyView is null && emptyViewTemplate is null)
			{
				RemoveEmptyView();
				if (_formsEmptyView is IView formsView && formsView.Handler is not null)
				{
					formsView.Handler.DisconnectHandler();
				}
				_emptyView = null;
				_formsEmptyView = null;
				(ListViewBase as IEmptyView)?.SetEmptyView(null, null);
				return;
			}

			if (emptyViewTemplate is DataTemplate template)
			{
				_emptyView = ItemsViewExtensions.RealizeEmptyViewTemplate(emptyView, template, MauiContext, ref _formsEmptyView, Element);
			}
			else if (emptyView is View view)
			{
				_emptyView = ItemsViewExtensions.RealizeEmptyView(view, MauiContext, ref _formsEmptyView);
			}
			else
			{
				_emptyView = new TextBlock
				{
					HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Center,
					VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center,
					Text = emptyView?.ToString() ?? string.Empty,
				};
			}

			if (_formsEmptyView is not null && _emptyView is not null)
			{
				var margin = _formsEmptyView.Margin;
				_emptyView.Margin = WinUIHelpers.CreateThickness(margin.Left, margin.Top, margin.Right, margin.Bottom);
			}

			(ListViewBase as IEmptyView)?.SetEmptyView(_emptyView, _formsEmptyView);

			UpdateEmptyViewVisibility();
		}

		protected virtual void UpdateItemsLayout()
		{
			ListViewBase.IsSynchronizedWithCurrentItem = false;

			FindScrollViewer(ListViewBase);

			ResetDefaultScrollBarVisibility();

			UpdateItemTemplate();
			UpdateItemsSource();
			UpdateScrollBarVisibility();
			UpdateEmptyView();
		}

		private protected void ResetDefaultScrollBarVisibility()
		{
			_defaultHorizontalScrollVisibility = null;
			_defaultVerticalScrollVisibility = null;
		}

		// Updates only the cached defaults; the control keeps the values the mapper applied last.
		private protected void SetDefaultScrollBarVisibility(WASDKScrollBarVisibility horizontal, WASDKScrollBarVisibility vertical)
		{
			_defaultHorizontalScrollVisibility = horizontal;
			_defaultVerticalScrollVisibility = vertical;
		}

		private protected void ReleaseScrollViewer()
		{
			if (_scrollViewer is not null)
			{
				_scrollViewer.ViewChanged -= ScrollViewChanged;
				_scrollViewer = null;
			}

			// The replacement control's ScrollViewer starts at the origin; don't report deltas relative to the old one.
			_previousHorizontalOffset = 0;
			_previousVerticalOffset = 0;
		}

		void RemoveEmptyView()
		{
			if (_emptyView is not null && ListViewBase is IEmptyView emptyViewControl)
			{
				emptyViewControl.EmptyViewVisibility = WVisibility.Collapsed;
			}

			if (_formsEmptyView is not null && _emptyViewDisplayed)
			{
				ItemsView.RemoveLogicalChild(_formsEmptyView);
			}

			_emptyViewDisplayed = false;
		}

		void FindScrollViewer(ListViewBase listView)
		{
			if (!ReferenceEquals(((IElementHandler)this).PlatformView, listView))
				return;

			var scrollViewer = listView.GetFirstDescendant<ScrollViewer>();

			if (scrollViewer != null)
			{
				OnScrollViewerFound(scrollViewer);
				return;
			}

			void ListViewLoaded(object sender, RoutedEventArgs e)
			{
				var lv = (ListViewBase)sender;
				lv.Loaded -= ListViewLoaded;
				FindScrollViewer(listView);
			}

			listView.Loaded += ListViewLoaded;
		}

		internal void UpdateScrollBarVisibility()
		{
			UpdateVerticalScrollBarVisibility();
			UpdateHorizontalScrollBarVisibility();
		}

		void UpdateVerticalScrollBarVisibility()
		{
			if (Element.VerticalScrollBarVisibility != ScrollBarVisibility.Default)
			{
				// If the value is changing to anything other than the default, record the default 
				if (_defaultVerticalScrollVisibility == null)
					_defaultVerticalScrollVisibility = ScrollViewer.GetVerticalScrollBarVisibility(Control);
			}

			if (_defaultVerticalScrollVisibility == null)
			{
				// If the default has never been recorded, then this has never been set to anything but the 
				// default value; there's nothing to do.
				return;
			}

			switch (Element.VerticalScrollBarVisibility)
			{
				case (ScrollBarVisibility.Always):
					ScrollViewer.SetVerticalScrollBarVisibility(Control, WASDKScrollBarVisibility.Visible);
					break;
				case (ScrollBarVisibility.Never):
					ScrollViewer.SetVerticalScrollBarVisibility(Control, WASDKScrollBarVisibility.Hidden);
					break;
				case (ScrollBarVisibility.Default):
					ScrollViewer.SetVerticalScrollBarVisibility(Control, _defaultVerticalScrollVisibility.Value);
					break;
			}
		}

		void UpdateHorizontalScrollBarVisibility()
		{
			if (_defaultHorizontalScrollVisibility == null)
				_defaultHorizontalScrollVisibility = ScrollViewer.GetHorizontalScrollBarVisibility(Control);

			switch (Element.HorizontalScrollBarVisibility)
			{
				case (ScrollBarVisibility.Always):
					ScrollViewer.SetHorizontalScrollBarVisibility(Control, WASDKScrollBarVisibility.Visible);
					break;
				case (ScrollBarVisibility.Never):
					ScrollViewer.SetHorizontalScrollBarVisibility(Control, WASDKScrollBarVisibility.Hidden);
					break;
				case (ScrollBarVisibility.Default):
					ScrollViewer.SetHorizontalScrollBarVisibility(Control, _defaultHorizontalScrollVisibility.Value);
					break;
			}
		}

		protected virtual void OnScrollViewerFound(ScrollViewer scrollViewer)
		{
			if (_scrollViewer == scrollViewer)
			{
				return;
			}

			if (_scrollViewer != null)
			{
				_scrollViewer.ViewChanged -= _scrollViewerViewChanged;
			}

			_scrollViewer = scrollViewer;
			// Bind the callback to its subscription rather than to WinRT's sender wrapper.
			var subscriptionVersion = ++_scrollViewerSubscriptionVersion;
			_scrollViewerViewChanged = (_, _) =>
			{
				if (subscriptionVersion == _scrollViewerSubscriptionVersion)
					HandleScroll(scrollViewer);
			};
			_scrollViewer.ViewChanged += _scrollViewerViewChanged;
		}

		internal void HandleScroll(ScrollViewer scrollViewer)
		{
			if (((IElementHandler)this).VirtualView is not TItemsView itemsView)
				return;

			var itemsViewScrolledEventArgs = new ItemsViewScrolledEventArgs
			{
				HorizontalOffset = scrollViewer.HorizontalOffset,
				HorizontalDelta = scrollViewer.HorizontalOffset - _previousHorizontalOffset,
				VerticalOffset = scrollViewer.VerticalOffset,
				VerticalDelta = scrollViewer.VerticalOffset - _previousVerticalOffset,
			};

			_previousHorizontalOffset = scrollViewer.HorizontalOffset;
			_previousVerticalOffset = scrollViewer.VerticalOffset;

			var layoutOrientaton = ItemsLayoutOrientation.Vertical;
			bool advancing = true;
			switch (Layout)
			{
				case LinearItemsLayout linearItemsLayout:
					layoutOrientaton = linearItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal ? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical;
					advancing = itemsViewScrolledEventArgs.HorizontalDelta > 0;
					break;
				case GridItemsLayout gridItemsLayout:
					layoutOrientaton = gridItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal ? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical;
					advancing = itemsViewScrolledEventArgs.VerticalDelta > 0;
					break;
				default:
					break;
			}

			itemsViewScrolledEventArgs = ComputeVisibleIndexes(itemsViewScrolledEventArgs, layoutOrientaton, advancing);

			SendScrolled(itemsView, itemsViewScrolledEventArgs);
			if (!ReferenceEquals(((IElementHandler)this).VirtualView, itemsView))
				return;

			var remainingItemsThreshold = itemsView.RemainingItemsThreshold;
			if (remainingItemsThreshold > -1 && CollectionViewSource is not null &&
				ItemCount - 1 - itemsViewScrolledEventArgs.LastVisibleItemIndex <= remainingItemsThreshold)
			{
				itemsView.SendRemainingItemsThresholdReached();
			}
		}

		private protected virtual void SendScrolled(TItemsView itemsView, ItemsViewScrolledEventArgs args) =>
			itemsView.SendScrolled(args);

		protected virtual ItemsViewScrolledEventArgs ComputeVisibleIndexes(ItemsViewScrolledEventArgs args, ItemsLayoutOrientation orientation, bool advancing)
		{
			var (firstVisibleItemIndex, lastVisibleItemIndex, centerItemIndex) = GetVisibleIndexes(orientation, advancing);

			args.FirstVisibleItemIndex = firstVisibleItemIndex;
			args.CenterItemIndex = centerItemIndex;
			args.LastVisibleItemIndex = lastVisibleItemIndex;

			return args;
		}

		(int firstVisibleItemIndex, int lastVisibleItemIndex, int centerItemIndex) GetVisibleIndexes(ItemsLayoutOrientation itemsLayoutOrientation, bool advancing)
		{
			int firstVisibleItemIndex = -1;
			int lastVisibleItemIndex = -1;

			if (ListViewBase.ItemsPanelRoot is ItemsStackPanel itemsPanel)
			{
				firstVisibleItemIndex = itemsPanel.FirstVisibleIndex;
				lastVisibleItemIndex = itemsPanel.LastVisibleIndex;
			}
			else if (CollectionViewSource?.IsSourceGrouped == false && ListViewBase.ItemsPanelRoot is ItemsWrapGrid itemsWrapGrid)
			{
				firstVisibleItemIndex = itemsWrapGrid.FirstVisibleIndex;
				lastVisibleItemIndex = itemsWrapGrid.LastVisibleIndex;
			}
			else
			{
				var presenters = ListViewBase.GetChildren<ListViewItemPresenter>();

				if (presenters != null && _scrollViewer != null)
				{
					int count = 0;
					foreach (ListViewItemPresenter presenter in presenters)
					{
						if (IsElementVisibleInContainer(presenter, _scrollViewer, itemsLayoutOrientation))
						{
							if (firstVisibleItemIndex == -1)
								firstVisibleItemIndex = count;

							lastVisibleItemIndex = count;
						}

						count++;
					}
				}
			}

			double center = (lastVisibleItemIndex + firstVisibleItemIndex) / 2.0;
			int centerItemIndex = advancing ? (int)Math.Ceiling(center) : (int)Math.Floor(center);

			return (firstVisibleItemIndex, lastVisibleItemIndex, centerItemIndex);
		}

		bool IsElementVisibleInContainer(FrameworkElement element, FrameworkElement container, ItemsLayoutOrientation itemsLayoutOrientation)
		{
			if (element == null || container == null)
				return false;

			if (element.Visibility != WVisibility.Visible)
				return false;

			var elementBounds = element.TransformToVisual(container).TransformBounds(new WRect(0, 0, element.ActualWidth, element.ActualHeight));
			var containerBounds = new WRect(0, 0, container.ActualWidth, container.ActualHeight);

			switch (itemsLayoutOrientation)
			{
				case ItemsLayoutOrientation.Vertical:
					return elementBounds.Top < containerBounds.Bottom && elementBounds.Bottom > containerBounds.Top;

				default:
					return elementBounds.Left < containerBounds.Right && elementBounds.Right > containerBounds.Left;
			}
			;
		}

		async void ScrollToRequested(object sender, ScrollToRequestEventArgs args)
		{
			await ScrollTo(args);
		}

		protected virtual async Task ScrollTo(ScrollToRequestEventArgs args)
		{
			if (!(Control is ListViewBase list))
			{
				return;
			}

			var item = FindBoundItem(args);

			if (item == null)
			{
				// Item wasn't found in the list, so there's nothing to scroll to
				return;
			}

			if (args.IsAnimated)
			{
				await ScrollHelpers.AnimateToItemAsync(list, item, args.ScrollToPosition);
			}
			else
			{
				await ScrollHelpers.JumpToItemAsync(list, item, args.ScrollToPosition);
			}
		}

		private protected object FindBoundItem(ScrollToRequestEventArgs args)
		{
			if (args.Mode == ScrollToMode.Position)
			{
				if (args.Index >= ItemCount)
				{
					return null;
				}

				if (CollectionViewSource.IsSourceGrouped && args.GroupIndex >= 0)
				{
					if (args.GroupIndex >= CollectionViewSource.View.CollectionGroups.Count)
					{
						return null;
					}

					// CollectionGroups property is of type IObservableVector, but these objects should implement ICollectionViewGroup
					var itemGroup = CollectionViewSource.View.CollectionGroups[args.GroupIndex] as ICollectionViewGroup;
					if (itemGroup != null &&
						args.Index < itemGroup.GroupItems.Count)
					{
						return itemGroup.GroupItems[args.Index];
					}
				}

				return GetItem(args.Index);
			}

			if (Element.ItemTemplate == null)
			{
				return args.Item;
			}

			for (int n = 0; n < ItemCount; n++)
			{
				if (CollectionViewSource.View[n] is ItemTemplateContext pair)
				{
					if (Equals(pair.Item, args.Item))
					{
						return CollectionViewSource.View[n];
					}
				}
			}

			return null;
		}

		protected virtual int ItemCount => CollectionViewSource.View.Count;

		protected virtual object GetItem(int index)
		{
			return CollectionViewSource.View[index];
		}
	}
}
