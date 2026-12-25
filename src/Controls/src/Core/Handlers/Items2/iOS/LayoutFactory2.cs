using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CoreGraphics;
using Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Handlers.Items;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2;

internal static class LayoutFactory2
{
	static readonly ConditionalWeakTable<UICollectionViewLayout, object> s_orthogonalCarouselLayouts = new();
	static readonly object s_orthogonalCarouselLayout = new();

	internal static bool UsesOrthogonalCarouselScrolling(UICollectionViewLayout? layout) =>
		layout is not null && s_orthogonalCarouselLayouts.TryGetValue(layout, out _);

	public static UICollectionViewLayout CreateList(LinearItemsLayout linearItemsLayout,
		LayoutGroupingInfo groupingInfo, LayoutHeaderFooterInfo headerFooterInfo)
		=> linearItemsLayout.Orientation == ItemsLayoutOrientation.Vertical
			? CreateVerticalList(linearItemsLayout, groupingInfo, headerFooterInfo)
			: CreateHorizontalList(linearItemsLayout, groupingInfo, headerFooterInfo);

	public static UICollectionViewLayout CreateGrid(GridItemsLayout gridItemsLayout,
	 LayoutGroupingInfo groupingInfo, LayoutHeaderFooterInfo headerFooterInfo)
		=> gridItemsLayout.Orientation == ItemsLayoutOrientation.Vertical
			? CreateVerticalGrid(gridItemsLayout, groupingInfo, headerFooterInfo)
			: CreateHorizontalGrid(gridItemsLayout, groupingInfo, headerFooterInfo);

	static NSCollectionLayoutBoundarySupplementaryItem[] CreateSupplementaryItems(LayoutGroupingInfo? groupingInfo, LayoutHeaderFooterInfo? layoutHeaderFooterInfo,
		UICollectionViewScrollDirection scrollDirection, NSCollectionLayoutDimension width, NSCollectionLayoutDimension height)
	{
		if (groupingInfo is not null && groupingInfo.IsGrouped)
		{
			var items = new List<NSCollectionLayoutBoundarySupplementaryItem>();

			if (groupingInfo.HasHeader)
			{
				items.Add(NSCollectionLayoutBoundarySupplementaryItem.Create(
					NSCollectionLayoutSize.Create(width, height),
					UICollectionElementKindSectionKey.Header.ToString(),
					scrollDirection == UICollectionViewScrollDirection.Vertical
						? NSRectAlignment.Top
						: NSRectAlignment.Leading));
			}

			if (groupingInfo.HasFooter)
			{
				items.Add(NSCollectionLayoutBoundarySupplementaryItem.Create(
					NSCollectionLayoutSize.Create(width, height),
					UICollectionElementKindSectionKey.Footer.ToString(),
					scrollDirection == UICollectionViewScrollDirection.Vertical
						? NSRectAlignment.Bottom
						: NSRectAlignment.Trailing));
			}

			return items.ToArray();
		}

		if (layoutHeaderFooterInfo is not null)
		{
			var items = new List<NSCollectionLayoutBoundarySupplementaryItem>();

			if (layoutHeaderFooterInfo.HasHeader)
			{
				items.Add(NSCollectionLayoutBoundarySupplementaryItem.Create(
					NSCollectionLayoutSize.Create(width, height),
					UICollectionElementKindSectionKey.Header.ToString(),
					scrollDirection == UICollectionViewScrollDirection.Vertical
						? NSRectAlignment.Top
						: NSRectAlignment.Leading));
			}
			;

			if (layoutHeaderFooterInfo.HasFooter)
			{
				items.Add(NSCollectionLayoutBoundarySupplementaryItem.Create(
					NSCollectionLayoutSize.Create(width, height),
					UICollectionElementKindSectionKey.Footer.ToString(),
					scrollDirection == UICollectionViewScrollDirection.Vertical
						? NSRectAlignment.Bottom
						: NSRectAlignment.Trailing));
			}

			return items.ToArray();
		}

		return [];
	}

	static void ApplyHeaderFooterBoundarySpacing(NSCollectionLayoutSection section, UICollectionViewScrollDirection scrollDirection, double verticalSpacing, double horizontalSpacing, bool hasHeader, bool hasFooter, bool applySpacing)
	{
		if (!applySpacing)
		{
			return;
		}

		if (scrollDirection == UICollectionViewScrollDirection.Vertical)
		{
			var topInset = hasHeader ? new NFloat(verticalSpacing) : new NFloat(0);
			var bottomInset = hasFooter ? new NFloat(verticalSpacing) : new NFloat(0);

			if (topInset > 0 || bottomInset > 0)
			{
				section.ContentInsets = new NSDirectionalEdgeInsets(topInset, 0, bottomInset, 0);
			}
		}
		else
		{
			var leadingInset = hasHeader ? new NFloat(horizontalSpacing) : new NFloat(0);
			var trailingInset = hasFooter ? new NFloat(horizontalSpacing) : new NFloat(0);

			if (leadingInset > 0 || trailingInset > 0)
			{
				section.ContentInsets = new NSDirectionalEdgeInsets(0, leadingInset, 0, trailingInset);
			}
		}
	}

	static UICollectionViewLayout CreateListLayout(UICollectionViewScrollDirection scrollDirection, LayoutGroupingInfo groupingInfo, LayoutHeaderFooterInfo layoutHeaderFooterInfo, LayoutSnapInfo snapInfo, NSCollectionLayoutDimension itemWidth, NSCollectionLayoutDimension itemHeight, NSCollectionLayoutDimension groupWidth, NSCollectionLayoutDimension groupHeight, double itemSpacing, Func<Thickness>? peekAreaInsetsFunc, ItemsLayout itemsLayout)
	{
		var layoutConfiguration = new UICollectionViewCompositionalLayoutConfiguration();
		layoutConfiguration.ScrollDirection = scrollDirection;

		// For grouped collections, add inter-section spacing to create the gap between the
		// trailing/bottom edge of each section and the leading/top edge (header) of the next section.
		// This mirrors CV1's GetInsetForSection right-inset (horizontal) / bottom-inset (vertical) approach.
		if (groupingInfo.IsGrouped && itemSpacing > 0)
		{
			layoutConfiguration.InterSectionSpacing = new NFloat(itemSpacing);
		}

		//create global header and footer
		layoutConfiguration.BoundarySupplementaryItems = CreateSupplementaryItems(null, layoutHeaderFooterInfo, scrollDirection, groupWidth, groupHeight);

		var layout = new CustomUICollectionViewCompositionalLayout(snapInfo, groupingInfo, layoutHeaderFooterInfo, (sectionIndex, environment) =>
		{
			// Each item has a size
			var itemSize = NSCollectionLayoutSize.Create(itemWidth, itemHeight);
			// Create the item itself from the size
			var item = NSCollectionLayoutItem.Create(layoutSize: itemSize);

			if (peekAreaInsetsFunc?.Invoke() is Thickness peekAreaInsets)
			{
				if (scrollDirection == UICollectionViewScrollDirection.Vertical)
				{
					var newGroupHeight = environment.Container.ContentSize.Height - peekAreaInsets.Top - peekAreaInsets.Bottom;
					groupHeight = NSCollectionLayoutDimension.CreateAbsolute((nfloat)newGroupHeight);
				}
				else
				{
					var newGroupWidth = environment.Container.ContentSize.Width - peekAreaInsets.Left - peekAreaInsets.Right;
					groupWidth = NSCollectionLayoutDimension.CreateAbsolute((nfloat)newGroupWidth);
				}
			}
			// Each group of items (for grouped collections) has a size
			var groupSize = NSCollectionLayoutSize.Create(groupWidth, groupHeight);

			// Create the group
			// If vertical list, we want the group to layout horizontally (eg: grid columns go left to right)
			// for horizontal list, we want to lay grid rows out vertically
			// For simple lists it doesn't matter so much since the items span the entire width or height
			var group = scrollDirection == UICollectionViewScrollDirection.Vertical
				? NSCollectionLayoutGroup.CreateHorizontal(groupSize, item, 1)
				: NSCollectionLayoutGroup.CreateVertical(groupSize, item, 1);

			//group.InterItemSpacing = NSCollectionLayoutSpacing.CreateFixed(new NFloat(itemSpacing));

			// Create our section layout
			var section = NSCollectionLayoutSection.Create(group: group);
			section.InterGroupSpacing = new NFloat(itemSpacing);
			// Disable section-level safe area insets — MAUI handles safe area via CellSafeAreaOverride.
			// On iOS 26.1+, the default (.automatic → .safeArea) actively insets cells at section level.
			if (OperatingSystem.IsIOSVersionAtLeast(26))
				section.ContentInsetsReference = UIContentInsetsReference.None;

			// For grouped sections with a group header/footer, add content insets to create
			// the gap between the header/footer supplementary item and the first/last item.
			// InterSectionSpacing (set on layoutConfiguration above) handles the gap between sections.
			ApplyHeaderFooterBoundarySpacing(
				section,
				scrollDirection,
				itemSpacing,
				itemSpacing,
				groupingInfo.HasHeader,
				groupingInfo.HasFooter,
				groupingInfo.IsGrouped && itemSpacing > 0);

			// Create header and footer for group
			section.BoundarySupplementaryItems = CreateSupplementaryItems(
				groupingInfo,
				null,
				scrollDirection,
				groupWidth,
				groupHeight);

			return section;
		}, layoutConfiguration, itemsLayout);

		return layout;
	}



	static UICollectionViewLayout CreateGridLayout(UICollectionViewScrollDirection scrollDirection, LayoutGroupingInfo groupingInfo, LayoutHeaderFooterInfo headerFooterInfo, LayoutSnapInfo snapInfo, NSCollectionLayoutDimension itemWidth, NSCollectionLayoutDimension itemHeight, NSCollectionLayoutDimension groupWidth, NSCollectionLayoutDimension groupHeight, double verticalItemSpacing, double horizontalItemSpacing, int columns, ItemsLayout itemsLayout)
	{
		var layoutConfiguration = new UICollectionViewCompositionalLayoutConfiguration();
		layoutConfiguration.ScrollDirection = scrollDirection;

		var mainAxisSpacing = scrollDirection == UICollectionViewScrollDirection.Vertical
			? verticalItemSpacing
			: horizontalItemSpacing;

		if (groupingInfo.IsGrouped && mainAxisSpacing > 0)
		{
			layoutConfiguration.InterSectionSpacing = new NFloat(mainAxisSpacing);
		}

		var layout = new CustomUICollectionViewCompositionalLayout(snapInfo, groupingInfo, headerFooterInfo, (sectionIndex, environment) =>
		{
			// Each item has a size
			var itemSize = NSCollectionLayoutSize.Create(itemWidth, itemHeight);
			// Create the item itself from the size
			var item = NSCollectionLayoutItem.Create(layoutSize: itemSize);

			// Each group of items (for grouped collections) has a size
			var groupSize = NSCollectionLayoutSize.Create(groupWidth, groupHeight);

			// Create the group
			// If vertical list, we want the group to layout horizontally (eg: grid columns go left to right)
			// for horizontal list, we want to lay grid rows out vertically
			// For simple lists it doesn't matter so much since the items span the entire width or height
			var group = scrollDirection == UICollectionViewScrollDirection.Vertical
				? NSCollectionLayoutGroup.CreateHorizontal(groupSize, item, columns)
				: NSCollectionLayoutGroup.CreateVertical(groupSize, item, columns);

			if (scrollDirection == UICollectionViewScrollDirection.Vertical)
			{
				group.InterItemSpacing = NSCollectionLayoutSpacing.CreateFixed(new NFloat(horizontalItemSpacing));
			}
			else
			{
				group.InterItemSpacing = NSCollectionLayoutSpacing.CreateFixed(new NFloat(verticalItemSpacing));
			}

			// Create our section layout
			var section = NSCollectionLayoutSection.Create(group: group);
			if (OperatingSystem.IsIOSVersionAtLeast(26))
				section.ContentInsetsReference = UIContentInsetsReference.None;

			if (scrollDirection == UICollectionViewScrollDirection.Vertical)
			{
				section.InterGroupSpacing = new NFloat(verticalItemSpacing);
			}
			else
			{
				section.InterGroupSpacing = new NFloat(horizontalItemSpacing);
			}

			ApplyHeaderFooterBoundarySpacing(
				section,
				scrollDirection,
				verticalItemSpacing,
				horizontalItemSpacing,
				groupingInfo.HasHeader,
				groupingInfo.HasFooter,
				groupingInfo.IsGrouped && mainAxisSpacing > 0);

			section.BoundarySupplementaryItems = CreateSupplementaryItems(
				groupingInfo,
				headerFooterInfo,
				scrollDirection,
				groupWidth,
				groupHeight);

			return section;
		}, layoutConfiguration, itemsLayout);

		return layout;
	}

	public static UICollectionViewLayout CreateVerticalList(LinearItemsLayout linearItemsLayout,
		LayoutGroupingInfo groupingInfo, LayoutHeaderFooterInfo headerFooterInfo)
		=> CreateListLayout(UICollectionViewScrollDirection.Vertical,
			groupingInfo,
			headerFooterInfo,
			new LayoutSnapInfo { SnapType = linearItemsLayout.SnapPointsType, SnapAligment = linearItemsLayout.SnapPointsAlignment },
			// Fill the width
			NSCollectionLayoutDimension.CreateFractionalWidth(1f),
			// Dynamic (estimate required)
			NSCollectionLayoutDimension.CreateEstimated(30f),
			NSCollectionLayoutDimension.CreateFractionalWidth(1f),
			NSCollectionLayoutDimension.CreateEstimated(30f),
			linearItemsLayout.ItemSpacing,
			null,
			linearItemsLayout);


	public static UICollectionViewLayout CreateHorizontalList(LinearItemsLayout linearItemsLayout,
		LayoutGroupingInfo groupingInfo, LayoutHeaderFooterInfo headerFooterInfo)
		=> CreateListLayout(UICollectionViewScrollDirection.Horizontal,
			groupingInfo,
			headerFooterInfo,
			new LayoutSnapInfo { SnapType = linearItemsLayout.SnapPointsType, SnapAligment = linearItemsLayout.SnapPointsAlignment },
			// Dynamic, estimated width
			NSCollectionLayoutDimension.CreateEstimated(30f),
			// Fill the height for horizontal
			NSCollectionLayoutDimension.CreateFractionalHeight(1f),
			NSCollectionLayoutDimension.CreateEstimated(30f),
			NSCollectionLayoutDimension.CreateFractionalHeight(1f),
			linearItemsLayout.ItemSpacing,
			null,
			linearItemsLayout);

	public static UICollectionViewLayout CreateVerticalGrid(GridItemsLayout gridItemsLayout,
		LayoutGroupingInfo groupingInfo, LayoutHeaderFooterInfo headerFooterInfo)
		=> CreateGridLayout(UICollectionViewScrollDirection.Vertical,
			groupingInfo,
			headerFooterInfo,
			new LayoutSnapInfo { SnapType = gridItemsLayout.SnapPointsType, SnapAligment = gridItemsLayout.SnapPointsAlignment },
			// Width is the number of columns
			NSCollectionLayoutDimension.CreateFractionalWidth(1f / gridItemsLayout.Span),
			// Height is dynamic, estimated
			NSCollectionLayoutDimension.CreateEstimated(30f),
			// Group spans all columns, full width for vertical
			NSCollectionLayoutDimension.CreateFractionalWidth(1f),
			// Group is dynamic height for vertical
			NSCollectionLayoutDimension.CreateEstimated(30f),
			gridItemsLayout.VerticalItemSpacing,
			gridItemsLayout.HorizontalItemSpacing,
			gridItemsLayout.Span,
			gridItemsLayout);


	public static UICollectionViewLayout CreateHorizontalGrid(GridItemsLayout gridItemsLayout,
		LayoutGroupingInfo groupingInfo, LayoutHeaderFooterInfo headerFooterInfo)
		=> CreateGridLayout(UICollectionViewScrollDirection.Horizontal,
			groupingInfo,
			headerFooterInfo,
			new LayoutSnapInfo { SnapType = gridItemsLayout.SnapPointsType, SnapAligment = gridItemsLayout.SnapPointsAlignment },
			// Item width is estimated
			NSCollectionLayoutDimension.CreateEstimated(30f),
			// Item height is number of rows
			NSCollectionLayoutDimension.CreateFractionalHeight(1f / gridItemsLayout.Span),
			// Group width is dynamic for horizontal
			NSCollectionLayoutDimension.CreateEstimated(30f),
			// Group spans all rows, full height for horizontal
			NSCollectionLayoutDimension.CreateFractionalHeight(1f),
			gridItemsLayout.VerticalItemSpacing,
			gridItemsLayout.HorizontalItemSpacing,
			gridItemsLayout.Span,
			gridItemsLayout);


#nullable disable
	public static UICollectionViewLayout CreateCarouselLayout(
		WeakReference<CarouselView> weakItemsView,
		WeakReference<CarouselViewController2> weakController)
	{
		// Keep the typed layout around so the final layout selection can opt vertical carousels
		// into the custom snap-aware compositional layout.
		var linearItemsLayout = weakItemsView.TryGetTarget(out var carouselView)
			? carouselView.ItemsLayout as LinearItemsLayout
			: null;

		NSCollectionLayoutDimension itemWidth = NSCollectionLayoutDimension.CreateFractionalWidth(1);
		NSCollectionLayoutDimension itemHeight = NSCollectionLayoutDimension.CreateFractionalHeight(1);
		NSCollectionLayoutDimension groupWidth = NSCollectionLayoutDimension.CreateFractionalWidth(1);
		NSCollectionLayoutDimension groupHeight = NSCollectionLayoutDimension.CreateFractionalHeight(1);
		NSCollectionLayoutGroup group = null;
		var layoutConfiguration = new UICollectionViewCompositionalLayoutConfiguration();

		var sectionProvider = new UICollectionViewCompositionalLayoutSectionProvider((sectionIndex, environment) =>
		{
			if (!weakItemsView.TryGetTarget(out var itemsView))
			{
				return null;
			}

			bool isHorizontal = itemsView.ItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal;
			var peekAreaInsets = itemsView.PeekAreaInsets;

			double sectionMargin = 0.0;

			if (!isHorizontal)
			{
				sectionMargin = peekAreaInsets.VerticalThickness / 2;
				var newGroupHeight = environment.Container.ContentSize.Height - peekAreaInsets.VerticalThickness;
				groupHeight = NSCollectionLayoutDimension.CreateAbsolute((nfloat)newGroupHeight);
				groupWidth = NSCollectionLayoutDimension.CreateFractionalWidth(1);
			}
			else
			{
				sectionMargin = peekAreaInsets.HorizontalThickness / 2;
				var newGroupWidth = environment.Container.ContentSize.Width - peekAreaInsets.HorizontalThickness;
				groupWidth = NSCollectionLayoutDimension.CreateAbsolute((nfloat)newGroupWidth);
				groupHeight = NSCollectionLayoutDimension.CreateFractionalHeight(1);
			}

			// Each item has a size
			var itemSize = NSCollectionLayoutSize.Create(itemWidth, itemHeight);
			// Create the item itself from the size
			var item = NSCollectionLayoutItem.Create(layoutSize: itemSize);

			//item.ContentInsets = new NSDirectionalEdgeInsets(0, itemInset, 0, 0);

			var groupSize = NSCollectionLayoutSize.Create(groupWidth, groupHeight);

			if (OperatingSystem.IsIOSVersionAtLeast(16))
			{
				group = isHorizontal
					? NSCollectionLayoutGroup.GetHorizontalGroup(groupSize, item, 1)
					: NSCollectionLayoutGroup.GetVerticalGroup(groupSize, item, 1);
			}
			else
			{
				group = isHorizontal
					? NSCollectionLayoutGroup.CreateHorizontal(groupSize, item, 1)
					: NSCollectionLayoutGroup.CreateVertical(groupSize, item, 1);
			}

			var section = NSCollectionLayoutSection.Create(group: group);
			if (OperatingSystem.IsIOSVersionAtLeast(26))
				section.ContentInsetsReference = UIContentInsetsReference.None;

			if (itemsView.ItemsLayout is LinearItemsLayout linearItemsLayout)
			{
				section.InterGroupSpacing = (nfloat)linearItemsLayout.ItemSpacing;
			}
			section.OrthogonalScrollingBehavior = isHorizontal
				? UICollectionLayoutSectionOrthogonalScrollingBehavior.GroupPagingCentered
				: UICollectionLayoutSectionOrthogonalScrollingBehavior.None;

			section.VisibleItemsInvalidationHandler = (items, offset, env) =>
			{
				if (!weakItemsView.TryGetTarget(out var itemsView) || !weakController.TryGetTarget(out var cv2Controller))
				{
					return;
				}

				if (isHorizontal)
				{
					cv2Controller.SectionScrolled(items, offset, env.Container.ContentSize);
				}

				// Calculate page index accounting for ItemSpacing
				var itemSpacing = itemsView.ItemsLayout is LinearItemsLayout linearLayout ? linearLayout.ItemSpacing : 0;

				var containerSize = isHorizontal
					? env.Container.ContentSize.Width
					: env.Container.ContentSize.Height;
				var effectiveItemSize = containerSize - sectionMargin * 2 + itemSpacing;

				if (effectiveItemSize <= 0)
				{
					return;
				}

				var pageOffset = isHorizontal ? offset.X : offset.Y;
				double page = (pageOffset + sectionMargin) / effectiveItemSize;
				if (Math.Abs(page % 1) > (double.Epsilon * 100) || cv2Controller.ItemsSource.ItemCount <= 0)
				{
					return;
				}

				var pageIndex = (int)page;
				var visiblePageIndex = pageIndex;
				var carouselPosition = pageIndex;

				if (itemsView.Loop && cv2Controller.ItemsSource is ILoopItemsViewSource loopSource)
				{
					var maxIndex = loopSource.LoopCount - 1;

					//To mimic looping, we needed to modify the ItemSource and inserted a new item at the beginning and at the end
					if (pageIndex == maxIndex)
					{
						//When at last item, we need to change to 2nd item, so we can scroll right or left
						pageIndex = 1;
					}
					else if (pageIndex == 0)
					{
						//When at first item, need to change to one before last, so we can scroll right or left
						pageIndex = maxIndex - 1;
					}

					//since we added one item at the beginning of our ItemSource, we need to subtract one
					carouselPosition = pageIndex - 1;

					if (itemsView.Position != carouselPosition)
					{
						//If we are updating the ItemsSource, we don't want to scroll the CollectionView
						if (cv2Controller.IsUpdating())
						{
							return;
						}

						var goToIndexPath = cv2Controller.GetScrollToIndexPath(carouselPosition);

						if (!IsIndexPathValid(goToIndexPath, cv2Controller.CollectionView))
						{
							return;
						}

						// Keep the loop correction aligned with the active axis so vertical carousels
						// jump back into the real range using Top instead of a horizontal anchor.
						//This will move the carousel to fake the loop
						// Only a move from a copy of an item to the item itself is a jump; scrolling to
						// the page that is already showing doesn't move the section.
						var isLoopCorrection = pageIndex != visiblePageIndex;
						if (isLoopCorrection)
						{
							cv2Controller.BeginLoopCorrection();
						}

						cv2Controller.CollectionView.ScrollToItem(
							NSIndexPath.FromItemSection(pageIndex, 0),
							isHorizontal ? UICollectionViewScrollPosition.Left : UICollectionViewScrollPosition.Top,
							false);

						if (isLoopCorrection)
						{
							cv2Controller.EndLoopCorrection();
						}
					}
				}

				if (cv2Controller.IsRotating())
				{
					return;
				}

				//Update the CarouselView position
				cv2Controller?.SetPosition(carouselPosition);
			};

			return section;
		});

		// Route vertical CarouselView layouts with snap points through the custom compositional
		// layout so MandatorySingle snapping uses the existing TargetContentOffset pipeline.
		// Vertical carousels without snap points continue to use the standard layout to avoid
		// unintended behavior changes.
		var layout = linearItemsLayout?.Orientation == ItemsLayoutOrientation.Vertical
				&& linearItemsLayout.SnapPointsType != SnapPointsType.None
			? new CustomUICollectionViewCompositionalLayout(
				new LayoutSnapInfo
				{
					SnapType = linearItemsLayout.SnapPointsType,
					SnapAligment = linearItemsLayout.SnapPointsAlignment
				},
				null,
				null,
				sectionProvider,
				layoutConfiguration,
				linearItemsLayout)
			: new UICollectionViewCompositionalLayout(sectionProvider, layoutConfiguration);

		if (linearItemsLayout?.Orientation == ItemsLayoutOrientation.Horizontal)
		{
			s_orthogonalCarouselLayouts.Add(layout, s_orthogonalCarouselLayout);
		}

		return layout;
	}
#nullable enable

	public static bool IsIndexPathValid(NSIndexPath indexPath, UICollectionView collectionView)
	{
		try
		{
			if (indexPath is null || collectionView is null || collectionView.Handle == IntPtr.Zero || collectionView.Superview is null)
			{
				return false;
			}

			if (indexPath.Item < 0 || indexPath.Section < 0)
			{
				return false;
			}

			if (indexPath.Section >= collectionView.NumberOfSections())
			{
				return false;
			}

			if (indexPath.Item >= collectionView.NumberOfItemsInSection(indexPath.Section))
			{
				return false;
			}

			return true;
		}
		catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
		{
			var logger = Application.Current?.FindMauiContext()?.Services?.GetService<ILoggerFactory>()?.CreateLogger("Microsoft.Maui.Controls.Handlers.Items2.LayoutFactory2");
			logger?.LogWarning($"IsIndexPathValid caught exception: {ex.GetType().Name} - {ex.Message}");
			return false;
		}
	}
	class CustomUICollectionViewCompositionalLayout : UICollectionViewCompositionalLayout
	{
		LayoutSnapInfo _snapInfo;
		ItemsLayout? _itemsLayout;
		LayoutGroupingInfo? _groupingInfo;
		LayoutHeaderFooterInfo? _headerFooterInfo;
		CGSize _currentSize;
		bool _hasUpdateItems;
		bool _hasAnchor;
		nint _anchorSection;
		nint _anchorItem;
		CGPoint _anchorOrigin;
		CGPoint _anchorOffset;
		bool _keepAnchor;
		CGPoint _anchorTargetOffset;

		public CustomUICollectionViewCompositionalLayout(LayoutSnapInfo snapInfo, LayoutGroupingInfo? groupingInfo, LayoutHeaderFooterInfo? headerFooterInfo, UICollectionViewCompositionalLayoutSectionProvider sectionProvider, UICollectionViewCompositionalLayoutConfiguration configuration, ItemsLayout? itemsLayout) : base(sectionProvider, configuration)
		{
			_snapInfo = snapInfo;
			_itemsLayout = itemsLayout;
			_groupingInfo = groupingInfo;
			_headerFooterInfo = headerFooterInfo;
		}

		public override void PrepareLayout()
		{
			base.PrepareLayout();

			// Track the CollectionView's own bounds size so ShouldInvalidateLayoutForBoundsChange
			// can tell a genuine resize of this CollectionView apart from an unrelated ancestor
			// layout pass (e.g. a sibling's MaximumHeightRequest changing) that merely re-runs
			// layout without actually changing this view's size. Mirrors ItemsViewLayout (CV1),
			// which already guards against this — see dotnet/maui#36546.
			if (CollectionView is { } collectionView)
			{
				_currentSize = collectionView.Bounds.Size;
			}
		}

		public override bool ShouldInvalidateLayoutForBoundsChange(CGRect newBounds)
		{
			if (newBounds.Size.IsCloseTo(_currentSize))
			{
				var currentBounds = CollectionView.Bounds;
				// Preserve the scroll position for unrelated layout passes, but let the native
				// compositional layout handle bounds-origin changes produced by scrolling.
				return newBounds.X == currentBounds.X && newBounds.Y == currentBounds.Y
					? false
					: base.ShouldInvalidateLayoutForBoundsChange(newBounds);
			}

			return true;
		}

		public override void PrepareForCollectionViewUpdates(UICollectionViewUpdateItem[] updateItems)
		{
			base.PrepareForCollectionViewUpdates(updateItems);

			_hasUpdateItems = updateItems.Length > 0;

			_hasAnchor = false;

			if (_itemsLayout is GridItemsLayout { ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset })
			{
				TrackVisibleAnchor(updateItems);
			}
		}

		void TrackVisibleAnchor(UICollectionViewUpdateItem[] updateItems)
		{
			var collectionView = CollectionView;

			if (collectionView is null)
			{
				return;
			}

			var keepAnchor = _keepAnchor;
			_keepAnchor = false;

			var scrollOffset = collectionView.ContentOffset;
			var start = Items.MauiCollectionView.GetStartContentOffset(collectionView);

			if (scrollOffset.X <= start.X && scrollOffset.Y <= start.Y)
			{
				return;
			}

			NSIndexPath? first = null;
			var reusedAnchor = false;

			if (keepAnchor
				&& Math.Abs(scrollOffset.X - _anchorTargetOffset.X) < 1
				&& Math.Abs(scrollOffset.Y - _anchorTargetOffset.Y) < 1
				&& _anchorSection < collectionView.NumberOfSections()
				&& _anchorItem < collectionView.NumberOfItemsInSection(_anchorSection))
			{
				first = NSIndexPath.FromItemSection(_anchorItem, _anchorSection);
				reusedAnchor = true;
			}
			else
			{
				foreach (var path in collectionView.IndexPathsForVisibleItems)
				{
					if (first is null || path.Section < first.Section || (path.Section == first.Section && path.Item < first.Item))
					{
						first = path;
					}
				}
			}

			if (first is null)
			{
				return;
			}

			var section = first.Section;
			var item = first.Item;
			var removed = 0;
			var newSection = section;
			List<nint>? insertedSections = null;
			var insertedInEarlierSection = false;
			var insertedAt = new List<nint>();

			foreach (var update in updateItems)
			{
				if (update.UpdateAction == UICollectionUpdateAction.Insert && update.IndexPathAfterUpdate is { } after)
				{
					// Section-level updates use NSNotFound as their item index.
					if (after.Item == nint.MaxValue)
					{
						(insertedSections ??= new()).Add(after.Section);
					}
				}
				else if (update.UpdateAction == UICollectionUpdateAction.Delete && update.IndexPathBeforeUpdate is { } before && before.Item != nint.MaxValue)
				{
					if (before.Section == section)
					{
						if (before.Item == item)
						{
							return;
						}

						if (before.Item < item)
						{
							removed++;
						}
					}
				}
				else if (update.UpdateAction != UICollectionUpdateAction.None)
				{
					return;
				}
			}

			if (insertedSections is not null)
			{
				insertedSections.Sort();
				foreach (var position in insertedSections)
				{
					if (position <= newSection)
					{
						newSection++;
						insertedInEarlierSection = true;
					}
				}
			}

			// Insert paths are in the updated coordinate space; deletes use the old indices.
			foreach (var update in updateItems)
			{
				if (update.UpdateAction == UICollectionUpdateAction.Insert
					&& update.IndexPathAfterUpdate is { } after && after.Item != nint.MaxValue)
				{
					if (after.Section < newSection)
					{
						insertedInEarlierSection = true;
					}
					else if (after.Section == newSection)
					{
						insertedAt.Add(after.Item);
					}
				}
			}

			insertedAt.Sort();

			var newItem = item - removed;

			foreach (var position in insertedAt)
			{
				if (position <= newItem)
				{
					newItem++;
				}
			}

			if (newItem == item && !insertedInEarlierSection)
			{
				_keepAnchor = reusedAnchor;
				return;
			}

			var attributes = LayoutAttributesForItem(first);

			if (attributes is null)
			{
				return;
			}

			_hasAnchor = true;
			_anchorSection = newSection;
			_anchorItem = newItem;
			_anchorOrigin = attributes.Frame.Location;
			_anchorOffset = scrollOffset;
		}

		void RestoreVisibleAnchor()
		{
			var hasAnchor = _hasAnchor;
			_hasAnchor = false;

			var collectionView = CollectionView;

			if (!hasAnchor || collectionView is null
				|| LayoutAttributesForItem(NSIndexPath.FromItemSection(_anchorItem, _anchorSection)) is not { } attributes)
			{
				return;
			}

			var inset = collectionView.AdjustedContentInset;
			var start = Items.MauiCollectionView.GetStartContentOffset(collectionView);
			var target = collectionView.ContentOffset;

			if (Configuration.ScrollDirection == UICollectionViewScrollDirection.Vertical)
			{
				var end = (nfloat)Math.Max(start.Y, CollectionViewContentSize.Height - collectionView.Bounds.Height + inset.Bottom);
				target.Y = (nfloat)Math.Clamp(_anchorOffset.Y + attributes.Frame.Y - _anchorOrigin.Y, start.Y, end);
			}
			else
			{
				var end = (nfloat)Math.Max(start.X, CollectionViewContentSize.Width - collectionView.Bounds.Width + inset.Right);
				target.X = (nfloat)Math.Clamp(_anchorOffset.X + attributes.Frame.X - _anchorOrigin.X, start.X, end);
			}

			if (target != collectionView.ContentOffset)
			{
				collectionView.SetContentOffset(target, false);
			}

			_anchorTargetOffset = collectionView.ContentOffset;
			_keepAnchor = true;
		}

		public override void FinalizeCollectionViewUpdates()
		{
			base.FinalizeCollectionViewUpdates();

			RestoreVisibleAnchor();

			if (_itemsLayout?.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView)
			{
				var position = Configuration.ScrollDirection == UICollectionViewScrollDirection.Vertical
					? UICollectionViewScrollPosition.Bottom
					: CollectionView.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft
						? UICollectionViewScrollPosition.Left
						: UICollectionViewScrollPosition.Right;
				ItemsViewScrollHelper.ForceScrollToLastItem(CollectionView, position);
			}
			else if (_itemsLayout?.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepItemsInView
				&& _hasUpdateItems
				&& CollectionView?.DataSource is not CarouselViewController2)
			{
				ItemsViewScrollHelper.ScrollToFirstItem(CollectionView, _itemsLayout.Orientation);
			}
		}

		public override CGPoint TargetContentOffset(CGPoint proposedContentOffset, CGPoint scrollingVelocity)
		{
			var snapPointsType = _snapInfo.SnapType;
			var alignment = _snapInfo.SnapAligment;

			if (snapPointsType == SnapPointsType.None)
			{
				// Nothing to do here; fall back to the default
				return base.TargetContentOffset(proposedContentOffset, scrollingVelocity);
			}

			if (snapPointsType == SnapPointsType.MandatorySingle)
			{
				// Mandatory snapping, single element
				return ScrollSingle(alignment, proposedContentOffset, scrollingVelocity);
			}

			// Get the viewport of the UICollectionView at the proposed content offset
			var viewport = new CGRect(proposedContentOffset, CollectionView.Bounds.Size);

			// And find all the elements currently visible in the viewport
			var visibleElements = LayoutAttributesForElementsInRect(viewport);

			if (visibleElements.Length == 0)
			{
				// Nothing to see here; fall back to the default
				return base.TargetContentOffset(proposedContentOffset, scrollingVelocity);
			}

			if (visibleElements.Length == 1)
			{
				// If there is only one item in the viewport,  then we need to align the viewport with it
				return Items.SnapHelpers.AdjustContentOffset(proposedContentOffset, visibleElements[0].Frame, viewport,
					alignment, Configuration.ScrollDirection);
			}

			// If there are multiple items in the viewport, we need to choose the one which is 
			// closest to the relevant part of the viewport while being sufficiently visible

			// Find the spot in the viewport we're trying to align with
			var alignmentTarget = Items.SnapHelpers.FindAlignmentTarget(alignment, proposedContentOffset,
				CollectionView, Configuration.ScrollDirection);

			// Find the closest sufficiently visible candidate
			var bestCandidate = Items.SnapHelpers.FindBestSnapCandidate(visibleElements, viewport, alignmentTarget);

			if (bestCandidate != null)
			{
				return Items.SnapHelpers.AdjustContentOffset(proposedContentOffset, bestCandidate.Frame, viewport, alignment,
					Configuration.ScrollDirection);
			}

			// If we got this far an nothing matched, it means that we have multiple items but somehow
			// none of them fit at least half in the viewport. So just fall back to the first item
			return Items.SnapHelpers.AdjustContentOffset(proposedContentOffset, visibleElements[0].Frame, viewport, alignment,
					Configuration.ScrollDirection);
		}

		public override CGSize CollectionViewContentSize
		{
			get
			{
				if (CollectionView != null)
				{
					bool hasGlobalHeaders = _headerFooterInfo?.HasHeader == true || _headerFooterInfo?.HasFooter == true;
					bool hasGroupHeaders = _groupingInfo?.HasHeader == true || _groupingInfo?.HasFooter == true;

					if (hasGlobalHeaders || hasGroupHeaders)
					{
						return base.CollectionViewContentSize;
					}

					if (CollectionView.NumberOfSections() > 0 &&
				CollectionView.NumberOfItemsInSection(0) > 0)
					{
						return base.CollectionViewContentSize;
					}

					return CGSize.Empty;
				}

				return base.CollectionViewContentSize;
			}
		}

		CGPoint ScrollSingle(SnapPointsAlignment alignment, CGPoint proposedContentOffset, CGPoint scrollingVelocity)
		{
			// Get the viewport of the UICollectionView at the current content offset
			var contentOffset = CollectionView.ContentOffset;
			var viewport = new CGRect(contentOffset, CollectionView.Bounds.Size);

			var carouselController = (CollectionView.Delegate as CarouselViewDelegator2)?.ViewController;
			if (carouselController?.DragStartPosition is >= 0)
			{
				var currentIndexPath = carouselController.GetScrollToIndexPath(carouselController.DragStartPosition);
				var itemCount = (int)CollectionView.NumberOfItemsInSection(currentIndexPath.Section);
				if (itemCount > 0)
				{
					var velocity = Configuration.ScrollDirection == UICollectionViewScrollDirection.Horizontal
						? scrollingVelocity.X
						: scrollingVelocity.Y;

					if (velocity != 0)
					{
						var targetItem = (int)currentIndexPath.Item;

						if (velocity > 0)
							targetItem++;
						else
							targetItem--;

						targetItem = Math.Clamp(targetItem, 0, itemCount - 1);
						var targetIndexPath = NSIndexPath.FromItemSection(targetItem, currentIndexPath.Section);
						var targetItemAttributes = LayoutAttributesForItem(targetIndexPath);

						if (targetItemAttributes is not null)
						{
							return Items.SnapHelpers.AdjustContentOffset(
								CollectionView.ContentOffset,
								targetItemAttributes.Frame,
								viewport,
								alignment,
								Configuration.ScrollDirection);
						}
					}
				}
			}

			// Find the spot in the viewport we're trying to align with
			var alignmentTarget = Items.SnapHelpers.FindAlignmentTarget(alignment, contentOffset, CollectionView, Configuration.ScrollDirection);

			var visibleElements = LayoutAttributesForElementsInRect(viewport);

			// Find the current aligned item
			var currentItem = Items.SnapHelpers.FindBestSnapCandidate(visibleElements, viewport, alignmentTarget);

			if (currentItem == null)
			{
				// Somehow we don't currently have an item in the viewport near the target; fall back to the
				// default behavior
				return base.TargetContentOffset(proposedContentOffset, scrollingVelocity);
			}

			// Determine the index of the current item
			var currentIndex = visibleElements.IndexOf(currentItem);

			// Figure out the step size when jumping to the "next" element 
			var span = 1;
			// if (_itemsLayout is GridItemsLayout gridItemsLayout)
			// {
			// 	span = gridItemsLayout.Span;
			// }

			// Find the next item in the
			currentItem = Items.SnapHelpers.FindNextItem(visibleElements, Configuration.ScrollDirection, span, scrollingVelocity, currentIndex);

			return Items.SnapHelpers.AdjustContentOffset(CollectionView.ContentOffset, currentItem.Frame, viewport, alignment,
				Configuration.ScrollDirection);
		}
	}

}