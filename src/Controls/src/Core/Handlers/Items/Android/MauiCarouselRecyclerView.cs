#nullable disable
using System;
using System.Collections.Generic;
using Android.Content;
using Android.Views;
using AndroidX.RecyclerView.Widget;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public class MauiCarouselRecyclerView : MauiRecyclerView<CarouselView, ItemsViewAdapter<CarouselView, IItemsViewSource>, IItemsViewSource>, IMauiCarouselRecyclerView
	{
		ItemDecoration _itemDecoration;
		CarouselViewLoopManager _carouselViewLoopManager;
		int _oldPosition;
		int _gotoPosition = -1;
		int _scrollToCounter = 0;
		int _applicationScrollCounter;
		int _positionRequest;
		int? _replayingSelectionPosition;
		bool _preserveSelectionOnNextAdapterUpdate;
		(int Position, object Item, Action Replay, int ScrollCounter, int ItemCounter)? _pendingPosition;
		PendingItemRequest _pendingItemRequest;
		(ScrollToRequestEventArgs Args, int Position)? _replayingApplicationScroll;
		(int Jump, int ScrollRequest, int PositionRequest, int ItemCounter, bool SupersededCorrection, bool ReportInScrolled)? _applicationJump;
		int _currentItemUpdateCounter;
		bool _noNeedForScroll;
		bool _initialized;
		bool _isVisible;
		bool _disposed;
		bool? _lastLoopValue;
		bool _isInternalPositionUpdate;
		bool _isUpdatingCurrentItem;
		readonly float _touchSlop;
		float _initialTouchX;
		float _initialTouchY;
		bool _directionLocked;
		bool _delegatingToChild;
		List<View> _oldViews;
		CarouselViewOnGlobalLayoutListener _carouselViewLayoutListener;

		protected CarouselView Carousel => ItemsView as CarouselView;

		internal bool IsInitialized => _initialized;

		public MauiCarouselRecyclerView(Context context, Func<IItemsLayout> getItemsLayout, Func<ItemsViewAdapter<CarouselView, IItemsViewSource>> getAdapter) : base(context, getItemsLayout, getAdapter)
		{
			_oldViews = new List<View>();
			_carouselViewLoopManager = new CarouselViewLoopManager();
			_touchSlop = ViewConfiguration.Get(context).ScaledTouchSlop;
		}

		// Gets or sets a value indicating whether swipe gestures are enabled for the carousel.
		public bool IsSwipeEnabled { get; set; }

		public override bool OnInterceptTouchEvent(MotionEvent ev)
		{
			// If ItemsView is disabled, defer to the base implementation to intercept all touch events and prevent interactions
			if (ItemsView?.IsEnabled == false)
			{
				return base.OnInterceptTouchEvent(ev);
			}

			if (!IsSwipeEnabled)
			{
				return false;
			}

			switch (ev.Action)
			{
				case MotionEventActions.Down:
					_initialTouchX = ev.GetX();
					_initialTouchY = ev.GetY();
					_directionLocked = false;
					_delegatingToChild = false;
					break;

				case MotionEventActions.Move:
					// Once a gesture has been delegated to a nested child, keep delegating for the
					// rest of the gesture. This prevents a later ambiguous move - or the child
					// reaching its scroll boundary - from letting the carousel hijack the swipe and
					// transition to the next item.
					if (_delegatingToChild)
					{
						return false;
					}

					if (!_directionLocked)
					{
						float deltaX = ev.GetX() - _initialTouchX;
						float deltaY = ev.GetY() - _initialTouchY;

						// Lock the gesture direction the first time movement exceeds touch slop.
						if (Math.Abs(deltaX) > _touchSlop || Math.Abs(deltaY) > _touchSlop)
						{
							_directionLocked = true;

							if (IsOffAxisGesture(deltaX, deltaY))
							{
								// Perpendicular gesture (e.g. a vertical swipe on a horizontal carousel):
								// it belongs to nested scrollable content, never the carousel.
								_delegatingToChild = true;
								return false;
							}
						}
					}
					break;

				case MotionEventActions.Cancel:
				case MotionEventActions.Up:
					// Reset gesture state at the end of the gesture
					// to prevent old values from being used if we don't get a Down event
					_initialTouchX = 0;
					_initialTouchY = 0;
					_directionLocked = false;
					_delegatingToChild = false;
					break;
			}

			return base.OnInterceptTouchEvent(ev);
		}

		// Determines whether the gesture's dominant axis is the opposite of the carousel's scroll
		// orientation (e.g. a vertical swipe on a horizontal carousel). Off-axis gestures belong to
		// nested scrollable content, so the carousel must not intercept them.
		bool IsOffAxisGesture(float deltaX, float deltaY)
		{
			float absDeltaX = Math.Abs(deltaX);
			float absDeltaY = Math.Abs(deltaY);
			bool isVerticalGesture = absDeltaY > absDeltaX;

			return IsHorizontal ? isVerticalGesture : !isVerticalGesture;
		}

		protected virtual bool IsHorizontal => (Carousel?.ItemsLayout)?.Orientation == ItemsLayoutOrientation.Horizontal;

		protected override int DetermineTargetPosition(ScrollToRequestEventArgs args)
		{
			if (args.Mode == ScrollToMode.Element)
				return ItemsViewAdapter.GetPositionForItem(args.Item);

			if (!Carousel.Loop)
				return args.Index;

			if (_carouselViewLoopManager == null)
				return -1;

			var getGoIndex = _carouselViewLoopManager.GetGoToIndex(this, Carousel.Position, args.Index);
			// A reset can invalidate the native center before an accepted selection is replayed.
			if (getGoIndex < 0 && args is SelectionReplayScrollRequest)
			{
				var count = ItemsViewAdapter.ItemsSource.Count;
				if ((uint)args.Index < (uint)count)
					return LoopedPosition(count) + args.Index;
			}

			return getGoIndex;
		}

		public override bool OnTouchEvent(MotionEvent e)
		{
			if (!IsSwipeEnabled)
			{
				return false;
			}

			if (Carousel.Loop)
				_carouselViewLoopManager.CenterIfNeeded(this, IsHorizontal);

			return base.OnTouchEvent(e);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing && !_disposed)
			{
				_disposed = true;
				_carouselViewLoopManager?.SetItemsSource(null);
				_carouselViewLoopManager = null;

				_itemDecoration?.Dispose();
				_itemDecoration = null;

				ClearLayoutListener();
			}

			base.Dispose(disposing);
		}

		public override void SetUpNewElement(CarouselView newElement)
		{
			base.SetUpNewElement(newElement);
			_lastLoopValue = null;

			AddLayoutListener();
			UpdateItemSpacing();
			UpdateInitialPosition();
		}

		protected override RecyclerViewScrollListener<CarouselView, IItemsViewSource> CreateScrollListener()
				=> new CarouselViewOnScrollListener(ItemsView, ItemsViewAdapter, _carouselViewLoopManager);


		public override void TearDownOldElement(CarouselView oldElement)
		{
			if (ItemsView is not null)
				ItemsView.Scrolled -= CarouselViewScrolled;

			// Reset lifecycle state so the next element setup starts cleanly.
			_initialized = false;
			_lastLoopValue = null;
			_pendingPosition = null;
			_pendingItemRequest = null;
			_applicationJump = null;

			ClearLayoutListener();
			UnsubscribeCollectionItemsSourceChanged(ItemsViewAdapter);
			base.TearDownOldElement(oldElement);
		}

		protected override void OnAttachedToWindow()
		{
			AddLayoutListener();
			base.OnAttachedToWindow();
		}

		protected override void OnDetachedFromWindow()
		{
			ClearLayoutListener();
			base.OnDetachedFromWindow();
		}

		public override void UpdateAdapter()
		{
			_applicationJump = null;
			var preservePosition = _preserveSelectionOnNextAdapterUpdate;
			_preserveSelectionOnNextAdapterUpdate = false;
			if (!preservePosition)
			{
				_pendingPosition = null;
				_pendingItemRequest = null;
			}

			// By default the CollectionViewAdapter creates the items at whatever size the template calls for
			// But for the Carousel, we want it to create the items to fit the width/height of the viewport
			// So we give it an alternate delegate for creating the views

			var oldItemViewAdapter = ItemsViewAdapter;

			UnsubscribeCollectionItemsSourceChanged(ItemsViewAdapter);
			if (!preservePosition && oldItemViewAdapter != null && _initialized)
			{
				ItemsView.SetValueFromRenderer(CarouselView.PositionProperty, 0);
				SetCurrentItemFromRenderer(null);
			}

			_gotoPosition = -1;

			base.UpdateAdapter();

			if (!preservePosition)
				UpdateInitialPosition();

			SubscribeCollectionItemsSourceChanged(ItemsViewAdapter);
		}

		void RebuildAdapterPreservingSelection()
		{
			var previousPreserveSelection = _preserveSelectionOnNextAdapterUpdate;
			_preserveSelectionOnNextAdapterUpdate = true;
			try
			{
				UpdateAdapter();
			}
			finally
			{
				_preserveSelectionOnNextAdapterUpdate = previousPreserveSelection;
			}
		}

		public override void UpdateItemsSource()
		{
			UpdateAdapter();
			UpdateEmptyView();
			_carouselViewLoopManager.SetItemsSource(ItemsViewAdapter.ItemsSource);
		}

		protected override ItemDecoration CreateSpacingDecoration(IItemsLayout itemsLayout)
		{
			return new CarouselSpacingItemDecoration(itemsLayout, Carousel);
		}

		protected override void UpdateItemSpacing()
		{
			if (ItemsLayout == null)
			{
				return;
			}

			UpdateItemDecoration();

			var adapter = GetAdapter();

			adapter?.NotifyItemChanged(_oldPosition);

			base.UpdateItemSpacing();
		}

		public override void ScrollTo(ScrollToRequestEventArgs args)
		{
			if (_carouselViewLoopManager == null || Carousel == null)
				return;

			if (_replayingApplicationScroll is { } replay && ReferenceEquals(replay.Args, args))
			{
				ApplyScrollTo(args, replay.Position);
				return;
			}

			if (TryDeferScroll(args, ReplayConcretePlatformScrollOverride
				? ScrollEntry.ConcretePlatformOverride : ScrollEntry.ConcretePlatform))
				return;

			var position = DetermineTargetPosition(args);
			var applicationRequest = args is not (ItemsUpdateScrollRequest or SelectionReplayScrollRequest);

			// Special case here
			// We could have a race condition where we are scrolling our collection to center the first item
			// And at the same time the user is requesting we go to a particular item
			if (position == -1)
			{
				// A missing element does not supersede an accepted selection.
				if (args.Mode == ScrollToMode.Element && _initialized && (HasPendingPosition() || HasPendingItemRequest()))
				{
					System.Diagnostics.Debug.WriteLine("CarouselView scroll target is not in the items source.");
					return;
				}

				_gotoPosition = -1;
				if (Carousel.Loop)
					_carouselViewLoopManager.AddPendingScrollTo(args);

				return;
			}

			_scrollToCounter++;
			var supersededCorrection = false;
			if (applicationRequest && position >= 0 && position < ItemsViewAdapter.ItemCount)
			{
				supersededCorrection = _pendingItemRequest is { CorrectingReplay: true } && HasPendingItemRequest();
				if (supersededCorrection)
					_gotoPosition = -1;
				_applicationScrollCounter++;
				CancelStartupIndexScroll();
				_pendingItemRequest = null;
			}

			var reportInScrolled = _initialized && !Carousel.Loop && !IsInLayout && !_isInternalPositionUpdate &&
				!supersededCorrection && args.ScrollToPosition == Microsoft.Maui.Controls.ScrollToPosition.Start &&
				!ItemsViewAdapter.CollectionChangedDispatcher.HasPendingChanges;
			ApplyScrollTo(args, position, supersededCorrection, reportInScrolled);
		}

		internal override bool TryDeferScroll(ScrollToRequestEventArgs args, bool fromPlatform = false)
			=> TryDeferScroll(args, fromPlatform ? ScrollEntry.PlatformInterface : ScrollEntry.ItemsView);

		bool TryDeferScroll(ScrollToRequestEventArgs args, ScrollEntry entry)
		{
			var adapter = ItemsViewAdapter;
			if (args is ItemsUpdateScrollRequest or SelectionReplayScrollRequest ||
				_carouselViewLoopManager == null || Carousel == null ||
				adapter?.CollectionChangedDispatcher is not { HasPendingChanges: true } dispatcher ||
				adapter.ItemsSource is not ObservableItemsSource { OriginalCollection: { } items })
				return false;

			// A non-animated index jump in a background observer can run before
			// younger replacements that don't shift the target's index.
			var hasPendingMainThreadChanges = !Carousel.Loop && !args.IsAnimated && args.Mode == ScrollToMode.Position
				? dispatcher.HasPendingMainThreadChangesBeforeIndexScroll
				: dispatcher.HasPendingMainThreadChanges;
			if (!_initialized && Carousel.Loop && args.Mode == ScrollToMode.Position && !hasPendingMainThreadChanges)
				return false;

			var position = DetermineTargetPosition(args);
			var resolved = position >= 0 && position < adapter.ItemCount;
			// Even a resolved target must follow queued main-thread edits; a startup index can also name a stale item.
			if (resolved && !hasPendingMainThreadChanges && (_initialized || args.Mode == ScrollToMode.Element))
				return false;

			var item = args.Item;
			if (args.Mode == ScrollToMode.Position
				? TryGetItemAt(items, args.Index, out item)
				: ContainsItem(items, item))
				return QueueItemRequest(adapter, dispatcher, item, args, entry: entry);

			if (resolved)
				System.Diagnostics.Debug.WriteLine("CarouselView scroll target is not in the pending items source.");
			return resolved;
		}

		void ApplyScrollTo(ScrollToRequestEventArgs args, int position, bool supersededCorrection = false, bool reportInScrolled = false)
		{
			_applicationJump = null;
			var applicationRequest = args is not (ItemsUpdateScrollRequest or SelectionReplayScrollRequest);
			var validTarget = (uint)position < (uint)ItemsViewAdapter.ItemCount;
			if (validTarget && (args is SelectionReplayScrollRequest || (applicationRequest && !_isInternalPositionUpdate)))
				ScrollHelper.CancelPendingOffsetAdjustment();

			if (args.IsAnimated)
			{
				if (_gotoPosition == -1 && _initialized)
					_gotoPosition = args.Index;
				ScrollHelper.AnimateScrollToPosition(position, args.ScrollToPosition);
			}
			else
			{
				ScrollHelper.JumpScrollToPosition(position, args.ScrollToPosition);
				if (applicationRequest && validTarget)
					_applicationJump = (ScrollHelper.Jumps, _applicationScrollCounter, _positionRequest, _currentItemUpdateCounter, supersededCorrection, reportInScrolled);
			}

			if (applicationRequest)
				OnScrollToApplied(args, position);
		}

		void UnsubscribeCollectionItemsSourceChanged(ItemsViewAdapter<CarouselView, IItemsViewSource> oldItemViewAdapter)
		{
			if (oldItemViewAdapter?.ItemsSource is ObservableItemsSource oldObservableItemsSource)
				oldObservableItemsSource.CollectionItemsSourceChanged -= CollectionItemsSourceChanged;
		}

		void SubscribeCollectionItemsSourceChanged(ItemsViewAdapter<CarouselView, IItemsViewSource> oldItemViewAdapter)
		{
			if (oldItemViewAdapter?.ItemsSource is ObservableItemsSource oldObservableItemsSource)
				oldObservableItemsSource.CollectionItemsSourceChanged += CollectionItemsSourceChanged;
		}

		void CollectionItemsSourceChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
		{
			if (!(ItemsViewAdapter.ItemsSource is IItemsViewSource observableItemsSource))
				return;

			// Set flag to disable animation during collection changes
			_isInternalPositionUpdate = true;

			// Guard: Carousel, Handler, or MauiContext may be null during a teardown race (a
			// background-thread collection change firing after TearDownOldElement begins, which
			// clears ItemsView and makes Carousel null). Reset the flag before bailing out so
			// future scroll interactions are not permanently blocked. All code paths below assume
			// Carousel, Handler, and MauiContext are non-null; a single guard here is preferable
			// to inconsistent null-checks scattered across individual paths.
			if (Carousel?.Handler?.MauiContext is null)
			{
				_isInternalPositionUpdate = false;
				return;
			}

			var carouselPosition = Carousel.Position;
			var currentItemPosition = observableItemsSource.GetPosition(Carousel.CurrentItem);
			// A correction protects an item already replayed, not a selection removed by a younger edit.
			if (currentItemPosition < 0 && _pendingItemRequest is { Scroll: null, CorrectingReplay: true })
				_pendingItemRequest = null;
			var count = observableItemsSource.Count;
			var savedScrollToCounter = _scrollToCounter;
			var savedCurrentItemUpdateCounter = _currentItemUpdateCounter;
			// Adapter observers run before this callback. A removal must not replace the
			// newer jump that already superseded the selection correction for that removal.
			var removalSupersededByJump = e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Remove &&
				_applicationJump is { SupersededCorrection: true } && IsCurrentApplicationJump();
			if (_applicationJump is { SupersededCorrection: true } jump)
			{
				jump.SupersededCorrection = false;
				_applicationJump = jump;
			}

			// Equal-count Replace keeps the item count unchanged, so the position is preserved
			// explicitly instead of relying on GetPosition(CurrentItem), which returns -1 for the
			// replaced item and would otherwise be misread as a removal. Unequal-count Replace
			// (Android's ObservableItemsSource falls back to a full refresh for these) can change
			// the total count, so it falls through to the existing count-changing logic below,
			// after clamping the position to avoid going out of range.
			if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Replace)
			{
				var oldReplaceCount = e.OldItems?.Count ?? 0;
				var newReplaceCount = e.NewItems?.Count ?? 0;

				if (oldReplaceCount > 0 && oldReplaceCount == newReplaceCount)
				{
					HandleReplaceAction(e, carouselPosition, count, savedScrollToCounter, savedCurrentItemUpdateCounter, observableItemsSource);
					return;
				}

				if (carouselPosition >= count)
				{
					// Clamp to 0 (not -1) when the unequal-count Replace leaves the collection
					// empty; a negative position later reaches ScrollToPosition/UpdatePosition,
					// and RecyclerView.ScrollToPosition(-1) can throw.
					carouselPosition = count > 0 ? count - 1 : 0;
				}
			}

			var keepLastItemInView = Carousel.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView;
			// A replacement earlier in this batch can leave CurrentItem pointing at the old
			// instance until its callback runs. An insertion into a nonempty source doesn't
			// remove that selection, and KeepLastItemInView will select the new tail anyway.
			bool insertingIntoNonemptyTailFollowingLoop = Carousel.Loop && keepLastItemInView &&
				e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add && e.NewItems.Count < count;
			bool removingCurrentElement = currentItemPosition == -1 && !insertingIntoNonemptyTailFollowingLoop;
			bool removingLastElement = e.OldStartingIndex == count;
			bool removingFirstElement = e.OldStartingIndex == 0;
			bool removingAnyPrevious =
				e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Remove
				&& e.OldStartingIndex < carouselPosition;

			_noNeedForScroll = true;
			_gotoPosition = -1;

			if (removingCurrentElement)
			{
				if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
				{
					carouselPosition = 0;
				}

				if (removingFirstElement)
					carouselPosition = 0;
				// A preceding replacement can leave CurrentItem stale even though its slot was not removed.
				else if (removingLastElement && carouselPosition >= count)
					carouselPosition = Math.Max(0, count - 1);

				if (Carousel.Loop)
				{
					// A rebuild snapshots the live source, discarding the old adapter's queued changes
					// and follow-ups. Preserve an explicit selection that is valid in that new snapshot.
					var rebuiltPosition = -1;
					var rebuiltScrollIndex = -1;
					var preserveItem = false;
					if (observableItemsSource is ObservableItemsSource { OriginalCollection: { } items, Snapshot: { } snapshot })
					{
						if (HasPendingPosition())
						{
							var pending = _pendingPosition.Value;
							rebuiltPosition = GetRebuildIndex(items, pending.Replay, pending.Position, pending.Item, snapshot);
						}
						else if (HasPendingItemRequest())
						{
							var pending = _pendingItemRequest;
							if (pending.TracksReplayedIndex || pending.Scroll is { Mode: ScrollToMode.Position })
							{
								rebuiltScrollIndex = pending.TracksReplayedIndex
									? ItemsViewAdapter.CollectionChangedDispatcher.GetTrackedIndexAfterPendingChanges(snapshot)
									: GetRebuildIndex(items, pending.Replay, pending.Scroll.Index, pending.Item, snapshot);
								if (pending.TracksReplayedIndex &&
									(!TryGetItemAt(items, rebuiltScrollIndex, out var item) ||
									 !ItemsViewCollectionChangedDispatcher.SameSnapshotItem(item, pending.TrackedItem)))
									rebuiltScrollIndex = -1;
								preserveItem = rebuiltScrollIndex >= 0;
							}
							else
								preserveItem = ContainsItem(items, pending.Item);
						}
					}
					if (rebuiltPosition >= 0 || preserveItem)
						RebuildAdapterPreservingSelection();
					else
						UpdateAdapter();

					// Sync the loop manager's source so GetGoToIndex uses the correct item count
					// after the adapter is rebuilt. Without this, _itemsSource stays stale and
					// GetNearestAdapterPosition produces wrong results
					_carouselViewLoopManager.SetItemsSource(ItemsViewAdapter.ItemsSource);
					if (rebuiltPosition >= 0)
						ReplayPendingPosition(rebuiltPosition);
					else if (preserveItem)
						ReplayPendingItemRequest(rebuiltAdapter: true, rebuiltScrollIndex);
					else
						ScrollToPosition(carouselPosition);
				}
			}
			//If we are adding a new item make sure to maintain the CurrentItemPosition
			else if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add
				&& currentItemPosition != -1)
			{
				carouselPosition = currentItemPosition;
			}

			// Queue the rest up for later after the Adapter has finished processing item change notifications

			if (removingAnyPrevious)
			{
				_isInternalPositionUpdate = false;
				return;
			}

			// While Modifying the collection we should consider the ItemsUpdatingScrollMode to update the position
			if (Carousel.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepItemsInView)
			{
				// Removing the current item falls back to the first item. A CurrentItem
				// assignment made after this notification is handled in the dispatched callback.
				carouselPosition = 0;
			}

			var adapter = ItemsViewAdapter;
			Carousel.
				Handler.
				MauiContext.
				GetDispatcher()
					.Dispatch(() =>
					{
						try
						{
							if (Carousel is null || ItemsViewAdapter != adapter)
								return;

							bool scrollRequested = removalSupersededByJump || _scrollToCounter != savedScrollToCounter;
							bool currentItemUpdated = _currentItemUpdateCounter != savedCurrentItemUpdateCounter;

							// Do not let this deferred collection update override a ScrollTo or
							// CurrentItem request made after the collection notification.
							var selectionReplayPending = HasProtectedSelectionReplay();
							if (!scrollRequested && !currentItemUpdated && !selectionReplayPending)
							{
								// The source may have shrunk again since this change was delivered.
								var currentCount = ItemsViewAdapter.ItemsSource.Count;
								var lastPosition = Math.Max(0, currentCount - 1);
								var position = keepLastItemInView ? lastPosition : Math.Clamp(carouselPosition, 0, lastPosition);
								var positionRequest = _positionRequest;
								var applicationScroll = _applicationScrollCounter;
								SetCurrentItem(position);
								if (_scrollToCounter != savedScrollToCounter ||
									!IsReplayTargetCurrent(adapter, positionRequest, applicationScroll, savedCurrentItemUpdateCounter))
									return;

								// The collection policy owns the native scroll. Mapping Position
								// here could also scroll, depending on flags left by older callbacks.
								SetReplayPosition(position);
								if (_scrollToCounter != savedScrollToCounter || Carousel?.Position != position ||
									!IsReplayTargetCurrent(adapter, positionRequest, applicationScroll, savedCurrentItemUpdateCounter))
									return;

								if (_applicationJump is not null)
								{
									// This policy was captured after the observer's scroll and takes
									// precedence; discard that jump's pending alignment as well.
									_applicationJump = null;
									ScrollHelper.CancelPendingAdjustment();
								}

								if (Carousel.Loop)
								{
									UpdateLoopCentering(currentCount);
								}
								else if (currentCount > 0)
								{
									if (removingLastElement && removingCurrentElement &&
										e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Remove)
									{
										// The removed tail has no offset to preserve; center its replacement.
										ScrollHelper.CancelPendingOffsetAdjustment();
										ScrollHelper.JumpScrollToPosition(position, Microsoft.Maui.Controls.ScrollToPosition.Center);
									}
									else
										ScrollToPosition(position);
								}
							}
							else if (!scrollRequested && currentItemUpdated && !selectionReplayPending)
							{
								var updatedCurrentItemPosition =
									ItemsViewAdapter.ItemsSource.GetPosition(Carousel.CurrentItem);

								if (updatedCurrentItemPosition >= 0)
								{
									_noNeedForScroll = true;
									Carousel.SetValueFromRenderer(
										CarouselView.PositionProperty,
										updatedCurrentItemPosition);

									if (Carousel.Loop)
									{
										UpdateLoopCentering(ItemsViewAdapter.ItemsSource.Count);
									}
									else
									{
										ScrollToItemPosition(
											updatedCurrentItemPosition,
											shouldAnimate: false);
									}
								}
							}

							// If we are adding or removing the last item we need to update
							// the inset that we give to items so they are centered.
							if (e.NewStartingIndex == count - 1 || removingLastElement)
							{
								UpdateItemDecoration();
							}

							UpdateVisualStates();
						}
						finally
						{
							// Reset flag after collection operations complete,
							// always reset even if ScrollTo was called or an exception occurred
							_isInternalPositionUpdate = false;
							_noNeedForScroll = false;
						}
					});
		}

		void UpdateItemDecoration()
		{
			if (_itemDecoration != null)
				RemoveItemDecoration(_itemDecoration);
			_itemDecoration = CreateSpacingDecoration(ItemsLayout);
			AddItemDecoration(_itemDecoration);
		}

		internal void UpdateLoop()
		{
			if (Carousel is null)
			{
				return;
			}

			var loopValue = Carousel.Loop;
			var previousLoopValue = _lastLoopValue;
			_lastLoopValue = loopValue;

			// Ignore startup mapper call and repeated same-value mapper calls.
			if (!_initialized || !previousLoopValue.HasValue || previousLoopValue.Value == loopValue)
			{
				return;
			}

			// Preserve both the Position and the CurrentItem because UpdateAdapter() resets
			// CarouselView.Position to 0 and CarouselView.CurrentItem to null on rebuild.
			int currentPosition = Carousel.Position;
			object currentItem = Carousel.CurrentItem;

			UpdateAdapter();

			// Restore the logical position and current item so bindings/MVVM observers
			// see the same state after the loop change.
			if (ItemsViewAdapter?.ItemsSource is not null && ItemsViewAdapter.ItemsSource.Count > 0)
			{
				if (currentPosition >= 0 && currentPosition < ItemsViewAdapter.ItemsSource.Count)
				{
					Carousel.SetValueFromRenderer(CarouselView.PositionProperty, currentPosition);

					var restoredItem = currentItem ?? ItemsViewAdapter.ItemsSource.GetItem(currentPosition);
					SetCurrentItemFromRenderer(restoredItem);
				}
			}

			// In Windows, the scrollbar is hidden when Loop is enabled.
			// For platform consistency, apply the same behavior on Android.
			UpdateScrollBarVisibility(Carousel);
			if (Carousel.Loop)
			{
				var itemCount = ItemsViewAdapter.ItemsSource.Count;
				int loopedPosition = LoopedPosition(itemCount) + currentPosition;
				ScrollToPosition(loopedPosition);
			}
			else
			{
				ScrollToPosition(currentPosition);
			}
		}

		void UpdateInitialPosition()
		{
			//if we don't have any items don't update position
			if (ItemsViewAdapter == null || ItemsViewAdapter.ItemsSource.Count == 0)
				return;

			int itemCount = 0;
			int position;

			if (Carousel.CurrentItem != null)
			{
				var carouselEnumerator = ItemsView.ItemsSource.GetEnumerator();
				var items = new List<object>();

				while (carouselEnumerator.MoveNext())
				{
					items.Add(carouselEnumerator.Current);
					itemCount++;
				}

				position = items.IndexOf(Carousel.CurrentItem);

				// The CurrentItem isn't found if, for example, enumerating the ItemsSource creates new items
				// each time. Keep the current Position then, as iOS does, instead of setting it to -1
				if (position == -1 && Carousel.Position >= 0 && Carousel.Position < items.Count)
					position = Carousel.Position;

				Carousel.Position = position;
			}
			else
			{
				position = Carousel.Position;
				if (Carousel.Loop && position == 0)
				{
					itemCount = ItemsViewAdapter.ItemsSource.Count;
				}
			}

			_oldPosition = position;

			SetCurrentItem(_oldPosition);

			if (Carousel.Loop)
			{
				UpdateLoopCentering(itemCount);
			}
			else
			{
				ScrollHelper.JumpScrollToPosition(_oldPosition, Microsoft.Maui.Controls.ScrollToPosition.Center);
			}
			_gotoPosition = -1;
		}

		int LoopedPosition(int itemCount)
		{
			if (itemCount == 0)
			{
				return 0;
			}

			var loopScale = CarouselViewLoopManager.LoopScale / 2;
			return loopScale - (loopScale % itemCount);
		}

		void UpdateLoopCentering(int itemCount)
		{
			if (ItemsViewAdapter is null || itemCount == 0)
			{
				return;
			}

			var currentPosition = Carousel.Position;

			// Calculate the proper looped index for centering
			var index = LoopedPosition(itemCount) + currentPosition;
			ScrollHelper.JumpScrollToPosition(index, Microsoft.Maui.Controls.ScrollToPosition.Center);
		}

		void UpdatePositionFromVisibilityChanges()
		{
			if (_isVisible != ItemsView.IsVisible)
				UpdateInitialPosition();

			_isVisible = ItemsView.IsVisible;
		}

		void UpdateScrollBarVisibility(CarouselView carouselView)
		{
			if (carouselView.Loop)
			{
				HorizontalScrollBarEnabled = false;
				VerticalScrollBarEnabled = false;
			}
			else
			{
				UpdateHorizontalScrollBarVisibility();
				UpdateVerticalScrollBarVisibility();
			}
		}

		void HandleReplaceAction(
			System.Collections.Specialized.NotifyCollectionChangedEventArgs e,
			int carouselPosition,
			int count,
			int savedScrollToCounter,
			int savedCurrentItemUpdateCounter,
			IItemsViewSource observableItemsSource)
		{
			_noNeedForScroll = true;
			_gotoPosition = -1;

			if (Carousel.Loop)
			{
				// In Loop mode the on-screen cells live at virtual positions
				// (virtualPosition % itemCount), so the NotifyItemChanged(realIndex) that the
				// items source already raised never reaches the visible virtual cell. Rebind
				// just the visible virtual cells that map to the replaced index so the new
				// value is shown, WITHOUT rebuilding the adapter (UpdateAdapter resets
				// Position/CurrentItem, which caused a visible flash to position 0 and a
				// cascade of PositionChanged/CurrentItemChanged events).
				// Iterate over the full replaced range in case the Replace event covers more
				// than one item (e.g. from a custom INotifyCollectionChanged source).
				var replaceCount = e.OldItems?.Count ?? 1;

				// An indexless Replace here means the items source already refreshed the
				// adapter because it could not identify a unique range.
				var startIndex = e.OldStartingIndex;
				for (int i = 0; startIndex >= 0 && i < replaceCount; i++)
				{
					RebindVisibleLoopItem(startIndex + i, count);
				}

				var dispatched = Carousel.Handler.MauiContext.GetDispatcher().Dispatch(() =>
				{
					try
					{
						// Carousel can become null if TearDownOldElement runs between the
						// Dispatch call above and this callback's execution (e.g. the user
						// navigates away while a live collection change is in flight).
						if (Carousel is null)
						{
							return;
						}

						if (_scrollToCounter == savedScrollToCounter)
						{
							var selectionReplayPending = HasProtectedSelectionReplay();
							if (!selectionReplayPending && _currentItemUpdateCounter != savedCurrentItemUpdateCounter)
							{
								var currentItemPosition = observableItemsSource.GetPosition(Carousel.CurrentItem);
								if (currentItemPosition >= 0)
								{
									Carousel.SetValueFromRenderer(CarouselView.PositionProperty, currentItemPosition);
									ScrollToItemPosition(currentItemPosition, shouldAnimate: false);
								}
							}
							else if (!selectionReplayPending)
							{
								// Position and the virtual scroll offset are unchanged, so we
								// only refresh CurrentItem to the new value at the same position.
								// We must NOT ScrollToPosition here: the logical index maps to
								// the start of the virtual range, which would jump the loop
								// carousel away from its current location.
								// A preceding append can have moved KeepLastItemInView to the new end by now.
								SetCurrentItem(Carousel.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView
									? Carousel.Position : carouselPosition);
							}

							UpdateVisualStates();
						}
					}
					finally
					{
						_isInternalPositionUpdate = false;

						// Replace doesn't change Position, so no PositionChanged-driven
						// UpdateFromPosition call arrives to consume the flag. Reset it here
						// so the next legitimate programmatic Position update isn't ignored.
						_noNeedForScroll = false;
					}
				});

				// Dispatch can refuse to queue work (e.g. during a teardown race). In that case the
				// callback above (and its finally block) never runs, so reset the flags here to avoid
				// leaving future position updates permanently blocked.
				if (!dispatched)
				{
					_isInternalPositionUpdate = false;
					_noNeedForScroll = false;
				}

				return;
			}

			// Handler and MauiContext are guaranteed non-null here — CollectionItemsSourceChanged
			// guards for null at its entry point and returns early.
			var replaceDispatched = Carousel.Handler.MauiContext.GetDispatcher().Dispatch(() =>
			{
				try
				{
					// Carousel can become null if TearDownOldElement runs between the
					// Dispatch call above and this callback's execution (e.g. the user
					// navigates away while a live collection change is in flight).
					if (Carousel is null)
					{
						return;
					}

					// If someone called explicit ScrollTo before the dispatched
					// callback was delivered then don't override it.
					if (_scrollToCounter == savedScrollToCounter)
					{
						var selectionReplayPending = HasProtectedSelectionReplay();
						if (!selectionReplayPending && _currentItemUpdateCounter != savedCurrentItemUpdateCounter)
						{
							var currentItemPosition = observableItemsSource.GetPosition(Carousel.CurrentItem);
							if (currentItemPosition >= 0)
							{
								Carousel.SetValueFromRenderer(CarouselView.PositionProperty, currentItemPosition);
								ScrollToItemPosition(currentItemPosition, shouldAnimate: false);
							}
						}
						else if (!selectionReplayPending)
						{
							// A prior add or removal can have already selected another position.
							// Refresh its item without restoring the captured pre-change position.
							SetCurrentItem(Carousel.Position);
						}

						UpdateVisualStates();
					}
				}
				finally
				{
					_isInternalPositionUpdate = false;

					// Replace doesn't change Position, so no PositionChanged-driven
					// UpdateFromPosition call arrives to consume the flag. Reset it here
					// so the next legitimate programmatic Position update isn't ignored.
					_noNeedForScroll = false;
				}
			});

			// Dispatch can refuse to queue work (e.g. during a teardown race). In that case the
			// callback above (and its finally block) never runs, so reset the flags here to avoid
			// leaving future position updates permanently blocked.
			if (!replaceDispatched)
			{
				_isInternalPositionUpdate = false;
				_noNeedForScroll = false;
			}
		}

		// Rebinds the visible virtual cells that currently display the replaced item so a Replace
		// is reflected on screen without rebuilding the adapter. In Loop mode the visible cells
		// live at virtual positions where (virtualPosition % itemCount) == changedIndex, so a plain
		// NotifyItemChanged(changedIndex) never reaches them. Off-screen cells are not touched;
		// they pick up the new value from the live items source when scrolled into view.
		void RebindVisibleLoopItem(int changedIndex, int itemCount)
		{
			if (itemCount <= 0 || changedIndex < 0)
			{
				return;
			}

			var adapter = GetAdapter();
			if (adapter is null)
			{
				return;
			}

			if (!(GetLayoutManager() is LinearLayoutManager layoutManager))
			{
				adapter.NotifyDataSetChanged();
				return;
			}

			var firstVisibleItemPosition = layoutManager.FindFirstVisibleItemPosition();
			var lastVisibleItemPosition = layoutManager.FindLastVisibleItemPosition();

			if (firstVisibleItemPosition == RecyclerView.NoPosition || lastVisibleItemPosition == RecyclerView.NoPosition)
			{
				adapter.NotifyDataSetChanged();
				return;
			}

			for (int virtualPosition = firstVisibleItemPosition; virtualPosition <= lastVisibleItemPosition; virtualPosition++)
			{
				if (virtualPosition % itemCount == changedIndex)
				{
					adapter.NotifyItemChanged(virtualPosition);
				}
			}
		}

		void UpdateVisualStates()
		{
			if (!(GetLayoutManager() is LinearLayoutManager layoutManager))
				return;

			var first = layoutManager.FindFirstVisibleItemPosition();
			var last = layoutManager.FindLastVisibleItemPosition();


			if (first == -1)
				return;

			var newViews = new List<View>();
			var carouselPosition = this.CalculateCenterItemIndex(first, layoutManager, false);
			var previousPosition = carouselPosition - 1;
			var nextPosition = carouselPosition + 1;

			for (int i = first; i <= last; i++)
			{
				var cell = layoutManager.FindViewByPosition(i);
				if (!((cell as ItemContentView)?.View is View itemView))
					return;

				if (i == carouselPosition)
				{
					VisualStateManager.GoToState(itemView, CarouselView.CurrentItemVisualState);
				}
				else if (i == previousPosition)
				{
					VisualStateManager.GoToState(itemView, CarouselView.PreviousItemVisualState);
				}
				else if (i == nextPosition)
				{
					VisualStateManager.GoToState(itemView, CarouselView.NextItemVisualState);
				}
				else
				{
					VisualStateManager.GoToState(itemView, CarouselView.DefaultItemVisualState);
				}

				newViews.Add(itemView);

				if (!Carousel.VisibleViews.Contains(itemView))
				{
					Carousel.VisibleViews.Add(itemView);
				}
			}

			foreach (var itemView in _oldViews)
			{
				if (!newViews.Contains(itemView))
				{
					VisualStateManager.GoToState(itemView, CarouselView.DefaultItemVisualState);
					if (Carousel.VisibleViews.Contains(itemView))
					{
						Carousel.VisibleViews.Remove(itemView);
					}
				}
			}

			_oldViews = newViews;
		}

		void CarouselViewScrolled(object sender, ItemsViewScrolledEventArgs e)
		{
			if (!_initialized || !_isVisible)
				return;

			// Do not process scroll events triggered by internal collection changes
			// (e.g. item inserted at index 0 shifts RecyclerView scroll offset)
			if (_isInternalPositionUpdate)
				return;

			// A jump's alignment can raise Scrolled before the final layout report.
			if (IsCurrentApplicationJump())
			{
				// An immediate Start jump has no second alignment step. Publish selection
				// before application Scrolled subscribers read it, without mapping another jump.
				if (_applicationJump is { ReportInScrolled: true } && e.CenterItemIndex >= 0 &&
					!ItemsViewAdapter.CollectionChangedDispatcher.HasPendingChanges && !HasPendingPosition() && !HasPendingItemRequest())
					ReportNativeSelection(e.CenterItemIndex);
				return;
			}

			_noNeedForScroll = false;
			var index = e.CenterItemIndex;
			if (index == -1)
				return;

			UpdatePosition(index);
			UpdateVisualStates();
		}

		int GetCarouselViewCurrentIndex() =>
			ItemsViewAdapter is { } adapter && GetAdapter() == adapter
				? CarouselViewOnScrollListener.GetItemIndex(this, this.GetCenteredView(), adapter.ItemsSource.Count, Carousel.Loop)
				: RecyclerView.NoPosition;

		void UpdatePosition(int position)
		{
			var carouselPosition = Carousel.Position;

			// We arrived center
			if (position == _gotoPosition)
				_gotoPosition = -1;

			if (_gotoPosition == -1 && carouselPosition != position && !HasPendingPosition() && !HasPendingItemRequest())
				Carousel.SetValueFromRenderer(CarouselView.PositionProperty, position);
		}

		void SetCurrentItem(int carouselPosition)
		{
			if (ItemsViewAdapter?.ItemsSource is not { } source || (uint)carouselPosition >= (uint)source.Count)
				return;

			var item = source.GetItem(carouselPosition);
			SetCurrentItemFromRenderer(item);
		}

		void SetCurrentItemFromRenderer(object item)
		{
			var carousel = Carousel;
			var wasUpdatingCurrentItem = _isUpdatingCurrentItem;
			_isUpdatingCurrentItem = true;
			try
			{
				carousel.SetValueFromRenderer(CarouselView.CurrentItemProperty, item);
			}
			finally
			{
				_isUpdatingCurrentItem = wasUpdatingCurrentItem;
			}

			// BindableObject drains nested assignments before the setter returns.
			// Replay an application selection after renderer synchronization finishes.
			if (!wasUpdatingCurrentItem && ReferenceEquals(Carousel, carousel)
				&& !Equals(carousel.CurrentItem, item))
			{
				((IMauiCarouselRecyclerView)this).UpdateFromCurrentItem();
			}
		}

		void IMauiCarouselRecyclerView.UpdateFromCurrentItem()
		{
			// Renderer synchronization is not a new application selection.
			if (_isUpdatingCurrentItem)
			{
				return;
			}

			_currentItemUpdateCounter++;
			CancelStartupIndexScroll();
			_pendingItemRequest = null;

			if (TryQueueCurrentItem(Carousel.CurrentItem))
				return;

			if (_isInternalPositionUpdate)
			{
				return;
			}

			var currentItemPosition = ItemsViewAdapter.ItemsSource.GetPosition(Carousel.CurrentItem);
			var carouselPosition = Carousel.Position;

			if (_gotoPosition == -1 && currentItemPosition != carouselPosition)
			{
				_gotoPosition = currentItemPosition;
				ScrollToItemPosition(currentItemPosition, Carousel.AnimateCurrentItemChanges);
			}
		}

		void IMauiCarouselRecyclerView.UpdateFromPosition()
		{
			var carouselPosition = Carousel.Position;
			if (_replayingSelectionPosition == carouselPosition)
				return;

			var adapter = ItemsViewAdapter;
			var itemCount = adapter?.ItemsSource.Count ?? 0;
			_pendingPosition = null;
			var request = ++_positionRequest;
			CancelStartupIndexScroll();

			// A synchronous append can leave its collection callback pending even
			// though the new position is already in the adapter.
			if (carouselPosition >= 0 &&
				adapter?.CollectionChangedDispatcher is { HasPendingChanges: true } dispatcher &&
				(carouselPosition >= itemCount || dispatcher.HasPendingMainThreadChanges || (!Carousel.Loop && _noNeedForScroll)) &&
				adapter.ItemsSource is ObservableItemsSource { OriginalCollection: { } items })
			{
				if (TryGetItemAt(items, carouselPosition, out var item))
				{
					if (TryQueuePosition(adapter, dispatcher, request, carouselPosition, item))
					{
						if (!_initialized && Carousel.Loop)
							_carouselViewLoopManager.RemovePendingStartupPositions();
						return;
					}
				}
				else if (carouselPosition < itemCount)
				{
					throw new IndexOutOfRangeException($"Can't set CarouselView to position {carouselPosition}. The pending ItemsSource does not have an item at that position.");
				}
			}

			if (!_initialized)
			{
				_carouselViewLoopManager.AddPendingStartupPosition(carouselPosition);
			}

			if (itemCount == 0)
			{
				//we are trying to set a position but our Collection doesn't have items still
				_oldPosition = carouselPosition;
				return;
			}

			if (carouselPosition >= itemCount || carouselPosition < 0)
				throw new IndexOutOfRangeException($"Can't set CarouselView to position {carouselPosition}. ItemsSource has {itemCount} items.");

			// A PositionChanged callback can redirect an accepted replay before its native jump.
			var redirectingReplay = _replayingSelectionPosition.HasValue;
			if (redirectingReplay)
			{
				_gotoPosition = -1;
				_noNeedForScroll = false;
			}
			ApplyPosition(carouselPosition, replayingPosition: redirectingReplay);
		}

		bool TryQueuePosition(ItemsViewAdapter<CarouselView, IItemsViewSource> adapter,
			ItemsViewCollectionChangedDispatcher dispatcher, int request, int position, object item)
		{
			Action replay = () =>
			{
				if (ItemsViewAdapter == adapter && request == _positionRequest)
					ReplayPendingPosition();
			};
			if (!dispatcher.TryDispatchAfterPendingChanges(replay, ordersSelection: true))
				return false;

			_pendingPosition = (position, item, replay, _applicationScrollCounter, _currentItemUpdateCounter);
			return true;
		}

		static bool TryGetItemAt(System.Collections.IEnumerable items, int position, out object item)
		{
			if (position < 0)
			{
				item = null;
				return false;
			}

			if (items is System.Collections.IList list)
			{
				if (position < list.Count)
				{
					item = list[position];
					return true;
				}
			}
			else
			{
				foreach (var candidate in items)
				{
					if (position-- == 0)
					{
						item = candidate;
						return true;
					}
				}
			}

			item = null;
			return false;
		}

		int GetRebuildIndex(System.Collections.IEnumerable items, Action replay, int position, object item, MarshalingObservableCollection snapshot)
		{
			var index = ItemsViewAdapter.CollectionChangedDispatcher.GetIndexAfterPendingChanges(replay, position, item, snapshot);
			return TryGetItemAt(items, index, out var current) &&
				ItemsViewCollectionChangedDispatcher.SameSnapshotItem(current, item) ? index : -1;
		}

		bool TryQueueCurrentItem(object item)
		{
			var adapter = ItemsViewAdapter;
			if (adapter?.CollectionChangedDispatcher is not { HasPendingChanges: true } dispatcher ||
				adapter.ItemsSource is not ObservableItemsSource { OriginalCollection: { } items } ||
				// A pending collection callback cannot be trusted to apply this selection after the queue drains.
				(!dispatcher.HasPendingMainThreadChanges && !_isInternalPositionUpdate && adapter.ItemsSource.GetPosition(item) >= 0) ||
				!ContainsItem(items, item))
				return false;

			if (!QueueItemRequest(adapter, dispatcher, item, null))
				return false;

			if (!_initialized && Carousel.Loop)
				_carouselViewLoopManager.RemovePendingStartupPositions();
			return true;
		}

		bool QueueItemRequest(ItemsViewAdapter<CarouselView, IItemsViewSource> adapter,
			ItemsViewCollectionChangedDispatcher dispatcher, object item, ScrollToRequestEventArgs scroll, bool rebuiltAdapter = false,
			ScrollEntry entry = ScrollEntry.ItemsView)
		{
			var scrollCounter = scroll != null ? _applicationScrollCounter + 1 : _applicationScrollCounter;
			var request = new PendingItemRequest(item, scroll, _positionRequest, scrollCounter, _currentItemUpdateCounter, entry);
			request.Replay = () =>
			{
				if (ItemsViewAdapter == adapter && ReferenceEquals(_pendingItemRequest, request))
					ReplayPendingItemRequest(rebuiltAdapter);
			};
			if (!dispatcher.TryDispatchAfterPendingChanges(request.Replay,
				ordersSelection: scroll == null || scroll.Mode == ScrollToMode.Position || Carousel.Loop))
				return false;

			CancelStartupIndexScroll();
			_pendingPosition = null;
			_applicationScrollCounter = scrollCounter;
			_pendingItemRequest = request;
			return true;
		}

		static bool ContainsItem(System.Collections.IEnumerable items, object item)
		{
			if (items is System.Collections.IList list)
				return list.Contains(item);

			foreach (var candidate in items)
			{
				if (Equals(candidate, item))
					return true;
			}

			return false;
		}

		bool HasPendingItemRequest() => _pendingItemRequest is { } pending && Carousel != null &&
			_positionRequest == pending.PositionRequest && _applicationScrollCounter == pending.ScrollCounter &&
			_currentItemUpdateCounter == pending.ItemCounter &&
			(pending.Scroll != null || Equals(Carousel.CurrentItem, pending.Item));

		bool HasProtectedSelectionReplay() => HasPendingPosition() ||
			_pendingItemRequest is ({ Scroll: null } or { AwaitingFirstLayout: true } or
				{ CorrectingReplay: true } or { TracksReplayedIndex: true }) &&
			HasPendingItemRequest();

		void CancelStartupIndexScroll()
		{
			if (_pendingItemRequest is { AwaitingFirstLayout: true, TracksReplayedIndex: true })
			{
				ItemsViewAdapter?.CollectionChangedDispatcher.CancelLayoutIndexScroll();
				_pendingItemRequest = null;
			}
		}

		void ReplayPendingItemRequest(bool rebuiltAdapter, int rebuiltScrollIndex = -1)
		{
			var hasPendingRequest = HasPendingItemRequest();
			var pending = _pendingItemRequest;
			if (!hasPendingRequest)
			{
				_pendingItemRequest = null;
				return;
			}

			// A jump before the first layout can miss CarouselView's Scrolled subscription.
			if (!_initialized && pending.Scroll is not null)
			{
				pending.AwaitingFirstLayout = true;
				if (pending.Scroll.Mode == ScrollToMode.Position &&
					ItemsViewAdapter.ItemsSource is ObservableItemsSource { Snapshot: { } snapshot })
				{
					var index = rebuiltScrollIndex >= 0 ? rebuiltScrollIndex : pending.Scroll.Index;
					if ((uint)index >= (uint)snapshot.Count ||
						!ItemsViewCollectionChangedDispatcher.SameSnapshotItem(snapshot[index], pending.Item))
					{
						_pendingItemRequest = null;
						return;
					}

					pending.TracksReplayedIndex = true;
					pending.TrackedItem = pending.Item;
					ItemsViewAdapter.CollectionChangedDispatcher.TrackIndexScroll(snapshot, index, pending.Item, mapped =>
					{
						if (!ReferenceEquals(_pendingItemRequest, pending))
							return;

						if ((uint)mapped >= (uint)snapshot.Count ||
							!ItemsViewCollectionChangedDispatcher.SameSnapshotItem(snapshot[mapped], pending.Item))
						{
							_pendingItemRequest = null;
							return;
						}

						pending.TracksReplayedIndex = false;
						ReplayPendingItemRequest(rebuiltAdapter: false, mapped);
					}, reportMissing: true, waitForLayout: true);
				}
				return;
			}

			_pendingItemRequest = null;

			var replayingAfterFirstLayout = pending.AwaitingFirstLayout;
			pending.AwaitingFirstLayout = false;
			var scroll = pending.Scroll;
			var positionRequest = scroll;
			if (rebuiltScrollIndex >= 0 && (scroll.Mode == ScrollToMode.Element || scroll.Index != rebuiltScrollIndex))
				positionRequest = new ScrollToRequestEventArgs(rebuiltScrollIndex, scroll.GroupIndex, scroll.ScrollToPosition, scroll.IsAnimated);
			if (scroll?.Mode == ScrollToMode.Position)
				scroll = positionRequest;

			var position = positionRequest != null ? DetermineTargetPosition(positionRequest) :
				ItemsViewAdapter.ItemsSource.GetPosition(pending.Item);
			if (position < 0)
			{
				var source = ItemsViewAdapter.ItemsSource;
				var itemCount = source.Count;
				if (rebuiltScrollIndex >= 0 && rebuiltScrollIndex < itemCount)
					position = LoopedPosition(itemCount) + rebuiltScrollIndex;
				// A collection notification can invalidate the laid-out center before replay,
				// even when it keeps the same adapter.
				else if (Carousel.Loop && scroll is { Mode: ScrollToMode.Position } &&
					(uint)scroll.Index < (uint)itemCount &&
					ItemsViewCollectionChangedDispatcher.SameSnapshotItem(source.GetItem(scroll.Index), pending.Item))
					position = LoopedPosition(itemCount) + scroll.Index;
			}

			if (position < 0 || position >= ItemsViewAdapter.ItemCount)
				return;

			_gotoPosition = -1;
			_noNeedForScroll = false;
			_scrollToCounter++;
			var adapter = ItemsViewAdapter;
			if (scroll != null)
			{
				// Native selection reporting belongs to the explicit scroll from this point on.
				_isInternalPositionUpdate = false;
				if (rebuiltAdapter || replayingAfterFirstLayout)
				{
					// Queue edits from the application scroll hooks until the replay target can be tracked.
					var replay = (Scroll: scroll, Position: position, pending.Entry);
					adapter.CollectionChangedDispatcher.DeliverSelection(() => ReplayApplicationScroll(replay.Scroll, replay.Position, replay.Entry));
				}
				else
					ReplayApplicationScroll(scroll, position, pending.Entry);
				// Include collection edits queued by observers of the initial jump.
				if (IsReplayTargetCurrent(adapter, pending.PositionRequest, pending.ScrollCounter, pending.ItemCounter) &&
					adapter.CollectionChangedDispatcher.HasPendingChanges)
				{
					if (Carousel.Loop && adapter.ItemsSource is ObservableItemsSource { Snapshot: { Count: > 0 } snapshot })
					{
						// A younger edit can discard this adapter before layout consumes the jump.
						var count = snapshot.Count;
						var index = scroll.Mode == ScrollToMode.Position ? scroll.Index :
							rebuiltScrollIndex >= 0 ? rebuiltScrollIndex : position % count;
						if ((uint)index >= (uint)count)
							return;
						var item = scroll.Mode == ScrollToMode.Position ? pending.Item : snapshot[index];
						pending.TracksReplayedIndex = true;
						pending.TrackedItem = item;
						_pendingItemRequest = pending;
						adapter.CollectionChangedDispatcher.TrackIndexScroll(snapshot, index, item, mapped =>
						{
							if (!ReferenceEquals(_pendingItemRequest, pending))
								return;

							if ((uint)mapped < (uint)snapshot.Count &&
								ItemsViewCollectionChangedDispatcher.SameSnapshotItem(snapshot[mapped], item) &&
								IsReplayTargetCurrent(adapter, pending.PositionRequest, pending.ScrollCounter, pending.ItemCounter))
							{
								if (mapped != index || snapshot.Count != count)
								{
									ReplayPendingItemRequest(rebuiltAdapter: false, mapped);
									return;
								}

								// The collection callbacks are stale even if the native target didn't move.
								_scrollToCounter++;
								ScrollHelper.CancelPendingOffsetAdjustment();
								_pendingItemRequest = null;
								ReportCompletedReplay(mapped);
								return;
							}
							_pendingItemRequest = null;
						}, reportMissing: true);
					}
					else if (!Carousel.Loop || scroll.Mode == ScrollToMode.Position)
						KeepReplayTarget(adapter, scroll.Mode == ScrollToMode.Position ? scroll.Index : position,
							pending.PositionRequest, pending.ScrollCounter, pending.ItemCounter,
							scroll, entry: pending.Entry, correction: Carousel.Loop ? null : pending);
				}
				return;
			}

			var centerWithoutRealizedCell = rebuiltAdapter || (!_initialized && Carousel.Loop);
			while (true)
			{
				// PositionChanged can mutate the snapshot synchronously.
				SetReplayPosition(position);
				if (!IsReplayTargetCurrent(adapter, pending.PositionRequest, pending.ScrollCounter, pending.ItemCounter) ||
					Carousel.Position != position || !Equals(Carousel.CurrentItem, pending.Item))
					return;

				if (!centerWithoutRealizedCell)
					break;

				var dispatcher = adapter.CollectionChangedDispatcher;
				if (dispatcher.HasPendingChanges && QueueItemRequest(adapter, dispatcher, pending.Item, null, rebuiltAdapter))
					return;

				var current = adapter.ItemsSource.GetPosition(pending.Item);
				if (current < 0)
					return;
				if (current == position)
					break;
				position = current;
			}

			if (centerWithoutRealizedCell)
				UpdateLoopCentering(adapter.ItemsSource.Count);
			else
			{
				var animate = Carousel.AnimateCurrentItemChanges;
				ItemsView.RequestScroll(new SelectionReplayScrollRequest(position, animate));
				if (ItemsViewAdapter == adapter && Carousel is
					({ Loop: false, ItemsUpdatingScrollMode: not ItemsUpdatingScrollMode.KeepLastItemInView } or
					 { Loop: true, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView }) &&
					IsReplayTargetCurrent(adapter, pending.PositionRequest, pending.ScrollCounter, pending.ItemCounter) &&
					Equals(Carousel.CurrentItem, pending.Item) && adapter.CollectionChangedDispatcher.HasPendingChanges)
					KeepReplayTarget(adapter, position, pending.PositionRequest, pending.ScrollCounter, pending.ItemCounter, animate: animate,
						centerLoop: Carousel.Loop, correction: pending);
			}
		}

		enum ScrollEntry { ItemsView, PlatformInterface, ConcretePlatform, ConcretePlatformOverride }

		void ReplayApplicationScroll(ScrollToRequestEventArgs scroll, int position, ScrollEntry entry)
		{
			if (entry == ScrollEntry.ConcretePlatform)
			{
				ApplyScrollTo(scroll, position);
				return;
			}

			var previous = _replayingApplicationScroll;
			_replayingApplicationScroll = (scroll, position);
			try
			{
				if (entry is ScrollEntry.PlatformInterface or ScrollEntry.ConcretePlatformOverride)
					ScrollTo(scroll);
				else
					ScrollToRequested(ItemsView, scroll);
			}
			finally
			{
				_replayingApplicationScroll = previous;
			}
		}

		void KeepReplayTarget(ItemsViewAdapter<CarouselView, IItemsViewSource> adapter, int originalIndex,
			int positionRequest, int scrollCounter, int itemCounter, ScrollToRequestEventArgs scroll = null, bool animate = false,
			bool centerLoop = false, ScrollEntry entry = ScrollEntry.ItemsView, PendingItemRequest correction = null,
			bool protectPosition = false)
		{
			var source = adapter.ItemsSource;
			if (source is not ObservableItemsSource { Snapshot: { } snapshot } ||
				originalIndex < 0 || originalIndex >= source.Count)
				return;

			var item = source.GetItem(originalIndex);
			var originalCount = source.Count;
			if (adapter.CollectionChangedDispatcher.TryDispatchMappedIndexAfterPendingChanges(originalIndex, item, snapshot, Complete))
			{
				if (protectPosition && IsReplayTargetCurrent(adapter, positionRequest, scrollCounter, itemCounter) &&
					Carousel.Position == originalIndex && Equals(Carousel.CurrentItem, item))
					correction = new PendingItemRequest(item, null, positionRequest, scrollCounter, itemCounter, entry);

				// Collection callbacks between drain batches must not supersede this replay.
				if (correction is not null)
				{
					correction.CorrectingReplay = true;
					_pendingItemRequest = correction;
				}
			}

			void Complete(int index)
			{
				if (correction is not null)
				{
					if (!ReferenceEquals(_pendingItemRequest, correction))
						return;

					_pendingItemRequest = null;
				}
				Correct(index);
			}

			void Correct(int index)
			{
				if (index < 0 || index >= source.Count ||
					!ItemsViewCollectionChangedDispatcher.SameSnapshotItem(source.GetItem(index), item) ||
					!IsReplayTargetCurrent(adapter, positionRequest, scrollCounter, itemCounter) ||
					(scroll == null && !Equals(Carousel.CurrentItem, item)))
					return;

				if (centerLoop)
				{
					if (!Carousel.Loop)
						return;

					// Collection callbacks already queued by these edits must not override this selection.
					_scrollToCounter++;
					ScrollHelper.CancelPendingOffsetAdjustment();
					if (index != originalIndex || source.Count != originalCount || Carousel.Position != index)
					{
						SetReplayPosition(index);
						if (!IsReplayTargetCurrent(adapter, positionRequest, scrollCounter, itemCounter) ||
							Carousel.Position != index || !Equals(Carousel.CurrentItem, item))
							return;

						_gotoPosition = -1;
						_noNeedForScroll = false;
						_isInternalPositionUpdate = false;
						UpdateLoopCentering(source.Count);
					}
				}
				else if (index != originalIndex)
				{
					// Native layout may not have consumed the original jump when the item moves.
					var adjusted = scroll?.Mode == ScrollToMode.Position
						? new ScrollToRequestEventArgs(index, scroll.GroupIndex, scroll.ScrollToPosition, scroll.IsAnimated)
						: scroll ?? new SelectionReplayScrollRequest(index, animate);
					var position = scroll?.Mode == ScrollToMode.Element ? index : DetermineTargetPosition(adjusted);
					if (position < 0 || position >= adapter.ItemCount)
						return;

					if (scroll == null)
					{
						SetReplayPosition(index);
						if (!IsReplayTargetCurrent(adapter, positionRequest, scrollCounter, itemCounter) ||
							Carousel.Position != index || !Equals(Carousel.CurrentItem, item))
							return;
					}

					_gotoPosition = -1;
					_noNeedForScroll = false;
					_isInternalPositionUpdate = false;
					_scrollToCounter++;
					if (scroll != null)
						ReplayApplicationScroll(adjusted, position, entry);
					else
						ApplyScrollTo(adjusted, position);
				}
				else
				{
					_scrollToCounter++;
					// Even an edit after the target can arm KeepScrollOffset before the jump is laid out.
					ScrollHelper.CancelPendingOffsetAdjustment();
					if (scroll is not null && correction is not null)
						ReportCompletedReplay(index);
				}

				// The correction itself can queue more collection changes via PositionChanged.
				if (IsReplayTargetCurrent(adapter, positionRequest, scrollCounter, itemCounter) &&
					adapter.CollectionChangedDispatcher.HasPendingChanges)
					KeepReplayTarget(adapter, index, positionRequest, scrollCounter, itemCounter, scroll, animate, centerLoop, entry, correction);
			}
		}

		void ReportCompletedReplay(int position)
		{
			// Native layout may have reached the target while collection changes blocked selection reporting.
			if (GetCarouselViewCurrentIndex() == position)
				ReportNativeSelection(position);
		}

		void ReportNativeSelection(int position)
		{
			_isInternalPositionUpdate = false;
			_noNeedForScroll = false;
			_gotoPosition = -1;
			// A completed native move is not a new mapped request. In particular,
			// mapping Position can overwrite the offset supplied by a ScrollTo override.
			var adapter = ItemsViewAdapter;
			var scrollCounter = _applicationScrollCounter;
			var positionRequest = _positionRequest;
			var itemCounter = _currentItemUpdateCounter;
			SetReplayPosition(position);
			if (IsReplayTargetCurrent(adapter, positionRequest, scrollCounter, itemCounter) &&
				Carousel.Position == position)
				SetCurrentItem(position);
		}

		void ReportApplicationJump()
		{
			if (_applicationJump is null || ScrollHelper.IsJumpPending)
				return;

			var isCurrent = IsCurrentApplicationJump();
			if (isCurrent && (HasPendingPosition() || HasPendingItemRequest()))
				return;

			_applicationJump = null;
			if (!isCurrent || !_isVisible || Carousel.IsDragging)
				return;

			// The requested alignment (or a native override) can settle on a different
			// center, and a layout at the same coordinates need not raise OnScrolled.
			if (ItemsViewAdapter is not { } adapter || GetAdapter() != adapter ||
				GetLayoutManager() is not LinearLayoutManager layout)
				return;

			// Hit testing sees item animator translations and disappearing views. Use
			// the layout manager's children and their settled bounds for the completed jump.
			float centerX = Width / 2f;
			float centerY = Height / 2f;
			var count = adapter.ItemsSource.Count;
			for (int i = 0; i < layout.ChildCount; i++)
			{
				var child = layout.GetChildAt(i);
				if (child is null || centerX < child.Left || centerX >= child.Right ||
					centerY < child.Top || centerY >= child.Bottom)
					continue;

				var centeredIndex = CarouselViewOnScrollListener.GetItemIndex(this, child, count, Carousel.Loop);
				if (centeredIndex != RecyclerView.NoPosition)
				{
					ReportNativeSelection(centeredIndex);
					break;
				}
			}
		}

		bool IsCurrentApplicationJump() => _applicationJump is { } jump &&
			jump.Jump == ScrollHelper.Jumps && jump.ScrollRequest == _applicationScrollCounter &&
			jump.PositionRequest == _positionRequest && jump.ItemCounter == _currentItemUpdateCounter;

		internal void PrepareApplicationJumpForLayout()
		{
			// Adapter observers can arm offset restoration after an observer requests the jump.
			if (IsCurrentApplicationJump())
				ScrollHelper.CancelPendingOffsetAdjustment();
		}

		bool IsReplayTargetCurrent(ItemsViewAdapter<CarouselView, IItemsViewSource> adapter, int positionRequest, int scrollCounter, int itemCounter) =>
			ItemsViewAdapter == adapter && Carousel is not null &&
			_positionRequest == positionRequest && _applicationScrollCounter == scrollCounter &&
			_currentItemUpdateCounter == itemCounter;

		void SetReplayPosition(int position)
		{
			var previousReplayPosition = _replayingSelectionPosition;
			_replayingSelectionPosition = position;
			try
			{
				Carousel.SetValueFromRenderer(CarouselView.PositionProperty, position);
			}
			finally
			{
				_replayingSelectionPosition = previousReplayPosition;
			}
		}

		sealed class PendingItemRequest(object item, ScrollToRequestEventArgs scroll, int positionRequest, int scrollCounter, int itemCounter,
			ScrollEntry entry)
		{
			public object Item { get; } = item;
			public ScrollToRequestEventArgs Scroll { get; } = scroll;
			public int PositionRequest { get; } = positionRequest;
			public int ScrollCounter { get; } = scrollCounter;
			public int ItemCounter { get; } = itemCounter;
			public ScrollEntry Entry { get; } = entry;
			public bool AwaitingFirstLayout { get; set; }
			public bool CorrectingReplay { get; set; }
			public bool TracksReplayedIndex { get; set; }
			public object TrackedItem { get; set; }
			public Action Replay { get; set; }
		}

		bool HasPendingPosition() => _pendingPosition is { } pending &&
			Carousel?.Position == pending.Position && _applicationScrollCounter == pending.ScrollCounter &&
			_currentItemUpdateCounter == pending.ItemCounter;

		void ReplayPendingPosition(int rebuiltPosition = -1)
		{
			var hasPendingPosition = HasPendingPosition();
			var pending = _pendingPosition.GetValueOrDefault();
			_pendingPosition = null;
			if (!hasPendingPosition)
				return;

			var adapter = ItemsViewAdapter;
			var source = adapter.ItemsSource;
			var rebuiltAdapter = rebuiltPosition >= 0;
			var position = rebuiltAdapter ? rebuiltPosition : pending.Position;
			if (position < 0 || position >= source.Count)
				return;

			// Older collection callbacks must not overwrite this explicit selection.
			_scrollToCounter++;
			_noNeedForScroll = false;
			_gotoPosition = -1;
			ScrollHelper.CancelPendingOffsetAdjustment();
			if (rebuiltAdapter || (!_initialized && Carousel.Loop))
			{
				// Startup and a rebuilt looping adapter can both lack a realized center cell.
				adapter.CollectionChangedDispatcher.DeliverSelection(() =>
				{
					var request = _positionRequest;
					SetReplayPosition(position);
					if (!IsReplayTargetCurrent(adapter, request, pending.ScrollCounter, pending.ItemCounter) ||
						Carousel.Position != position)
						return;

					UpdateLoopCentering(source.Count);
					SetCurrentItem(position);
					if (IsReplayTargetCurrent(adapter, request, pending.ScrollCounter, pending.ItemCounter) &&
						adapter.CollectionChangedDispatcher.HasPendingChanges)
						KeepReplayTarget(adapter, position, request, pending.ScrollCounter, pending.ItemCounter, centerLoop: true,
							protectPosition: true);
				});
			}
			else
			{
				var request = _positionRequest;
				var animate = Carousel.AnimatePositionChanges && !_isInternalPositionUpdate;
				var scrolled = ApplyPosition(position, replayingPosition: true);
				// Even when this occurrence is already centered, a younger loop count change
				// can change the meaning of its native index before the next layout.
				if ((scrolled || Carousel is { Loop: true }) &&
					IsReplayTargetCurrent(adapter, request, pending.ScrollCounter, pending.ItemCounter) &&
					Carousel.Position == position && Carousel is
						({ Loop: false, ItemsUpdatingScrollMode: not ItemsUpdatingScrollMode.KeepLastItemInView } or
						 { Loop: true, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset or ItemsUpdatingScrollMode.KeepItemsInView }) &&
					adapter.CollectionChangedDispatcher.HasPendingChanges)
					KeepReplayTarget(adapter, position, request, pending.ScrollCounter, pending.ItemCounter, animate: animate,
						centerLoop: Carousel.Loop, protectPosition: true);
			}
		}

		bool ApplyPosition(int carouselPosition, bool replayingPosition = false)
		{
			if (carouselPosition == _gotoPosition)
				_gotoPosition = -1;

			if (_noNeedForScroll)
			{
				_noNeedForScroll = false;
				return false;
			}

			var centerPosition = GetCarouselViewCurrentIndex();
			var scroll = _gotoPosition == -1 && !Carousel.IsDragging &&
				(replayingPosition || !Carousel.IsScrolling) && centerPosition != carouselPosition;
			// A realized center cell can supply the loop index before the first global layout callback.
			if (scroll && (_initialized || !Carousel.Loop || centerPosition >= 0 || this.GetCenteredView() is not null))
			{
				if (_initialized)
				{
					_gotoPosition = carouselPosition;
				}
				else if (Carousel.Loop)
				{
					_carouselViewLoopManager.RemovePendingStartupPositions();
				}

				ScrollToItemPosition(carouselPosition, Carousel.AnimatePositionChanges, replayingPosition);
			}
			SetCurrentItem(carouselPosition);
			return scroll;
		}

		void ScrollToItemPosition(int position, bool shouldAnimate, bool replayingPosition = false)
		{
			if (position < 0 || position >= (ItemsViewAdapter?.ItemsSource?.Count ?? 0))
				return;

			// Disable animation during collection changes to prevent cascading scroll events
			var animate = shouldAnimate && !_isInternalPositionUpdate;
			if (replayingPosition)
			{
				// This is the continuation of an accepted selection, not a new request
				// that can move behind later changes in the queue.
				ItemsView.RequestScroll(new SelectionReplayScrollRequest(position, animate));
			}
			else
			{
				ItemsView.ScrollTo(position, position: Microsoft.Maui.Controls.ScrollToPosition.Center, animate: animate);
			}
		}

		sealed class SelectionReplayScrollRequest(int position, bool animate)
			: ScrollToRequestEventArgs(position, -1, Microsoft.Maui.Controls.ScrollToPosition.Center, animate);

		void AddLayoutListener()
		{
			if (_carouselViewLayoutListener is not null)
				return;

			_carouselViewLayoutListener = new CarouselViewOnGlobalLayoutListener(this);
			ViewTreeObserver.AddOnGlobalLayoutListener(_carouselViewLayoutListener);
		}

		void LayoutReady()
		{
			if (ItemsView is null)
				return;

			if (!_initialized)
			{
				ItemsView.Scrolled += CarouselViewScrolled;
				if (Carousel.Loop)
				{
					// A jump requested at the end of native layout has not landed yet.
					if (!ScrollHelper.IsJumpPending)
						_carouselViewLoopManager.CenterIfNeeded(this, IsHorizontal);
					_carouselViewLoopManager.CheckPendingScrollToEvents(this);
				}
				_initialized = true;
				_isVisible = ItemsView.IsVisible;
			}

			UpdatePositionFromVisibilityChanges();
			ItemsViewAdapter?.CollectionChangedDispatcher.ReleaseLayoutIndexScroll();
			if (_pendingItemRequest is { AwaitingFirstLayout: true, TracksReplayedIndex: false })
				ReplayPendingItemRequest(rebuiltAdapter: false);
			ReportApplicationJump();
			UpdateVisualStates();
		}

		void ClearLayoutListener()
		{
			if (_carouselViewLayoutListener == null)
				return;

			ViewTreeObserver?.RemoveOnGlobalLayoutListener(_carouselViewLayoutListener);
			_carouselViewLayoutListener = null;
		}

		// https://github.com/dotnet/maui/issues/13323
		// CarouselView is a full-page pager; child-initiated rectangle scroll requests
		// (e.g. EditText cursor positioning) must not scroll the carousel.
		public override bool RequestChildRectangleOnScreen(
			global::Android.Views.View child,
			global::Android.Graphics.Rect rect,
			bool immediate)
		{
			return false;
		}

		// https://github.com/dotnet/maui/issues/13323
		// base.RequestChildFocus preserves normal focus propagation, but it may
		// start a focus-driven scroll from an otherwise idle CarouselView.
		public override void RequestChildFocus(
			global::Android.Views.View child,
			global::Android.Views.View focused)
		{
			var wasIdleBeforeFocus = ScrollState == RecyclerView.ScrollStateIdle;

			base.RequestChildFocus(child, focused);

			if (wasIdleBeforeFocus && ScrollState != RecyclerView.ScrollStateIdle)
			{
				StopScroll();
			}
		}

		protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
		{
			// If the height or width are unbounded and the user is set to
			// Loop then we can't just do an infinite measure.
			// Looping works by setting item count to 16384 so if the 
			// CarV has infinite room it'll generate all 16384 items.
			// This code forces the adapter to just measure the first item
			// And then that measure is used for the WxH of the CarouselView

			// I found that "AtMost" also causes this behavior so
			// that's why I'm turning "AtMost" into "Exactly"
			if (MeasureSpec.GetMode(widthMeasureSpec) == MeasureSpecMode.AtMost)
			{
				widthMeasureSpec = MeasureSpecMode.Exactly.MakeMeasureSpec(widthMeasureSpec.GetSize());
			}

			if (MeasureSpec.GetMode(heightMeasureSpec) == MeasureSpecMode.AtMost)
			{
				heightMeasureSpec = MeasureSpecMode.Exactly.MakeMeasureSpec(heightMeasureSpec.GetSize());
			}

			if (MeasureSpec.GetMode(widthMeasureSpec) == MeasureSpecMode.Unspecified ||
				MeasureSpec.GetMode(heightMeasureSpec) == MeasureSpecMode.Unspecified)
			{
				if (ItemsViewAdapter.ItemCount > 0)
				{
					// Retrieve the first item of the CarouselView and measure it
					// This is what we'll use for the CarV WxH if the requested measure
					// is for an infinite amount of space

					var viewType = ItemsViewAdapter.GetItemViewType(0);
					var viewHolder = (ViewHolder)ItemsViewAdapter.CreateViewHolder(this, viewType);
					ItemsViewAdapter.BindViewHolder(viewHolder, 0);
					viewHolder.ItemView.Measure(widthMeasureSpec, heightMeasureSpec);

					if (widthMeasureSpec.GetMode() == MeasureSpecMode.Unspecified)
					{
						widthMeasureSpec = MeasureSpecMode.Exactly.MakeMeasureSpec(viewHolder.ItemView.MeasuredWidth);
					}

					if (heightMeasureSpec.GetMode() == MeasureSpecMode.Unspecified)
					{
						heightMeasureSpec = MeasureSpecMode.Exactly.MakeMeasureSpec(viewHolder.ItemView.MeasuredHeight);
					}
				}
			}
			base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
		}

		class CarouselViewOnGlobalLayoutListener : Java.Lang.Object, ViewTreeObserver.IOnGlobalLayoutListener
		{
			readonly WeakReference<MauiCarouselRecyclerView> _recyclerView;

			public CarouselViewOnGlobalLayoutListener(MauiCarouselRecyclerView recyclerView)
			{
				_recyclerView = new(recyclerView);
			}

			public void OnGlobalLayout()
			{
				if (_recyclerView.TryGetTarget(out var recyclerView) &&
					recyclerView.IsAlive())
				{
					recyclerView.LayoutReady();
				}
			}
		}
	}
}
