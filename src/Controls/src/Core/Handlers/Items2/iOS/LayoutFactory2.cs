using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Handlers.Items;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2;

internal static class LayoutFactory2
{
	const float DefaultEstimatedSize = 30f;
	const float ItemHeightTolerance = 0.001f;

	internal static void PerformItemsUpdate(UICollectionView collectionView, Action<UICollectionView> update)
	{
		if (collectionView.CollectionViewLayout is CustomUICollectionViewCompositionalLayout { KeepsFirstItemInView: true } layout &&
			collectionView.Window is not null)
		{
			var mauiCollectionView = collectionView as MauiCollectionView;
			var wasPerformingItemsUpdate = mauiCollectionView?.IsPerformingItemsUpdate ?? false;
			if (mauiCollectionView is not null)
			{
				mauiCollectionView.IsPerformingItemsUpdate = true;
			}

			try
			{
				collectionView.PerformBatchUpdates(() => update(collectionView), layout.BeginFirstItemUpdate());
			}
			finally
			{
				if (mauiCollectionView is not null)
				{
					mauiCollectionView.IsPerformingItemsUpdate = wasPerformingItemsUpdate;
					if (!wasPerformingItemsUpdate && mauiCollectionView.NeedsCellLayout)
					{
						// Run the cell reconfiguration skipped during the batch update.
						mauiCollectionView.SetNeedsLayout();
					}
				}
			}
		}
		else
		{
			update(collectionView);
		}
	}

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
	 LayoutGroupingInfo groupingInfo, LayoutHeaderFooterInfo headerFooterInfo, CGSize estimatedItemSize = default)
		=> gridItemsLayout.Orientation == ItemsLayoutOrientation.Vertical
			? CreateVerticalGrid(gridItemsLayout, groupingInfo, headerFooterInfo, GetGridEstimate(estimatedItemSize.Height))
			: CreateHorizontalGrid(gridItemsLayout, groupingInfo, headerFooterInfo, GetGridEstimate(estimatedItemSize.Width));

	// The previous cell size can be stale (e.g. text wraps taller in narrower columns),
	// so never estimate smaller than the default; smaller estimates make UIKit bind more cells.
	static double GetGridEstimate(NFloat measuredSize)
		=> Math.Max((double)measuredSize, DefaultEstimatedSize);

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

		// The native layout retains the section provider, which must not hold the layout strongly
		var layoutReference = new WeakReference<CustomUICollectionViewCompositionalLayout?>(null);
		var layout = new CustomUICollectionViewCompositionalLayout(snapInfo, groupingInfo, headerFooterInfo, (sectionIndex, environment) =>
		{
			var rowHeight = layoutReference.TryGetTarget(out var currentLayout) && currentLayout?.MeasuredItemHeight > 0
				? NSCollectionLayoutDimension.CreateEstimated(currentLayout.MeasuredItemHeight)
				: null;

			// Each item has a size
			var itemSize = NSCollectionLayoutSize.Create(itemWidth, rowHeight ?? itemHeight);
			// Create the item itself from the size
			var item = NSCollectionLayoutItem.Create(layoutSize: itemSize);

			// Each group of items (for grouped collections) has a size
			var groupSize = NSCollectionLayoutSize.Create(groupWidth, rowHeight ?? groupHeight);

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

		layoutReference.SetTarget(layout);
		layout.TracksItemHeight = scrollDirection == UICollectionViewScrollDirection.Vertical && columns > 1;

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
			NSCollectionLayoutDimension.CreateEstimated(DefaultEstimatedSize),
			NSCollectionLayoutDimension.CreateFractionalWidth(1f),
			NSCollectionLayoutDimension.CreateEstimated(DefaultEstimatedSize),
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
			NSCollectionLayoutDimension.CreateEstimated(DefaultEstimatedSize),
			// Fill the height for horizontal
			NSCollectionLayoutDimension.CreateFractionalHeight(1f),
			NSCollectionLayoutDimension.CreateEstimated(DefaultEstimatedSize),
			NSCollectionLayoutDimension.CreateFractionalHeight(1f),
			linearItemsLayout.ItemSpacing,
			null,
			linearItemsLayout);

	public static UICollectionViewLayout CreateVerticalGrid(GridItemsLayout gridItemsLayout,
		LayoutGroupingInfo groupingInfo, LayoutHeaderFooterInfo headerFooterInfo, double estimatedItemHeight = DefaultEstimatedSize)
		=> CreateGridLayout(UICollectionViewScrollDirection.Vertical,
			groupingInfo,
			headerFooterInfo,
			new LayoutSnapInfo { SnapType = gridItemsLayout.SnapPointsType, SnapAligment = gridItemsLayout.SnapPointsAlignment },
			// Width is the number of columns
			NSCollectionLayoutDimension.CreateFractionalWidth(1f / gridItemsLayout.Span),
			// Height is dynamic, estimated
			NSCollectionLayoutDimension.CreateEstimated((nfloat)estimatedItemHeight),
			// Group spans all columns, full width for vertical
			NSCollectionLayoutDimension.CreateFractionalWidth(1f),
			// Group is dynamic height for vertical
			NSCollectionLayoutDimension.CreateEstimated((nfloat)estimatedItemHeight),
			gridItemsLayout.VerticalItemSpacing,
			gridItemsLayout.HorizontalItemSpacing,
			gridItemsLayout.Span,
			gridItemsLayout);


	public static UICollectionViewLayout CreateHorizontalGrid(GridItemsLayout gridItemsLayout,
		LayoutGroupingInfo groupingInfo, LayoutHeaderFooterInfo headerFooterInfo, double estimatedItemWidth = DefaultEstimatedSize)
		=> CreateGridLayout(UICollectionViewScrollDirection.Horizontal,
			groupingInfo,
			headerFooterInfo,
			new LayoutSnapInfo { SnapType = gridItemsLayout.SnapPointsType, SnapAligment = gridItemsLayout.SnapPointsAlignment },
			// Item width is estimated
			NSCollectionLayoutDimension.CreateEstimated((nfloat)estimatedItemWidth),
			// Item height is number of rows
			NSCollectionLayoutDimension.CreateFractionalHeight(1f / gridItemsLayout.Span),
			// Group width is dynamic for horizontal
			NSCollectionLayoutDimension.CreateEstimated((nfloat)estimatedItemWidth),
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

					// Re-centering an intermediate page would interrupt the native animation.
					if (cv2Controller.ShouldSuppressLoopScrollToPosition(carouselPosition))
						return;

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
	internal class CustomUICollectionViewCompositionalLayout : UICollectionViewCompositionalLayout
	{
		internal const string DisableHorizontalEmptyViewSnappingSwitch = "Microsoft.Maui.Controls.DisableHorizontalEmptyViewSnapping";

		static readonly string HeaderKind = UICollectionElementKindSectionKey.Header.ToString();
		static readonly string FooterKind = UICollectionElementKindSectionKey.Footer.ToString();

		LayoutSnapInfo _snapInfo;
		ItemsLayout? _itemsLayout;
		LayoutGroupingInfo? _groupingInfo;
		LayoutHeaderFooterInfo? _headerFooterInfo;
		CGSize _currentSize;
		nfloat _emptyViewWidth;
		bool _itemHeightInvalidationPending;
		bool _keepFirstItemInViewDuringUpdate;
		WeakReference<CustomUICollectionViewCompositionalLayout>? _pendingFirstItemUpdate;

		internal bool TracksItemHeight { get; set; }

		internal nfloat MeasuredItemHeight { get; private set; }

		internal bool KeepsFirstItemInView => _groupingInfo is not null &&
			_itemsLayout?.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepItemsInView;

		public CustomUICollectionViewCompositionalLayout(LayoutSnapInfo snapInfo, LayoutGroupingInfo? groupingInfo, LayoutHeaderFooterInfo? headerFooterInfo, UICollectionViewCompositionalLayoutSectionProvider sectionProvider, UICollectionViewCompositionalLayoutConfiguration configuration, ItemsLayout? itemsLayout) : base(sectionProvider, configuration)
		{
			_snapInfo = snapInfo;
			_itemsLayout = itemsLayout;
			_groupingInfo = groupingInfo;
			_headerFooterInfo = headerFooterInfo;
		}

		public override bool ShouldInvalidateLayout(UICollectionViewLayoutAttributes preferredAttributes, UICollectionViewLayoutAttributes originalAttributes)
		{
			// Cells which are still at a smaller estimate than their row siblings can end up outside
			// the visible area while scrolling back, and UIKit doesn't create them (#34538).
			var height = preferredAttributes.Size.Height;
			if (TracksItemHeight &&
				preferredAttributes.RepresentedElementCategory == UICollectionElementCategory.Cell &&
				height > DefaultEstimatedSize &&
				height - MeasuredItemHeight > ItemHeightTolerance &&
				double.IsFinite((double)height))
			{
				MeasuredItemHeight = height;

				// The section provider only picks up the new estimate on a full invalidation.
				// Coalesce measurements from the same pass so every subsequent invalidation
				// sees a height at least as large as the previous one and converges.
				if (!_itemHeightInvalidationPending)
				{
					_itemHeightInvalidationPending = true;
					DispatchQueue.MainQueue.DispatchAsync(RefreshItemHeightEstimate);
				}
			}

			return base.ShouldInvalidateLayout(preferredAttributes, originalAttributes);
		}

		void RefreshItemHeightEstimate()
		{
			_itemHeightInvalidationPending = false;
			if (CollectionView is not null)
			{
				InvalidateLayout();
			}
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

			nfloat headerWidth = 0, footerWidth = 0;
			if (IsEmptyViewAttached)
			{
				foreach (var attributes in GetBaseAttributes(GetHorizontalEmptyViewContentSize(_emptyViewWidth)))
				{
					if (IsSupplementary(attributes, HeaderKind))
						headerWidth = attributes.Frame.Width;
					else if (IsSupplementary(attributes, FooterKind))
						footerWidth = attributes.Frame.Width;
				}
			}

			// Base self-sizing invalidations refresh these widths (estimated -> measured).
			if (!IsClose(headerWidth, HeaderWidth) || !IsClose(footerWidth, FooterWidth))
			{
				HeaderWidth = headerWidth;
				FooterWidth = footerWidth;
				_supplementaryWidthsChanged = true;
			}
		}

		bool _supplementaryWidthsChanged;

		internal bool ConsumeSupplementaryWidthsChanged()
		{
			var changed = _supplementaryWidthsChanged;
			_supplementaryWidthsChanged = false;
			return changed;
		}

		static bool IsClose(nfloat a, nfloat b) => Math.Abs((double)(a - b)) < 0.5;

		internal nfloat HeaderWidth { get; private set; }

		internal nfloat FooterWidth { get; private set; }

		internal bool IsEmptyViewAttached { get; private set; }

		// The horizontal EmptyView is a plain subview the layout doesn't know about, so reserve its
		// width between the global header and footer (#41051).
		internal void SetEmptyView(CGRect frame, bool attached)
		{
			attached = attached && Configuration.ScrollDirection == UICollectionViewScrollDirection.Horizontal
				&& _groupingInfo?.IsGrouped != true;
			nfloat width = attached ? (nfloat)Math.Max(0, frame.Width) : 0;
			bool reservationChanged = (width > 0) != (_emptyViewWidth > 0);
			if (attached == IsEmptyViewAttached && !reservationChanged && IsClose(width, _emptyViewWidth))
				return;

			IsEmptyViewAttached = attached;
			_emptyViewWidth = width;
			InvalidateLayout();
		}

		static bool IsSupplementary(UICollectionViewLayoutAttributes attributes, string kind) =>
			attributes.RepresentedElementCategory == UICollectionElementCategory.SupplementaryView
			&& attributes.RepresentedElementKind == kind;

		bool IsRightToLeft =>
			CollectionView?.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;

		CGSize GetHorizontalEmptyViewContentSize(nfloat width)
		{
			var contentSize = base.CollectionViewContentSize;
			return new CGSize(Math.Max(contentSize.Width, HeaderWidth + width + FooterWidth),
				Math.Max(contentSize.Height, CollectionView?.Bounds.Height ?? 0));
		}

		internal nfloat GetHorizontalEmptyViewX(nfloat width) =>
			IsRightToLeft ? GetHorizontalEmptyViewContentSize(width).Width - HeaderWidth - width : HeaderWidth;

		UICollectionViewLayoutAttributes[] GetBaseAttributes(CGSize size) =>
			base.LayoutAttributesForElementsInRect(new CGRect(CGPoint.Empty, size)) ?? Array.Empty<UICollectionViewLayoutAttributes>();

		UICollectionViewLayoutAttributes AdjustSupplementaryPosition(UICollectionViewLayoutAttributes attributes, nfloat? rightEdge)
		{
			var frame = attributes.Frame;
			nfloat x;
			if (IsSupplementary(attributes, FooterKind))
				x = rightEdge is { } right ? right - HeaderWidth - _emptyViewWidth - frame.Width : HeaderWidth + _emptyViewWidth;
			else if (rightEdge is { } leading && IsSupplementary(attributes, HeaderKind))
				x = leading - frame.Width;
			else
				return attributes;

			if (frame.X == x)
				return attributes;

			// Base attributes may be cached, so adjust a copy.
			var adjusted = (UICollectionViewLayoutAttributes)attributes.Copy();
			adjusted.Frame = new CGRect(x, frame.Y, frame.Width, frame.Height);
			return adjusted;
		}

		public override UICollectionViewLayoutAttributes[] LayoutAttributesForElementsInRect(CGRect rect)
		{
			if (_emptyViewWidth <= 0)
				return base.LayoutAttributesForElementsInRect(rect) ?? Array.Empty<UICollectionViewLayoutAttributes>();

			// Query the expanded extent before filtering so moved boundary items can be realized.
			var size = GetHorizontalEmptyViewContentSize(_emptyViewWidth);
			nfloat? rightEdge = IsRightToLeft ? size.Width : null;
			var result = new List<UICollectionViewLayoutAttributes>(2);
			foreach (var attributes in GetBaseAttributes(size))
			{
				var adjusted = AdjustSupplementaryPosition(attributes, rightEdge);
				if (adjusted.Frame.IntersectsWith(rect))
					result.Add(adjusted);
			}

			return result.ToArray();
		}

		public override UICollectionViewLayoutAttributes LayoutAttributesForSupplementaryView(NSString kind, NSIndexPath indexPath)
		{
			var attributes = base.LayoutAttributesForSupplementaryView(kind, indexPath);
			return attributes is null || _emptyViewWidth <= 0 ? attributes! : AdjustSupplementaryPosition(attributes,
				IsRightToLeft ? GetHorizontalEmptyViewContentSize(_emptyViewWidth).Width : null);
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

			// CollectionView supplies grouping info even for ungrouped layouts. CarouselView handles its own positioning.
			_keepFirstItemInViewDuringUpdate = KeepsFirstItemInView;
		}

		internal UICompletionHandler BeginFirstItemUpdate()
		{
			// The weak reference also identifies the latest batch, so older completions cannot scroll.
			var pendingUpdate = _pendingFirstItemUpdate = new(this);

			// The finalizer runs inside UIKit's update animation block, not at completion.
			return _ =>
			{
				if (pendingUpdate.TryGetTarget(out var layout) && layout._pendingFirstItemUpdate == pendingUpdate)
				{
					layout.CompleteFirstItemUpdate();
				}
			};
		}

		void CompleteFirstItemUpdate()
		{
			_pendingFirstItemUpdate = null;
			if (Handle == IntPtr.Zero || !KeepsFirstItemInView || _keepFirstItemInViewDuringUpdate ||
				CollectionView is not { Window: not null } collectionView ||
				collectionView.CollectionViewLayout != this)
			{
				return;
			}

			var current = collectionView.ContentOffset;
			if (ResolveFirstItemContentOffset(collectionView, current, scrollIfFrameUnavailable: true) is { } offset &&
				offset != current)
			{
				collectionView.SetContentOffset(offset, false);
			}
		}

		public override void FinalizeCollectionViewUpdates()
		{
			base.FinalizeCollectionViewUpdates();
			_keepFirstItemInViewDuringUpdate = false;

			if (_itemsLayout?.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView)
			{
				var position = Configuration.ScrollDirection == UICollectionViewScrollDirection.Vertical
					? UICollectionViewScrollPosition.Bottom
					: CollectionView.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft
						? UICollectionViewScrollPosition.Left
						: UICollectionViewScrollPosition.Right;
				ItemsViewScrollHelper.ForceScrollToLastItem(CollectionView, position);
			}
		}

		public override CGPoint TargetContentOffsetForProposedContentOffset(CGPoint proposedContentOffset)
		{
			var offset = base.TargetContentOffsetForProposedContentOffset(proposedContentOffset);
			if (!_keepFirstItemInViewDuringUpdate || CollectionView is not { } collectionView)
			{
				return offset;
			}

			var firstItemOffset = ResolveFirstItemContentOffset(collectionView, offset, scrollIfFrameUnavailable: false);
			if (firstItemOffset is not { } target)
			{
				return offset;
			}

			// UIKit may not apply this proposed offset, so leave the pending completion to verify it.
			return target;
		}

		CGPoint? ResolveFirstItemContentOffset(UICollectionView collectionView, CGPoint offset, bool scrollIfFrameUnavailable)
		{
			var bounds = collectionView.Bounds;
			var inset = collectionView.AdjustedContentInset;
			var contentSize = collectionView.ContentSize;
			var vertical = Configuration.ScrollDirection == UICollectionViewScrollDirection.Vertical;
			var rtl = !vertical && collectionView.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
			double minimum = vertical ? -inset.Top : -inset.Left;
			double maximum = Math.Max(minimum, vertical
				? contentSize.Height - bounds.Height + inset.Bottom
				: contentSize.Width - bounds.Width + inset.Right);
			double current = vertical ? offset.Y : offset.X;

			// A plain list at its leading edge needs no native item layout lookup.
			if (_headerFooterInfo?.HasHeader != true && _groupingInfo?.IsGrouped != true
				&& (rtl ? current >= maximum : current <= minimum))
			{
				return offset;
			}

			var sections = collectionView.NumberOfSections();
			for (int section = 0; section < sections; section++)
			{
				if (collectionView.NumberOfItemsInSection(section) == 0)
				{
					continue;
				}

				// Don't dispose: UIKit can return an existing NSIndexPath whose managed wrapper is
				// shared with index paths that the items controller still holds (e.g. during ReconfigureItems).
				var indexPath = NSIndexPath.FromItemSection(0, section);
				var viewport = new CGRect(offset, bounds.Size);
				if (LayoutAttributesForItem(indexPath) is not { Frame: var frame } || frame.IsEmpty)
				{
					if (scrollIfFrameUnavailable)
					{
						var position = vertical ? UICollectionViewScrollPosition.Top
							: rtl ? UICollectionViewScrollPosition.Right : UICollectionViewScrollPosition.Left;
						collectionView.ScrollToItem(indexPath, position, false);
					}

					return null;
				}

				if (viewport.Contains(frame))
				{
					return offset;
				}

				double target = vertical ? frame.Y - inset.Top
					: rtl ? frame.Right - bounds.Width + inset.Right
					: frame.X - inset.Left;
				target = Math.Clamp(target, minimum, maximum);

				return vertical ? new CGPoint((double)offset.X, target) : new CGPoint(target, (double)offset.Y);
			}

			return offset;
		}

		public override CGPoint TargetContentOffset(CGPoint proposedContentOffset, CGPoint scrollingVelocity)
		{
			var snapPointsType = _snapInfo.SnapType;
			var alignment = _snapInfo.SnapAligment;

			// Keep configured snapping unless the app opts out to scroll freely through the reserved slot.
			if (snapPointsType == SnapPointsType.None ||
				(_emptyViewWidth > 0 && AppContext.TryGetSwitch(DisableHorizontalEmptyViewSnappingSwitch, out var disableSnapping) && disableSnapping))
			{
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

					if (_emptyViewWidth > 0)
					{
						return GetHorizontalEmptyViewContentSize(_emptyViewWidth);
					}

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