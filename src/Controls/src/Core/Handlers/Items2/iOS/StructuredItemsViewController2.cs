#nullable disable
using System;
using System.Collections.Generic;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	public class StructuredItemsViewController2<TItemsView> : ItemsViewController2<TItemsView>
		where TItemsView : StructuredItemsView
	{
		public const int HeaderTag = 111;
		public const int FooterTag = 222;

		bool _disposed;

		public StructuredItemsViewController2(TItemsView structuredItemsView, UICollectionViewLayout layout)
			: base(structuredItemsView, layout)
		{
		}

		protected override void RegisterViewTypes()
		{
			base.RegisterViewTypes();

			RegisterSupplementaryViews(UICollectionElementKindSection.Header);
			RegisterSupplementaryViews(UICollectionElementKindSection.Footer);
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;

			if (disposing)
			{

			}

			base.Dispose(disposing);
		}

		protected override bool IsHorizontal => (ItemsView?.ItemsLayout as ItemsLayout)?.Orientation == ItemsLayoutOrientation.Horizontal;

		public override nint NumberOfSections(UICollectionView collectionView)
		{
			var count = base.NumberOfSections(collectionView);

			// UICollectionViewCompositionalLayout does not render global boundary supplementary items
			// (header/footer set on NSCollectionLayoutConfiguration) when there are 0 sections.
			// Return at least 1 section so the header/footer remains visible when ItemsSource is empty.
			// Only applies to non-grouped collections: grouped collections put group headers in
			// per-section supplementary items, which would crash when accessing the empty group source.
			if (count == 0
				&& ItemsSource is not null && !(ItemsView is GroupableItemsView { IsGrouped: true })
				&& (ItemsView?.Header is not null || ItemsView?.HeaderTemplate is not null
					|| ItemsView?.Footer is not null || ItemsView?.FooterTemplate is not null))
			{
				return 1;
			}

			return count;
		}

		internal void UpdateHeaderView()
		{
			// Clean up header view if no header content
			if (ItemsView.Header is null && ItemsView.HeaderTemplate is null)
			{
				var headerView = CollectionView.ViewWithTag(HeaderTag);
				headerView?.RemoveFromSuperview();
			}
		}

		internal void UpdateFooterView()
		{
			// Clean up footer view if no footer content
			if (ItemsView.Footer is null && ItemsView.FooterTemplate is null)
			{
				var footerView = CollectionView.ViewWithTag(FooterTag);
				footerView?.RemoveFromSuperview();
			}
		}

		public override UICollectionReusableView GetViewForSupplementaryElement(UICollectionView collectionView, NSString elementKind, NSIndexPath indexPath)
		{
			// We don't have a header or footer, so we don't need to do anything
			if (ItemsView.Header is null && ItemsView.Footer is null && ItemsView.HeaderTemplate is null && ItemsView.FooterTemplate is null)
			{
				return null;
			}

			var reuseId = DetermineViewReuseId(elementKind);

			var view = collectionView.DequeueReusableSupplementaryView(elementKind, reuseId, indexPath) as UICollectionReusableView;

			switch (view)
			{
				case DefaultCell2 defaultCell:
					UpdateDefaultSupplementaryView(defaultCell, elementKind);
					defaultCell.Label.UpdateFlowDirection(ItemsView);
					break;
				case TemplatedCell2 templatedCell:
					templatedCell.ScrollDirection = ScrollDirection;
					UpdateTemplatedSupplementaryView(templatedCell, elementKind);
					break;
			}

			return view;
		}

		private protected virtual void RegisterSupplementaryViews(UICollectionElementKindSection kind)
		{
			CollectionView.RegisterClassForSupplementaryView(typeof(HorizontalSupplementaryView2),
				kind, HorizontalSupplementaryView2.ReuseId);
			CollectionView.RegisterClassForSupplementaryView(typeof(HorizontalDefaultSupplementalView2),
				kind, HorizontalDefaultSupplementalView2.ReuseId);
			CollectionView.RegisterClassForSupplementaryView(typeof(VerticalSupplementaryView2),
				kind, VerticalSupplementaryView2.ReuseId);
			CollectionView.RegisterClassForSupplementaryView(typeof(VerticalDefaultSupplementalView2),
				kind, VerticalDefaultSupplementalView2.ReuseId);
		}

		string DetermineViewReuseId(NSString elementKind)
		{
			return DetermineViewReuseId(elementKind == UICollectionElementKindSectionKey.Header
				? ItemsView.HeaderTemplate
				: ItemsView.FooterTemplate, elementKind == UICollectionElementKindSectionKey.Header
				? ItemsView.Header
				: ItemsView.Footer);
		}

		void UpdateDefaultSupplementaryView(DefaultCell2 cell, NSString elementKind)
		{
			var obj = elementKind == UICollectionElementKindSectionKey.Header
				? ItemsView.Header
				: ItemsView.Footer;

			cell.Label.Text = obj?.ToString();
			cell.Tag = elementKind == UICollectionElementKindSectionKey.Header
				? HeaderTag
				: FooterTag;
		}

		void UpdateTemplatedSupplementaryView(TemplatedCell2 cell, NSString elementKind)
		{
			bool isHeader = elementKind == UICollectionElementKindSectionKey.Header;
			cell.isHeaderOrFooterChanged = true;
			cell.isSupplementaryView = true;

			if (isHeader)
			{
				if (ItemsView.Header is View headerView)
				{
					cell.Bind(headerView, ItemsView);
				}
				else if (ItemsView.HeaderTemplate is not null)
				{
					cell.Bind(ItemsView.HeaderTemplate, ItemsView.Header, ItemsView);
				}
				cell.Tag = HeaderTag;
			}
			else
			{
				if (ItemsView.Footer is View footerView)
				{
					cell.Bind(footerView, ItemsView);
				}
				else if (ItemsView.FooterTemplate is not null)
				{
					cell.Bind(ItemsView.FooterTemplate, ItemsView.Footer, ItemsView);
				}
				cell.Tag = FooterTag;
			}

			cell.isHeaderOrFooterChanged = false;
		}

		string DetermineViewReuseId(DataTemplate template, object item)
		{
			if (template == null)
			{
				if (item is View)
				{
					// No template, but we can fall back to the view
					return IsHorizontal
						? HorizontalSupplementaryView2.ReuseId
						: VerticalSupplementaryView2.ReuseId;
				}
				// No template, no item, fall back to the default supplemental views
				return IsHorizontal
					? HorizontalDefaultSupplementalView2.ReuseId
					: VerticalDefaultSupplementalView2.ReuseId;
			}

			return IsHorizontal
				? HorizontalSupplementaryView2.ReuseId
				: VerticalSupplementaryView2.ReuseId;
		}

		LayoutFactory2.CustomUICollectionViewCompositionalLayout HorizontalEmptyViewLayout =>
			IsHorizontal
			&& ItemsView is not GroupableItemsView { IsGrouped: true }
			&& CollectionView?.CollectionViewLayout is LayoutFactory2.CustomUICollectionViewCompositionalLayout layout
			&& layout.Configuration.ScrollDirection == UICollectionViewScrollDirection.Horizontal
				? layout
				: null;

		internal override CGRect LayoutEmptyView()
		{
			var horizontalLayout = HorizontalEmptyViewLayout;
			var emptyViewFrame = base.LayoutEmptyView(frameIsCollectionLocal: horizontalLayout is not null);

			if (horizontalLayout is not null)
			{
				horizontalLayout.SetEmptyView(emptyViewFrame, IsEmptyViewAttached);
				if (horizontalLayout.IsEmptyViewAttached)
				{
					return emptyViewFrame;
				}
			}

			var footerView = CollectionView.ViewWithTag(FooterTag);

			if (footerView is not null)
			{
				if (emptyViewFrame.Height > 0)
					footerView.Frame = new CGRect(footerView.Frame.X, emptyViewFrame.Bottom, footerView.Frame.Width, footerView.Frame.Height);
				else
					footerView.Frame = new CGRect(footerView.Frame.X, CollectionView.ContentSize.Height - footerView.Frame.Height, footerView.Frame.Width, footerView.Frame.Height);
			}

			return emptyViewFrame;
		}

		protected override CGRect DetermineEmptyViewFrame()
		{
			if (HorizontalEmptyViewLayout is { } layout)
			{
				return DetermineHorizontalEmptyViewFrame(layout);
			}

			var itemsView = ItemsView;
			nfloat headerHeight = 0;
			var headerView = itemsView is not null && (itemsView.Header is not null || itemsView.HeaderTemplate is not null)
				? CollectionView.ViewWithTag(HeaderTag)
				: null;

			if (headerView != null)
				headerHeight = headerView.Frame.Height;

			nfloat footerHeight = 0;
			var footerView = itemsView is not null && (itemsView.Footer is not null || itemsView.FooterTemplate is not null)
				? CollectionView.ViewWithTag(FooterTag)
				: null;

			if (footerView != null)
				footerHeight = footerView.Frame.Height;

			return new CGRect(CollectionView.Frame.X, CollectionView.Frame.Y + headerHeight, CollectionView.Frame.Width,
							Math.Abs(CollectionView.Frame.Height - (headerHeight + footerHeight)));
		}

		CGRect DetermineHorizontalEmptyViewFrame(LayoutFactory2.CustomUICollectionViewCompositionalLayout layout)
		{
			var bounds = CollectionView.Bounds;

			// Keep the EmptyView's desired width when the header and footer fill the viewport.
			var desiredWidth = MeasureEmptyViewWidth(bounds.Size);
			var width = Math.Max(0, Math.Max(bounds.Width - layout.HeaderWidth - layout.FooterWidth, desiredWidth));

			return new CGRect(layout.GetHorizontalEmptyViewX((nfloat)width), 0, width, bounds.Height);
		}

		public override void ViewWillLayoutSubviews()
		{
			if (CollectionView is Items.MauiCollectionView { NeedsCellLayout: true })
			{
				InvalidateLayoutIfItemsMeasureChanged();
			}

			base.ViewWillLayoutSubviews();
		}

		void InvalidateLayoutIfItemsMeasureChanged()
		{
			// Header and footer cells (including group headers and footers) are supplementary
			// views: their size comes from the layout, not from the visible item cells.
			// Invalidating only the items leaves the old header height in place (#30924).
			// Invalidating a single supplementary element makes other cells collapse
			// (Issue25362), so the whole layout is invalidated instead.
			var collectionView = CollectionView;
			var headers = collectionView.GetVisibleSupplementaryViews(UICollectionElementKindSectionKey.Header);
			var footers = collectionView.GetVisibleSupplementaryViews(UICollectionElementKindSectionKey.Footer);

			foreach (var header in headers)
			{
				if (header is TemplatedCell2 { MeasureInvalidated: true })
				{
					collectionView.CollectionViewLayout.InvalidateLayout();
					return;
				}
			}

			foreach (var footer in footers)
			{
				if (footer is TemplatedCell2 { MeasureInvalidated: true })
				{
					collectionView.CollectionViewLayout.InvalidateLayout();
					return;
				}
			}
		}

		public override void UpdateFlowDirection()
		{
			base.UpdateFlowDirection();

			// Update DefaultCell2 string-based header/footer flow direction via tag lookup
			if (CollectionView.ViewWithTag(HeaderTag) is DefaultCell2 headerCell)
			{
				headerCell.Label.UpdateFlowDirection(ItemsView);
			}

			if (CollectionView.ViewWithTag(FooterTag) is DefaultCell2 footerCell)
			{
				footerCell.Label.UpdateFlowDirection(ItemsView);
			}
		}
	}
}