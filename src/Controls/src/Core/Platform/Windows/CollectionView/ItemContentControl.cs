#nullable disable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WSize = Windows.Foundation.Size;
using WThickness = Microsoft.UI.Xaml.Thickness;

namespace Microsoft.Maui.Controls.Platform
{
	public partial class ItemContentControl : ContentControl
	{
		static readonly ConditionalWeakTable<ListViewBase, StrongBox<WSize>> EstimatedItemSizes = new();

		VisualElement _visualElement;
		IViewHandler _handler;
		DataTemplate _currentTemplate;
		bool _isMeasureInvalidationPending;
		// Cached so that realizing and recycling items doesn't allocate a delegate per subscription.
		EventHandler _measureInvalidatedHandler;
		System.ComponentModel.PropertyChangedEventHandler _propertyChangedHandler;

		public ItemContentControl()
		{
			DefaultStyleKey = typeof(ItemContentControl);
			IsTabStop = false;
			DataContextChanged += OnDataContextChanged;
		}

		internal bool IsHeaderOrFooter => DataContext is ItemTemplateContext { IsHeaderOrFooter: true };

		internal bool IsSelectionExcluded(bool useLegacyGroupFooterBehavior) =>
			IsSelectionExcluded(DataContext as ItemTemplateContext, useLegacyGroupFooterBehavior);

		static bool IsSelectionExcluded(ItemTemplateContext context, bool useLegacyGroupFooterBehavior) =>
			context is { IsHeaderOrFooter: true } || (!useLegacyGroupFooterBehavior && context is GroupFooterItemTemplateContext);

		void OnDataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
		{
			var previousContext = _templateContext;
			var context = args.NewValue as ItemTemplateContext;
			_templateContext = context;

			var previousContainer = previousContext?.Container;
			if (context is null)
			{
				if (previousContext is not null)
				{
					Realize(FormsDataContext, FormsDataTemplate, FormsContainer, MauiContext, previousContainer as ItemsView);
				}

				return;
			}

			var container = context.Container;
			if (previousContext is null ||
				!ReferenceEquals(previousContext.Item, context.Item) ||
				!ReferenceEquals(previousContext.FormsDataTemplate, context.FormsDataTemplate) ||
				!ReferenceEquals(previousContainer, container) ||
				!ReferenceEquals(previousContext.MauiContext, context.MauiContext) ||
				previousContext.IsHeaderOrFooter != context.IsHeaderOrFooter ||
				(container is CollectionView && IsRegularItem(previousContext) != IsRegularItem(context)))
			{
				Realize(context.Item, context.FormsDataTemplate, container, context.MauiContext,
					previousContainer as ItemsView, context);
			}

			if (context is not { RefreshBindingsAfterReset: true, Item: { } resetItem })
			{
				return;
			}

			context.RefreshBindingsAfterReset = false;
			if (_visualElement is not { } element ||
				!ReferenceEquals(context, _templateContext) ||
				container is null || context.FormsDataTemplate is null || context.MauiContext is null ||
				!ReferenceEquals(resetItem, element.BindingContext))
			{
				return;
			}

			RefreshItemBindings(element, resetItem);
		}

		static void RefreshItemBindings(Element element, object item)
		{
			if (!ReferenceEquals(element.BindingContext, item))
			{
				return;
			}

			List<BindableProperty> properties = null;
			using (var values = element.GetLocalValueEnumerator())
			{
				while (values.MoveNext())
				{
					var property = values.Current.Property;
					if (element.GetContext(property)?.Bindings.GetValue() is not null)
					{
						(properties ??= new()).Add(property);
					}
				}
			}

			// Applying a binding can change the element's property store.
			if (properties is not null)
			{
				foreach (var property in properties)
				{
					element.RefreshBindingFromContext(property);
				}
			}

			var children = element.LogicalChildrenInternal;
			for (int i = 0; i < children.Count; i++)
			{
				RefreshItemBindings(children[i], item);
			}

			// Label propagates its context to FormattedText outside the logical children.
			if (element is Label { FormattedText: { } formattedText })
			{
				RefreshItemBindings(formattedText, item);
			}
		}

		internal object ItemDataContext => DataContext is ItemTemplateContext context ? context.Item : FormsDataContext;

		static bool IsRegularItem(ItemTemplateContext context) =>
			context is { IsHeaderOrFooter: false } and not GroupHeaderItemTemplateContext and not GroupFooterItemTemplateContext;

		public static readonly DependencyProperty MauiContextProperty = DependencyProperty.Register(
			nameof(MauiContext), typeof(IMauiContext), typeof(ItemContentControl),
			new PropertyMetadata(default(IMauiContext), MauiContextChanged));

		static void MauiContextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			if (e.NewValue == null)
			{
				return;
			}

			var itemContentControl = (ItemContentControl)d;
			itemContentControl.RealizeFromExplicitProperties();
		}

		public IMauiContext MauiContext
		{
			get => (IMauiContext)GetValue(MauiContextProperty);
			set => SetValue(MauiContextProperty, value);
		}

		public static readonly DependencyProperty FormsDataTemplateProperty = DependencyProperty.Register(
			nameof(FormsDataTemplate), typeof(DataTemplate), typeof(ItemContentControl),
			new PropertyMetadata(default(DataTemplate), FormsDataTemplateChanged));

		static void FormsDataTemplateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			if (e.NewValue == null)
			{
				return;
			}

			var itemContentControl = (ItemContentControl)d;
			itemContentControl.RealizeFromExplicitProperties();
		}

		public DataTemplate FormsDataTemplate
		{
			get => (DataTemplate)GetValue(FormsDataTemplateProperty);
			set => SetValue(FormsDataTemplateProperty, value);
		}

		public static readonly DependencyProperty FormsDataContextProperty = DependencyProperty.Register(
			nameof(FormsDataContext), typeof(object), typeof(ItemContentControl),
			new PropertyMetadata(default(object), FormsDataContextChanged));

		static void FormsDataContextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			var formsContentControl = (ItemContentControl)d;
			formsContentControl.RealizeFromExplicitProperties();
		}

		public object FormsDataContext
		{
			get => GetValue(FormsDataContextProperty);
			set => SetValue(FormsDataContextProperty, value);
		}

		public static readonly DependencyProperty FormsContainerProperty = DependencyProperty.Register(
			nameof(FormsContainer), typeof(BindableObject), typeof(ItemContentControl),
			new PropertyMetadata(default(BindableObject), FormsContainerChanged));

		static void FormsContainerChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			var formsContentControl = (ItemContentControl)d;
			formsContentControl.RealizeFromExplicitProperties();
		}

		public BindableObject FormsContainer
		{
			get => (BindableObject)GetValue(FormsContainerProperty);
			set => SetValue(FormsContainerProperty, value);
		}

		public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register(
			nameof(ItemHeight), typeof(double), typeof(ItemContentControl),
			new PropertyMetadata(default(double), OnItemDimensionChanged));

		public double ItemHeight
		{
			get => (double)GetValue(ItemHeightProperty);
			set => SetValue(ItemHeightProperty, value);
		}

		public static readonly DependencyProperty ItemWidthProperty = DependencyProperty.Register(
			nameof(ItemWidth), typeof(double), typeof(ItemContentControl),
			new PropertyMetadata(default(double), OnItemDimensionChanged));

		public double ItemWidth
		{
			get => (double)GetValue(ItemWidthProperty);
			set => SetValue(ItemWidthProperty, value);
		}

		static void OnItemDimensionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			if (Equals(e.OldValue, e.NewValue))
			{
				return;
			}

			((ItemContentControl)d).InvalidateItemDimensionMeasure();
		}

		public static readonly DependencyProperty ItemSpacingProperty = DependencyProperty.Register(
			nameof(ItemSpacing), typeof(Thickness), typeof(ItemContentControl),
			new PropertyMetadata(default(Thickness)));

		public Thickness ItemSpacing
		{
			get => (Thickness)GetValue(ItemSpacingProperty);
			set => SetValue(ItemSpacingProperty, value);
		}

		protected override void OnContentChanged(object oldContent, object newContent)
		{
			base.OnContentChanged(oldContent, newContent);

			if (oldContent != null && _visualElement != null)
			{
				_visualElement.MeasureInvalidated -= _measureInvalidatedHandler ??= OnViewMeasureInvalidated;
				_visualElement.PropertyChanged -= _propertyChangedHandler ??= OnViewPropertyChanged;
			}

			if (newContent != null && _visualElement != null)
			{
				_visualElement.MeasureInvalidated += _measureInvalidatedHandler ??= OnViewMeasureInvalidated;
				_visualElement.PropertyChanged += _propertyChangedHandler ??= OnViewPropertyChanged;
				UpdateSemanticProperties(_visualElement);
			}
		}

		void RealizeFromExplicitProperties()
		{
			// WinUI updates individual bindings before DataContextChanged, including when a row leaves a template context.
			if (_templateContext is null && DataContext is not ItemTemplateContext)
			{
				Realize(FormsDataContext, FormsDataTemplate, FormsContainer, MauiContext);
			}
		}

		void Realize(object dataContext, DataTemplate dataTemplate, BindableObject container, IMauiContext mauiContext,
			ItemsView previousItemsView = null, ItemTemplateContext context = null)
		{
			var itemsView = container as ItemsView;

			if ((previousItemsView ?? itemsView) is { } realizedOwner && _handler?.VirtualView is Element e)
			{
				realizedOwner.RemoveLogicalChild(e);
			}

			if (dataContext is null || dataTemplate is null || container is null || mauiContext is null)
			{
				return;
			}

			// If the template is a DataTemplateSelector, we need to get the actual DataTemplate to use
			// for our recycle check below
			dataTemplate = dataTemplate.SelectDataTemplate(dataContext, container);

			if (Content is null || _currentTemplate != dataTemplate || !ReferenceEquals(_handler?.MauiContext, mauiContext))
			{
				// If the content has never been realized (i.e., this is a new instance), 
				// or if we need to switch DataTemplates (because this instance is being recycled)
				// then we'll need to create the content from the template 
				var content = dataTemplate.CreateContent();
				_visualElement = content as VisualElement;

				if (_visualElement is null)
				{
					throw new InvalidOperationException($"{dataTemplate} could not be created from {content}");
				}

				_visualElement.BindingContext = dataContext;
				itemsView?.AddLogicalChild(_visualElement);
				_handler = _visualElement.ToHandler(mauiContext);

				// We need to set IsPlatformStateConsistent explicitly; otherwise, it won't be set until the renderer's Loaded 
				// event. If the CollectionView is in a Layout, the Layout won't measure or layout the CollectionView until
				// every visible descendant has `IsPlatformStateConsistent == true`. And the problem that Layout is trying
				// to avoid by skipping layout for controls with not-yet-loaded children does not apply to CollectionView
				// items. If we don't set this, the CollectionView just won't get layout at all, and will be invisible until
				// the window is resized. 
				SetNativeStateConsistent(_visualElement);

				// Keep track of the template in case this instance gets reused later
				_currentTemplate = dataTemplate;
			}
			else
			{
				// We are reusing this ItemContentControl and we can reuse the Element
				_visualElement.BindingContext = dataContext;

				// Re-add to the logical tree after RemoveLogicalChild was called at the top of Realize(),
				// so styles, resources, and VSM states continue to resolve correctly on recycled cells.
				itemsView?.AddLogicalChild(_visualElement);
			}

			// A root ContentView must go through MAUI's Arrange so its Frame is set
			// before gesture callbacks read its Width and Height. Keep supplementary
			// and group templates on their existing native layout path.
			bool arrangeContentView = itemsView is CollectionView && IsRegularItem(context) && _handler.VirtualView is ContentView;
			var platformView = _handler.ToPlatform();
			if (_handler.VirtualView is ICrossPlatformLayout && !arrangeContentView)
			{
				if (Content is ContentLayoutPanel panel)
					panel.RemoveChild(platformView);

				Content = platformView;
			}
			else if (!arrangeContentView || Content is not ContentLayoutPanel || !ReferenceEquals(platformView.Parent, Content))
			{
				if (ReferenceEquals(Content, platformView))
					Content = null;

				var layoutPanel = new ContentLayoutPanel(_handler.VirtualView, platformView);
				if (arrangeContentView && _handler.PlatformView is FrameworkElement nativeView)
				{
					layoutPanel.SetBinding(VisibilityProperty, new UI.Xaml.Data.Binding
					{
						Source = nativeView,
						Path = new PropertyPath(nameof(FrameworkElement.Visibility)),
					});
				}
				Content = layoutPanel;
			}

			if (itemsView is SelectableItemsView selectableItemsView &&
				selectableItemsView.SelectionMode is not SelectionMode.None &&
				!IsSelectionExcluded(context, GroupFooterItemTemplateContext.UsesLegacyBehavior(itemsView.Handler?.PlatformView)))
			{
				bool isSelected = false;
				if (selectableItemsView.SelectionMode == SelectionMode.Single)
					isSelected = object.Equals(selectableItemsView.SelectedItem, dataContext);
				else
					isSelected = selectableItemsView.SelectedItems.Contains(dataContext);

				if (isSelected)
					UpdateIsSelected(isSelected);
			}
		}

		void SetNativeStateConsistent(VisualElement visualElement)
		{
			visualElement.IsPlatformStateConsistent = true;

			foreach (var child in ((IElementController)visualElement).LogicalChildren)
			{
				if (!(child is VisualElement ve))
				{
					continue;
				}

				SetNativeStateConsistent(ve);
			}
		}

		internal void UpdateIsSelected(bool isSelected)
		{
			var formsElement = _handler?.VirtualView as VisualElement;

			if (formsElement == null)
				return;

			formsElement.IsItemSelected = isSelected;
		}

		void OnViewMeasureInvalidated(object sender, EventArgs e)
		{
			InvalidateMeasure();

			if (!_isGridWidthMeasurementPending && GetGridForWidthMeasurement() is not null)
			{
				// Bindings can invalidate measure during layout. Remeasure outside that pass.
				_isGridWidthMeasurementPending = DispatcherQueue.TryEnqueue(_remeasureGridItem ??= RemeasureGridItem);
			}
		}

		FormsGridView GetGridForWidthMeasurement() =>
			IsLoaded && FormsContainer is CollectionView { Handler.PlatformView: FormsGridView { UsesMeasuredItemWidth: true } grid } &&
			DataContext is ItemTemplateContext { IsHeaderOrFooter: false } and not GroupHeaderItemTemplateContext and not GroupFooterItemTemplateContext
				? grid
				: null;

		void RemeasureGridItem()
		{
			_isGridWidthMeasurementPending = false;
			if (GetGridForWidthMeasurement() is { } grid && this.GetParentOfType<GridViewItem>() is { } container)
			{
				grid.RemeasureRealizedItemWidth(container);
			}
		}

		void InvalidateItemDimensionMeasure()
		{
			if (_isMeasureInvalidationPending)
			{
				return;
			}

			var dispatcherQueue = DispatcherQueue ?? DispatcherQueue.GetForCurrentThread();

			if (dispatcherQueue is null)
			{
				InvalidateMeasure();
				return;
			}

			_isMeasureInvalidationPending = true;

			if (!dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Normal, () =>
				{
					_isMeasureInvalidationPending = false;
					InvalidateMeasure();
				}))
			{
				_isMeasureInvalidationPending = false;
				InvalidateMeasure();
			}
		}

		void OnViewPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.IsOneOf(
				SemanticProperties.HeadingLevelProperty,
				SemanticProperties.HintProperty,
				SemanticProperties.DescriptionProperty,
				AutomationProperties.IsInAccessibleTreeProperty) &&
				sender is IView view)
			{
				UpdateSemanticProperties(view);
			}
		}

		void UpdateSemanticProperties(IView view)
		{
			// If you don't set the automation properties on the root element
			// of a list item it just reads out the class type to narrator
			// https://docs.microsoft.com/en-us/accessibility-tools-docs/items/uwpxaml/listitem_name
			// Because this is the root element of the ListViewItem we need to propagate
			// the semantic properties from the root xplat element to this platform element
			if (view == null)
				return;

			this.UpdateSemantics(view);

			var semantics = view.Semantics;

			UI.Xaml.Automation.Peers.AccessibilityView defaultAccessibilityView =
				UI.Xaml.Automation.Peers.AccessibilityView.Content;

			if (!String.IsNullOrWhiteSpace(semantics?.Description) || !String.IsNullOrWhiteSpace(semantics?.Hint))
			{
				defaultAccessibilityView = UI.Xaml.Automation.Peers.AccessibilityView.Raw;
			}

			this.SetAutomationPropertiesAccessibilityView(_visualElement, defaultAccessibilityView);
		}

		/// <inheritdoc/>
		protected override WSize ArrangeOverride(WSize finalSize)
		{
			return base.ArrangeOverride(finalSize);
		}

		/// <inheritdoc/>
		protected override WSize MeasureOverride(WSize availableSize)
		{
			if (_handler is null)
			{
				// Reuse a realized item's size to reduce changes to the estimated scroll extent.
				if (double.IsFinite(availableSize.Width) && !double.IsFinite(availableSize.Height))
					return new WSize(availableSize.Width, GetEstimatedItemSize()?.Height ?? 32);
				else if (!double.IsFinite(availableSize.Width) && double.IsFinite(availableSize.Height))
					return new WSize(GetEstimatedItemSize()?.Width ?? 88, availableSize.Height);

				return base.MeasureOverride(availableSize);
			}

			var width = ItemWidth == default ? availableSize.Width : ItemWidth;
			var height = ItemHeight == default ? availableSize.Height : ItemHeight;

			// I realize if ItemWidth and ItemHeight are set that this call seems pointless, but it's not.
			// From what I can tell, calling `base.MeasureOverride` causes the `ContentControl` to realize its content
			// and build its visual tree. So, in order to just play nice with the WinUI `ContentControl` we always
			// call base.MeasureOverride, so that we don't short circuit whatever bookkeeping it needs to do.

			var measureSize = base.MeasureOverride(new WSize(width, height));

			var desiredSize = new WSize(Max(measureSize.Width, width), Max(measureSize.Height, height));

			UpdateEstimatedItemSize(desiredSize);

			return desiredSize;
		}

		internal static void ClearEstimatedItemSize(ListViewBase owner)
		{
			EstimatedItemSizes.Remove(owner);
		}

		WSize? GetEstimatedItemSize()
		{
			if (GetOwner() is ListViewBase owner && EstimatedItemSizes.TryGetValue(owner, out var estimate))
			{
				return estimate.Value;
			}

			return null;
		}

		void UpdateEstimatedItemSize(WSize desiredSize)
		{
			if (FormsContainer is not CollectionView collectionView || desiredSize.Width <= 0 || desiredSize.Height <= 0
				|| DataContext is ItemTemplateContext { IsHeaderOrFooter: true } or GroupHeaderItemTemplateContext or GroupFooterItemTemplateContext
				|| !double.IsFinite(desiredSize.Width) || !double.IsFinite(desiredSize.Height))
			{
				return;
			}

			if (collectionView.Handler?.PlatformView is ListViewBase owner && ReferenceEquals(owner, GetOwner()))
			{
				EstimatedItemSizes.GetOrCreateValue(owner).Value = desiredSize;
			}
		}

		ListViewBase GetOwner()
		{
			// An ancestor can move to another list without changing this control's immediate parent.
			DependencyObject parent = VisualTreeHelper.GetParent(this);

			while (parent is not null and not ListViewBase)
			{
				parent = VisualTreeHelper.GetParent(parent);
			}

			return parent as ListViewBase;
		}

		double Max(double requested, double available)
		{
			return Math.Max(requested, ClampInfinity(available));
		}

		double ClampInfinity(double value)
		{
			return double.IsInfinity(value) ? 0 : value;
		}

		internal VisualElement GetVisualElement() => _visualElement;

		internal void ReleaseContent()
		{
			Content = null;
		}

		partial class ContentLayoutPanel : Panel
		{
			IView _view;
			public ContentLayoutPanel(IView view, FrameworkElement platformView)
			{
				_view = view;

				// Just in case this view is already parented to a wrapper that's been cycled out
				if (platformView.Parent is ContentLayoutPanel clp)
					clp.RemoveChild(platformView);

#pragma warning disable RS0030 // Do not use banned APIs; Panel.Children is banned for performance reasons. Here we cannot avoid accessing it.
				Children.Add(platformView);
#pragma warning restore RS0030 // Do not use banned APIs
			}

			internal void RemoveChild(FrameworkElement platformView)
			{
#pragma warning disable RS0030 // Do not use banned APIs; Panel.Children is required to detach a recycled view.
				Children.Remove(platformView);
#pragma warning restore RS0030 // Do not use banned APIs
			}

			protected override WSize ArrangeOverride(WSize finalSize) => _view.Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height)).ToPlatform();

			protected override WSize MeasureOverride(WSize availableSize) => _view.Measure(availableSize.Width, availableSize.Height).ToPlatform();
		}
	}
}
