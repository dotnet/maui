#nullable disable
using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	public class GroupableItemsViewController2<TItemsView> : SelectableItemsViewController2<TItemsView>
		where TItemsView : GroupableItemsView
	{
		// Keep a cached value for the current state of grouping around so we can avoid hitting the 
		// BindableProperty all the time 
		bool _isGrouped;

		// Keep out header measurement cells for iOS handy so we don't have to
		// create new ones all the time. For other versions, the reusable cells
		// queueing mechanism does this for us.
		// TemplatedCell2 _measurementCellTemplated;
		// DefaultCell2 _measurementCellDefault;

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Transient: cleared (set to null) immediately after it is invoked, so it is not retained.")]
		Action _scrollAnimationEndedCallback;
		int _groupHeaderScrollVersion;
		bool _groupHeaderScrollCorrectionPending;
		(int Request, Action Realign)? _realignGroupHeader;
		int? _executingGroupHeaderRequest;
		(int Request, int ScrolledDepth)? _groupHeaderLookup;

		public GroupableItemsViewController2(TItemsView groupableItemsView, UICollectionViewLayout layout)
			: base(groupableItemsView, layout)
		{
			_isGrouped = ItemsView.IsGrouped;
		}

		protected override UICollectionViewDelegateFlowLayout CreateDelegator()
		{
			return new GroupableItemsViewDelegator2<TItemsView, GroupableItemsViewController2<TItemsView>>(ItemsViewLayout, this);
		}

		protected override Items.IItemsViewSource CreateItemsViewSource()
		{
			// Use the BindableProperty here (instead of _isGroupingEnabled) because the cached value might not be set yet
			if (ItemsView.IsGrouped)
			{
				return Items.ItemsSourceFactory.CreateGrouped(ItemsView.ItemsSource, this, ItemsView.IsItemTapEnabled);
			}

			return base.CreateItemsViewSource();
		}

		public override void UpdateItemsSource()
		{
			_isGrouped = ItemsView.IsGrouped;
			base.UpdateItemsSource();
		}

		protected override void RegisterViewTypes()
		{
			base.RegisterViewTypes();

			RegisterSupplementaryViews(UICollectionElementKindSection.Header);
			RegisterSupplementaryViews(UICollectionElementKindSection.Footer);
		}

		private protected override void RegisterSupplementaryViews(UICollectionElementKindSection kind)
		{
			base.RegisterSupplementaryViews(kind);
			CollectionView.RegisterClassForSupplementaryView(typeof(HorizontalSupplementaryView2),
				kind, HorizontalSupplementalView2ReuseId);
			CollectionView.RegisterClassForSupplementaryView(typeof(HorizontalDefaultSupplementalView2),
				kind, HorizontalDefaultSupplementalView2ReuseId);
			CollectionView.RegisterClassForSupplementaryView(typeof(VerticalSupplementaryView2),
				kind, VerticalSupplementaryView2ReuseId);
			CollectionView.RegisterClassForSupplementaryView(typeof(VerticalDefaultSupplementalView2),
				kind, VerticalDefaultSupplementalView2ReuseId);
		}

		// Returns the registered static reuse id instance, so dequeuing doesn't marshal a new NSString per call.
		internal NSString DetermineViewReuseId(NSString elementKind)
		{
			return DetermineViewReuseId(elementKind == UICollectionElementKindSectionKey.Header
				? ItemsView.GroupHeaderTemplate
				: ItemsView.GroupFooterTemplate);
		}

		public override UICollectionReusableView GetViewForSupplementaryElement(UICollectionView collectionView,
			NSString elementKind, NSIndexPath indexPath)
		{
			// Non-grouped grid layouts attach the CollectionView Header/Footer to each section, so those
			// requests have a 2-part index path and must not be resolved as group headers/footers.
			if (!_isGrouped)
			{
				var supplementaryView = base.GetViewForSupplementaryElement(collectionView, elementKind, indexPath);
				if (supplementaryView is not null)
				{
					return supplementaryView;
				}

				// The outgoing grouped layout can still request a view before MapIsGrouped replaces it.
				// Dequeue an empty view to satisfy UIKit without accessing the now-ungrouped source.
				var emptyView = (DefaultCell2)collectionView.DequeueReusableSupplementaryView(
					elementKind, DetermineViewReuseId(template: null), indexPath);
				emptyView.Label.Text = null;
				return emptyView;
			}

			// If the IndexPath is less than 2, it's a header or footer for a section not a group
			if (indexPath.Length < 2 || (ItemsView.GroupFooterTemplate is null && ItemsView.GroupHeaderTemplate is null))
			{

				var suplementaryViewFromStructuredView = base.GetViewForSupplementaryElement(collectionView, elementKind, indexPath);
				if (suplementaryViewFromStructuredView is not null)
				{
					return suplementaryViewFromStructuredView;
				}
			}

			var reuseId = DetermineViewReuseId(elementKind);

			var view = collectionView.DequeueReusableSupplementaryView(elementKind, reuseId, indexPath) as UICollectionReusableView;

			switch (view)
			{
				case DefaultCell2 DefaultCell2:
					UpdateDefaultSupplementaryView(DefaultCell2, elementKind, indexPath);
					break;
				case TemplatedCell2 TemplatedCell2:
					// Set the scroll direction so GetMeasureConstraints constrains the correct axis.
					// Without this, horizontal group headers default to Vertical and constrain their
					// width to the estimated size (~30pt), causing text to wrap.
					TemplatedCell2.ScrollDirection = ScrollDirection;
					UpdateTemplatedSupplementaryView(TemplatedCell2, elementKind, indexPath);
					break;
			}

			return view;
		}

		void UpdateDefaultSupplementaryView(DefaultCell2 cell, NSString elementKind, NSIndexPath indexPath)
		{
			cell.Label.Text = ItemsSource?.Group(indexPath)?.ToString();

			// if (cell is ItemsViewCell2)
			// {
			// 	cell.ConstrainTo(GetLayoutSpanCount() * ItemsViewLayout.ConstrainedDimension);
			// }
		}

		void UpdateTemplatedSupplementaryView(TemplatedCell2 cell, NSString elementKind, NSIndexPath indexPath)
		{
			DataTemplate template = elementKind == UICollectionElementKindSectionKey.Header
				? ItemsView.GroupHeaderTemplate
				: ItemsView.GroupFooterTemplate;

			var bindingContext = ItemsSource.Group(indexPath);

			// Mark this templated cell as a supplementary view (header/footer)
			cell.isSupplementaryView = true;
			cell.isHeaderOrFooterChanged = true;
			cell.Bind(template, bindingContext, ItemsView);
			cell.isHeaderOrFooterChanged = false;

			// if (cell is ItemsViewCell2)
			// {
			// 	cell.ConstrainTo(GetLayoutSpanCount() * ItemsViewLayout.ConstrainedDimension);
			// }
		}



		NSString DetermineViewReuseId(DataTemplate template)
		{
			var orientation = ItemsLayoutOrientation.Vertical;

			if (this.ItemsView.ItemsLayout is LinearItemsLayout linearItemsLayout)
				orientation = linearItemsLayout.Orientation;
			else if (this.ItemsView.ItemsLayout is GridItemsLayout gridItemsLayout)
				orientation = gridItemsLayout.Orientation;

			if (template == null)
			{
				// No template, fall back the the default supplemental views
				return orientation == ItemsLayoutOrientation.Horizontal
					? HorizontalDefaultSupplementalView2ReuseId
					: VerticalDefaultSupplementalView2ReuseId;
			}

			return orientation == ItemsLayoutOrientation.Horizontal
				? HorizontalSupplementalView2ReuseId
				: VerticalSupplementaryView2ReuseId;
		}

		static NSString HorizontalDefaultSupplementalView2ReuseId = new NSString("Microsoft.Maui.Controls.HorizontalDefaultSupplementalGroupView2");
		static NSString VerticalDefaultSupplementalView2ReuseId = new NSString("Microsoft.Maui.Controls.VerticalDefaultSupplementaryGroupView2");
		static NSString HorizontalSupplementalView2ReuseId = new NSString("Microsoft.Maui.Controls.HorizontalSupplementalGroupView2");
		static NSString VerticalSupplementaryView2ReuseId = new NSString("Microsoft.Maui.Controls.VerticalSupplementaryGroupView2");


		// internal CGSize GetReferenceSizeForHeader(UICollectionView collectionView, UICollectionViewLayout layout, nint section)
		// {
		// 	if (!_isGrouped)
		// 	{
		// 		return CGSize.Empty;
		// 	}
		//
		// 	// Currently we explicitly measure all of the headers/footers 
		// 	// Long-term, we might want to look at performance hints (similar to ItemSizingStrategy) for 
		// 	// headers/footers (if the dev knows for sure they'll all the be the same size)
		// 	return GetReferenceSizeForheaderOrFooter(collectionView, ItemsView.GroupHeaderTemplate, UICollectionElementKindSectionKey.Header, section);
		// }

		// internal CGSize GetReferenceSizeForFooter(UICollectionView collectionView, UICollectionViewLayout layout, nint section)
		// {
		// 	if (!_isGrouped)
		// 	{
		// 		return CGSize.Empty;
		// 	}
		//
		// 	return GetReferenceSizeForheaderOrFooter(collectionView, ItemsView.GroupFooterTemplate, UICollectionElementKindSectionKey.Footer, section);
		// }

		// internal CGSize GetReferenceSizeForheaderOrFooter(UICollectionView collectionView, DataTemplate template, NSString elementKind, nint section)
		// {
		// 	if (!_isGrouped || template == null)
		// 	{
		// 		return CGSize.Empty;
		// 	}
		//
		// 	if (ItemsSource.GroupCount < 1 || section > ItemsSource.GroupCount - 1)
		// 	{
		// 		return CGSize.Empty;
		// 	}
		//
		// 	// if (!(OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsTvOSVersionAtLeast(11)))
		// 	// {
		// 	// 	// iOS 10 crashes if we try to dequeue a cell for measurement
		// 	// 	// so we'll use an alternate method
		// 	// 	return MeasureSupplementaryView(elementKind, section);
		// 	// }
		//
		// 	var cell = GetViewForSupplementaryElement(collectionView, elementKind,
		// 		NSIndexPath.FromItemSection(0, section)) as ItemsViewCell2;
		//
		// 	return cell.Measure();
		// }

		internal void SetScrollAnimationEndedCallback(Action callback)
		{
			_scrollAnimationEndedCallback = callback;
		}

		internal void CancelGroupHeaderScroll()
		{
			_groupHeaderScrollVersion++;
			_scrollAnimationEndedCallback = null;
			_groupHeaderScrollCorrectionPending = false;
			_realignGroupHeader = null;
		}

		private protected override void OnLayoutInvalidated()
		{
			// An invalidation outside the request's own layout, such as cells the Mac Catalyst focus system
			// realizes and self-sizes above an aligned header, can move the header without scrolling.
			if (_realignGroupHeader is { } realign && !_groupHeaderScrollCorrectionPending)
			{
				_realignGroupHeader = null;
				if (IsLatestScrollRequest(realign.Request))
					realign.Realign();
			}
		}

		internal bool TryScrollToGroupHeader(int? groupIndex, object group, bool animate)
		{
			if (ItemsSource is not Items.ObservableGroupedSource source ||
				CollectionView is not { Window: not null, Bounds.IsEmpty: false } collectionView)
				return false;

			int section = groupIndex ?? source.IndexOfGroup(group);
			if ((uint)section >= (uint)source.GroupCount)
				return false;

			var layout = collectionView.CollectionViewLayout;
			// UIKit can return a shared index path. Disposing its managed peer invalidates
			// it for other consumers, including a reentrant layout for the same header.
			var path = NSIndexPath.FromItemSection(0, section);
			var targetGroup = source.Group(path);
			var template = ItemsView.GroupHeaderTemplate;
			const int maxCorrections = 16;
			int corrections = 0;
			bool retryAfterHeaderLoad = false;
			int preflightRequest = CurrentScrollRequest;
			int preflightVersion = _groupHeaderScrollVersion;

			bool hasHeader = TryGetCurrentHeaderFrame(out var initialFrame, preflight: true);
			if (preflightRequest != CurrentScrollRequest || preflightVersion != _groupHeaderScrollVersion)
				return true;
			if (!hasHeader)
				return false;

			int request = StartScrollRequest();
			ScrollingToEdge(null);
			int version = _groupHeaderScrollVersion;

#if MACCATALYST
			if (collectionView is Items.MauiCollectionView mauiCollectionView)
				mauiCollectionView.ClearPendingScrollRestore();
#endif
			ScrollToHeaderFrame(initialFrame, animate, stopPreviousAnimation: true);
			return true;

			bool IsCurrentRequest() => version == _groupHeaderScrollVersion && IsLatestScrollRequest(request);

			bool IsCurrentTarget(NSIndexPath path)
			{
				if (ItemsSource != source ||
					collectionView.Window is null || collectionView.CollectionViewLayout != layout ||
					!ReferenceEquals(template, ItemsView.GroupHeaderTemplate) ||
					collectionView.Bounds.IsEmpty || section >= source.GroupCount || section >= collectionView.NumberOfSections())
					return false;

				var currentGroup = source.Group(path);
				return targetGroup is ValueType ? Equals(targetGroup, currentGroup) : ReferenceEquals(targetGroup, currentGroup);
			}

			bool TryGetCurrentHeaderFrame(out CGRect frame, bool preflight = false)
			{
				var previousLookup = _groupHeaderLookup;
				_groupHeaderLookup = (CurrentScrollRequest, ScrolledNotificationDepth);
				try
				{
					return FindHeaderFrame(out frame, preflight);
				}
				finally
				{
					_groupHeaderLookup = previousLookup;
				}
			}

			bool FindHeaderFrame(out CGRect frame, bool preflight)
			{
				frame = default;
				LayoutGroupHeaderIfNeeded(collectionView);

				if (!IsCurrentTarget(path))
					return false;

				var kind = UICollectionElementKindSectionKey.Header;
				var header = collectionView.GetSupplementaryView(kind, path);
				if (header is TemplatedCell2 { PlatformHandler.VirtualView.Visibility: Visibility.Collapsed })
					return false;

				var resolvedFrame = header?.Frame
					?? collectionView.GetLayoutAttributesForSupplementaryElement(kind, path)?.Frame;
				if (resolvedFrame is not { IsEmpty: false } headerFrame)
					return false;

				// Offscreen attributes still have a nonzero estimate for headers that measure to zero.
				if (preflight && header is null && template is not null)
				{
					var offsetBeforeProbe = collectionView.ContentOffset;
					bool hasExtent = HasOffscreenHeaderExtent(collectionView, template, targetGroup, headerFrame.Size, out retryAfterHeaderLoad);
					// A lifecycle callback can set the native offset without issuing a managed scroll request.
					if (preflightRequest == CurrentScrollRequest && preflightVersion == _groupHeaderScrollVersion &&
						collectionView.ContentOffset != offsetBeforeProbe)
						CancelGroupHeaderScroll();

					if (!hasExtent || !IsCurrentTarget(path))
						return false;
				}

				frame = headerFrame;
				return true;
			}

			void ScrollToHeaderFrame(CGRect headerFrame, bool animated, bool stopPreviousAnimation = false)
			{
				if (!IsCurrentRequest())
					return;

				_realignGroupHeader = null;

				bool animating;
				var previousRequest = _executingGroupHeaderRequest;
				_executingGroupHeaderRequest = request;
				try
				{
					// Stop the previous animation even if the requested header is already aligned.
					if (stopPreviousAnimation)
						StopScrollAnimation(request);

					if (!IsCurrentRequest())
						return;

					var offset = GetGroupHeaderOffset(collectionView, headerFrame);
					var current = collectionView.ContentOffset;
					if (Math.Abs((double)(offset.X - current.X)) <= 0.5 &&
						Math.Abs((double)(offset.Y - current.Y)) <= 0.5)
					{
						if (corrections < maxCorrections)
							_realignGroupHeader = (request, QueueCorrection);
						return;
					}

					// Re-resolve offscreen estimates after UIKit realizes cells at the new offset.
					animating = ScrollToGroupHeaderOffset(offset, animated, request);
				}
				finally
				{
					_executingGroupHeaderRequest = previousRequest;
				}

				if (!IsCurrentRequest())
					return;

				if (animating)
					SetScrollAnimationEndedCallback(QueueCorrection);
				else
					QueueCorrection();
			}

			void QueueCorrection()
			{
				if (!IsCurrentRequest())
					return;

				_groupHeaderScrollCorrectionPending = true;
				DispatchQueue.MainQueue.DispatchAsync(CorrectOffset);
			}

			void CorrectOffset()
			{
				if (!IsCurrentRequest())
					return;

				_groupHeaderScrollCorrectionPending = false;
				if (corrections++ < maxCorrections)
				{
					bool hasCurrentFrame = TryGetCurrentHeaderFrame(out var frame);
					if (!IsCurrentRequest())
						return;

					if (hasCurrentFrame)
					{
						ScrollToHeaderFrame(frame, animated: false);
						return;
					}

					// The first layout at the destination may just have queued the real header's Loaded event.
					if (retryAfterHeaderLoad)
					{
						retryAfterHeaderLoad = false;
						QueueCorrection();
						return;
					}
				}

				Debug.WriteLine("Unable to finish aligning the requested group header.");
			}
		}

		bool HasOffscreenHeaderExtent(UICollectionView collectionView, DataTemplate template, object group,
			CGSize estimatedSize, out bool needsLoaded)
		{
			needsLoaded = false;
			var itemsView = ItemsView;
			var mauiContext = itemsView.FindMauiContext();
			if (mauiContext is null || template.CreateContent(group, itemsView) is not View header)
				return false;

			// Match the supplementary cell's binding and handler setup before measuring.
			try
			{
				header.BindingContext = group;
				var platformHeader = header.ToPlatform(mauiContext);
				header.Parent = itemsView;
				if (collectionView.Window is not { } window || platformHeader.Superview is not null)
					return false;

				bool hadExtent = HasExtent(header, estimatedSize);
				// Loaded can give the header an extent or collapse a previously measurable header.
				using var host = new UIView { Hidden = true };
				try
				{
					window.AddSubview(host);
					host.AddSubview(platformHeader);
					VisualElement.RefreshPlatformLoadedStatusForSubtree(header);
					bool hasExtent = HasExtent(header, estimatedSize);
					needsLoaded = hasExtent && !hadExtent;
					return hasExtent;
				}
				finally
				{
					platformHeader.RemoveFromSuperview();
					host.RemoveFromSuperview();
				}
			}
			finally
			{
				header.Parent = null;
				header.BindingContext = null;
				header.DisconnectHandlers();
			}
		}

		bool HasExtent(IView header, CGSize estimatedSize) =>
			header.Visibility != Visibility.Collapsed &&
			(ScrollDirection == UICollectionViewScrollDirection.Vertical
				? header.Measure(estimatedSize.Width, double.PositiveInfinity).Height > 0
				: header.Measure(double.PositiveInfinity, estimatedSize.Height).Width > 0);

		internal override void NativeScrolled(bool reenteredScrolled)
		{
			// Both preflight and correction layout can raise Scrolled. A scroll from that callback
			// takes precedence, unlike the layout notification that raised it. That includes a layout
			// UIKit runs before the queued correction. Any other scroll, before the correction or after
			// the header is aligned, ends the request; an offset UIKit adjusts in a layout invalidation doesn't.
			if ((reenteredScrolled && _groupHeaderLookup is { } lookup &&
				 lookup.Request == CurrentScrollRequest && ScrolledNotificationDepth > lookup.ScrolledDepth) ||
				((_groupHeaderScrollCorrectionPending || _realignGroupHeader?.Request == CurrentScrollRequest) && !IsExecutingNativeScrollRequest &&
				 (!IsInScrollLayout || reenteredScrolled)) ||
				(!IsInScrollLayout && reenteredScrolled && _executingGroupHeaderRequest == CurrentScrollRequest))
				CancelGroupHeaderScroll();
		}

		CGPoint GetGroupHeaderOffset(UICollectionView collectionView, CGRect frame)
		{
			var inset = collectionView.AdjustedContentInset;
			var bounds = collectionView.Bounds;
			var contentSize = collectionView.ContentSize;
			var offset = collectionView.ContentOffset;

			if (GetScrollDirection() == UICollectionViewScrollDirection.Vertical)
			{
				double min = -inset.Top;
				double max = Math.Max(min, contentSize.Height - bounds.Height + inset.Bottom);
				return new CGPoint((double)offset.X, Math.Clamp((double)(frame.Y - inset.Top), min, max));
			}

			double horizontalMin = -inset.Left;
			double horizontalMax = Math.Max(horizontalMin, contentSize.Width - bounds.Width + inset.Right);
			bool rtl = collectionView.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
			double leading = rtl ? frame.X + frame.Width - bounds.Width + inset.Right : frame.X - inset.Left;
			return new CGPoint(Math.Clamp(leading, horizontalMin, horizontalMax), (double)offset.Y);
		}

		internal void HandleScrollAnimationEnded()
		{
			// Ending an earlier scroll can synchronously start a newer animation from Scrolled.
			// UIKit reports the earlier end after that request returns; it must not finish the newer scroll.
			if (HasSupersededNativeScrollRequest)
			{
				return;
			}

			ScrollAnimationEnded();

			// Clear it first: what it does can raise Scrolled, from which the app can start a newer scroll that leaves what to
			// do once its own animation ends.
			var callback = _scrollAnimationEndedCallback;
			_scrollAnimationEndedCallback = null;
			callback?.Invoke();
		}

		internal override void ScrollingToEdge(Action animationEnded)
		{
			base.ScrollingToEdge(animationEnded);
			if (animationEnded is null)
				CancelGroupHeaderScroll();
			else
				SetScrollAnimationEndedCallback(animationEnded);
		}


		// internal UIEdgeInsets GetInsetForSection(UICollectionViewLayout itemsViewLayout,
		// 	UICollectionView collectionView, nint section)
		// {
		// 	var uIEdgeInsets = itemsViewLayout.GetInsetForSection(collectionView, itemsViewLayout, section);
		//
		// 	if (!ItemsView.IsGrouped)
		// 	{
		// 		return uIEdgeInsets;
		// 	}
		//
		// 	// If we're grouping, we'll need to inset the sections to maintain the spacing between the 
		// 	// groups and their group headers/footers
		// 	
		// 	nfloat spacing = itemsViewLayout.GetMinimumLineSpacingForSection(collectionView, itemsViewLayout, section);
		//
		// 	var top = uIEdgeInsets.Top;
		// 	var left = uIEdgeInsets.Left;
		//
		// 	if (itemsViewLayout.ScrollDirection == UICollectionViewScrollDirection.Horizontal)
		// 	{
		// 		left += spacing;
		// 	}
		// 	else
		// 	{
		// 		top += spacing;
		// 	}
		//
		// 	return new UIEdgeInsets(top, left,
		// 		uIEdgeInsets.Bottom, uIEdgeInsets.Right);
		// }

		// These measurement methods are only necessary for iOS 10 and lower
		// CGSize MeasureTemplatedSupplementaryCell(NSString elementKind, nint section, NSString reuseId)
		// {
		// 	if (_measurementCellTemplated == null)
		// 	{
		// 		if (reuseId == HorizontalSupplementaryView2.ReuseId)
		// 		{
		// 			_measurementCellTemplated = new HorizontalSupplementaryView2(CGRect.Empty);
		// 		}
		// 		else if (reuseId == VerticalSupplementaryView2.ReuseId)
		// 		{
		// 			_measurementCellTemplated = new VerticalSupplementaryView2(CGRect.Empty);
		// 		}
		// 	}
		//
		// 	if (_measurementCellTemplated == null)
		// 	{
		// 		return CGSize.Empty;
		// 	}
		//
		// 	UpdateTemplatedSupplementaryView(_measurementCellTemplated, elementKind, NSIndexPath.FromItemSection(0, section));
		// 	return _measurementCellTemplated.Measure();
		// }

		// CGSize MeasureDefaultSupplementaryCell(NSString elementKind, nint section, NSString reuseId)
		// {
		// 	if (_measurementCellDefault == null)
		// 	{
		// 		if (reuseId == HorizontalDefaultSupplementalView2.ReuseId)
		// 		{
		// 			_measurementCellDefault = new HorizontalDefaultSupplementalView2(CGRect.Empty);
		// 		}
		// 		else if (reuseId == VerticalDefaultSupplementalView2.ReuseId)
		// 		{
		// 			_measurementCellDefault = new VerticalDefaultSupplementalView2(CGRect.Empty);
		// 		}
		// 	}
		//
		// 	if (_measurementCellDefault == null)
		// 	{
		// 		return CGSize.Empty;
		// 	}
		//
		// 	UpdateDefaultSupplementaryView(_measurementCellDefault, elementKind, NSIndexPath.FromItemSection(0, section));
		// 	return _measurementCellDefault.Measure();
		// }
		//
		// CGSize MeasureSupplementaryView(NSString elementKind, nint section)
		// {
		// 	var reuseId = (NSString)DetermineViewReuseId(elementKind);
		//
		// 	if (reuseId == HorizontalDefaultSupplementalView2.ReuseId
		// 		|| reuseId == VerticalDefaultSupplementalView2.ReuseId)
		// 	{
		// 		return MeasureDefaultSupplementaryCell(elementKind, section, reuseId);
		// 	}
		//
		// 	return MeasureTemplatedSupplementaryCell(elementKind, section, reuseId);
		// }

		// end of iOS 10 workaround stuff
	}
}