#nullable disable
using System;
using System.Collections.Specialized;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using UWPApp = Microsoft.UI.Xaml.Application;
using UWPControls = Microsoft.UI.Xaml.Controls;
using WScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.Controls.Platform
{
	internal partial class FormsGridView : GridView, IEmptyView
	{
		internal const string MeasureAllHorizontalGridItemsSwitch = "Microsoft.Maui.Controls.Windows.LegacyCollectionView.MeasureAllHorizontalGridItems";

		internal bool MeasuresAllHorizontalGridItems { get; } =
			AppContext.TryGetSwitch(MeasureAllHorizontalGridItemsSwitch, out var enabled) && enabled;
		internal bool UsesLegacyGroupFooterBehavior { get; } = GroupFooterItemTemplateContext.UseLegacyBehavior;
		int _span;
		ItemsWrapGrid _wrapGrid;
		ContentControl _emptyViewContentControl;
		ScrollViewer _scrollViewer;
		readonly FormsListView.EmptyViewLayout _emptyViewLayout = new();
		Orientation _orientation;
		ItemSizingStrategy _itemSizingStrategy;
		bool _updatingItemSize;
		bool _itemWidthRecalculationQueued;
		double _measuredItemWidth;
		bool _horizontalOffsetAdjustmentQueued;
		(int Column, double ItemWidth, double Offset, double ExpectedOffset)? _horizontalAnchor;
		DispatcherQueueHandler _applyHorizontalOffsetAdjustment;

		internal bool UsesMeasuredItemWidth =>
			MeasuresAllHorizontalGridItems && _orientation == Orientation.Horizontal &&
			ItemSizingStrategy == ItemSizingStrategy.MeasureAllItems;

		public FormsGridView()
		{
			// Using the full style for this control, because for some reason on 16299 we can't set the ControlTemplate
			// (it just fails silently saying it can't find the resource key)
			DefaultStyleKey = typeof(FormsGridView);

			RegisterPropertyChangedCallback(ItemsPanelProperty, ItemsPanelChanged);
			ChoosingItemContainer += OnChoosingItemContainer;

			if (MeasuresAllHorizontalGridItems)
			{
				RegisterPropertyChangedCallback(ItemsSourceProperty, ResetMeasuredItemWidth);
				RegisterPropertyChangedCallback(ItemTemplateProperty, ResetMeasuredItemWidth);
				RegisterPropertyChangedCallback(ItemContainerStyleProperty, ResetMeasuredItemWidth);
				ContainerContentChanging += OnContainerContentChanging;
			}
		}

		public ItemSizingStrategy ItemSizingStrategy
		{
			get => _itemSizingStrategy;
			set
			{
				if (_itemSizingStrategy == value)
				{
					return;
				}

				if (UsesMeasuredItemWidth)
				{
					ResetMeasuredItemWidth();
				}

				_itemSizingStrategy = value;
				UpdateItemSize();
			}
		}

		public int Span
		{
			get => _span;
			set
			{
				if (_span != value && UsesMeasuredItemWidth)
				{
					ResetMeasuredItemWidth();
				}
				_span = value;
				if (_wrapGrid != null)
				{
					UpdateItemSize();
				}
			}
		}

		public static readonly DependencyProperty EmptyViewVisibilityProperty =
			DependencyProperty.Register(nameof(EmptyViewVisibility), typeof(Visibility),
				typeof(FormsGridView), new PropertyMetadata(WVisibility.Collapsed, EmptyViewVisibilityChanged));

		static void EmptyViewVisibilityChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			if (d is FormsGridView gridView)
			{
				// Update this manually; normally we'd just bind this, but TemplateBinding doesn't seem to work
				// for WASDK right now.
				gridView.UpdateEmptyViewVisibility((WVisibility)e.NewValue);
			}
		}

		public WVisibility EmptyViewVisibility
		{
			get { return (WVisibility)GetValue(EmptyViewVisibilityProperty); }
			set { SetValue(EmptyViewVisibilityProperty, value); }
		}

		public Orientation Orientation
		{
			get => _orientation;
			set
			{
				if (_orientation != value && UsesMeasuredItemWidth)
				{
					ResetMeasuredItemWidth();
				}
				_orientation = value;
				if (_orientation == Orientation.Horizontal)
				{
					ItemsPanel = (ItemsPanelTemplate)UWPApp.Current.Resources["HorizontalGridItemsPanel"];
					ScrollViewer.SetHorizontalScrollMode(this, WScrollMode.Auto);
					ScrollViewer.SetHorizontalScrollBarVisibility(this, UWPControls.ScrollBarVisibility.Auto);
				}
				else
				{
					ItemsPanel = (ItemsPanelTemplate)UWPApp.Current.Resources["VerticalGridItemsPanel"];
				}
			}
		}

		void FindItemsWrapGrid(bool updateItemSize = false)
		{
			var wrapGrid = this.GetFirstDescendant<ItemsWrapGrid>();
			var wrapGridChanged = !ReferenceEquals(_wrapGrid, wrapGrid);
			if (wrapGridChanged)
			{
				if (_wrapGrid is not null)
				{
					_wrapGrid.SizeChanged -= WrapGridSizeChanged;
				}

				_wrapGrid = wrapGrid;
				_measuredItemWidth = 0;
				_horizontalAnchor = null;
				if (_wrapGrid is not null)
				{
					_wrapGrid.SizeChanged += WrapGridSizeChanged;
				}
			}

			if (_wrapGrid == null)
			{
				return;
			}

			if (wrapGridChanged || updateItemSize || !UsesMeasuredItemWidth)
			{
				UpdateItemSize();
			}
		}

		void OnChoosingItemContainer(ListViewBase sender, ChoosingItemContainerEventArgs args)
		{
			FindItemsWrapGrid();
		}

		void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
		{
			if (args.InRecycleQueue || !UsesMeasuredItemWidth)
			{
				return;
			}

			if (args.Phase == 0)
			{
				args.RegisterUpdateCallback(1, OnContainerContentChanging);
			}
			else
			{
				FindItemsWrapGrid();
				if (args.ItemContainer is FrameworkElement container)
				{
					MeasureItemWidth(container);
				}
			}
		}

		internal void OnItemsChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			if (!UsesMeasuredItemWidth ||
				e.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Move)
			{
				return;
			}

			if (_itemWidthRecalculationQueued)
			{
				return;
			}

			_itemWidthRecalculationQueued = true;
			if (!DispatcherQueue.TryEnqueue(() =>
			{
				_itemWidthRecalculationQueued = false;
				if (UsesMeasuredItemWidth)
				{
					ResetMeasuredItemWidth();
					UpdateItemSize();
				}
			}))
			{
				_itemWidthRecalculationQueued = false;
			}
		}

		void ResetMeasuredItemWidth(DependencyObject sender, DependencyProperty property)
		{
			if (!UsesMeasuredItemWidth)
			{
				return;
			}

			ResetMeasuredItemWidth();
			if (property == ItemContainerStyleProperty)
			{
				UpdateItemSize();
			}
		}

		void ResetMeasuredItemWidth()
		{
			_measuredItemWidth = 0;
			_horizontalAnchor = null;
			_wrapGrid?.ClearValue(ItemsWrapGrid.ItemWidthProperty);
		}

		void WrapGridSizeChanged(object sender, SizeChangedEventArgs e)
		{
			UpdateItemSize(remeasureItems: false);
		}

		void ScrollViewerSizeChanged(object sender, SizeChangedEventArgs e)
		{
			if (UsesMeasuredItemWidth)
			{
				UpdateItemSize(remeasureItems: false);
			}
		}

		void ScrollViewerViewChanging(object sender, ScrollViewerViewChangingEventArgs e)
		{
			// A native scroll can have a new target before HorizontalOffset is updated.
			if (sender is ScrollViewer scrollViewer && scrollViewer == _scrollViewer && _horizontalAnchor is { } anchor &&
				Math.Abs(e.NextView.HorizontalOffset - anchor.ExpectedOffset) >= 1)
			{
				_horizontalAnchor = null;
			}
		}

		internal void RemeasureRealizedItemWidth(GridViewItem container)
		{
			if (UsesMeasuredItemWidth && IsLoaded && IndexFromContainer(container) >= 0)
			{
				container.InvalidateMeasure();
				MeasureItemWidth(container);
			}
		}

		void MeasureItemWidth(FrameworkElement container)
		{
			if (_wrapGrid is null || _updatingItemSize)
			{
				return;
			}

			var constraint = new global::Windows.Foundation.Size(double.PositiveInfinity, _wrapGrid.ItemHeight);
			container.Measure(constraint);
			var measuredWidth = Math.Max(_measuredItemWidth, container.DesiredSize.Width);
			if (measuredWidth <= _measuredItemWidth)
			{
				return;
			}

			_measuredItemWidth = measuredWidth;
			if (_wrapGrid.ItemWidth != measuredWidth)
			{
				var previousOffset = _scrollViewer?.HorizontalOffset ?? 0;
				if (_horizontalAnchor is { } pendingAnchor && Math.Abs(previousOffset - pendingAnchor.ExpectedOffset) >= 1)
				{
					_horizontalAnchor = null;
				}

				if (_horizontalAnchor is null && !_horizontalOffsetAdjustmentQueued)
				{
					var column = GetFirstVisibleColumn();
					if (column > 0)
					{
						_horizontalAnchor = (column, _wrapGrid.ItemWidth, previousOffset, previousOffset);
					}
				}

				_wrapGrid.ItemWidth = measuredWidth;
				if (_horizontalAnchor is { } anchor)
				{
					anchor.ExpectedOffset = _scrollViewer.HorizontalOffset;
					_horizontalAnchor = anchor;
					QueueHorizontalOffsetAdjustment();
				}
			}
		}

		int GetFirstVisibleColumn()
		{
			if (_scrollViewer is null || _scrollViewer.ViewportWidth <= 0 ||
				!double.IsFinite(_wrapGrid.ItemWidth) || _wrapGrid.ItemWidth <= 0)
			{
				return 0;
			}

			var gridOriginX = _wrapGrid.TransformToVisual(_scrollViewer)
				.TransformPoint(new global::Windows.Foundation.Point()).X;
			return Math.Max(0, (int)Math.Floor(-gridOriginX / _wrapGrid.ItemWidth));
		}

		void QueueHorizontalOffsetAdjustment()
		{
			if (_horizontalOffsetAdjustmentQueued)
			{
				return;
			}

			_horizontalOffsetAdjustmentQueued = true;
			if (!DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, _applyHorizontalOffsetAdjustment ??= ApplyHorizontalOffsetAdjustment))
			{
				ApplyHorizontalOffsetAdjustment();
			}
		}

		void ApplyHorizontalOffsetAdjustment()
		{
			var scrollViewer = _scrollViewer;
			if (_horizontalAnchor is { } anchor && scrollViewer is not null &&
				Math.Abs(scrollViewer.HorizontalOffset - anchor.ExpectedOffset) < 1)
			{
				scrollViewer.UpdateLayout();
				if (scrollViewer == _scrollViewer && _horizontalAnchor is { } finalAnchor &&
					Math.Abs(scrollViewer.HorizontalOffset - finalAnchor.ExpectedOffset) < 1 &&
					_wrapGrid.ItemWidth > finalAnchor.ItemWidth)
				{
					var offset = Math.Clamp(finalAnchor.Offset + finalAnchor.Column * (_wrapGrid.ItemWidth - finalAnchor.ItemWidth),
						0, scrollViewer.ScrollableWidth);
					scrollViewer.ChangeView(offset, null, null, true);
				}
			}

			_horizontalAnchor = null;
			_horizontalOffsetAdjustmentQueued = false;
		}

		void UpdateItemSize(bool remeasureItems = true)
		{
			if (_wrapGrid is null || _updatingItemSize)
			{
				return;
			}

			_updatingItemSize = true;
			try
			{
				// Avoid the ItemWrapGrid grow beyond what this grid view is configured to
				_wrapGrid.MaximumRowsOrColumns = Span;

				if (_orientation == Orientation.Horizontal)
				{
					var availableHeight = UsesMeasuredItemWidth && _scrollViewer is { ViewportHeight: > 0 }
						? _scrollViewer.ViewportHeight
						: _wrapGrid.ActualHeight;
					var itemHeight = Math.Floor(availableHeight / Span);
					var itemHeightChanged = _wrapGrid.ItemHeight != itemHeight;
					if (itemHeightChanged)
					{
						_wrapGrid.ItemHeight = itemHeight;
					}

					if (UsesMeasuredItemWidth)
					{
						// WinUI otherwise derives the horizontal item width from the first realized item.
						if (itemHeightChanged)
						{
							ResetMeasuredItemWidth();
						}

						var measuredWidth = itemHeightChanged ? 0 : _measuredItemWidth;
						if (remeasureItems || itemHeightChanged)
						{
							var constraint = new global::Windows.Foundation.Size(double.PositiveInfinity, itemHeight);
							var childCount = VisualTreeHelper.GetChildrenCount(_wrapGrid);
							for (var i = 0; i < childCount; i++)
							{
								if (VisualTreeHelper.GetChild(_wrapGrid, i) is GridViewItem container && IndexFromContainer(container) >= 0)
								{
									container.Measure(constraint);
									measuredWidth = Math.Max(measuredWidth, container.DesiredSize.Width);
								}
							}
						}

						if (measuredWidth > 0 && _wrapGrid.ItemWidth != measuredWidth)
						{
							_wrapGrid.ItemWidth = measuredWidth;
						}
						else if (measuredWidth <= 0)
						{
							_wrapGrid.ClearValue(ItemsWrapGrid.ItemWidthProperty);
						}
						_measuredItemWidth = measuredWidth;
					}
				}
				else if (Span > 1)
				{
					_wrapGrid.ItemWidth = Math.Floor(_wrapGrid.ActualWidth / Span);
				}
				else
				{
					_wrapGrid.ClearValue(ItemsWrapGrid.ItemWidthProperty);
				}
			}
			finally
			{
				_updatingItemSize = false;
			}
		}

		void ItemsPanelChanged(DependencyObject sender, DependencyProperty dp)
		{
			FindItemsWrapGrid(updateItemSize: true);
		}

		public void SetEmptyView(FrameworkElement emptyView, View formsEmptyView)
		{
			_emptyViewLayout.SetContent(emptyView, formsEmptyView);

			if (_emptyViewContentControl != null)
			{
				_emptyViewContentControl.Content = _emptyViewLayout;
				UpdateEmptyViewVisibility(EmptyViewVisibility);
			}
		}

		protected override void OnApplyTemplate()
		{
			base.OnApplyTemplate();

			if (_emptyViewContentControl is not null)
			{
				_emptyViewContentControl.Content = null;
			}

			_emptyViewContentControl = GetTemplateChild("EmptyViewContentControl") as ContentControl;

			var scrollViewer = GetTemplateChild("ScrollViewer") as ScrollViewer;
			if (_scrollViewer != scrollViewer)
			{
				_horizontalAnchor = null;
				if (MeasuresAllHorizontalGridItems && _scrollViewer is not null)
				{
					_scrollViewer.SizeChanged -= ScrollViewerSizeChanged;
					_scrollViewer.ViewChanging -= ScrollViewerViewChanging;
				}

				_scrollViewer = scrollViewer;
				if (MeasuresAllHorizontalGridItems && _scrollViewer is not null)
				{
					_scrollViewer.SizeChanged += ScrollViewerSizeChanged;
					_scrollViewer.ViewChanging += ScrollViewerViewChanging;
				}
			}

			if (_emptyViewLayout.HasContent && _emptyViewContentControl != null)
			{
				_emptyViewContentControl.Content = _emptyViewLayout;
				UpdateEmptyViewVisibility(EmptyViewVisibility);
			}
		}

		protected override global::Windows.Foundation.Size ArrangeOverride(global::Windows.Foundation.Size finalSize)
		{
			FormsListView.UpdateEmptyViewInset(this, _scrollViewer, _emptyViewContentControl, _emptyViewLayout);

			return base.ArrangeOverride(finalSize);
		}

		protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
		{
			base.PrepareContainerForItemOverride(element, item);
			if (UsesLegacyGroupFooterBehavior)
				GroupFooterItemTemplateContext.UpdateContainerHitTesting(element, item, prepare: true);
		}

		protected override void ClearContainerForItemOverride(DependencyObject element, object item)
		{
			if (UsesLegacyGroupFooterBehavior)
				GroupFooterItemTemplateContext.UpdateContainerHitTesting(element, item, prepare: false);
			base.ClearContainerForItemOverride(element, item);
		}

		void UpdateEmptyViewVisibility(WVisibility visibility)
		{
			if (_emptyViewContentControl is null)
			{
				return;
			}

			// Adjust the ScrollViewer's hit test visibility if it exists
			if (_scrollViewer is not null)
			{
				// When the empty view is visible, disable hit testing for the ScrollViewer.
				// This ensures that interactions are directed to the empty view instead of the ScrollViewer.
				// In the template, the empty view is placed below the ScrollViewer in the visual tree.
				_scrollViewer.IsHitTestVisible = visibility != WVisibility.Visible;
			}

			_emptyViewContentControl.Visibility = visibility;
		}
	}
}
