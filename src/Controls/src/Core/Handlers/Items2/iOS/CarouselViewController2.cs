#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.ApplicationModel;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	public class CarouselViewController2 : ItemsViewController2<CarouselView>
	{
		bool _isRotating = false;
		bool _isUpdating = false;
		bool _isInternalCollectionUpdate = false;
		int _section = 0;
		bool _wasDetachedFromWindow = false;
		int _gotoPosition = -1;
		int _gotoPositionOrigin = -1;
		// Bounds of an in-flight animated ScrollTo. UIKit reports every page the animation passes
		// over, so positions strictly between these bounds are transient and must not become Position.
		int _scrollToOrigin = -1;
		int _scrollToTarget = -1;
		// Native cell callbacks still require loop-index mapping after detachment.
		CarouselViewLoopManager _carouselViewLoopManager;
		CancellationTokenSource _scrollDebounce;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The orientation observer token is removed from NSNotificationCenter in TearDown and Dispose, so it does not root this controller.")]
		NSObject _orientationObserver;
		internal int DragStartPosition { get; private set; } = -1;

		// Tracks the last position the controller synced with the CarouselView. This survives
		// detach/re-attach (it is intentionally not reset in TearDown) so that when the view
		// re-attaches we can tell whether Position was explicitly changed while we were detached.
		int _lastSyncedPosition = -1;

		// We need to keep track of the old views to update the visual states
		// if this is null we are not attached to the window
		List<View> _oldViews;
		// UpdateVisualStates runs on every scroll-driven layout pass, so the outermost call recycles the previous
		// _oldViews list instead of allocating a new one each time. Nested calls (e.g. from a VisibleViews or
		// PositionChanged handler) allocate as before, because an outer call may still be enumerating these lists.
		// If a call throws, the depth stays raised and later calls simply allocate.
		List<View> _spareViews;
		int _visualStatesUpdateDepth;
		Items.ILoopItemsViewSource LoopItemsSource => ItemsSource as Items.ILoopItemsViewSource;

		public CarouselViewController2(CarouselView itemsView, UICollectionViewLayout layout) : base(itemsView, layout)
		{
			CollectionView.AllowsSelection = false;
			CollectionView.AllowsMultipleSelection = false;
		}

		private protected override NSIndexPath GetAdjustedIndexPathForItemSource(NSIndexPath indexPath)
		{
			return NSIndexPath.FromItemSection(GetIndexFromIndexPath(indexPath), _section);
		}

		public override UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
		{
			UICollectionViewCell cell;

			cell = base.GetCell(collectionView, indexPath);

			var element = (cell as TemplatedCell2)?.PlatformHandler?.VirtualView as VisualElement;

			if (element is not null)
			{
				VisualStateManager.GoToState(element, CarouselView.DefaultItemVisualState);
			}

			return cell;
		}

		public override nint GetItemsCount(UICollectionView collectionView, nint section) => LoopItemsSource.Loop ? LoopItemsSource.LoopCount : LoopItemsSource.ItemCount;

		void InitializeCarouselViewLoopManager()
		{
			if (_carouselViewLoopManager is null)
			{
				_carouselViewLoopManager = new CarouselViewLoopManager();
				_carouselViewLoopManager.SetItemsSource(LoopItemsSource);
			}
		}

		public override void ViewDidLoad()
		{
			InitializeCarouselViewLoopManager();
			base.ViewDidLoad();
		}

		void DeviceOrientationChanged(NSNotification notification)
		{
			if (InitialPositionSet)
			{
				_isRotating = true;
			}
		}

		public override void ViewWillLayoutSubviews()
		{
			base.ViewWillLayoutSubviews();
			UpdateVisualStates();
		}


		public override async void ViewDidLayoutSubviews()
		{
			base.ViewDidLayoutSubviews();
			await UpdateInitialPosition();

			if (_isRotating)
			{
				BoundsSizeChanged();
				_isRotating = false;
			}
		}

		void BoundsSizeChanged()
		{
			// Re-center the current item after bounds change to ensure proper positioning
			// This is especially important during device rotation to maintain the correct scroll position
			if (ItemsView is CarouselView carousel && carousel.Position >= 0)
			{
				carousel.ScrollTo(carousel.Position, position: Microsoft.Maui.Controls.ScrollToPosition.Center, animate: false);
			}
		}

		public override void DraggingStarted(UIScrollView scrollView)
		{
			if (_isLoopItemScroll)
				ClearScrollToRange();

			DragStartPosition = ItemsView?.Position ?? -1;
			ItemsView?.SetIsDragging(true);
		}

		public override void DraggingEnded(UIScrollView scrollView, bool willDecelerate)
		{
			DragStartPosition = -1;
			ItemsView?.SetIsDragging(false);
		}

		public override void UpdateItemsSource()
		{
			UnsubscribeCollectionItemsSourceChanged(ItemsSource);
			_isUpdating = true;
			// Pending scroll target belongs to the old source; clear it.
			_gotoPosition = -1;
			ClearScrollToRange();
			base.UpdateItemsSource();
			//we don't need to Subscribe because base calls CreateItemsViewSource
			_carouselViewLoopManager?.SetItemsSource(LoopItemsSource);
			ItemsVersion++;
			ResetSectionScrollTracking();

			if (InitialPositionSet && ItemsView is CarouselView carousel)
			{
				carousel.SetValueFromRenderer(CarouselView.CurrentItemProperty, null);
				carousel.SetValueFromRenderer(CarouselView.PositionProperty, 0);
				// The Position=0 reset above indirectly sets _gotoPosition via
				// UpdateFromPosition -> ScrollToPosition(0, oldPos, ...); clear it so later
				// programmatic Position/CurrentItem changes aren't suppressed.
				_gotoPosition = -1;

				// A new items source means a fresh baseline. Reset the tracked position so the next
				// re-attach treats a subsequent source swap as a reset (Position 0) rather than a
				// detached position change. This keeps a new ItemsSource/ViewModel resetting to the
				// first item, matching Android behavior.
				_lastSyncedPosition = 0;
			}

			_isUpdating = false;
		}

		protected override bool IsHorizontal => ItemsView?.ItemsLayout?.Orientation == ItemsLayoutOrientation.Horizontal;

		protected override UICollectionViewDelegateFlowLayout CreateDelegator() => new CarouselViewDelegator2(ItemsViewLayout, this);

		protected override string DetermineCellReuseId(NSIndexPath indexPath)
		{
			var itemIndex = GetAdjustedIndexPathForItemSource(indexPath);
			return base.DetermineCellReuseId(itemIndex);
		}

		private protected override (Type CellType, string CellTypeReuseId) DetermineTemplatedCellType()
			=> (typeof(CarouselTemplatedCell2), CarouselTemplatedCell2.ReuseId);

		protected override Items.IItemsViewSource CreateItemsViewSource()
		{
			var itemsSource = ItemsSourceFactory2.CreateForCarouselView(ItemsView.ItemsSource, this, ItemsView.Loop);
			_carouselViewLoopManager?.SetItemsSource(itemsSource);
			SubscribeCollectionItemsSourceChanged(itemsSource);
			return itemsSource;
		}

		private protected override async void AttachingToWindow()
		{
			base.AttachingToWindow();
			Setup(ItemsView);
			// Refresh the current visible items after setup to catch any ItemsSource changes that occurred on other pages
			// This ensures that updates made on other pages are reflected when navigating back
			if (_wasDetachedFromWindow)
			{
				RefreshVisibleItems();
			}
			_wasDetachedFromWindow = false;
			// if we navigate back on NavigationController LayoutSubviews might not fire.
			await UpdateInitialPosition();
		}

		void RefreshVisibleItems()
		{
			if (CollectionView is null || ItemsSource?.ItemCount == 0)
			{
				return;
			}

			// Get current visible item index paths to ensure proper refresh of carousel items
			var indexPaths = CollectionView.IndexPathsForVisibleItems;
			if (indexPaths?.Length > 0)
			{
				CollectionView.ReloadItems(indexPaths);
			}
		}

		private protected override void DetachingFromWindow()
		{
			_wasDetachedFromWindow = true;
			base.DetachingFromWindow();
			TearDown(ItemsView);
		}

		internal bool InitialPositionSet { get; private set; }

		void TearDown(CarouselView carouselView)
		{
			_oldViews = null;
			InitialPositionSet = false;
			ResetSectionScrollTracking();

			// Cancel any pending iOS 26 scroll debounce so it can't fire after detach
			CancelPositionDebounce();

			UnsubscribeCollectionItemsSourceChanged(ItemsSource);
			// Remove the block-based observer using the stored token (RemoveObserver(this,...) does not remove block observers).
			if (_orientationObserver is not null)
			{
				NSNotificationCenter.DefaultCenter.RemoveObserver(_orientationObserver);
				_orientationObserver = null;
			}
			_isUpdating = false;
			_isRotating = false;
			_isInternalCollectionUpdate = false;
			// Don't let a pending scroll target survive re-attach.
			_gotoPosition = -1;
			ClearScrollToRange();
		}

		internal void UpdateScrollingConstraints()
		{
			CollectionView.AlwaysBounceVertical = !IsHorizontal;
			CollectionView.AlwaysBounceHorizontal = IsHorizontal;
		}

		void Setup(CarouselView carouselView)
		{
			InitializeCarouselViewLoopManager();

			_oldViews = new List<View>();

			SubscribeCollectionItemsSourceChanged(ItemsSource);

			// Re-register on every attach for proper Setup/TearDown symmetry.
			// ViewDidLoad is called only once, but TearDown removes the observer on every detach.
			_orientationObserver = NSNotificationCenter.DefaultCenter.AddObserver(UIDevice.OrientationDidChangeNotification, DeviceOrientationChanged);
		}

		internal void UpdateIsScrolling(bool isScrolling)
		{
			if (ItemsView is CarouselView carousel)
			{
				carousel.IsScrolling = isScrolling;
			}
		}

		internal NSIndexPath GetScrollToIndexPath(int position)
		{
			if (ItemsView?.Loop == true && _carouselViewLoopManager != null)
			{
				return _carouselViewLoopManager.GetCorrectedIndexPathFromIndex(position);
			}

			return NSIndexPath.FromItemSection(position, _section);
		}

		// True while the carousel layout scrolls its items in an orthogonal section, which UIKit
		// doesn't report through the collection view's Scrolled; false for a custom layout.
		internal bool UsesOrthogonalSectionScrolling =>
			LayoutFactory2.UsesOrthogonalCarouselScrolling(CollectionView?.CollectionViewLayout);

		// Changes whenever the items change, so a scroll report queued before the change can be dropped.
		internal int ItemsVersion { get; private set; }

		internal void SectionScrolled(INSCollectionLayoutVisibleItem[] visibleItems, CGPoint offset, CGSize containerSize)
			=> (Delegator as CarouselViewDelegator2)?.SectionScrolled(visibleItems, offset, containerSize);

		internal void ResetSectionScrollTracking()
			=> (Delegator as CarouselViewDelegator2)?.ResetSectionScrollTracking();

		internal void BeginLoopCorrection()
			=> (Delegator as CarouselViewDelegator2)?.BeginLoopCorrection();

		internal void EndLoopCorrection()
			=> (Delegator as CarouselViewDelegator2)?.EndLoopCorrection();

		internal int GetIndexFromIndexPath(NSIndexPath indexPath)
		{
			if (ItemsView?.Loop == true && _carouselViewLoopManager != null)
			{
				return _carouselViewLoopManager.GetCorrectedIndexFromIndexPath(indexPath);
			}

			return indexPath.Row;
		}

		// [UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		// void CarouselViewScrolled(object sender, ItemsViewScrolledEventArgs e)
		// {
		// 	System.Diagnostics.Debug.WriteLine($"CarouselViewScrolled: {e.CenterItemIndex}");
		// 	// If we are trying to center the item when Loop is enabled we don't want to update the position
		// 	// if (_isCenteringItem)
		// 	// {
		// 	// 	return;
		// 	// }

		// 	// // If we are dragging the carousel we don't want to update the position
		// 	// // We will do it when the dragging ends
		// 	// if (_isDragging)
		// 	// {
		// 	// 	return;
		// 	// }

		// 	//	SetPosition(e.CenterItemIndex);

		// 	UpdateVisualStates();
		// }

		int _positionAfterUpdate = -1;

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		void CollectionViewUpdating(object sender, NotifyCollectionChangedEventArgs e)
		{
			_isUpdating = true;
			ItemsVersion++;
			if (ItemsView is not CarouselView carousel)
			{
				return;
			}

			var count = ItemsSource.ItemCount;

			if (count == 0)
			{
				_positionAfterUpdate = -1;
				return;
			}

			int carouselPosition = carousel.Position;
			_positionAfterUpdate = carouselPosition;
			var currentItemPosition = ItemsSource.GetIndexForItem(carousel.CurrentItem).Row;

			if (e.Action == NotifyCollectionChangedAction.Remove)
			{
				_positionAfterUpdate = GetPositionWhenRemovingItems(e.OldStartingIndex, carouselPosition, currentItemPosition, count);
			}

			if (e.Action == NotifyCollectionChangedAction.Reset)
			{
				_positionAfterUpdate = GetPositionWhenResetItems();
			}

			if (e.Action == NotifyCollectionChangedAction.Add)
			{
				_positionAfterUpdate = GetPositionWhenAddingItems(carouselPosition, currentItemPosition);
			}

			// Suppress any scroll-driven SetPosition calls that UIKit fires during the batch update
			_isInternalCollectionUpdate = true;
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		void CollectionViewUpdated(object sender, NotifyCollectionChangedEventArgs e)
		{
			// Clear before anything else so SetPosition/SetCurrentItem called from this method are not suppressed
			_isInternalCollectionUpdate = false;

			int targetPosition;
			if (_positionAfterUpdate == -1)
			{
				_isUpdating = false;
				return;
			}

			_gotoPosition = -1;
			ClearScrollToRange();

			// We need to update the position while modifying the collection.
			targetPosition = GetTargetPosition();

			_positionAfterUpdate = -1;

			SetPosition(targetPosition);
			SetCurrentItem(targetPosition);

			if (e.Action == NotifyCollectionChangedAction.Reset)
			{

			}
			else
			{
				//Since we can be removing the item that is already created next to the current item we need to update the visible cells
				if (ItemsView.Loop)
				{
					CollectionView.ReloadItems(new NSIndexPath[] { GetScrollToIndexPath(targetPosition) });
				}
			}

			_isUpdating = false;
			ScrollToPosition(targetPosition, targetPosition, false, true);
			// The forced scroll above sets _gotoPosition but fires no callback when already at the target; clear it so a later user-initiated scroll isn't suppressed.
			_gotoPosition = -1;
		}

		int GetPositionWhenAddingItems(int carouselPosition, int currentItemPosition)
		{
			//If we are adding a new item make sure to maintain the CurrentItemPosition
			return currentItemPosition != -1 ? currentItemPosition : carouselPosition;
		}

		int GetTargetPosition()
		{
			if (ItemsSource.ItemCount == 0)
			{
				return 0;
			}

			return ItemsView.ItemsUpdatingScrollMode switch
			{
				ItemsUpdatingScrollMode.KeepItemsInView => 0,
				ItemsUpdatingScrollMode.KeepLastItemInView => ItemsSource.ItemCount - 1,
				_ => _positionAfterUpdate
			};
		}

		int GetPositionWhenResetItems()
		{
			//If we are reseting the collection Position should go to 0
			ItemsView?.SetValueFromRenderer(CarouselView.CurrentItemProperty, null);
			return 0;
		}

		int GetPositionWhenRemovingItems(int oldStartingIndex, int carouselPosition, int currentItemPosition, int count)
		{
			bool removingCurrentElement = currentItemPosition == -1;

			bool removingFirstElement = oldStartingIndex == 0;
			bool removingLastElement = oldStartingIndex == count;

			int currentPosition = ItemsView?.Position ?? 0;
			bool removingCurrentElementAndLast = removingCurrentElement && removingLastElement && currentPosition > 0;
			if (removingCurrentElementAndLast)
			{
				//If we are removing the last element update the position
				carouselPosition = currentPosition - 1;
			}
			else if (removingFirstElement && !removingCurrentElement)
			{
				//If we are not removing the current element set position to the CurrentItem
				carouselPosition = currentItemPosition;
			}

			return carouselPosition;
		}

		void SubscribeCollectionItemsSourceChanged(Items.IItemsViewSource itemsSource)
		{
			UnsubscribeCollectionItemsSourceChanged(ItemsSource);

			if (itemsSource is Items.ObservableItemsSource newItemsSource)
			{
				newItemsSource.CollectionViewUpdating += CollectionViewUpdating;
				newItemsSource.CollectionViewUpdated += CollectionViewUpdated;
			}
		}

		void UnsubscribeCollectionItemsSourceChanged(Items.IItemsViewSource oldItemsSource)
		{
			if (oldItemsSource is Items.ObservableItemsSource oldObservableItemsSource)
			{
				oldObservableItemsSource.CollectionViewUpdating -= CollectionViewUpdating;
				oldObservableItemsSource.CollectionViewUpdated -= CollectionViewUpdated;
			}
		}

		internal bool IsUpdating()
		{
			return _isUpdating;
		}

		internal bool IsRotating()
		{
			return _isRotating;
		}

		internal void UpdateLoop()
		{
			if (!InitialPositionSet)
			{
				return;
			}

			if (ItemsView is not CarouselView carousel)
			{
				return;
			}

			var carouselPosition = carousel.Position;

			if (LoopItemsSource is not null)
			{
				LoopItemsSource.Loop = carousel.Loop;
			}

			UpdateScrollBarVisibility();
			CollectionView.ReloadData();

			ScrollToPosition(carouselPosition, carouselPosition, false, true);

			// Adding or removing the loop copies moves the section offset without the user scrolling.
			// Apply the new layout now, then drop the section reports it queued and start tracking
			// from the new offset, so the jump isn't raised as a Scrolled delta.
			CollectionView.LayoutIfNeeded();
			ItemsVersion++;
			ResetSectionScrollTracking();

			// Symmetric to CollectionViewUpdated: this forced re-center may leave
			// _gotoPosition stuck (no-op scroll, or dropped while another scroll was
			// in-flight), so clear it to avoid blocking future programmatic scrolls.
			_gotoPosition = -1;
			ClearScrollToRange();
		}

		void UpdateScrollBarVisibility()
		{
			if (ItemsView is CarouselView carousel)
			{
				// Mirror the legacy iOS controller and Android behavior: hide the scrollbars
				// when Loop is enabled, otherwise honor the user's ScrollBarVisibility settings.
				var horizontalVisibility = carousel.Loop ? ScrollBarVisibility.Never : carousel.HorizontalScrollBarVisibility;
				var verticalVisibility = carousel.Loop ? ScrollBarVisibility.Never : carousel.VerticalScrollBarVisibility;
				CollectionView.UpdateHorizontalScrollBarVisibility(horizontalVisibility);
				CollectionView.UpdateVerticalScrollBarVisibility(verticalVisibility);
			}
		}

		void ScrollToPosition(int goToPosition, int carouselPosition, bool animate, bool forceScroll = false)
		{
			if (ItemsView is not CarouselView carousel)
			{
				return;
			}

			if (ItemsSource is null || ItemsSource.ItemCount == 0 || goToPosition >= ItemsSource.ItemCount)
			{
				return;
			}

			if (_gotoPosition == -1 && (goToPosition != carouselPosition || forceScroll))
			{
				UICollectionViewScrollPosition uICollectionViewScrollPosition = IsHorizontal ? UICollectionViewScrollPosition.CenteredHorizontally : UICollectionViewScrollPosition.CenteredVertically;
				var goToIndexPath = GetScrollToIndexPath(goToPosition);

				if (!LayoutFactory2.IsIndexPathValid(goToIndexPath, CollectionView))
				{
					return;
				}

				_gotoPosition = goToPosition;
				// For a Position change, carousel.Position already holds the target.
				_gotoPositionOrigin = animate && carousel.Loop ? carouselPosition : -1;
				ClearScrollToRange();

				// This scroll (Position/CurrentItem changes, loop toggles) bypasses ScrollToRequested,
				// so it must clear/arm the MacCatalyst pending restore itself; otherwise it is not
				// protected from the silent contentOffset clamp.
#if MACCATALYST
				if (CollectionView is Items.MauiCollectionView mauiCV)
				{
					mauiCV.ClearPendingScrollRestore();
				}
#endif

				CollectionView.ScrollToItem(goToIndexPath, uICollectionViewScrollPosition, animate);

#if MACCATALYST
				if (!animate && CollectionView is Items.MauiCollectionView mauiCVAfter)
				{
					mauiCVAfter.SetPendingScrollRestore((int)goToIndexPath.Section, (int)goToIndexPath.Item, uICollectionViewScrollPosition);
				}
#endif
			}
		}

		internal void SetPosition(int position)
		{
			// Suppress spurious calls from UIKit scroll callbacks during a collection batch update
			if (_isInternalCollectionUpdate)
			{
				return;
			}

			if (ItemsView is not CarouselView carousel)
			{
				return;
			}

			if (ItemsSource is null || ItemsSource.ItemCount == 0)
			{
				return;
			}

			if (!InitialPositionSet || position == -1)
			{
				return;
			}

			if (_gotoPosition != -1)
			{
				if (position == _gotoPosition)
				{
					_gotoPosition = -1;
				}
				else
				{
					// Suppress intermediate positions while scrolling to target
					return;
				}
			}

			if (_scrollToTarget != -1)
			{
				if (ShouldSuppressScrollToPosition(position))
					return;

				if (position != _scrollToOrigin || (_isLoopItemScroll && (position == _scrollToTarget || IsUserScrolling())))
					ClearScrollToRange();
			}

			_lastSyncedPosition = position;
			ItemsView.SetValueFromRenderer(CarouselView.PositionProperty, position);
			SetCurrentItem(position);
			UpdateVisualStates();
		}

		internal void PrepareScrollTo(ScrollToRequestEventArgs args)
		{
			ClearScrollToRange();

			if (!args.IsAnimated || !InitialPositionSet || ItemsView is not CarouselView carousel || carousel.Loop)
			{
				return;
			}

			if (ItemsSource is null || ItemsSource.ItemCount == 0)
			{
				return;
			}

			var target = args.Mode == ScrollToMode.Position ? args.Index : GetIndexForItem(args.Item).Row;
			SetScrollToRange(carousel.Position, target);
		}

		internal void PrepareLoopScrollTo(ScrollToRequestEventArgs args, int target)
		{
			var replacesLoopItemScroll = _isLoopItemScroll;
			var previousRange = _replacedLoopScrollRange;
			if (previousRange is null)
			{
				if (_isLoopItemScroll)
					previousRange = (Math.Min(_scrollToOrigin, _scrollToTarget), Math.Max(_scrollToOrigin, _scrollToTarget));
				else if (_gotoPosition >= 0 && _gotoPositionOrigin >= 0)
					previousRange = (Math.Min(_gotoPositionOrigin, _gotoPosition), Math.Max(_gotoPositionOrigin, _gotoPosition));
			}
			ClearScrollToRange();

			if ((args.Mode != ScrollToMode.Element && !replacesLoopItemScroll) ||
				!InitialPositionSet || ItemsView is not CarouselView carousel)
				return;

			// A pending Position assignment has not yet moved the native view.
			var origin = _scrollDebounce is not null && _lastSyncedPosition >= 0
				? _lastSyncedPosition
				: carousel.Position;
			CancelPositionDebounce();
			_gotoPosition = -1;
			if (args.IsAnimated)
			{
				// The displayed page is also transient if Position already holds an unapplied value.
				if (origin != carousel.Position && target != origin)
					previousRange ??= (origin, origin);

				if (previousRange is { } range)
				{
					// Include the old path: UIKit can advance without reporting any exact intermediate page.
					_scrollToOrigin = origin;
					_scrollToTarget = target;
					_replacedLoopScrollRange = (Math.Min(Math.Min(range.Start, origin), target), Math.Max(Math.Max(range.End, origin), target));
				}
				else
				{
					SetScrollToRange(origin, target);
				}

				_isLoopItemScroll = _scrollToTarget != -1;
			}
		}

		internal bool ShouldSuppressLoopScrollToPosition(int position) =>
			(_isLoopItemScroll && ShouldSuppressScrollToPosition(position)) ||
			(_gotoPosition >= 0 && _gotoPositionOrigin >= 0 && position != _gotoPosition &&
			 (position == _gotoPositionOrigin || IsStrictlyBetween(position, _gotoPositionOrigin, _gotoPosition)) &&
			 !IsUserScrolling());

		bool ShouldSuppressScrollToPosition(int position) =>
			(_replacedLoopScrollRange is { } range
				? position != _scrollToTarget && position >= range.Start && position <= range.End
				: IsStrictlyBetween(position, _scrollToOrigin, _scrollToTarget)) && !IsUserScrolling();

		void SetScrollToRange(int origin, int target)
		{
			if (target < 0 || target >= ItemsSource.ItemCount || origin < 0 || Math.Abs(target - origin) < 2)
			{
				return;
			}

			_scrollToOrigin = origin;
			_scrollToTarget = target;
		}

		void ClearScrollToRange()
		{
			_scrollToOrigin = -1;
			_scrollToTarget = -1;
			_isLoopItemScroll = false;
			_replacedLoopScrollRange = null;
		}

		static bool IsStrictlyBetween(int value, int bound1, int bound2) =>
			value > Math.Min(bound1, bound2) && value < Math.Max(bound1, bound2);

		// Horizontal carousels scroll an orthogonal section scroller rather than the collection view,
		// and its drag callbacks don't reach this controller, so inspect the scroller hosting the cells.
		private protected virtual bool IsUserScrolling()
		{
			if (CollectionView is not UICollectionView collectionView)
			{
				return false;
			}

			if (IsInteracting(collectionView))
			{
				return true;
			}

			foreach (var cell in collectionView.VisibleCells)
			{
				if (cell.Superview is UIScrollView scroller && scroller != collectionView)
				{
					return IsInteracting(scroller);
				}
			}

			return false;

			static bool IsInteracting(UIScrollView scrollView) =>
				scrollView.Tracking || scrollView.Dragging || scrollView.Decelerating;
		}

		void SetCurrentItem(int carouselPosition)
		{
			if (ItemsView is not CarouselView carousel)
			{
				return;
			}

			if (ItemsSource is null || ItemsSource.ItemCount == 0)
			{
				return;
			}

			var item = GetItemAtIndex(NSIndexPath.FromItemSection(carouselPosition, _section));
			ItemsView?.SetValueFromRenderer(CarouselView.CurrentItemProperty, item);
			UpdateVisualStates();
		}

		internal void UpdateFromCurrentItem()
		{
			if (!InitialPositionSet)
				return;

			if (ItemsView is not CarouselView carousel)
			{
				return;
			}

			if (carousel.CurrentItem is null || ItemsSource is null || ItemsSource.ItemCount == 0)
			{
				return;
			}

			var currentItemIndex = GetIndexForItem(carousel.CurrentItem);
			if (currentItemIndex.Row < 0)
			{
				return;
			}

			if (currentItemIndex.Row == _gotoPosition)
			{
				_gotoPosition = -1;
			}

			ScrollToPosition(currentItemIndex.Row, carousel.Position, carousel.AnimateCurrentItemChanges);

			UpdateVisualStates();
		}

		void CancelPositionDebounce()
		{
			_scrollDebounce?.Cancel();
			_scrollDebounce?.Dispose();
			_scrollDebounce = null;
		}

		internal async void UpdateFromPosition()
		{
			if (!InitialPositionSet)
			{
				return;
			}

			if (ItemsView is not CarouselView carousel)
			{
				return;
			}

			if (ItemsSource is null || ItemsSource.ItemCount == 0)
			{
				return;
			}

			var currentItemIndex = GetIndexForItem(carousel.CurrentItem);
			var currentItemPosition = currentItemIndex.Row;
			var carouselPosition = carousel.Position;

			if (OperatingSystem.IsIOSVersionAtLeast(26))
			{
				CancelPositionDebounce();
				_scrollDebounce = new CancellationTokenSource();
				var token = _scrollDebounce.Token;

				try
				{
					// On iOS 26, UICollectionView can emit intermediate scroll callbacks before settling.
					// A slightly longer delay than UpdateInitialPosition's 100ms was empirically chosen
					// to ensure the scroll operation runs after those intermediate callbacks complete.
					await Task.Delay(100, token).ContinueWith(_ =>
					{
						MainThread.BeginInvokeOnMainThread(() =>
						{
							// Re-validate state after the delay to avoid operating on stale or disposed views
							if (token.IsCancellationRequested || !InitialPositionSet)
							{
								return;
							}

							_scrollDebounce?.Dispose();
							_scrollDebounce = null;

							if (ItemsView is not CarouselView currentCarousel)
							{
								return;
							}

							if (ItemsSource is null || ItemsSource.ItemCount == 0)
							{
								return;
							}

							var updatedCurrentItemPosition = GetIndexForItem(currentCarousel.CurrentItem).Row;
							var updatedCarouselPosition = currentCarousel.Position;

							// CurrentItem can be null here (e.g. cleared by UpdateItemsSource during a ViewModel
							// swap), giving -1. Bailing out avoids a spurious ScrollToPosition that would re-sync
							// Position and corrupt _lastSyncedPosition, causing the position to drift each cycle.
							if (updatedCurrentItemPosition < 0)
							{
								return;
							}

							ScrollToPosition(updatedCarouselPosition, updatedCurrentItemPosition, currentCarousel.AnimatePositionChanges);
						});
					}, token);
				}
				catch (OperationCanceledException)
				{
					// Expected when a newer UpdateFromPosition call cancels this one
				}
			}
			else
			{
				ScrollToPosition(carouselPosition, currentItemPosition, carousel.AnimatePositionChanges);
			}

			// SetCurrentItem(carouselPosition);
		}

		async Task UpdateInitialPosition()
		{
			if (ItemsView is not CarouselView carousel)
			{
				return;
			}

			if (!ItemsView.IsVisible)
			{
				// If the CarouselView is not visible we don't want to set the initial position
				// since it will be set when the CarouselView becomes visible
				return;
			}

			if (ItemsSource is null)
			{
				return;
			}

			if (InitialPositionSet)
			{
				return;
			}

			await Task.Delay(100).ContinueWith(_ =>
			{
				MainThread.BeginInvokeOnMainThread(() =>
				{
					if (!IsViewLoaded)
					{
						return;
					}

					if (ItemsSource is null || ItemsSource.ItemCount == 0)
					{
						return;
					}

					InitialPositionSet = true;

					int position = carousel.Position;
					var currentItem = carousel.CurrentItem;

					// Position and CurrentItem are only kept in sync while the handler is attached, so
					// they can disagree once the view re-attaches (e.g. when navigating back from another
					// page). Decide which one to honor:
					//  - If Position changed while we were detached (the user/binding moved it), honor
					//    Position so the explicit value isn't lost.
					//  - Otherwise fall back to CurrentItem's current index, which keeps the same item
					//    visible when the collection was mutated (e.g. items removed) while we were away.
					bool positionChangedWhileDetached = _lastSyncedPosition != -1 && position != _lastSyncedPosition;

					if (!positionChangedWhileDetached && currentItem != null)
					{
						var positionCurrentItem = ItemsSource.GetIndexForItem(currentItem).Row;
						if (positionCurrentItem != -1)
						{
							position = positionCurrentItem;
						}
					}

					var projectedPosition = LoopItemsSource.Loop
						? GetScrollToIndexPath(position) // We need to set the position to the correct position since we added 1 item at the beginning
						: NSIndexPath.FromItemSection(position, _section);

					var uICollectionViewScrollPosition = IsHorizontal ? UICollectionViewScrollPosition.CenteredHorizontally : UICollectionViewScrollPosition.CenteredVertically;

					if (!LayoutFactory2.IsIndexPathValid(projectedPosition, CollectionView))
					{
						return;
					}

					// This scroll bypasses ScrollToRequested, so it must clear/arm the MacCatalyst
					// pending restore itself; otherwise it is not protected from the silent
					// contentOffset clamp.
#if MACCATALYST
					if (CollectionView is Items.MauiCollectionView mauiCV)
					{
						mauiCV.ClearPendingScrollRestore();
					}
#endif

					CollectionView.ScrollToItem(projectedPosition, uICollectionViewScrollPosition, false);

#if MACCATALYST
					if (CollectionView is Items.MauiCollectionView mauiCVAfter)
					{
						mauiCVAfter.SetPendingScrollRestore((int)projectedPosition.Section, (int)projectedPosition.Item, uICollectionViewScrollPosition);
					}
#endif

					//Set the position on VirtualView to update the CurrentItem also
					SetPosition(position);

					UpdateVisualStates();
				});
			});
		}

		internal void UpdateVisualStates()
		{
			if (ItemsView is not CarouselView carousel)
			{
				return;
			}

			// We aren't ready to update the visual states yet
			if (_oldViews is null)
			{
				return;
			}

			var cells = CollectionView.VisibleCells;

			List<View> newViews;
			if (_visualStatesUpdateDepth == 0 && _spareViews is not null)
			{
				newViews = _spareViews;
				_spareViews = null;
			}
			else
			{
				newViews = new List<View>();
			}

			_visualStatesUpdateDepth++;

			var carouselPosition = carousel.Position;
			var previousPosition = carouselPosition - 1;
			var nextPosition = carouselPosition + 1;

			foreach (var cell in cells)
			{
				if (!((cell as TemplatedCell2)?.PlatformHandler?.VirtualView is View itemView))
				{
					_visualStatesUpdateDepth--;
					return;
				}

				var item = itemView.BindingContext;
				var pos = GetVisualStateIndexForItem(item);

				if (pos == carouselPosition)
				{
					VisualStateManager.GoToState(itemView, CarouselView.CurrentItemVisualState);
				}
				else if (pos == previousPosition)
				{
					VisualStateManager.GoToState(itemView, CarouselView.PreviousItemVisualState);
				}
				else if (pos == nextPosition)
				{
					VisualStateManager.GoToState(itemView, CarouselView.NextItemVisualState);
				}
				else
				{
					VisualStateManager.GoToState(itemView, CarouselView.DefaultItemVisualState);
				}

				newViews.Add(itemView);

				if (!carousel.VisibleViews.Contains(itemView))
				{
					carousel.VisibleViews.Add(itemView);
				}
			}

			var oldViews = _oldViews;
			foreach (var itemView in oldViews)
			{
				if (!newViews.Contains(itemView))
				{
					VisualStateManager.GoToState(itemView, CarouselView.DefaultItemVisualState);
					if (carousel.VisibleViews.Contains(itemView))
					{
						carousel.VisibleViews.Remove(itemView);
					}
				}
			}

			_oldViews = newViews;

			if (--_visualStatesUpdateDepth == 0)
			{
				oldViews.Clear();
				_spareViews = oldViews;
			}
		}

		// Returns GetIndexForItem(item).Row without allocating an NSIndexPath for every visible cell on every layout pass.
		// GetIndexForItem is public virtual, so it is only bypassed when it cannot have been overridden.
		int GetVisualStateIndexForItem(object item)
		{
			if (GetType() == typeof(CarouselViewController2))
			{
				if (ItemsSource is Items.ListSource listSource)
				{
					return listSource.IndexOfItem(item);
				}

				if (ItemsSource is Items.ObservableItemsSource observableSource)
				{
					return observableSource.IndexOfItem(item);
				}
			}

			return (int)GetIndexForItem(item).Row;
		}

		internal protected override void UpdateVisibility()
		{
			if (ItemsView.IsVisible)
			{
				CollectionView.Hidden = false;
			}
			else
			{
				CollectionView.Hidden = true;
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_carouselViewLoopManager?.Dispose();
				_carouselViewLoopManager = null;
				if (_orientationObserver is not null)
				{
					NSNotificationCenter.DefaultCenter.RemoveObserver(_orientationObserver);
					_orientationObserver = null;
				}
				CancelPositionDebounce();
			}

			base.Dispose(disposing);
		}
	}

	class CarouselViewLoopManager : IDisposable
	{
		int _section = 0;
		Items.ILoopItemsViewSource _itemsSource;
		bool _disposed;

		public CarouselViewLoopManager()
		{

		}
		protected virtual void Dispose(bool disposing)
		{
			if (!_disposed)
			{
				if (disposing)
				{
					_itemsSource = null;
				}

				_disposed = true;
			}
		}

		public void Dispose()
		{
			Dispose(disposing: true);
			GC.SuppressFinalize(this);
		}

		public NSIndexPath GetCorrectedIndexPathFromIndex(int index)
		{
			return NSIndexPath.FromItemSection(index + 1, _section);
		}

		public int GetCorrectedIndexFromIndexPath(NSIndexPath indexPath)
		{
			if (indexPath.Row == 0)
			{
				return Math.Max(0, _itemsSource.ItemCount - 1);
			}
			else if (indexPath.Row == _itemsSource.ItemCount + 1)
			{
				return 0;
			}
			else
			{
				return Math.Max(0, indexPath.Row - 1);
			}
		}

		public void SetItemsSource(Items.ILoopItemsViewSource itemsSource) => _itemsSource = itemsSource;
	}
}
