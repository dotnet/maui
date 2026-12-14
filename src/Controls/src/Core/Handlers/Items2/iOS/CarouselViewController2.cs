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
		bool _orientationChangePending;
		bool _rotationRequestPendingAfterInteraction;
		bool _isResizing = false;
		bool _applyingBoundsRestoration;
		bool _pagingAxisChanged;
		BoundsSelectionAnimation _boundsSelectionAnimation;
		bool _deferredForcedBoundsScroll;
		UICollectionViewScrollPosition? _boundsScrollToAlignment;
		CGSize _lastBoundsSize = CGSize.Empty;
		int _positionBeforeBoundsChange = -1;
		(Items.IItemsViewSource Source, int Position, object Item)? _boundsSelectionSync;
		ScrollToRequestEventArgs _boundsRestorationRequest;
		bool _deferBoundsRestorationScroll;
		bool _isUpdating = false;
		bool _isInternalCollectionUpdate = false;
		bool _isResettingSourceOffset;
		bool _isReloadingSource;
		(bool Preserve, bool RequiresSingleton) _sourceResetScrollOrder;
		(Items.IItemsViewSource Source, int Position)? _sourceResetPositionSync;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The reset scope holds the source only during synchronous notification or offset repair and restores the previous value in finally.")]
		(Items.IItemsViewSource Source, bool IsOffsetRepair)? _sourceResetScope;
		int _sourceResetScrollTarget = -1;
		int _section = 0;
		bool _wasDetachedFromWindow = false;
		int _gotoPosition = -1;
		bool _gotoPositionIsSourceReset;
		// Horizontal native callbacks still own selection completion, but explicit requests must cancel the reset target.
		bool _gotoPositionIsHorizontalSourceReset;
		bool _sourceResetTargetFromPosition;
		bool _gotoPositionIsAnimated;
		// Bounds of an in-flight animated ScrollTo. Non-looping carousels suppress transient
		// page notifications between these bounds.
		int _scrollToOrigin = -1;
		int _scrollToTarget = -1;
		bool _scrollToIsSourceReset;
		bool _scrollToSupersedesSourceResetCurrentItem;
		UICollectionViewScrollPosition _scrollToAlignment;
		// Native cell callbacks still require loop-index mapping after detachment.
		CarouselViewLoopManager _carouselViewLoopManager;
		CancellationTokenSource _scrollDebounce;
		int _positionDebounceCurrentItem = -1;
		int _sourceResetDebounceOrigin = -1;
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
			if (InitialPositionSet && !_isUpdating)
			{
				// A notification is only a hint; device orientation can change without a layout transition.
				_orientationChangePending = true;
			}
		}

		void CapturePositionBeforeBoundsChange()
		{
			// A completed restoration may still be filtering native callbacks, but a new resize needs a fresh target.
			if (_positionBeforeBoundsChange < 0 || (!_isRotating && !_isResizing))
			{
				// On iOS 26 Position can change before its debounced native scroll starts.
				if (_scrollDebounce is not null && ItemsView is CarouselView carousel &&
					ItemsSource is { } source && carousel.Position >= 0 && carousel.Position < source.ItemCount &&
					GetIndexForItem(carousel.CurrentItem).Row is var currentItemPosition &&
					(_sourceResetDebounceOrigin >= 0 || (currentItemPosition >= 0 && currentItemPosition != carousel.Position)))
				{
					_positionBeforeBoundsChange = carousel.Position;
					_boundsSelectionAnimation = carousel.AnimatePositionChanges
						? BoundsSelectionAnimation.Captured : BoundsSelectionAnimation.None;
					return;
				}

				if (_scrollToTarget >= 0)
				{
					_positionBeforeBoundsChange = _scrollToTarget;
					_boundsSelectionAnimation = BoundsSelectionAnimation.Captured;
					_boundsScrollToAlignment = _scrollToAlignment;
					return;
				}

				// CurrentItem changes leave Position unchanged until the animated scroll completes.
				_positionBeforeBoundsChange = _gotoPosition >= 0
					? _gotoPosition
					: (ItemsView as CarouselView)?.Position ?? -1;
				_boundsSelectionAnimation = _gotoPosition >= 0 && _gotoPositionIsAnimated
					? BoundsSelectionAnimation.Captured : BoundsSelectionAnimation.None;
			}
		}

		public override void ViewWillLayoutSubviews()
		{
			UpdateResizeState();
			base.ViewWillLayoutSubviews();

			UpdateVisualStates();
		}

		internal void UpdateResizeState()
		{
			var boundsSize = CollectionView.Bounds.Size;
			// Bounds can change without an orientation notification, so detect resizing here as well.
			if (InitialPositionSet && !_isUpdating && _lastBoundsSize != CGSize.Empty && boundsSize != _lastBoundsSize)
			{
				CapturePositionBeforeBoundsChange();
				_isResizing = true;
				_pagingAxisChanged |= IsHorizontal
					? boundsSize.Width != _lastBoundsSize.Width
					: boundsSize.Height != _lastBoundsSize.Height;
				_isRotating |= _orientationChangePending;
				_orientationChangePending = false;
			}

			_lastBoundsSize = boundsSize;
		}

		public override async void ViewDidLayoutSubviews()
		{
			base.ViewDidLayoutSubviews();
			if (_applyingBoundsRestoration)
			{
				return;
			}

			if (_isUpdating && (_orientationChangePending || _rotationRequestPendingAfterInteraction))
			{
				// Reload can lay out synchronously before the replacement selection is ready.
				View.SetNeedsLayout();
				return;
			}

			bool orientationChangePending = _orientationChangePending;
			_orientationChangePending = false;
			await UpdateInitialPosition();

			bool restoreBounds = IsRotatingOrResizing();
			if (_rotationRequestPendingAfterInteraction)
			{
				CancelBoundsChangeRestoration();
				SendRotationScrollRequestWithoutRestoration(deferNativeScroll: true);
			}
			else if (restoreBounds)
			{
				_applyingBoundsRestoration = true;
				try
				{
					BoundsSizeChanged();
				}
				finally
				{
					_applyingBoundsRestoration = false;
				}
			}
			else if (orientationChangePending)
			{
				SendRotationScrollRequestWithoutRestoration(IsScrollInteractionActive());
			}
		}

		void SendRotationScrollRequestWithoutRestoration(bool deferNativeScroll)
		{
			if (InitialPositionSet && ItemsView is CarouselView carousel && carousel.Position >= 0)
			{
				// The notification is independent of whether the built-in handler can recenter safely.
				deferNativeScroll = deferNativeScroll || _gotoPosition >= 0 || _scrollToTarget >= 0 ||
					_scrollDebounce is not null ||
					ItemsSource is not { } source || carousel.Position >= source.ItemCount ||
					carousel.Position != _lastSyncedPosition;
				SendRotationScrollRequest(carousel, carousel.Position, deferNativeScroll);
			}
		}

		void CancelUnavailableBoundsRestoration()
		{
			bool notifyRotation = _isRotating;
			CancelBoundsChangeRestoration();
			if (notifyRotation)
			{
				SendRotationScrollRequestWithoutRestoration(deferNativeScroll: true);
			}
		}

		void SendRotationScrollRequest(CarouselView carousel, int position, bool deferNativeScroll = false)
		{
			var request = new ScrollToRequestEventArgs(position, -1, Controls.ScrollToPosition.Center, false);
			var previousRequest = _boundsRestorationRequest;
			var previousDeferNativeScroll = _deferBoundsRestorationScroll;
			_boundsRestorationRequest = request;
			_deferBoundsRestorationScroll = deferNativeScroll;
			try
			{
				carousel.SendScrollToRequested(request);
			}
			finally
			{
				_boundsRestorationRequest = previousRequest;
				_deferBoundsRestorationScroll = previousDeferNativeScroll;
			}
		}

		void BoundsSizeChanged()
		{
			if (ItemsView is not CarouselView carousel || ItemsSource is null || ItemsSource.ItemCount == 0)
			{
				CancelUnavailableBoundsRestoration();
				return;
			}

			var position = _positionBeforeBoundsChange >= 0
				? _positionBeforeBoundsChange
				: carousel.Position;
			if (position < 0 || position >= ItemsSource.ItemCount)
			{
				CancelUnavailableBoundsRestoration();
				return;
			}

			if (!_isRotating && !_pagingAxisChanged && _boundsSelectionAnimation == BoundsSelectionAnimation.None && !_deferredForcedBoundsScroll &&
				_gotoPosition < 0 && _scrollToTarget < 0 &&
				position == carousel.Position &&
				Equals(ItemsSource[NSIndexPath.FromItemSection(position, _section)], carousel.CurrentItem))
			{
				// A cross-axis-only resize does not need to center an already selected page.
				CancelBoundsChangeRestoration();
				return;
			}

			var indexPath = GetScrollToIndexPath(position);
			if (!LayoutFactory2.IsIndexPathValid(indexPath, CollectionView))
			{
				CancelUnavailableBoundsRestoration();
				return;
			}

			bool restoreNatively = !_isRotating;
			if (_isRotating)
			{
				// Notify listeners of the captured destination without jumping there before replay.
				var deferNativeScroll = ShouldReplayBoundsSelectionAnimation();
				SendRotationScrollRequest(carousel, position, deferNativeScroll);
				if (_positionBeforeBoundsChange >= 0 &&
					(deferNativeScroll || _boundsSelectionAnimation == BoundsSelectionAnimation.FreshRequest ||
						_deferredForcedBoundsScroll || _positionBeforeBoundsChange != position))
				{
					// A hook can reload the loop mapping without changing the logical position.
					position = _positionBeforeBoundsChange;
					if (ItemsSource is null || position >= ItemsSource.ItemCount)
					{
						CancelBoundsChangeRestoration();
						return;
					}

					indexPath = GetScrollToIndexPath(position);
					if (!LayoutFactory2.IsIndexPathValid(indexPath, CollectionView))
					{
						CancelBoundsChangeRestoration();
						return;
					}

					restoreNatively = true;
				}
			}

			if (TryReplayBoundsSelectionAnimation())
			{
				return;
			}

			if (restoreNatively)
			{
				var restoringSource = ItemsSource;
				// Only rotation raised ScrollToRequested before resize handling existed; keep resize-only and
				// hook-correction restoration internal so the public event frequency does not increase.
				var scrollPosition = IsHorizontal
					? UICollectionViewScrollPosition.CenteredHorizontally
					: UICollectionViewScrollPosition.CenteredVertically;

#if MACCATALYST
				var mauiCollectionView = CollectionView as Items.MauiCollectionView;
#endif

				for (int attempt = 0; ; attempt++)
				{
					bool restoringLoop = carousel.Loop;
#if MACCATALYST
					mauiCollectionView?.ClearPendingScrollRestore();
#endif
					CollectionView.ScrollToItem(indexPath, scrollPosition, false);

					if (!ReferenceEquals(ItemsView, carousel) || !ReferenceEquals(ItemsSource, restoringSource) ||
						!IsRotatingOrResizing())
					{
						return;
					}

					if (_positionBeforeBoundsChange == position && carousel.Loop == restoringLoop)
					{
						break;
					}

					// Honor the first Scrolled redirect now, but don't let alternating callbacks starve layout.
					if (attempt != 0)
					{
						_isRotating = false;
						_isResizing = true;
						CollectionView.SetNeedsLayout();
						return;
					}

					position = _positionBeforeBoundsChange;
					if (position < 0 || position >= restoringSource.ItemCount)
					{
						CancelBoundsChangeRestoration();
						return;
					}

					indexPath = GetScrollToIndexPath(position);
					if (!LayoutFactory2.IsIndexPathValid(indexPath, CollectionView))
					{
						CancelBoundsChangeRestoration();
						return;
					}

					if (TryReplayBoundsSelectionAnimation())
					{
						return;
					}
				}

#if MACCATALYST
				mauiCollectionView?.SetPendingScrollRestore((int)indexPath.Section, (int)indexPath.Item, scrollPosition);
#endif
			}

			// Native restoration is complete. Selection callbacks may now request a different item.
			_isRotating = false;
			_isResizing = false;
			_pagingAxisChanged = false;
			_boundsSelectionAnimation = BoundsSelectionAnimation.None;
			_deferredForcedBoundsScroll = false;
			_boundsScrollToAlignment = null;
			if (_positionBeforeBoundsChange == position && ItemsSource is { } source && position < source.ItemCount)
			{
				if (_sourceResetDebounceOrigin >= 0 && carousel.Position == position)
				{
					CancelPositionDebounce();
				}

				// A PositionChanged redirect must still be able to establish selection in the new source.
				var sourceReset = _scrollToTarget == position && _scrollToIsSourceReset &&
					carousel.CurrentItem is null ? source : null;
				SetScrollTarget(position);
				var previous = _boundsSelectionSync;
				_boundsSelectionSync = (source, position, source[NSIndexPath.FromItemSection(position, _section)]);
				try
				{
					SetPosition(position, sourceReset);
					if (IsHorizontal && _positionBeforeBoundsChange == position && carousel.Position == position &&
						ReferenceEquals(source, ItemsSource) && ReferenceEquals(carousel, ItemsView) &&
						!_isRotating && !_isResizing && IsAtNativeScrollDestination(position))
					{
						_positionBeforeBoundsChange = -1;
					}
				}
				finally
				{
					_boundsSelectionSync = previous;
				}
			}

			bool TryReplayBoundsSelectionAnimation()
			{
				if (!ShouldReplayBoundsSelectionAnimation())
				{
					return false;
				}

				bool sourceResetFromPosition = carousel.Position == position &&
					(_sourceResetDebounceOrigin >= 0 || (_gotoPosition == position && _sourceResetTargetFromPosition));
				bool sourceReset = sourceResetFromPosition ||
					(_gotoPosition == position && (_gotoPositionIsSourceReset || _gotoPositionIsHorizontalSourceReset) &&
						ItemsSource is { } resetSource &&
						IsCurrentSourceResetTarget(carousel, resetSource, position, _sourceResetTargetFromPosition));
				CancelPositionDebounce();
				var alignment = _boundsScrollToAlignment;
				CancelBoundsChangeRestoration();
				if (alignment is { } nativeAlignment)
				{
					// Replay the original native request without raising the public event again.
					ReplayAnimatedScrollToItem(indexPath, nativeAlignment);
				}
				else
				{
					_gotoPosition = -1;
					ScrollToPosition(position, carousel.Position, true, forceScroll: true, sourceReset: sourceReset,
						sourceResetFromPosition: sourceResetFromPosition);
				}
				return true;
			}
		}

		internal virtual void ReplayAnimatedScrollToItem(NSIndexPath indexPath, UICollectionViewScrollPosition alignment) =>
			CollectionView.ScrollToItem(indexPath, alignment, true);

		internal virtual void ScrollToSelection(NSIndexPath indexPath, UICollectionViewScrollPosition alignment, bool animated) =>
			CollectionView.ScrollToItem(indexPath, alignment, animated);

		public override void DraggingStarted(UIScrollView scrollView)
		{
			DragStartPosition = ItemsView?.Position ?? -1;
			CancelAnimatedSourceResetScroll();
			if (_sourceResetDebounceOrigin >= 0)
			{
				CancelPositionDebounce();
			}
			//	_isDragging = true;
			CancelBoundsChangeRestoration(preserveRotationRequest: true);
			ClearScrollToRange();
			ItemsView?.SetIsDragging(true);
		}

		public override void DraggingEnded(UIScrollView scrollView, bool willDecelerate)
		{
			DragStartPosition = -1;
			ItemsView?.SetIsDragging(false);
		}

		private protected override bool ShouldResetContentOffsetAfterReload =>
			!InitialPositionSet || IsHorizontal ||
			(_sourceResetScrollOrder.Preserve &&
				(ItemsSource is { ItemCount: 1 } || (!_sourceResetScrollOrder.RequiresSingleton && ItemsView?.Loop != true))) ||
			ItemsSource is not { ItemCount: > 0 };

		public override void UpdateItemsSource()
		{
			var current = ItemsView;
			var sourceVersion = ++_sourceReplacementVersion;
			var verticalPeek = current?.PeekAreaInsets.VerticalThickness ?? 0;
			bool negativePeek = verticalPeek < 0;
			bool needsSingletonReplacement = negativePeek ||
				(verticalPeek > 0 && current?.Loop == true && ItemsSource is not { ItemCount: 1 });
			// Negative peek can leave page zero away from the origin. For a looping
			// replacement singleton, every new native page represents the same item regardless of the old count.
			// A hint alone does not change paging geometry for a settled non-loop or singleton loop.
			bool preserveScrollOrder = InitialPositionSet && !IsHorizontal &&
				current is { ItemsLayout: LinearItemsLayout } &&
				(negativePeek
					? CollectionView.Window is not null && (current.Loop || ItemsSource is { ItemCount: 1 })
					: verticalPeek >= 0) &&
				!_isRotating && !_isResizing && _positionBeforeBoundsChange < 0 &&
				_gotoPosition < 0 && _scrollToTarget < 0 && _scrollDebounce is null && !IsScrollInteractionActive() &&
				(!_orientationChangePending ||
					(_lastBoundsSize != CGSize.Empty && CollectionView.Bounds.Size == _lastBoundsSize &&
						(!current.Loop || (verticalPeek >= 0 && ItemsSource is { ItemCount: 1 }))));
			// Only peek along the paging axis changes the first page's native offset.
			bool resetNativeOffset = current is not null &&
				(current.Position != 0 ||
					_gotoPosition >= 0 || _scrollToTarget >= 0 || _positionBeforeBoundsChange >= 0 ||
					(!IsHorizontal && CollectionView.ContentOffset.Y != 0) ||
					(InitialPositionSet && IsScrollInteractionActive()) ||
					(IsHorizontal ? current.PeekAreaInsets.HorizontalThickness : verticalPeek) != 0);
			var previousCurrentItem = current?.CurrentItem;
			UnsubscribeCollectionItemsSourceChanged(ItemsSource);
			_isUpdating = true;
			// Pending targets belong to the old source, but an undelivered rotation request does not.
			CancelPositionDebounce();
			bool pendingOrientation = _orientationChangePending || (_isRotating && !_applyingBoundsRestoration);
			CancelBoundsChangeRestoration(preserveRotationRequest: _rotationRequestPendingAfterInteraction);
			_orientationChangePending = pendingOrientation && !_rotationRequestPendingAfterInteraction;
			_gotoPosition = -1;
			ClearScrollToRange();
			bool wasReloadingSource = _isReloadingSource;
			var previousScrollOrder = _sourceResetScrollOrder;
			_isReloadingSource = true;
			_sourceResetScrollOrder = (preserveScrollOrder, needsSingletonReplacement);
			try
			{
				base.UpdateItemsSource();
				if (_sourceReplacementVersion != sourceVersion || !ReferenceEquals(ItemsView, current))
				{
					return;
				}

				if (InitialPositionSet && UsesOrthogonalSectionScrolling)
				{
					// Establish the replacement layout before selection notifications can start an animation.
					var reloadedSource = ItemsSource;
					CollectionView.LayoutIfNeeded();
					if (!ReferenceEquals(ItemsView, current) || !ReferenceEquals(ItemsSource, reloadedSource))
					{
						return;
					}
				}
			}
			finally
			{
				_isReloadingSource = wasReloadingSource;
				_sourceResetScrollOrder = previousScrollOrder;
			}
			//we don't need to Subscribe because base calls CreateItemsViewSource
			_carouselViewLoopManager?.SetItemsSource(LoopItemsSource);
			ItemsVersion++;
			ResetSectionScrollTracking();

			if (InitialPositionSet && ItemsView is CarouselView carousel)
			{
				var resetSource = ItemsSource;
				var reloadTarget = _gotoPosition;
				bool reloadFromPosition = _sourceResetTargetFromPosition;
				var reloadItem = carousel.CurrentItem;
				if (!IsHorizontal && _scrollDebounce is null && reloadTarget >= 0 &&
					(reloadFromPosition || (reloadItem is not null && !ReferenceEquals(previousCurrentItem, reloadItem))) &&
					IsCurrentSourceResetTarget(carousel, resetSource, reloadTarget, reloadFromPosition))
				{
					// Scrolled can request selection while native arrivals are suppressed.
					_isUpdating = false;
					if (!_gotoPositionIsAnimated)
					{
						CollectionView.LayoutIfNeeded();
					}

					if (!ReferenceEquals(ItemsView, carousel) || !ReferenceEquals(ItemsSource, resetSource) ||
						_gotoPosition != reloadTarget || _scrollDebounce is not null ||
						_sourceResetTargetFromPosition != reloadFromPosition ||
						(!reloadFromPosition && !ReferenceEquals(carousel.CurrentItem, reloadItem)) ||
						!IsCurrentSourceResetTarget(carousel, resetSource, reloadTarget, reloadFromPosition))
					{
						return;
					}

					if (IsAtNativeScrollDestination(reloadTarget))
					{
						CompleteScrollRedirect(reloadTarget, canSupersedeCurrentItem: reloadFromPosition);
					}
					else if (_gotoPositionIsAnimated)
					{
						_gotoPositionIsSourceReset = true;
						if (!reloadFromPosition)
						{
							_lastSyncedPosition = carousel.Position;
						}
					}
					else
					{
						_gotoPosition = -1;
						ScrollToPosition(reloadTarget, carousel.Position, false, forceScroll: true, sourceReset: true,
							sourceResetFromPosition: reloadFromPosition);
					}
					return;
				}

				if (!IsHorizontal && _scrollToTarget >= 0 && !_scrollToIsSourceReset)
				{
					// An animated public request can have reached a clamped edge without an arrival.
					var target = _scrollToTarget;
					var alignment = _scrollToAlignment;
					_scrollToIsSourceReset = true;
					_scrollToSupersedesSourceResetCurrentItem = true;
					_isUpdating = false;
					CollectionView.LayoutIfNeeded();
					if (ReferenceEquals(ItemsView, carousel) && ReferenceEquals(ItemsSource, resetSource) &&
						_scrollToIsSourceReset && _scrollToTarget == target && _scrollToAlignment == alignment &&
						!IsScrollInteractionActive() && IsAtNativeScrollDestination(target, alignment))
					{
						CompleteScrollRedirect(target, canSupersedeCurrentItem: true);
					}
					return;
				}

				var scrollTarget = NotifyReset(CarouselView.CurrentItemProperty, null);
				// The null notification can synchronously start a scroll into the replacement source.
				// Leave that request (or a selection already committed by UIKit) in control.
				if (!ReferenceEquals(ItemsView, carousel) || !ReferenceEquals(ItemsSource, resetSource))
				{
					_isUpdating = false;
					return;
				}

				if (_gotoPosition >= 0 || _scrollToTarget >= 0 || _sourceResetDebounceOrigin >= 0 ||
					(carousel.CurrentItem is { } currentItem &&
						resetSource.ItemCount > 0 &&
						GetIndexForItem(currentItem).Row == carousel.Position))
				{
					// When CurrentItem supersedes Position, detaching before arrival must not
					// mistake that superseded Position for an edit made while detached.
					if (InitialPositionSet && _gotoPosition >= 0 &&
						(_gotoPositionIsSourceReset || _gotoPositionIsHorizontalSourceReset) &&
						!_sourceResetTargetFromPosition)
					{
						_lastSyncedPosition = carousel.Position;
					}

					_isUpdating = false;
					return;
				}

				if (CompleteScrollRedirect(scrollTarget))
				{
					return;
				}

				// Position 0 is the new source's baseline, including when a CurrentItem
				// listener starts an animation that has not updated Position before detach.
				_lastSyncedPosition = 0;
				scrollTarget = NotifyReset(CarouselView.PositionProperty, 0);

				// PositionChanged runs before the mapper and can redirect the replacement.
				if (!ReferenceEquals(ItemsView, carousel) || !ReferenceEquals(ItemsSource, resetSource) ||
					_gotoPosition >= 0 || _scrollToTarget >= 0 || _sourceResetDebounceOrigin >= 0)
				{
					_isUpdating = false;
					return;
				}

				if (CompleteScrollRedirect(scrollTarget, canSupersedeCurrentItem: true))
				{
					return;
				}

				if (resetSource.ItemCount > 0 && carousel.CurrentItem is { } selectedItem &&
					GetIndexForItem(selectedItem).Row > 0)
				{
					_isUpdating = false;
					return;
				}

				// Native offset repair must not publish the default selection before the app can redirect it.
				if (resetSource.ItemCount > 0)
				{
					var sourceOffsetRepairTarget = resetNativeOffset || carousel.Loop
						? RepairNativeOffsetAfterSourceReset(carousel, resetSource)
						: -1;

					if (!ReferenceEquals(ItemsView, carousel) || !ReferenceEquals(ItemsSource, resetSource))
					{
						_isUpdating = false;
						return;
					}

					if (CompleteScrollRedirect(sourceOffsetRepairTarget, canSupersedeCurrentItem: true))
					{
						return;
					}

					// A settled first page may not produce a native scroll callback after reload.
					CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
					{
						if (InitialPositionSet && ReferenceEquals(ItemsView, carousel) &&
							ReferenceEquals(ItemsSource, resetSource) && carousel.CurrentItem is null &&
							carousel.Position == 0 && _gotoPosition < 0 && _scrollToTarget < 0 &&
							_positionBeforeBoundsChange < 0 && !IsScrollInteractionActive())
						{
							SetPosition(0);
						}
					});
				}

				int NotifyReset(BindableProperty property, object value)
				{
					var previousScope = _sourceResetScope;
					var previousScrollTarget = _sourceResetScrollTarget;
					_sourceResetScope = (resetSource, false);
					_sourceResetScrollTarget = -1;
					try
					{
						if (property == CarouselView.PositionProperty)
						{
							WriteSourceResetPosition(carousel, resetSource, (int)value);
						}
						else
						{
							carousel.SetValueFromRenderer(property, value);
						}
						return _sourceResetScrollTarget;
					}
					finally
					{
						_sourceResetScope = previousScope;
						_sourceResetScrollTarget = previousScrollTarget;
					}
				}

				bool CompleteScrollRedirect(int target, bool canSupersedeCurrentItem = false)
				{
					if (target < 0 || target >= resetSource.ItemCount)
					{
						return false;
					}

					_isUpdating = false;
					var previousSync = _boundsSelectionSync;
					// The logical path may share a wrapper with an enclosing native scroll.
					var indexPath = NSIndexPath.FromItemSection(target, _section);
					var item = resetSource[indexPath];
					_boundsSelectionSync = (resetSource, target, item);
					try
					{
						// A later public ScrollTo can replace a CurrentItem request recorded during the reset.
						bool supersedesCurrentItem = canSupersedeCurrentItem &&
							carousel.CurrentItem is { } previousItem && !ReferenceEquals(item, previousItem);
						SetPosition(target, resetSource, supersedesSourceResetCurrentItem: supersedesCurrentItem);
					}
					finally
					{
						_boundsSelectionSync = previousSync;
					}
					return true;
				}
			}

			_isUpdating = false;
		}

		void WriteSourceResetPosition(CarouselView carousel, Items.IItemsViewSource source, int position)
		{
			var previousSync = _sourceResetPositionSync;
			_sourceResetPositionSync = (source, position);
			try
			{
				carousel.SetValueFromRenderer(CarouselView.PositionProperty, position);
			}
			finally
			{
				_sourceResetPositionSync = previousSync;
			}
		}

		int RepairNativeOffsetAfterSourceReset(CarouselView carousel, Items.IItemsViewSource source)
		{
			// Native layout can report either the old orthogonal offset or page zero.
			bool wasResettingSourceOffset = _isResettingSourceOffset;
			var previousScope = _sourceResetScope;
			var previousScrollTarget = _sourceResetScrollTarget;
			_isResettingSourceOffset = true;
			_sourceResetScope = (source, true);
			_sourceResetScrollTarget = -1;
			try
			{
				CollectionView.LayoutIfNeeded();

				if (!ReferenceEquals(ItemsView, carousel) || !ReferenceEquals(ItemsSource, source))
				{
					return -1;
				}

				// Layout itself may have notified a listener, which has already moved the carousel.
				if (HasSourceResetScrollRedirect())
				{
					return _sourceResetScrollTarget;
				}

				var indexPath = GetScrollToIndexPath(0);
				if (!LayoutFactory2.IsIndexPathValid(indexPath, CollectionView))
				{
					return -1;
				}

				var scrollPosition = IsHorizontal
					? UICollectionViewScrollPosition.CenteredHorizontally
					: UICollectionViewScrollPosition.CenteredVertically;

#if MACCATALYST
				var mauiCollectionView = CollectionView as Items.MauiCollectionView;
				bool loop = carousel.Loop;
				int section = (int)indexPath.Section;
				int item = (int)indexPath.Item;
				mauiCollectionView?.ClearPendingScrollRestore();
#endif

				CollectionView.ScrollToItem(indexPath, scrollPosition, false);

#if MACCATALYST
				if (!HasSourceResetScrollRedirect() && ReferenceEquals(ItemsView, carousel) &&
					ReferenceEquals(ItemsSource, source) && carousel.Loop == loop)
				{
					mauiCollectionView?.SetPendingScrollRestore(section, item, scrollPosition);
				}
#endif
				return _sourceResetScrollTarget;
			}
			finally
			{
				_sourceResetScrollTarget = previousScrollTarget;
				_sourceResetScope = previousScope;
				_isResettingSourceOffset = wasResettingSourceOffset;
			}

			bool HasSourceResetScrollRedirect() =>
				_sourceResetScrollTarget >= 0 || (_scrollToTarget >= 0 && _scrollToIsSourceReset) ||
				(_gotoPosition >= 0 && (_gotoPositionIsSourceReset || _gotoPositionIsHorizontalSourceReset));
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
			CancelBoundsChangeRestoration();
			_lastBoundsSize = CGSize.Empty;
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

		internal void HandleScrollAnimationEnded(UIScrollView scrollView)
		{
			UpdateIsScrolling(false);
			if (!ReferenceEquals(scrollView, CollectionView))
			{
				return;
			}

			if (_scrollToIsSourceReset && !IsHorizontal)
			{
				var scrollTarget = _scrollToTarget;
				if (!_isRotating && !_isResizing && !IsScrollInteractionActive() &&
					IsAtNativeScrollDestination(scrollTarget, _scrollToAlignment))
				{
					SetPosition(scrollTarget);
				}
				return;
			}

			var target = _gotoPosition;
			if (!_gotoPositionIsSourceReset || target < 0)
			{
				return;
			}

			bool sourceResetFromPosition = _sourceResetTargetFromPosition;
			if (ItemsView is not CarouselView carousel || ItemsSource is not { } source ||
				IsScrollInteractionActive() || !IsCurrentSourceResetTarget(carousel, source, target, sourceResetFromPosition))
			{
				CancelAnimatedSourceResetScroll();
				return;
			}

			// A clamped edge can be the native destination without producing an integral layout page.
			if (!_isRotating && !_isResizing && IsAtNativeScrollDestination(target))
			{
				SetPosition(target, source, sourceResetFromPosition);
			}
		}

		bool IsCurrentSourceResetTarget(CarouselView carousel, Items.IItemsViewSource source, int target, bool sourceResetFromPosition = false)
		{
			if (target < 0 || target >= source.ItemCount)
			{
				return false;
			}

			if (sourceResetFromPosition || carousel.CurrentItem is not { } item)
			{
				return carousel.Position == target;
			}

			var indexPath = NSIndexPath.FromItemSection(target, _section);
			return Equals(source[indexPath], item);
		}

		internal void CancelAnimatedSourceResetScroll()
		{
			if (_gotoPositionIsSourceReset || _gotoPositionIsHorizontalSourceReset)
			{
				_gotoPosition = -1;
				_gotoPositionIsSourceReset = false;
				_gotoPositionIsHorizontalSourceReset = false;
				_sourceResetTargetFromPosition = false;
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

		// In-place edits invalidate scroll reports but do not supersede source replacement.
		int _sourceReplacementVersion;

		internal void SectionScrolled(INSCollectionLayoutVisibleItem[] visibleItems, CGPoint offset, CGSize containerSize)
			=> (Delegator as CarouselViewDelegator2)?.SectionScrolled(visibleItems, offset, containerSize);

		internal void CancelAnimatedHorizontalScrollOnInteraction()
		{
			// UIKit does not send DraggingStarted for the embedded paging scroller.
			// Check before the page settles, when the scroller still reports interaction.
			bool hasSelectionReset = _gotoPosition >= 0 && _gotoPositionIsHorizontalSourceReset;
			bool hasPublicScroll = _scrollToTarget >= 0;
			if (!_isUpdating && (hasSelectionReset || hasPublicScroll) &&
				!_isInternalCollectionUpdate && !_isResettingSourceOffset && IsScrollInteractionActive())
			{
				if (hasSelectionReset)
				{
					CancelAnimatedSourceResetScroll();
				}

				if (hasPublicScroll)
				{
					ClearScrollToRange();
					CancelBoundsChangeRestoration(preserveRotationRequest: true);
				}
			}
		}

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

		internal bool IsRotatingOrResizing()
		{
			if (!_isRotating && !_isResizing)
			{
				return false;
			}

			if (IsScrollInteractionActive())
			{
				CancelBoundsChangeRestoration(preserveRotationRequest: true);
				return false;
			}

			return _isRotating || _isResizing;
		}

		internal int PositionBeforeBoundsChange => _positionBeforeBoundsChange;

		internal bool HasPendingAnimatedScrollTo => _scrollToTarget >= 0;

		internal bool ShouldIgnorePositionUpdateAfterBoundsChange(int position, bool isRestoredItemVisible)
		{
			if (_positionBeforeBoundsChange < 0)
			{
				return false;
			}

			if (ItemsSource is null || _positionBeforeBoundsChange >= ItemsSource.ItemCount)
			{
				CancelBoundsChangeRestoration();
				return false;
			}

			if (IsScrollInteractionActive())
			{
				CancelBoundsChangeRestoration(preserveRotationRequest: true);
				return false;
			}

			if (position == _positionBeforeBoundsChange && isRestoredItemVisible)
			{
				_positionBeforeBoundsChange = -1;
				// Let the confirming callback synchronize CurrentItem and complete any pending scroll.
				return false;
			}

			return true;
		}

		internal bool IsScrollInteractionActive()
		{
			if (IsScrollViewInteractionActive(CollectionView))
			{
				return true;
			}

			return IsHorizontal && HasActiveEmbeddedScrollView(CollectionView);
		}

		static bool HasActiveEmbeddedScrollView(UIView view)
		{
			var subviews = view.Subviews;
			for (int i = 0; i < subviews.Length; i++)
			{
				var subview = subviews[i];
				// Item content can contain unrelated scroll views; only inspect the paging container.
				if (subview is UICollectionReusableView || subview is UICollectionView)
				{
					continue;
				}

				if (subview is UIScrollView scrollView
					? IsScrollViewInteractionActive(scrollView)
					: HasActiveEmbeddedScrollView(subview))
				{
					return true;
				}
			}

			return false;
		}

		static bool IsScrollViewInteractionActive(UIScrollView scrollView)
		{
			var panState = scrollView.PanGestureRecognizer?.State;
			return scrollView.Tracking || scrollView.Dragging || scrollView.Decelerating ||
				panState is UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed;
		}

		void CancelBoundsChangeRestoration(bool preserveRotationRequest = false)
		{
			_rotationRequestPendingAfterInteraction = preserveRotationRequest &&
				(_rotationRequestPendingAfterInteraction || _isRotating || _orientationChangePending);
			_isRotating = false;
			_isResizing = false;
			_orientationChangePending = false;
			_pagingAxisChanged = false;
			_boundsSelectionAnimation = BoundsSelectionAnimation.None;
			_deferredForcedBoundsScroll = false;
			_boundsScrollToAlignment = null;
			_positionBeforeBoundsChange = -1;
		}

		internal void CancelPendingBoundsChangeRestoration()
		{
			CancelBoundsChangeRestoration();
		}

		internal bool IsBoundsRestorationRequest(ScrollToRequestEventArgs request)
			=> ReferenceEquals(request, _boundsRestorationRequest);

		internal bool ShouldDeferBoundsRestorationScroll(ScrollToRequestEventArgs request)
			=> _deferBoundsRestorationScroll && IsBoundsRestorationRequest(request);

		enum BoundsSelectionAnimation : byte
		{
			None,
			Captured,
			FreshRequest
		}

		// A paging-axis change snaps inherited animations, not selections requested after capture.
		bool ShouldReplayBoundsSelectionAnimation() =>
			_boundsSelectionAnimation == BoundsSelectionAnimation.FreshRequest ||
			(!_pagingAxisChanged && _boundsSelectionAnimation == BoundsSelectionAnimation.Captured);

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

		void SetScrollTarget(int position, bool animate = false, bool sourceReset = false, bool sourceResetFromPosition = false)
		{
			_gotoPosition = position;
			_gotoPositionIsAnimated = animate;
			_gotoPositionIsSourceReset = animate && sourceReset && !IsHorizontal;
			_gotoPositionIsHorizontalSourceReset = animate && sourceReset && IsHorizontal;
			_sourceResetTargetFromPosition = sourceReset && sourceResetFromPosition;
			ClearScrollToRange();
		}

		bool IsAtNativeScrollDestination(int position,
			UICollectionViewScrollPosition verticalAlignment = UICollectionViewScrollPosition.CenteredVertically)
		{
			if (ItemsSource is null || position < 0 || position >= ItemsSource.ItemCount)
			{
				return false;
			}

			return IsAtNativeScrollDestination(GetScrollToIndexPath(position), verticalAlignment);
		}

		bool IsAtNativeScrollDestination(NSIndexPath indexPath,
			UICollectionViewScrollPosition verticalAlignment = UICollectionViewScrollPosition.CenteredVertically)
		{
			if (CollectionView.CellForItem(indexPath) is not { Hidden: false } cell)
			{
				return false;
			}

			var bounds = cell.Bounds;
			if (bounds.Width <= 0 || bounds.Height <= 0)
			{
				return false;
			}

			// Horizontal compositional cells live in an embedded scroller.
			var frame = cell.ConvertRectToView(bounds, CollectionView);
			var viewport = CollectionView.Bounds;
			if (IsHorizontal)
			{
				return Math.Abs((double)(frame.GetMidX() - viewport.GetMidX())) <= 1;
			}

			var inset = CollectionView.AdjustedContentInset;
			if (verticalAlignment == UICollectionViewScrollPosition.None)
			{
				return frame.GetMinY() >= viewport.GetMinY() + inset.Top &&
					frame.GetMaxY() <= viewport.GetMaxY() - inset.Bottom;
			}

			// The requested alignment can be limited by the vertical scroll range at either edge.
			double offset = CollectionView.ContentOffset.Y;
			double minimum = -inset.Top;
			double maximum = Math.Max(minimum, (double)(CollectionView.ContentSize.Height - viewport.Height + inset.Bottom));
			double delta;
			switch (verticalAlignment)
			{
				case UICollectionViewScrollPosition.Top:
					delta = (double)(frame.GetMinY() - viewport.GetMinY() - inset.Top);
					break;
				case UICollectionViewScrollPosition.CenteredVertically:
					delta = (double)(frame.GetMidY() - viewport.GetMidY());
					break;
				case UICollectionViewScrollPosition.Bottom:
					delta = (double)(frame.GetMaxY() - viewport.GetMaxY() + inset.Bottom);
					break;
				default:
					return false;
			}

			return Math.Abs(offset - Math.Clamp(offset + delta, minimum, maximum)) <= 1;
		}

		void ScrollToPosition(int goToPosition, int carouselPosition, bool animate, bool forceScroll = false,
			bool supersedePositionDebounce = false, bool sourceReset = false, bool sourceResetFromPosition = false,
			bool fromPositionDebounce = false)
		{
			if (ItemsView is not CarouselView carousel)
			{
				return;
			}

			var source = ItemsSource;
			if (source is null || source.ItemCount == 0 || goToPosition >= source.ItemCount)
			{
				return;
			}

			bool supersedesBoundsRestoration = false;
			if (_positionBeforeBoundsChange >= 0)
			{
				if (_isRotating || _isResizing)
				{
					if (supersedePositionDebounce)
					{
						CancelPositionDebounce();
					}

					// The mapper or capture already classified a queued Position scroll to this target.
					if (!fromPositionDebounce || goToPosition != _positionBeforeBoundsChange)
					{
						_boundsSelectionAnimation = animate && (goToPosition != carouselPosition || forceScroll)
							? BoundsSelectionAnimation.FreshRequest : BoundsSelectionAnimation.None;
					}

					_positionBeforeBoundsChange = goToPosition;
					_deferredForcedBoundsScroll |= forceScroll;
					_boundsScrollToAlignment = null;
					return;
				}

				if (goToPosition != _positionBeforeBoundsChange)
				{
					// A clamped edge can leave the snapshot awaiting a callback after restoration has finished.
					CancelBoundsChangeRestoration();
					supersedesBoundsRestoration = true;
				}
			}

			if (_gotoPosition == -1 && (goToPosition != carouselPosition || forceScroll))
			{
				UICollectionViewScrollPosition uICollectionViewScrollPosition = IsHorizontal ? UICollectionViewScrollPosition.CenteredHorizontally : UICollectionViewScrollPosition.CenteredVertically;
				// UIKit can return the same managed index path to a reentrant scroll or layout callback.
				var goToIndexPath = GetScrollToIndexPath(goToPosition);

				if (!LayoutFactory2.IsIndexPathValid(goToIndexPath, CollectionView))
				{
					return;
				}

				if (supersedePositionDebounce)
				{
					CancelPositionDebounce();
				}

				// UIKit need not report an animation ending if the replacement target is already reached.
				animate = animate && (!sourceReset || !IsAtNativeScrollDestination(goToIndexPath));
				var requestedItem = supersedesBoundsRestoration ? carousel.CurrentItem : null;
				var requestedPosition = carousel.Position;
				SetScrollTarget(goToPosition, animate, sourceReset, sourceResetFromPosition);
				if (sourceReset && !animate && _isResettingSourceOffset && IsCapturingSourceResetScroll)
				{
					// Complete after repair; a newer request can replace this target during the native scroll.
					RecordSourceResetScrollTarget(goToPosition);
				}

				// This scroll (Position/CurrentItem changes, loop toggles) bypasses ScrollToRequested,
				// so it must clear/arm the MacCatalyst pending restore itself; otherwise it is not
				// protected from the silent contentOffset clamp.
#if MACCATALYST
				if (CollectionView is Items.MauiCollectionView mauiCV)
				{
					mauiCV.ClearPendingScrollRestore();
				}
#endif

				ScrollToSelection(goToIndexPath, uICollectionViewScrollPosition, animate);

#if MACCATALYST
				if (!animate && ReferenceEquals(source, ItemsSource) && ReferenceEquals(carousel, ItemsView) &&
					CollectionView is Items.MauiCollectionView mauiCVAfter)
				{
					mauiCVAfter.SetPendingScrollRestore((int)goToIndexPath.Section, (int)goToIndexPath.Item, uICollectionViewScrollPosition);
				}
#endif

				bool IsPendingSelection() =>
					_gotoPosition == goToPosition && !_gotoPositionIsAnimated &&
					ReferenceEquals(source, ItemsSource) && ReferenceEquals(carousel, ItemsView);

				if (!animate && !_isReloadingSource && (sourceReset || supersedesBoundsRestoration) && IsPendingSelection())
				{
					// A nonanimated jump to a clamped vertical edge need not produce a page callback.
					if (!IsHorizontal)
					{
						CollectionView.LayoutIfNeeded();
					}

					if (IsPendingSelection() &&
						(sourceReset
							? _sourceResetTargetFromPosition == sourceResetFromPosition &&
								IsCurrentSourceResetTarget(carousel, source, goToPosition, sourceResetFromPosition)
							: carousel.Position == requestedPosition && ReferenceEquals(carousel.CurrentItem, requestedItem)) &&
						((sourceReset && IsHorizontal) || IsAtNativeScrollDestination(goToIndexPath)))
					{
						SetPosition(goToPosition, sourceReset ? source : null, sourceResetFromPosition);
					}
				}
			}
		}

		internal void SetPosition(int position, Items.IItemsViewSource sourceReset = null, bool supersedesSourceResetCurrentItem = false)
		{
			// Suppress spurious UIKit scroll callbacks while the native source offset is changing.
			if (_isInternalCollectionUpdate || _isResettingSourceOffset ||
				(_sourceResetScrollTarget >= 0 && IsNotifyingSourceReset))
			{
				return;
			}

			if (_isReloadingSource)
			{
				return;
			}

			if (ItemsView is not CarouselView carousel)
			{
				return;
			}

			if (ItemsSource is not { ItemCount: > 0 } source)
			{
				return;
			}

			if (!InitialPositionSet || position == -1)
			{
				return;
			}

			if (_sourceResetDebounceOrigin >= 0)
			{
				if (!IsScrollInteractionActive())
				{
					return;
				}

				// The horizontal paging scroller does not notify our DraggingStarted delegate.
				CancelPositionDebounce();
			}

			if (_gotoPosition != -1)
			{
				if (position == _gotoPosition)
				{
					_gotoPosition = -1;
					_gotoPositionIsSourceReset = false;
					_gotoPositionIsHorizontalSourceReset = false;
					_sourceResetTargetFromPosition = false;
					if (IsNotifyingSourceReset && _sourceResetPositionSync is { } reset &&
						ReferenceEquals(reset.Source, source))
					{
						// A reentrant Position write would queue behind the reset and could outlive this request.
						RecordSourceResetScrollTarget(position);
						return;
					}
				}
				else
				{
					// Suppress intermediate positions while scrolling to target
					return;
				}
			}

			if (_scrollToIsSourceReset && position != _scrollToTarget && !IsScrollInteractionActive())
			{
				// The replacement layout can still report the origin or a page outside the new scroll's range.
				return;
			}

			if (_scrollToTarget != -1 && position != _scrollToOrigin)
			{
				if (_scrollToIsSourceReset && position == _scrollToTarget)
				{
					if (IsNotifyingSourceReset && _sourceResetPositionSync is { } reset &&
						ReferenceEquals(reset.Source, source))
					{
						// Finish after the enclosing Position write so a newer redirect can still take over.
						ClearScrollToRange();
						RecordSourceResetScrollTarget(position);
						return;
					}

					sourceReset ??= source;
					supersedesSourceResetCurrentItem |= _scrollToSupersedesSourceResetCurrentItem;
				}

				bool isIntermediate = IsStrictlyBetween(position, _scrollToOrigin, _scrollToTarget) && !IsUserScrolling();
				if (!isIntermediate)
				{
					ClearScrollToRange();
				}
				else if (!carousel.Loop)
				{
					return;
				}
			}

			bool isBoundsSelection = _boundsSelectionSync is { } sync &&
				ReferenceEquals(sync.Source, source) && sync.Position == position;
			_lastSyncedPosition = position;
			if (sourceReset is null)
			{
				carousel.SetValueFromRenderer(CarouselView.PositionProperty, position);
			}
			else
			{
				WriteSourceResetPosition(carousel, sourceReset, position);
			}
			// PositionChanged can replace or shrink the source, or redirect bounds restoration.
			if (!ReferenceEquals(source, ItemsSource) || !ReferenceEquals(carousel, ItemsView) ||
				position < 0 || position >= source.ItemCount || (isBoundsSelection && carousel.Position != position))
			{
				return;
			}

			if (sourceReset is not null && (!ReferenceEquals(sourceReset, source) ||
				carousel.Position != position || _gotoPosition >= 0 ||
				_scrollToTarget >= 0))
			{
				return;
			}

			// A Position-owned or explicit scroll request can supersede the existing CurrentItem.
			if (sourceReset is not null && carousel.CurrentItem is not null && !supersedesSourceResetCurrentItem)
			{
				if (IsCurrentSourceResetTarget(carousel, source, position))
				{
					UpdateVisualStates();
				}
				return;
			}

			SetCurrentItem(position);
			UpdateVisualStates();
		}

		// The rotation hook is restoring this request, not replacing its source-reset ownership.
		bool IsRestoringAnimatedSourceReset(ScrollToRequestEventArgs args) =>
			IsBoundsRestorationRequest(args) && _scrollToIsSourceReset && args.Index == _scrollToTarget;

		internal int PrepareScrollTo(ScrollToRequestEventArgs args)
		{
			if (IsRestoringAnimatedSourceReset(args))
			{
				return -1;
			}

			bool supersedesPositionDebounce = _scrollDebounce is not null && _gotoPosition < 0 && _scrollToTarget < 0;
			bool supersedesSourceResetDebounce = supersedesPositionDebounce && _sourceResetDebounceOrigin >= 0;
			ClearScrollToRange();

			if ((!args.IsAnimated && !IsCapturingSourceResetScroll && _sourceResetDebounceOrigin < 0) ||
				!InitialPositionSet || ItemsView is not CarouselView carousel || carousel.Loop)
			{
				return -1;
			}

			if (ItemsSource is null || ItemsSource.ItemCount == 0)
			{
				return -1;
			}

			var target = args.Mode == ScrollToMode.Position ? args.Index : GetIndexForItem(args.Item).Row;
			if ((args.Mode == ScrollToMode.Position && args.GroupIndex is not (-1 or 0)) ||
				target < 0 || target >= ItemsSource.ItemCount)
			{
				return -1;
			}

			if (_sourceResetDebounceOrigin >= 0)
			{
				CancelPositionDebounce();
			}

			if ((!args.IsAnimated && (IsCapturingSourceResetScroll || !supersedesSourceResetDebounce)) ||
				(target == carousel.Position && IsNotifyingSourceReset))
			{
				// The first item's path can share a wrapper with the enclosing offset repair scroll.
				var indexPath = GetScrollToIndexPath(target);
				if (!LayoutFactory2.IsIndexPathValid(indexPath, CollectionView))
				{
					return -1;
				}

				RecordSourceResetScrollTarget(target);
				return -1;
			}

			ClearSourceResetScrollTarget();
			var alignment = Items.ScrollToPositionExtensions.ToCollectionViewScrollPosition(args.ScrollToPosition, GetScrollDirection());
			// A pending Position write can disagree with the settled page. UIKit may skip callbacks
			// when the explicit request scrolls back to that same native destination.
			bool canCompleteAtDestination = supersedesPositionDebounce &&
				(supersedesSourceResetDebounce || (!IsCapturingSourceResetScroll && target == _positionDebounceCurrentItem));
			if (IsHorizontal)
			{
				canCompleteAtDestination = IsHorizontalSettledAlignment(alignment) &&
					(canCompleteAtDestination || IsNotifyingSourceReset || supersedesSourceResetDebounce);
			}

			bool alreadyAtDestination = canCompleteAtDestination && target != carousel.Position &&
				!IsScrollInteractionActive() && IsAtNativeScrollDestination(target, alignment);
			if (args.IsAnimated || alreadyAtDestination)
			{
				TrackScrollTo(args, target, carousel.Position, alignment);
			}
			return alreadyAtDestination ? target : -1;
		}

		internal void CompleteScrollToAtCurrentDestination(int target, ScrollToPosition scrollToPosition) =>
			CompleteScrollToAtCurrentDestination(target,
				Items.ScrollToPositionExtensions.ToCollectionViewScrollPosition(scrollToPosition, GetScrollDirection()));

		internal void CompleteScrollToAtCurrentDestination(int target, UICollectionViewScrollPosition alignment)
		{
			if (_scrollToTarget == target && _scrollToAlignment == alignment &&
				(!_scrollToIsSourceReset || IsCapturingSourceResetScroll) &&
				_scrollDebounce is null && _gotoPosition < 0 && !_isRotating && !_isResizing &&
				ItemsView is CarouselView carousel && carousel.Position == _scrollToOrigin &&
				(!IsHorizontal || IsHorizontalSettledAlignment(alignment)) &&
				!IsScrollInteractionActive() && IsAtNativeScrollDestination(target, alignment))
			{
				if (_scrollToIsSourceReset)
				{
					// Complete after the reset notification or offset repair unwinds.
					ClearScrollToRange();
					RecordSourceResetScrollTarget(target);
				}
				else
				{
					SetPosition(target);
				}
			}
		}

		// MakeVisible can leave the centered page in place without an arrival callback.
		// Non-looping ScrollTo uses the outer collection's vertical direction for an orthogonal section.
		bool IsHorizontalSettledAlignment(UICollectionViewScrollPosition alignment) =>
			alignment is UICollectionViewScrollPosition.None or UICollectionViewScrollPosition.CenteredHorizontally ||
			(UsesOrthogonalSectionScrolling && alignment == UICollectionViewScrollPosition.CenteredVertically);

		internal bool PrepareLoopScrollTo(ScrollToRequestEventArgs args, int target, UICollectionViewScrollPosition alignment)
		{
			if (IsRestoringAnimatedSourceReset(args))
			{
				return false;
			}

			bool hasSourceResetPositionDebounce = _sourceResetDebounceOrigin >= 0;
			bool canSupersedePositionDebounce = _scrollDebounce is not null && _gotoPosition < 0 && _scrollToTarget < 0 &&
				(hasSourceResetPositionDebounce || target == _positionDebounceCurrentItem);
			ClearScrollToRange();

			// Only real items can be replayed after resize; leave loop sentinels to UIKit.
			if (InitialPositionSet && ItemsView is CarouselView carousel &&
				ItemsSource is { } source && target >= 0 && target < source.ItemCount)
			{
				if (_sourceResetDebounceOrigin >= 0)
				{
					CancelPositionDebounce();
				}

				// UIKit need not report arrival when a public scroll takes over a pending
				// Position request but the requested page is already at its destination.
				bool alreadyAtDestination = canSupersedePositionDebounce &&
					(!IsCapturingSourceResetScroll || (IsNotifyingSourceReset && hasSourceResetPositionDebounce)) &&
					target != carousel.Position && (!IsHorizontal || IsHorizontalSettledAlignment(alignment)) &&
					!IsScrollInteractionActive() && IsAtNativeScrollDestination(target, alignment);
				if (args.IsAnimated || alreadyAtDestination)
				{
					ClearSourceResetScrollTarget();
					TrackScrollTo(args, target, carousel.Position, alignment);
				}
				else
				{
					RecordSourceResetScrollTarget(target);
				}

				return alreadyAtDestination;
			}

			return false;
		}

		internal bool IsNotifyingSourceReset =>
			_sourceResetScope is { IsOffsetRepair: false } scope && ReferenceEquals(scope.Source, ItemsSource);

		internal bool IsCapturingSourceResetScroll =>
			_sourceResetScope is { } scope && ReferenceEquals(scope.Source, ItemsSource);

		void RecordSourceResetScrollTarget(int target)
		{
			if (IsCapturingSourceResetScroll)
			{
				CancelPositionDebounce();
				_gotoPosition = -1;
				// UIKit can skip a callback during the reset or when the offset is already correct.
				_sourceResetScrollTarget = target;
			}
		}

		void ClearSourceResetScrollTarget()
		{
			if (IsCapturingSourceResetScroll)
			{
				_sourceResetScrollTarget = -1;
			}
		}

		void TrackScrollTo(ScrollToRequestEventArgs args, int target, int origin, UICollectionViewScrollPosition alignment)
		{
			if (target == origin)
			{
				// The same index in the replacement source is a new selection, even if UIKit
				// is already at that offset and produces no arrival callback.
				RecordSourceResetScrollTarget(target);
				return;
			}

			if (origin < 0)
			{
				return;
			}

			_gotoPosition = -1;
			CancelPositionDebounce();
			_scrollToOrigin = origin;
			_scrollToTarget = target;
			_scrollToIsSourceReset = IsCapturingSourceResetScroll;
			_scrollToSupersedesSourceResetCurrentItem = _scrollToIsSourceReset &&
				((_sourceResetScope is { IsOffsetRepair: true } && !IsBoundsRestorationRequest(args)) ||
					(_sourceResetPositionSync is { } reset && ReferenceEquals(reset.Source, ItemsSource)));
			_scrollToAlignment = alignment;
		}

		void ClearScrollToRange()
		{
			_scrollToOrigin = -1;
			_scrollToTarget = -1;
			_scrollToIsSourceReset = false;
			_scrollToSupersedesSourceResetCurrentItem = false;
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

			// The renderer's CurrentItem write maps after its change event, which may have redirected Position.
			if (_boundsSelectionSync is { } sync && ReferenceEquals(sync.Source, ItemsSource) &&
				Equals(carousel.CurrentItem, sync.Item))
			{
				return;
			}

			var currentItemIndex = GetIndexForItem(carousel.CurrentItem);
			if (currentItemIndex.Row < 0)
			{
				return;
			}

			ClearSourceResetScrollTarget();
			bool supersedesReloadPosition = _isReloadingSource && _gotoPosition >= 0 && _sourceResetTargetFromPosition;
			// Returning to Position must still replace the native animation moving away from it.
			bool returnsToSourceResetOrigin = currentItemIndex.Row == carousel.Position &&
				((_gotoPosition >= 0 && (_gotoPositionIsSourceReset || _gotoPositionIsHorizontalSourceReset) &&
					_gotoPosition != currentItemIndex.Row) ||
					(_scrollToIsSourceReset && _scrollToTarget != currentItemIndex.Row));
			bool confirmsPendingResetPosition = _sourceResetDebounceOrigin >= 0 && currentItemIndex.Row == carousel.Position;
			if (_sourceResetDebounceOrigin >= 0)
			{
				CancelPositionDebounce();
			}

			CancelAnimatedSourceResetScroll();
			if (supersedesReloadPosition || currentItemIndex.Row == _gotoPosition)
			{
				_gotoPosition = -1;
			}

			// Keep a Position request mapped during CurrentItemChanged, or followed by a native selection update.
			bool supersedesPositionDebounce = _scrollDebounce is not null &&
				currentItemIndex.Row != _positionDebounceCurrentItem && currentItemIndex.Row != _lastSyncedPosition;
			bool sourceReset = IsCapturingSourceResetScroll || confirmsPendingResetPosition ||
				returnsToSourceResetOrigin || supersedesReloadPosition;
			bool animate = carousel.AnimateCurrentItemChanges;
			if (!animate && !sourceReset &&
				CanScrollSelectionDuringWidthOnlyResize(carousel, carousel.Position, currentItemIndex.Row))
			{
				// Vertical peek changes page height, not its dependence on width. Let the
				// explicit selection scroll immediately and raise its native callbacks.
				CancelBoundsChangeRestoration();
			}

			ScrollToPosition(currentItemIndex.Row, carousel.Position, animate,
				forceScroll: sourceReset, supersedePositionDebounce: supersedesPositionDebounce, sourceReset: sourceReset);

			UpdateVisualStates();
		}

		bool CanScrollSelectionDuringWidthOnlyResize(CarouselView carousel, int settledPosition, int requestedPosition) =>
			!IsHorizontal && (!carousel.Loop || carousel.ItemsLayout is LinearItemsLayout) &&
			_isResizing && !_isRotating && !_pagingAxisChanged &&
			!_orientationChangePending && !_rotationRequestPendingAfterInteraction && !_applyingBoundsRestoration &&
			_boundsSelectionAnimation == BoundsSelectionAnimation.None && !_deferredForcedBoundsScroll &&
			_gotoPosition < 0 && _scrollToTarget < 0 && _scrollDebounce is null &&
			_positionBeforeBoundsChange == settledPosition && settledPosition == _lastSyncedPosition &&
			requestedPosition != settledPosition && !IsScrollInteractionActive();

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

			var carouselPosition = carousel.Position;

			int sourceResetOrigin = _sourceResetDebounceOrigin;
			if ((_gotoPositionIsSourceReset || _gotoPositionIsHorizontalSourceReset) &&
				_gotoPosition >= 0 && carouselPosition != _gotoPosition &&
				carouselPosition >= 0 && carouselPosition < ItemsSource.ItemCount)
			{
				// The new request still needs to establish selection in the replacement source.
				CancelAnimatedSourceResetScroll();
				sourceResetOrigin = 0;
			}

			if (_sourceResetPositionSync is { } reset && ReferenceEquals(reset.Source, ItemsSource))
			{
				if (carouselPosition == reset.Position)
				{
					// The reset owns its renderer write, not the listener's different Position.
					return;
				}

				sourceResetOrigin = reset.Position;
			}
			else if (IsNotifyingSourceReset && sourceResetOrigin < 0)
			{
				// A Position assignment from the null CurrentItem notification also owns the reset.
				sourceResetOrigin = 0;
			}
			else if (sourceResetOrigin < 0 && _sourceResetScope is { IsOffsetRepair: true } &&
				IsCapturingSourceResetScroll && carousel.CurrentItem is null)
			{
				// Native offset repair can raise Scrolled after both reset notifications have returned.
				sourceResetOrigin = 0;
			}
			else if (sourceResetOrigin < 0 && _isReloadingSource && !IsHorizontal)
			{
				sourceResetOrigin = 0;
			}

			if (sourceResetOrigin >= 0 && (carouselPosition < 0 || carouselPosition >= ItemsSource.ItemCount))
			{
				CancelPositionDebounce();
				return;
			}

			if (carouselPosition >= 0 && carouselPosition < ItemsSource.ItemCount)
			{
				ClearSourceResetScrollTarget();
			}

			var currentItemIndex = GetIndexForItem(carousel.CurrentItem);
			var currentItemPosition = currentItemIndex.Row;

			if (_boundsSelectionSync is { } sync && ReferenceEquals(sync.Source, ItemsSource))
			{
				if (carouselPosition == sync.Position)
				{
					return;
				}

				if (_positionBeforeBoundsChange >= 0 && carouselPosition >= 0 && carouselPosition < ItemsSource.ItemCount)
				{
					// Keep stale native callbacks from undoing the redirect before the iOS 26 debounce runs.
					_positionBeforeBoundsChange = carouselPosition;
				}
			}

			bool supersedesPublicSourceReset = _scrollToIsSourceReset && carouselPosition != _scrollToTarget &&
				carouselPosition >= 0 && carouselPosition < ItemsSource.ItemCount;
			bool debouncesPosition = OperatingSystem.IsIOSVersionAtLeast(26);
			if (supersedesPublicSourceReset)
			{
				// The new Position must establish selection even if CurrentItem is still null.
				sourceResetOrigin = 0;
				if (debouncesPosition)
				{
					// The debounce will suppress stale pages; otherwise SetScrollTarget replaces the old range.
					ClearScrollToRange();
				}
			}

			if (!debouncesPosition && sourceResetOrigin < 0 && !carousel.AnimatePositionChanges &&
				carouselPosition >= 0 && carouselPosition < ItemsSource.ItemCount &&
				CanScrollSelectionDuringWidthOnlyResize(carousel, currentItemPosition, carouselPosition))
			{
				// The requested Position can scroll immediately without restoring the previous page.
				CancelBoundsChangeRestoration();
			}
			else if (_positionBeforeBoundsChange >= 0 && (_isRotating || _isResizing) &&
				carouselPosition >= 0 && carouselPosition < ItemsSource.ItemCount)
			{
				// Restoration can run before the debounced scroll and overwrite the requested Position.
				_positionBeforeBoundsChange = carouselPosition;
				_boundsSelectionAnimation = carousel.AnimatePositionChanges && carouselPosition != currentItemPosition
					? BoundsSelectionAnimation.FreshRequest : BoundsSelectionAnimation.None;
				_boundsScrollToAlignment = null;
			}

			if (debouncesPosition)
			{
				// Cancel any pending position update to prevent race conditions
				CancelPositionDebounce();
				var debounce = new CancellationTokenSource();
				_scrollDebounce = debounce;
				_positionDebounceCurrentItem = currentItemPosition;
				_sourceResetDebounceOrigin = sourceResetOrigin;
				var token = debounce.Token;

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
							if (!ReferenceEquals(_scrollDebounce, debounce) || token.IsCancellationRequested)
							{
								return;
							}

							_scrollDebounce = null;
							_sourceResetDebounceOrigin = -1;
							debounce.Dispose();

							if (!InitialPositionSet || ItemsView is not CarouselView currentCarousel)
							{
								return;
							}

							if (ItemsSource is not { ItemCount: > 0 })
							{
								return;
							}

							if (sourceResetOrigin >= 0 && IsScrollInteractionActive())
							{
								return;
							}

							var updatedCurrentItemPosition = GetIndexForItem(currentCarousel.CurrentItem).Row;
							var updatedCarouselPosition = currentCarousel.Position;

							// CurrentItem can be null here (e.g. cleared by UpdateItemsSource during a ViewModel
							// swap), giving -1. Bailing out avoids a spurious ScrollToPosition that would re-sync
							// Position and corrupt _lastSyncedPosition, causing the position to drift each cycle.
							if (updatedCurrentItemPosition < 0 && sourceResetOrigin < 0)
							{
								return;
							}

							ScrollToPosition(updatedCarouselPosition, updatedCurrentItemPosition,
								currentCarousel.AnimatePositionChanges, forceScroll: sourceResetOrigin >= 0,
								sourceReset: sourceResetOrigin >= 0, sourceResetFromPosition: sourceResetOrigin >= 0,
								fromPositionDebounce: true);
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
				ScrollToPosition(carouselPosition, currentItemPosition, carousel.AnimatePositionChanges,
					forceScroll: supersedesPublicSourceReset || (_isReloadingSource && sourceResetOrigin >= 0),
					sourceReset: sourceResetOrigin >= 0, sourceResetFromPosition: sourceResetOrigin >= 0);
			}

			// SetCurrentItem(carouselPosition);
		}

		void CancelPositionDebounce()
		{
			_scrollDebounce?.Cancel();
			_scrollDebounce?.Dispose();
			_scrollDebounce = null;
			_sourceResetDebounceOrigin = -1;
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
					if (!IsViewLoaded || InitialPositionSet || _oldViews is null || !ReferenceEquals(ItemsView, carousel))
					{
						return;
					}

					if (ItemsSource is null || ItemsSource.ItemCount == 0)
					{
						return;
					}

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

					InitialPositionSet = true;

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

		void UpdateVisualStates()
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

			var newViews = new List<View>();

			var carouselPosition = carousel.Position;
			var previousPosition = carouselPosition - 1;
			var nextPosition = carouselPosition + 1;

			foreach (var cell in cells)
			{
				if (!((cell as TemplatedCell2)?.PlatformHandler?.VirtualView is View itemView))
				{
					return;
				}

				var item = itemView.BindingContext;
				var pos = GetIndexForItem(item).Row;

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

			foreach (var itemView in _oldViews)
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
