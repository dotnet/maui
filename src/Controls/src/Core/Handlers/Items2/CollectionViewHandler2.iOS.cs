#nullable disable
using System;
using System.Collections.Generic;
using System.Text;
using Foundation;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	internal class LayoutHeaderFooterInfo
	{
		public IView FooterView { get; set; }
		public IView HeaderView { get; set; }
		public DataTemplate FooterTemplate { get; set; }
		public DataTemplate HeaderTemplate { get; set; }
		public bool HasHeader { get; set; }
		public bool HasFooter { get; set; }
	}

	internal class LayoutGroupingInfo
	{
		public bool IsGrouped { get; set; }
		public bool HasHeader { get; set; }
		public bool HasFooter { get; set; }
	}

	internal class LayoutSnapInfo
	{
		public SnapPointsAlignment SnapAligment { get; set; }
		public SnapPointsType SnapType { get; set; }
	}

	public partial class CollectionViewHandler2
	{
		// Cache for MeasureFirstItem optimization
		CoreGraphics.CGSize _firstItemMeasuredSize = CoreGraphics.CGSize.Empty;

		public CollectionViewHandler2() : base(Mapper)
		{


		}
		public CollectionViewHandler2(PropertyMapper mapper = null) : base(mapper ?? Mapper)
		{

		}

		/// <summary>
		/// Gets the cached first item measured size for MeasureFirstItem optimization.
		/// Returns CGSize.Empty if not cached or not using MeasureFirstItem strategy.
		/// </summary>
		internal CoreGraphics.CGSize GetCachedFirstItemSize()
		{
			if (VirtualView is CollectionView cv && cv.ItemSizingStrategy == ItemSizingStrategy.MeasureFirstItem)
			{
				return _firstItemMeasuredSize;
			}
			return CoreGraphics.CGSize.Empty;
		}

		/// <summary>
		/// Sets the cached first item measured size for MeasureFirstItem optimization.
		/// </summary>
		internal void SetCachedFirstItemSize(CoreGraphics.CGSize size)
		{
			if (VirtualView is CollectionView cv && cv.ItemSizingStrategy == ItemSizingStrategy.MeasureFirstItem)
			{
				_firstItemMeasuredSize = size;
			}
		}

		public static PropertyMapper<CollectionView, CollectionViewHandler2> Mapper = new(ItemsViewMapper)
		{
			[nameof(IView.Visibility)] = MapEffectiveVisibility,
			[ReorderableItemsView.CanReorderItemsProperty.PropertyName] = MapCanReorderItems,
			[GroupableItemsView.IsGroupedProperty.PropertyName] = MapIsGrouped,
			[SelectableItemsView.SelectedItemProperty.PropertyName] = MapSelectedItem,
			[SelectableItemsView.SelectedItemsProperty.PropertyName] = MapSelectedItems,
			[SelectableItemsView.SelectionModeProperty.PropertyName] = MapSelectionMode,
			[StructuredItemsView.HeaderTemplateProperty.PropertyName] = MapHeaderTemplate,
			[StructuredItemsView.FooterTemplateProperty.PropertyName] = MapFooterTemplate,
			[StructuredItemsView.HeaderProperty.PropertyName] = MapHeaderTemplate,
			[StructuredItemsView.FooterProperty.PropertyName] = MapFooterTemplate,
			[StructuredItemsView.ItemsLayoutProperty.PropertyName] = MapItemsLayout,
			[StructuredItemsView.ItemSizingStrategyProperty.PropertyName] = MapItemSizingStrategy,
			[GroupableItemsView.GroupHeaderTemplateProperty.PropertyName] = MapHeaderTemplate,
			[GroupableItemsView.GroupFooterTemplateProperty.PropertyName] = MapFooterTemplate,
		};
	}

	public partial class CollectionViewHandler2 : ItemsViewHandler2<ReorderableItemsView>
	{
		// Reorderable
		protected override ItemsViewController2<ReorderableItemsView> CreateController(ReorderableItemsView itemsView, UICollectionViewLayout layout)
			 => new ReorderableItemsViewController2<ReorderableItemsView>(itemsView, layout);

		static void MapEffectiveVisibility(CollectionViewHandler2 handler, CollectionView itemsView)
		{
			if (itemsView is null)
				return;

			var visibility = ((IView)itemsView).Visibility;
			var controller = handler.Controller;
			var collectionView = controller?.CollectionView as Items.MauiCollectionView;
			var revealing = visibility == Visibility.Visible && collectionView is { Hidden: true };
			var hasSeparateCollectionView = collectionView is not null &&
				!ReferenceEquals(((IElementHandler)handler).PlatformView, collectionView);

			// The controller's collection view can differ from the view mapped by the base handler.
			// Hide the actual collection before the outer view can trigger a layout pass.
			if (hasSeparateCollectionView && visibility != Visibility.Visible)
				collectionView.Hidden = true;

			if (revealing)
			{
				// Reload replaces pending cell reconfiguration against the old item count.
				collectionView.NeedsCellLayout = false;
				controller.ReloadDataForVisibility();
			}

			ItemsViewMapper.UpdateProperty(handler, itemsView, nameof(IView.Visibility));

			if (revealing &&
				ReferenceEquals(handler.VirtualView, itemsView) &&
				((IView)itemsView).Visibility == Visibility.Visible &&
				ReferenceEquals(handler.Controller?.CollectionView, collectionView))
			{
				if (hasSeparateCollectionView)
					collectionView.Hidden = false;

				// The visibility mapper runs before descendants receive their effective visibility.
				// Defer layout so cells and siblings are measured in the revealed tree.
				if (!collectionView.Hidden)
				{
					collectionView.CollectionViewLayout.InvalidateLayout();
					collectionView.SetNeedsLayout();
				}
			}
		}

		public static void MapCanReorderItems(CollectionViewHandler2 handler, ReorderableItemsView itemsView)
		{
			(handler.Controller as ReorderableItemsViewController2<ReorderableItemsView>)?.UpdateCanReorderItems();
		}

		// Groupable
		protected override void ScrollToRequested(object sender, ScrollToRequestEventArgs args)
		{
			if (WillNeedScrollAdjustment(args))
			{
				if (args.IsAnimated)
				{
					(Controller as GroupableItemsViewController2<ReorderableItemsView>)?.SetScrollAnimationEndedCallback(() => base.ScrollToRequested(sender, args));
				}
				else
				{
					base.ScrollToRequested(sender, args);
				}
			}

			base.ScrollToRequested(sender, args);
		}

		public static void MapIsGrouped(CollectionViewHandler2 handler, GroupableItemsView itemsView)
		{
			handler.Controller?.UpdateItemsSource();
			handler.UpdateLayout();
		}

		bool WillNeedScrollAdjustment(ScrollToRequestEventArgs args)
		{
			return ItemsView.ItemSizingStrategy == ItemSizingStrategy.MeasureAllItems
				&& ItemsView.IsGrouped
				&& (args.ScrollToPosition == ScrollToPosition.End || args.ScrollToPosition == ScrollToPosition.MakeVisible);
		}


		// Selectable
		public static void MapItemsSource(CollectionViewHandler2 handler, SelectableItemsView itemsView)
		{
			ItemsViewHandler2<ReorderableItemsView>.MapItemsSource(handler, itemsView);
			MapSelectedItem(handler, itemsView);
		}

		public static void MapSelectedItem(CollectionViewHandler2 handler, SelectableItemsView itemsView)
		{
			(handler.Controller as SelectableItemsViewController2<ReorderableItemsView>)?.UpdatePlatformSelection();
		}

		public static void MapSelectedItems(CollectionViewHandler2 handler, SelectableItemsView itemsView)
		{
			(handler.Controller as SelectableItemsViewController2<ReorderableItemsView>)?.UpdatePlatformSelection();
		}

		public static void MapSelectionMode(CollectionViewHandler2 handler, SelectableItemsView itemsView)
		{
			(handler.Controller as SelectableItemsViewController2<ReorderableItemsView>)?.UpdateSelectionMode();
		}


		// Structured
		protected override UICollectionViewLayout SelectLayout()
		{
			var headerFooterInfo = new LayoutHeaderFooterInfo();
			var groupInfo = new LayoutGroupingInfo();

			if (ItemsView is GroupableItemsView groupableItemsView && groupableItemsView.IsGrouped)
			{
				groupInfo.IsGrouped = groupableItemsView.IsGrouped;
				groupInfo.HasHeader = groupableItemsView.GroupHeaderTemplate is not null;
				groupInfo.HasFooter = groupableItemsView.GroupFooterTemplate is not null;
			}

			if (ItemsView is StructuredItemsView structuredItemsView)
			{
				headerFooterInfo.HeaderTemplate = structuredItemsView.HeaderTemplate;
				headerFooterInfo.FooterTemplate = structuredItemsView.FooterTemplate;
				if (structuredItemsView.Header is View headerView)
				{
					headerFooterInfo.HeaderView = headerView;
				}
				if (structuredItemsView.Footer is View footerView)
				{
					headerFooterInfo.FooterView = footerView;
				}
				headerFooterInfo.HasHeader = structuredItemsView.Header is not null || structuredItemsView.HeaderTemplate is not null;
				headerFooterInfo.HasFooter = structuredItemsView.Footer is not null || structuredItemsView.FooterTemplate is not null;
			}

			var itemSizingStrategy = ItemsView.ItemSizingStrategy;
			var itemsLayout = ItemsView.ItemsLayout;

			if (itemsLayout is GridItemsLayout gridItemsLayout)
			{
				return LayoutFactory2.CreateGrid(gridItemsLayout, groupInfo, headerFooterInfo);
			}

			if (itemsLayout is LinearItemsLayout listItemsLayout)
			{
				return LayoutFactory2.CreateList(listItemsLayout, groupInfo, headerFooterInfo);
			}

			// Fall back to vertical list
			var fallbackItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);
			// Manually setting the value to ensure the property changed event is properly wired..
			ItemsView.ItemsLayout = fallbackItemsLayout;
			return LayoutFactory2.CreateList(fallbackItemsLayout, groupInfo, headerFooterInfo);
		}

		public static void MapHeaderTemplate(CollectionViewHandler2 handler, StructuredItemsView itemsView)
		{
			handler.UpdateLayout();
			(handler.Controller as StructuredItemsViewController2<ReorderableItemsView>)?.UpdateHeaderView();
		}

		public static void MapFooterTemplate(CollectionViewHandler2 handler, StructuredItemsView itemsView)
		{
			handler.UpdateLayout();
			(handler.Controller as StructuredItemsViewController2<ReorderableItemsView>)?.UpdateFooterView();
		}

		public static void MapItemsLayout(CollectionViewHandler2 handler, StructuredItemsView itemsView)
		{
			handler.UpdateItemsLayoutSubscription(itemsView.ItemsLayout);
			handler.UpdateLayout();
		}

		public static void MapItemSizingStrategy(CollectionViewHandler2 handler, StructuredItemsView itemsView)
		{
			handler.UpdateLayout();
		}

		Dictionary<string, object> _layoutPropertyCache = new();
		IItemsLayout _subscribedItemsLayout;

		protected override void DisconnectHandler(UIView platformView)
		{
			base.DisconnectHandler(platformView);
			_layoutPropertyCache?.Clear();
			_layoutPropertyCache = null;
			UpdateItemsLayoutSubscription(null);
		}

		internal void UpdateItemsLayoutSubscription(IItemsLayout newLayout)
		{
			if (_subscribedItemsLayout == newLayout)
			{
				return;
			}

			if (_subscribedItemsLayout is not null)
			{
				_subscribedItemsLayout.PropertyChanged -= OnItemsLayoutPropertyChanged;
			}

			_subscribedItemsLayout = newLayout;

			if (_subscribedItemsLayout is not null)
			{
				// Reinitialize the cache if it was cleared by DisconnectHandler
				_layoutPropertyCache ??= new Dictionary<string, object>();
				_subscribedItemsLayout.PropertyChanged += OnItemsLayoutPropertyChanged;
			}
		}

		void OnItemsLayoutPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs args)
		{
			if (_subscribedItemsLayout == null)
			{
				return;
			}

			// Handle all layout-affecting property changes with caching
			if (args.PropertyName == nameof(ItemsLayout.SnapPointsAlignment) ||
				args.PropertyName == nameof(ItemsLayout.SnapPointsType) ||
				args.PropertyName == nameof(GridItemsLayout.VerticalItemSpacing) ||
				args.PropertyName == nameof(GridItemsLayout.HorizontalItemSpacing) ||
				args.PropertyName == nameof(GridItemsLayout.Span) ||
				args.PropertyName == nameof(LinearItemsLayout.ItemSpacing))
			{
				// Get the current value of the changed property
				object newValue = GetPropertyValue(_subscribedItemsLayout, args.PropertyName);

				// Check if value actually changed by comparing with cached value
				if (!_layoutPropertyCache.TryGetValue(args.PropertyName, out var cachedValue) ||
					!Equals(cachedValue, newValue))
				{
					// Update cache and trigger layout update
					_layoutPropertyCache[args.PropertyName] = newValue;
					UpdateLayout();
				}
			}
		}

		object GetPropertyValue(IItemsLayout itemsLayout, string propertyName)
		{
			return propertyName switch
			{
				nameof(GridItemsLayout.Span) when itemsLayout is GridItemsLayout grid => grid.Span,
				nameof(GridItemsLayout.HorizontalItemSpacing) when itemsLayout is GridItemsLayout grid => grid.HorizontalItemSpacing,
				nameof(GridItemsLayout.VerticalItemSpacing) when itemsLayout is GridItemsLayout grid => grid.VerticalItemSpacing,
				nameof(LinearItemsLayout.ItemSpacing) when itemsLayout is LinearItemsLayout linear => linear.ItemSpacing,
				nameof(ItemsLayout.SnapPointsAlignment) when itemsLayout is GridItemsLayout grid => grid.SnapPointsAlignment,
				nameof(ItemsLayout.SnapPointsAlignment) when itemsLayout is LinearItemsLayout linear => linear.SnapPointsAlignment,
				nameof(ItemsLayout.SnapPointsType) when itemsLayout is GridItemsLayout grid => grid.SnapPointsType,
				nameof(ItemsLayout.SnapPointsType) when itemsLayout is LinearItemsLayout linear => linear.SnapPointsType,
				_ => null
			};
		}
	}
}
