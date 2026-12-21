#nullable disable
using System;
using System.ComponentModel;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WASDKApp = Microsoft.UI.Xaml.Application;
using WBorder = Microsoft.UI.Xaml.Controls.Border;
using WListView = Microsoft.UI.Xaml.Controls.ListView;
using WScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode;
using WSetter = Microsoft.UI.Xaml.Setter;
using WStyle = Microsoft.UI.Xaml.Style;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public partial class StructuredItemsViewHandler<TItemsView> : ItemsViewHandler<TItemsView> where TItemsView : StructuredItemsView
	{
		View _currentHeader;
		View _currentFooter;
		WeakNotifyPropertyChangedProxy _layoutPropertyChangedProxy;
		PropertyChangedEventHandler _layoutPropertyChanged;
		ItemsLayoutOrientation _listViewOrientation;
		const string ListViewItemStyleKey = "DefaultListViewItemStyle";
		const string GridViewItemStyleKey = "DefaultGridViewItemStyle";
		static WStyle _listViewItemStyle;
		static WStyle _gridViewItemStyle;

		~StructuredItemsViewHandler() => _layoutPropertyChangedProxy?.Unsubscribe();

		protected override IItemsLayout Layout { get => ItemsView?.ItemsLayout; }

		protected override void ConnectHandler(ListViewBase platformView)
		{
			if (Layout is LinearItemsLayout linearLayout)
				_listViewOrientation = linearLayout.Orientation;

			base.ConnectHandler(platformView);
			UpdateItemsLayoutSubscription();
		}

		bool UpdateItemsLayoutSubscription()
		{
			var layout = Layout;
			if (_layoutPropertyChangedProxy is not null &&
				_layoutPropertyChangedProxy.TryGetSource(out var source) &&
				ReferenceEquals(source, layout))
			{
				return false;
			}

			if (layout is not null)
			{
				_layoutPropertyChanged ??= LayoutPropertyChanged;
				_layoutPropertyChangedProxy ??= new WeakNotifyPropertyChangedProxy();
				_layoutPropertyChangedProxy.Subscribe(layout, _layoutPropertyChanged);
			}
			else
			{
				_layoutPropertyChangedProxy?.Unsubscribe();
				_layoutPropertyChangedProxy = null;
			}

			return true;
		}

		protected override void DisconnectHandler(ListViewBase platformView)
		{
			base.DisconnectHandler(platformView);

			_layoutPropertyChangedProxy?.Unsubscribe();
			_layoutPropertyChangedProxy = null;
		}

		void LayoutPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (((IElementHandler)this).VirtualView is not TItemsView itemsView ||
				!ReferenceEquals(sender, itemsView.ItemsLayout))
			{
				return;
			}

			if (e.PropertyName == GridItemsLayout.SpanProperty.PropertyName)
				UpdateItemsLayoutSpan();
			else if (e.PropertyName == GridItemsLayout.HorizontalItemSpacingProperty.PropertyName || e.PropertyName == GridItemsLayout.VerticalItemSpacingProperty.PropertyName)
				UpdateItemsLayoutItemSpacing();
			else if (e.PropertyName == LinearItemsLayout.ItemSpacingProperty.PropertyName)
				UpdateItemsLayoutItemSpacing();
		}

		public static void MapHeaderTemplate(StructuredItemsViewHandler<TItemsView> handler, StructuredItemsView itemsView)
		{
			handler.UpdateHeader();
		}

		public static void MapFooterTemplate(StructuredItemsViewHandler<TItemsView> handler, StructuredItemsView itemsView)
		{
			handler.UpdateFooter();
		}

		public static void MapItemsLayout(StructuredItemsViewHandler<TItemsView> handler, StructuredItemsView itemsView)
		{
			handler.UpdateItemsLayout();
		}

		public static void MapItemSizingStrategy(StructuredItemsViewHandler<TItemsView> handler, StructuredItemsView itemsView)
		{
			if (handler.ListViewBase is FormsGridView gridView)
			{
				gridView.ItemSizingStrategy = itemsView.ItemSizingStrategy;
			}
		}

		protected override void UpdateItemsLayout()
		{
			if (RequiresNewListViewBase())
			{
				ReplaceListViewBase();
				return;
			}

			var layoutChanged = UpdateItemsLayoutSubscription();

			if (layoutChanged && ListViewBase is FormsGridView gridView && Layout is GridItemsLayout gridLayout)
			{
				ConfigureGridView(gridView, gridLayout);
			}

			base.UpdateItemsLayout();
		}

		// The native control type depends on the layout kind (and orientation for linear layouts), so it can't be updated in place.
		bool RequiresNewListViewBase() =>
			(ListViewBase, Layout) switch
			{
				(FormsGridView, LinearItemsLayout) => true,
				(FormsListView, GridItemsLayout) => true,
				(FormsListView, LinearItemsLayout linearLayout) => _listViewOrientation != linearLayout.Orientation,
				_ => false
			};

		void ReplaceListViewBase()
		{
			var oldListViewBase = PlatformView;

			OnDisconnectHandler(oldListViewBase);
			ReleaseScrollViewer();

			// Release content that is reassigned to the new control; a UIElement can have only one parent.
			oldListViewBase.ItemsSource = null;
			oldListViewBase.Header = null;
			oldListViewBase.Footer = null;
			(oldListViewBase as IEmptyView)?.SetEmptyView(null, null);
			_currentHeader?.DisconnectHandlers();
			_currentFooter?.DisconnectHandlers();

			var newListViewBase = CreatePlatformView();
			PlatformView = newListViewBase;
			OnConnectHandler(newListViewBase);

			if (ContainerView is WrapperView)
			{
				ReconnectContainer();
			}
			else
			{
				ReplaceInParent(oldListViewBase, newListViewBase);
			}

			// Capture the new control's native defaults before the replay applies explicit scrollbar overrides;
			// the cached defaults belong to the old control and the ItemsLayout mapping would recapture overridden values.
			var horizontalDefault = ScrollViewer.GetHorizontalScrollBarVisibility(newListViewBase);
			var verticalDefault = ScrollViewer.GetVerticalScrollBarVisibility(newListViewBase);
			ResetDefaultScrollBarVisibility();
			_mapper.UpdateProperties(this, VirtualView);
			SetDefaultScrollBarVisibility(horizontalDefault, verticalDefault);
		}

		static void ReplaceInParent(FrameworkElement oldView, FrameworkElement newView)
		{
			switch (oldView.Parent)
			{
				// Use the owner's Content setter so it tracks the new view and keeps it inside its clip host.
				case ContentPanel contentPanel when ReferenceEquals(contentPanel.Content, oldView):
					contentPanel.Content = newView;
					break;
				case ContentPanelClipHost clipHost when ReferenceEquals(clipHost.Owner.Content, oldView):
					clipHost.Owner.Content = newView;
					break;
				case Panel panel:
#pragma warning disable RS0030 // Do not use banned APIs; Panel.Children is banned for performance reasons. MauiPanel might not be used everywhere though.
					var children = panel is MauiPanel mauiPanel ? mauiPanel.CachedChildren : panel.Children;
#pragma warning restore RS0030 // Do not use banned APIs
					var index = children.IndexOf(oldView);
					if (index >= 0)
					{
						children[index] = newView;
					}
					break;
				case ContentControl contentControl:
					contentControl.Content = newView;
					break;
				case WBorder border:
					border.Child = newView;
					break;
			}
		}

		protected override ListViewBase SelectListViewBase()
		{
			_listViewItemStyle = GetDefaultStyle(ListViewItemStyleKey);
			_gridViewItemStyle = GetDefaultStyle(GridViewItemStyleKey);

			switch (VirtualView.ItemsLayout)
			{
				case GridItemsLayout gridItemsLayout:
					return CreateGridView(gridItemsLayout, VirtualView.ItemSizingStrategy);
				case LinearItemsLayout listItemsLayout when listItemsLayout.Orientation == ItemsLayoutOrientation.Vertical:
					return CreateVerticalListView(listItemsLayout);
				case LinearItemsLayout listItemsLayout when listItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal:
					return CreateHorizontalListView(listItemsLayout);
			}

			throw new NotImplementedException("The layout is not implemented");
		}

		protected virtual void UpdateHeader()
		{
			if (ListViewBase == null)
			{				return;
			}

			var header = ItemsView.Header;
			var headerTemplate = ItemsView.HeaderTemplate;

			// Header and HeaderTemplate both map here, so the same view comes through again. Taking it out
			// of the logical tree and back would set its inherited BindingContext to null in between.
			if (_currentHeader != null && (headerTemplate != null || !ReferenceEquals(_currentHeader, header)))
			{
				Element.RemoveLogicalChild(_currentHeader);
				_currentHeader.Cleanup();
				_currentHeader = null;
			}

			if (headerTemplate != null)
			{
				ListViewBase.HeaderTemplate = ItemsViewTemplate;
				ListViewBase.Header = new ItemTemplateContext(headerTemplate, header ?? headerTemplate, Element,
					mauiContext: MauiContext, isHeaderOrFooter: true);
				return;
			}

			switch (header)
			{
				case null:
					ListViewBase.Header = null;
					break;

				case string text:
					ListViewBase.HeaderTemplate = null;
					ListViewBase.Header = new TextBlock { Text = text };
					break;

				case View view:
					ListViewBase.HeaderTemplate = ViewTemplate;
					if (_currentHeader is null)
					{
						_currentHeader = view;
						Element.AddLogicalChild(_currentHeader);
					}
					ListViewBase.Header = view;
					break;

				default:
					ListViewBase.HeaderTemplate = null;
					ListViewBase.Header = null;
					break;
			}
		}

		protected virtual void UpdateFooter()
		{
			if (ListViewBase == null)
			{
				return;
			}

			var footer = ItemsView.Footer;
			var footerTemplate = ItemsView.FooterTemplate;

			// the same as for the header: keep a view that comes through again in the logical tree
			if (_currentFooter != null && (footerTemplate != null || !ReferenceEquals(_currentFooter, footer)))
			{
				Element.RemoveLogicalChild(_currentFooter);
				_currentFooter.Cleanup();
				_currentFooter = null;
			}

			if (footerTemplate != null)
			{
				ListViewBase.FooterTemplate = ItemsViewTemplate;
				ListViewBase.Footer = new ItemTemplateContext(footerTemplate, footer ?? footerTemplate, Element,
					mauiContext: MauiContext, isHeaderOrFooter: true);
				return;
			}

			switch (footer)
			{
				case null:
					ListViewBase.Footer = null;
					break;

				case string text:
					ListViewBase.FooterTemplate = null;
					ListViewBase.Footer = new TextBlock { Text = text };
					break;

				case View view:
					ListViewBase.FooterTemplate = ViewTemplate;
					if (_currentFooter is null)
					{
						_currentFooter = view;
						Element.AddLogicalChild(_currentFooter);
					}
					ListViewBase.Footer = view;
					break;

				default:
					ListViewBase.FooterTemplate = null;
					ListViewBase.Footer = null;
					break;
			}
		}

		static ListViewBase CreateGridView(GridItemsLayout gridItemsLayout, ItemSizingStrategy itemSizingStrategy)
		{
			var gridView = new FormsGridView { ItemSizingStrategy = itemSizingStrategy };
			ConfigureGridView(gridView, gridItemsLayout, isInitialLayout: true);
			return gridView;
		}

		static void ConfigureGridView(FormsGridView gridView, GridItemsLayout gridItemsLayout, bool isInitialLayout = false)
		{
			var orientation = gridItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal
				? Orientation.Horizontal
				: Orientation.Vertical;

			var orientationChanged = gridView.Orientation != orientation;
			if (isInitialLayout || orientationChanged)
			{
				gridView.Orientation = orientation;

				if (orientation == Orientation.Horizontal)
				{
					ScrollViewer.SetVerticalScrollMode(gridView, WScrollMode.Disabled);
					ScrollViewer.SetHorizontalScrollMode(gridView, WScrollMode.Enabled);
				}
				else
				{
					gridView.ClearValue(ScrollViewer.VerticalScrollModeProperty);
					gridView.ClearValue(ScrollViewer.HorizontalScrollModeProperty);
					gridView.ClearValue(ScrollViewer.HorizontalScrollBarVisibilityProperty);
				}
			}

			gridView.Span = gridItemsLayout.Span;
			gridView.ItemContainerStyle = GetItemContainerStyle(gridItemsLayout);
		}

		static ListViewBase CreateVerticalListView(LinearItemsLayout listItemsLayout)
		{
			return new FormsListView()
			{
				ItemContainerStyle = GetVerticalItemContainerStyle(listItemsLayout)
			};
		}

		static ListViewBase CreateHorizontalListView(LinearItemsLayout listItemsLayout)
		{
			var horizontalListView = new FormsListView()
			{
				ItemsPanel = (ItemsPanelTemplate)WASDKApp.Current.Resources["HorizontalListItemsPanel"],
				ItemContainerStyle = GetHorizontalItemContainerStyle(listItemsLayout)
			};
			ScrollViewer.SetVerticalScrollBarVisibility(horizontalListView, Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Hidden);
			ScrollViewer.SetVerticalScrollMode(horizontalListView, WScrollMode.Disabled);
			ScrollViewer.SetHorizontalScrollMode(horizontalListView, WScrollMode.Auto);
			ScrollViewer.SetHorizontalScrollBarVisibility(horizontalListView, Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Auto);

			return horizontalListView;
		}

		static WStyle GetItemContainerStyle(GridItemsLayout layout)
		{
			var h = (layout?.HorizontalItemSpacing ?? 0) / 2;
			var v = (layout?.VerticalItemSpacing ?? 0) / 2;
			var margin = WinUIHelpers.CreateThickness(h, v, h, v);

			var style = new WStyle(typeof(GridViewItem));

			if (_gridViewItemStyle is not null)
			{
				style.BasedOn = _gridViewItemStyle;
			}

			if (layout.Orientation == ItemsLayoutOrientation.Vertical)
			{
				style.Setters.Add(new WSetter(FrameworkElement.MinHeightProperty, 0d));
			}
			else
			{
				style.Setters.Add(new WSetter(FrameworkElement.MinWidthProperty, 0d));
			}

			style.Setters.Add(new WSetter(FrameworkElement.MarginProperty, margin));
			style.Setters.Add(new WSetter(Control.PaddingProperty, WinUIHelpers.CreateThickness(0)));
			style.Setters.Add(new WSetter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
			style.Setters.Add(new WSetter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Stretch));

			return style;
		}

		static WStyle GetDefaultStyle(string resourceKey)
		{
			return Microsoft.UI.Xaml.Application.Current.Resources[resourceKey] as WStyle;
		}

		static WStyle GetVerticalItemContainerStyle(LinearItemsLayout layout)
		{
			var v = (layout?.ItemSpacing ?? 0) / 2;
			var margin = WinUIHelpers.CreateThickness(0, v, 0, v);

			var style = new WStyle(typeof(ListViewItem));

			if (_listViewItemStyle is not null)
			{
				style.BasedOn = _listViewItemStyle;
			}

			style.Setters.Add(new WSetter(FrameworkElement.MinHeightProperty, 0));
			style.Setters.Add(new WSetter(FrameworkElement.MarginProperty, margin));
			style.Setters.Add(new WSetter(Control.PaddingProperty, WinUIHelpers.CreateThickness(0)));
			style.Setters.Add(new WSetter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));

			return style;
		}

		static WStyle GetHorizontalItemContainerStyle(LinearItemsLayout layout)
		{
			var h = (layout?.ItemSpacing ?? 0) / 2;
			var padding = WinUIHelpers.CreateThickness(h, 0, h, 0);

			var style = new WStyle(typeof(ListViewItem));

			if (_listViewItemStyle is not null)
			{
				style.BasedOn = _listViewItemStyle;
			}

			style.Setters.Add(new WSetter(FrameworkElement.MinWidthProperty, 0));
			style.Setters.Add(new WSetter(Control.PaddingProperty, padding));
			style.Setters.Add(new WSetter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Stretch));

			return style;
		}

		void UpdateItemsLayoutSpan()
		{
			if (ListViewBase is FormsGridView formsGridView)
			{
				formsGridView.Span = ((GridItemsLayout)Layout).Span;
			}
		}

		void UpdateItemsLayoutItemSpacing()
		{
			if (ListViewBase is FormsGridView formsGridView && Layout is GridItemsLayout gridLayout)
			{
				formsGridView.ItemContainerStyle = GetItemContainerStyle(gridLayout);
			}

			if (Layout is LinearItemsLayout linearItemsLayout)
			{
				switch (ListViewBase)
				{
					case FormsListView formsListView:
						// Set the ItemContainerStyle based on the orientation
						formsListView.ItemContainerStyle = (linearItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal)
							? GetHorizontalItemContainerStyle(linearItemsLayout)
							: GetVerticalItemContainerStyle(linearItemsLayout);
						break;
					case WListView listView:
						listView.ItemContainerStyle = GetHorizontalItemContainerStyle(linearItemsLayout);
						break;
				}
			}
		}
	}
}