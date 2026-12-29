using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WItemsView = Microsoft.UI.Xaml.Controls.ItemsView;
using WAccessibilityView = Microsoft.UI.Xaml.Automation.Peers.AccessibilityView;
using WAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WBinding = Microsoft.UI.Xaml.Data.Binding;
using WGrid = Microsoft.UI.Xaml.Controls.Grid;

namespace Microsoft.Maui.Controls.Handlers.Items2;
/// <summary>
/// Element factory that creates, recycles, and manages <see cref="ItemContainer"/> elements
/// for the WinUI ItemsView/ItemsRepeater, using a recycle pool keyed by template and role.
/// </summary>
internal partial class ItemFactory(ItemsView view) : IElementFactory
{
	// WinUI retains this factory through COM; it must not own the MAUI view.
	readonly WeakReference<ItemsView> _view = new(view);
	// Keep recycled views alive only while their owner is alive, not while WinUI retains the factory.
	readonly ConditionalWeakTable<ItemsView, Dictionary<(DataTemplate Template, bool IsHeaderOrFooter), List<ItemContainer>>> _recyclePools = new();

	/// <summary>
	/// A minimal ControlTemplate for ItemContainer that contains no selection visuals
	/// (no PART_SelectionCheckbox, no PART_SelectionVisual, no PART_CommonVisual).
	/// Defined in ItemsViewStyles.xaml and applied to group header/footer containers
	/// so they can never show a checkbox or selection highlight.
	/// </summary>
	static Microsoft.UI.Xaml.Controls.ControlTemplate NonSelectableItemContainerTemplate =>
		(Microsoft.UI.Xaml.Controls.ControlTemplate)Microsoft.UI.Xaml.Application.Current.Resources["NonSelectableItemContainerTemplate"];

	internal static readonly BindableProperty OriginTemplateProperty =
		BindableProperty.CreateAttached(
			"OriginTemplate", typeof(DataTemplate), typeof(ItemFactory), null);

	/// <summary>
	/// Creates or retrieves a recycled <see cref="ItemContainer"/> for the given data context.
	/// </summary>
	public UIElement? GetElement(ElementFactoryGetArgs args)
	{
		if (!_view.TryGetTarget(out var itemsView))
		{
			return null;
		}

		var recyclePool = _recyclePools.GetOrCreateValue(itemsView);

		// NOTE: 1.6: replace w/ RecyclePool
		if (args.Data is ItemTemplateContext2 templateContext)
		{
			DataTemplate? template = templateContext.MauiDataTemplate;
			if (template is DataTemplateSelector selector)
			{
				template = selector.SelectTemplate(templateContext.Item, itemsView);
			}

			if (template is null)
			{
				template = itemsView.EmptyViewTemplate;
			}

			ItemContainer? container = null;
			ElementWrapper? wrapper = null;
			bool isHeaderOrFooter = templateContext.IsHeader || templateContext.IsFooter;

			if (recyclePool.TryGetValue((template, isHeaderOrFooter), out var itemContainers))
			{
				if (itemContainers.Count > 0)
				{
					container = itemContainers[0];
					if (container is not null)
					{
						wrapper = container.Child as ElementWrapper;
					}

					itemContainers.RemoveAt(0);
				}
			}

			if (wrapper is null)
			{
				var viewContent = template.CreateContent() as View;
				if (itemsView.Handler?.MauiContext is not null && viewContent is not null)
				{
					wrapper = new ElementWrapper(itemsView.Handler.MauiContext) { IsHeaderOrFooter = isHeaderOrFooter };
					wrapper.HorizontalAlignment = viewContent.HorizontalOptions.Alignment switch
					{
						LayoutAlignment.Start => HorizontalAlignment.Left,
						LayoutAlignment.Center => HorizontalAlignment.Center,
						LayoutAlignment.End => HorizontalAlignment.Right,
						_ => HorizontalAlignment.Stretch
					};
					wrapper.VerticalAlignment = viewContent.VerticalOptions.Alignment switch
					{
						LayoutAlignment.Start => VerticalAlignment.Top,
						LayoutAlignment.Center => VerticalAlignment.Center,
						LayoutAlignment.End => VerticalAlignment.Bottom,
						_ => VerticalAlignment.Stretch
					};
					wrapper.HorizontalContentAlignment = HorizontalAlignment.Stretch;
					wrapper.VerticalContentAlignment = VerticalAlignment.Stretch;
					wrapper.SetContent(viewContent);

					if (wrapper.VirtualView is View virtualView)
					{
						virtualView.SetValue(OriginTemplateProperty, template);
					}
				}
			}

			if (wrapper?.VirtualView is View view)
			{
				// For header/footer contexts the item can legitimately be null (standalone
				// header with no group), so fall back to the parent ItemsView.BindingContext.
				// For regular data items a null entry must stay null so the cell renders
				// blank — matching CV1 behaviour and avoiding the parent viewmodel leaking
				// into the cell when the source contains null elements.
				view.BindingContext = isHeaderOrFooter
					? (templateContext.Item ?? itemsView.BindingContext)
					: templateContext.Item;
				wrapper.UpdateAccessibilityView();
				itemsView.AddLogicalChild(view);

				// Keep the selection flag in sync with the visual state on every bind.
				// The handler uses the flag to detect when an item must leave Selected.
				if (view is VisualElement visualElement &&
					itemsView is SelectableItemsView selectableItemsView)
				{
					bool isSelected = selectableItemsView.SelectionMode != SelectionMode.None &&
						(selectableItemsView.SelectionMode == SelectionMode.Single
							? object.Equals(selectableItemsView.SelectedItem, templateContext.Item)
							: selectableItemsView.SelectedItems.Contains(templateContext.Item));

					if (visualElement.IsItemSelected != isSelected)
					{
						visualElement.IsItemSelected = isSelected;

						if (!isSelected && !visualElement.IsEnabled)
						{
							ResetDisabledSelection(visualElement);
						}
					}
					else
					{
						// A new or recycled template can need its CommonStates reset even
						// when the flag already matches the item.
						VisualStateManager.GoToState(visualElement, isSelected
							? VisualStateManager.CommonStates.Selected
							: VisualStateManager.CommonStates.Normal);
					}
				}

			}

			container ??= new ItemContainer()
			{
				Child = wrapper,
				VerticalAlignment = VerticalAlignment.Stretch,
				HorizontalAlignment = HorizontalAlignment.Stretch
			};

			// Prevent group headers/footers from being selectable by swapping
			// the ItemContainer's ControlTemplate to one that has no checkbox
			// or selection visuals. This is stable across all selection modes
			// and visual state transitions.
			if (wrapper is not null)
			{
				container.IsTabStop = true;

				if (wrapper.VirtualView is View semanticView)
				{
					RefreshContainerAutomationProperties(container, semanticView);

					// Live-refresh automation metadata (and the wrapper's AccessibilityView) when
					// the item's semantics change after binding — e.g. a bound
					// SemanticProperties.Description updates via INotifyPropertyChanged. Subscribed
					// once per wrapper; wrapper/container pairs are recycled together for their
					// lifetime, so the captured `container` stays valid for as long as `semanticView`
					// (the wrapper's persistent VirtualView) is alive.
					if (wrapper.TryAttachSemanticsRefresh())
					{
						semanticView.PropertyChanged += (_, e) =>
						{
							if (e.Is(SemanticProperties.DescriptionProperty) ||
								e.Is(SemanticProperties.HintProperty) ||
								e.Is(SemanticProperties.HeadingLevelProperty))
							{
								RefreshContainerAutomationProperties(container, semanticView);
								wrapper.UpdateAccessibilityView();
							}
						};
					}
				}

				if (isHeaderOrFooter)
				{
					container.Template = NonSelectableItemContainerTemplate;
				}
				else
				{
					// When in multi-select mode, push content right so it doesn't
					// overlap the WinUI ItemContainer checkbox.
					bool isMultiSelect = itemsView.Handler?.PlatformView is WItemsView platformView
						? platformView.SelectionMode == ItemsViewSelectionMode.Multiple
						: itemsView is SelectableItemsView { SelectionMode: SelectionMode.Multiple };
					if (isMultiSelect)
					{
						wrapper.Margin = CollectionViewHandler2.MultiSelectContentMargin;
					}
					else
					{
						wrapper.Margin = new Microsoft.UI.Xaml.Thickness(0);
					}
				}
			}
			return container;
		}

		return null;
	}

	/// <summary>
	/// Returns an element to the recycle pool under its original template and role.
	/// </summary>
	public void RecycleElement(ElementFactoryRecycleArgs args)
	{
		var item = args.Element as ItemContainer;
		var wrapper = item?.Child as ElementWrapper;
		var wrapperView = wrapper?.VirtualView as View;

		// Do NOT set wrapperView.BindingContext = null here.
		//
		// WinUI's ItemsRepeater can call RecycleElement immediately followed by GetElement
		// for the SAME item during its layout/measurement pass. Nulling BindingContext here
		// causes three BindingContextChanged events instead of one (null→item, item→null, null→item),
		// which breaks Issue #16787 (BindingContextChanged fires too many times).
		//
		// Memory note: pooled containers hold a reference to the last BindingContext while
		// sitting in the pool. This is bounded by the number of visible (realized) items —
		// WinUI's ItemsRepeater only creates as many containers as fit on screen — so the
		// pool can never grow to O(total-list-size). References are released as soon as:
		//   (a) GetElement reuses the container and overwrites BindingContext, or
		//   (b) CleanUp() runs when ItemsSource changes (which nulls all pooled BCs), or
		//   (c) the owner is collected, releasing its dependent recycle pool.
		// CleanUp() is the correct place for full teardown; RecycleElement is not.

		if (wrapper is not null)
		{
			wrapper.DataContext = null;
			// Unsubscribe the first-item SizeChanged observer so a recycled wrapper
			// cannot update the global size cache when rebound to a different item.
			wrapper.UnwireContentSizeObserver();
		}

		DataTemplate? template = wrapperView?.GetValue(OriginTemplateProperty) as DataTemplate;
		if (!_view.TryGetTarget(out var itemsView))
		{
			return;
		}

		var recyclePool = _recyclePools.GetOrCreateValue(itemsView);
		if (template != null && item is not null && wrapper is not null)
		{
			var key = (template, wrapper.IsHeaderOrFooter);
			if (recyclePool.TryGetValue(key, out var itemContainers))
			{
				itemContainers.Add(item);
			}
			else
			{
				recyclePool[key] = new List<ItemContainer> { item };
			}
		}

		itemsView.RemoveLogicalChild(wrapperView);
	}

	static void ResetDisabledSelection(VisualElement element)
	{
		if (!element.HasVisualStateGroups())
			return;

		// Disabled can be active in another group without replacing Selected.
		var groups = VisualStateManager.GetVisualStateGroups(element);
		var hasDisabledState = false;
		var isDisabledStateActive = false;
		var hasStaleSelection = false;
		for (var i = 0; i < groups.Count; i++)
		{
			var group = groups[i];
			var currentState = group.CurrentState?.Name;
			isDisabledStateActive |= currentState == VisualStateManager.CommonStates.Disabled;
			for (var j = 0; j < group.States.Count; j++)
			{
				var name = group.States[j].Name;
				hasStaleSelection |= currentState == VisualStateManager.CommonStates.Selected &&
					name == VisualStateManager.CommonStates.Normal;
				hasDisabledState |= name == VisualStateManager.CommonStates.Disabled;
			}
		}

		if ((hasStaleSelection || !hasDisabledState) &&
			VisualStateManager.GoToState(element, VisualStateManager.CommonStates.Normal) &&
			isDisabledStateActive)
		{
			// Leaving Selected can clear a setter shared with the already-active Disabled state.
			VisualStateManager.GoToState(element, VisualStateManager.CommonStates.Disabled, force: true);
		}
	}

	/// <summary>
	/// Refreshes the WinUI automation Name/HelpText/HeadingLevel on <paramref name="container"/>
	/// from <paramref name="semanticView"/>'s current <see cref="SemanticProperties"/> values.
	/// Called both when a container is bound/recycled and whenever those semantics change later.
	/// </summary>
	static void RefreshContainerAutomationProperties(ItemContainer container, View semanticView)
	{
		container.ClearValue(WAutomationProperties.NameProperty);
		container.ClearValue(WAutomationProperties.HelpTextProperty);
		container.ClearValue(WAutomationProperties.HeadingLevelProperty);
		container.UpdateSemantics(semanticView);
		if (string.IsNullOrWhiteSpace(((IView)semanticView).Semantics?.Description))
		{
			WAutomationProperties.SetName(container, semanticView.BindingContext?.ToString() ?? string.Empty);
		}
	}

	/// <summary>
	/// Clears the recycle pool and removes logical children held by pooled elements.
	/// Must be called when the items source changes or when the handler disconnects
	/// to prevent memory leaks from pooled ItemContainers holding strong references.
	/// </summary>
	internal void CleanUp()
	{
		if (!_view.TryGetTarget(out var itemsView) || !_recyclePools.TryGetValue(itemsView, out var recyclePool))
		{
			return;
		}

		foreach (var kvp in recyclePool)
		{
			foreach (var container in kvp.Value)
			{
				var wrapper = container?.Child as ElementWrapper;
				var wrapperView = wrapper?.VirtualView as View;
				if (wrapperView is not null)
				{
					wrapperView.BindingContext = null;
					itemsView.RemoveLogicalChild(wrapperView);
				}

				if (wrapper is not null)
				{
					wrapper.DataContext = null;
				}
			}
		}

		recyclePool.Clear();
	}
}

/// <summary>
/// A <see cref="ContentControl"/> wrapper that hosts a MAUI <see cref="IView"/> inside a WinUI element tree.
/// Handles MeasureFirstItem optimization by caching the first measured size.
/// </summary>
internal partial class ElementWrapper : ContentControl
{
	/// <summary>The MAUI virtual view hosted by this wrapper.</summary>
	public IView? VirtualView { get; private set; }
	IMauiContext _context;

	/// <summary>Whether this wrapper hosts a group header or footer (excluded from size caching).</summary>
	public bool IsHeaderOrFooter { get; set; }

	// Stored so RecycleElement can unsubscribe without a flag — mirrors iOS prepareForReuse.
	SizeChangedEventHandler? _contentSizeChangedHandler;
	RoutedEventHandler? _contentUnloadedHandler;
	FrameworkElement? _observedContent;
	WAccessibilityView? _defaultAccessibilityView;
	bool _semanticsRefreshAttached;

	/// <summary>
	/// Returns true only the first time it's called for this wrapper instance, so callers can
	/// guard a one-time semantics-changed subscription against being registered again on every
	/// recycle/rebind of the same wrapper.
	/// </summary>
	internal bool TryAttachSemanticsRefresh()
	{
		if (_semanticsRefreshAttached)
		{
			return false;
		}

		_semanticsRefreshAttached = true;
		return true;
	}

	/// <summary>
	/// Unsubscribes the first-item SizeChanged and Unloaded observers wired during MeasureOverride.
	/// Must be called from RecycleElement so a recycled wrapper cannot poison the global size cache.
	/// </summary>
	internal void UnwireContentSizeObserver()
	{
		if (_observedContent is not null)
		{
			if (_contentSizeChangedHandler is not null)
			{
				_observedContent.SizeChanged -= _contentSizeChangedHandler;
			}

			if (_contentUnloadedHandler is not null)
			{
				_observedContent.Unloaded -= _contentUnloadedHandler;
			}
		}

		_contentSizeChangedHandler = null;
		_contentUnloadedHandler = null;
		_observedContent = null;
	}

	internal void ReleaseContent()
	{
		UnwireContentSizeObserver();
		// WinUI can measure a retired wrapper again; do not recreate its disconnected view.
		VirtualView = null;
		Content = null;
	}

	/// <summary>
	/// Detaches the native content but keeps <see cref="VirtualView"/> so the wrapper can
	/// recreate its platform view when an unloaded items view is shown again.
	/// </summary>
	internal void DetachContent()
	{
		UnwireContentSizeObserver();
		Content = null;
	}

	public ElementWrapper(IMauiContext context)
	{
		_context = context;
		IsTabStop = false;
	}

	/// <summary>
	/// Sets the MAUI view content, converting it to a platform element.
	/// Only sets content if not already initialized.
	/// </summary>
	public void SetContent(IView view)
	{
		if (VirtualView is null || VirtualView.Handler is null)
		{
			// Store the virtual view but defer ToPlatform() until MeasureOverride.
			// At this point the ElementWrapper is not yet in the WinUI visual tree
			// (no XamlRoot). Calling ToPlatform() here would create a handler and
			// GesturePlatformManager, which tries to subscribe pointer events on
			// a disconnected element — causing a COM exception when the view has
			// a PointerOver visual state. By deferring to MeasureOverride, the
			// element is already in the visual tree with a valid XamlRoot.
			VirtualView = view;
		}
	}

	void EnsurePlatformViewCreated()
	{
		if (VirtualView is not null && Content is null)
		{
			if (XamlRoot is null)
			{
				// Element is not yet in the visual tree. Defer ToPlatform()
				// to avoid a COM exception when GesturePlatformManager tries
				// to subscribe pointer events on a disconnected element.
				// Re-trigger layout once the element is loaded.
				Loaded += OnLoadedCreatePlatformView;
				return;
			}

			var platformView = VirtualView.ToPlatform(_context);
			_defaultAccessibilityView = WAutomationProperties.GetAccessibilityView(platformView);
			Content = CreateViewHost(VirtualView, platformView, isSupplementary: IsHeaderOrFooter);
			UpdateAccessibilityView();
		}
	}

	internal static FrameworkElement CreateViewHost(IView view, FrameworkElement platformView, bool isSupplementary = false, FrameworkElement? previousHost = null)
	{
		// Item templates need MAUI Arrange to populate a root ContentView's Frame before gesture callbacks read it.
		// Supplementary views already receive their MAUI margin through the native host.
		bool arrangeContentView = !isSupplementary && view is ContentView;
		if ((!arrangeContentView && view is ICrossPlatformLayout) ||
			view.Handler is not IViewHandler handler ||
			!ReferenceEquals(handler.ContainerView ?? handler.PlatformView, platformView))
		{
			return platformView;
		}

		// Parent may not be available until the supplementary host enters the visual tree.
		if (previousHost is ItemContentPanel previousPanel && ReferenceEquals(previousPanel.Child, platformView))
		{
			return previousPanel;
		}

		if (platformView.Parent is ItemContentPanel existingHost)
		{
			return existingHost;
		}

		var host = new ItemContentPanel(platformView, arrangeContentView ? view : null);
		if ((isSupplementary || arrangeContentView) && handler.PlatformView is FrameworkElement nativeView)
		{
			// Collapse the host as well so neither native nor MAUI layout adds a margin.
			host.SetBinding(VisibilityProperty, new WBinding
			{
				Source = nativeView,
				Path = new PropertyPath(nameof(FrameworkElement.Visibility)),
			});
		}

		return host;
	}

	internal static void ReleaseViewHost(FrameworkElement? host)
	{
		if (host is ItemContentPanel panel)
		{
			panel.ReleaseChild();
		}
	}

	internal void UpdateAccessibilityView()
	{
		var platformView = Content is ItemContentPanel contentPanel
			? contentPanel.Child
			: Content as FrameworkElement;
		if (platformView is null || VirtualView is not Element element)
		{
			return;
		}

		var semantics = VirtualView.Semantics;
		var accessibilityView = !string.IsNullOrWhiteSpace(semantics?.Description) ||
			!string.IsNullOrWhiteSpace(semantics?.Hint)
				? WAccessibilityView.Raw
				: _defaultAccessibilityView;

		platformView.SetAutomationPropertiesAccessibilityView(element, accessibilityView);
		if (Content is ItemContentPanel && platformView is WrapperView { Child: FrameworkElement child })
		{
			child.SetAutomationPropertiesAccessibilityView(element, accessibilityView);
		}
	}

	// Use native layout so margins and alignment on the host are not applied again to its child.
	sealed partial class ItemContentPanel : WGrid
	{
		readonly UIElementCollection _children;
		readonly IView? _arrangedView;

		internal ItemContentPanel(FrameworkElement platformView, IView? arrangedView = null)
		{
			_arrangedView = arrangedView;
#pragma warning disable RS0030 // Cache the Children collection for this WinUI Grid.
			_children = Children;
#pragma warning restore RS0030 // Do not use banned APIs
			_children.Add(platformView);
		}

		protected override global::Windows.Foundation.Size MeasureOverride(global::Windows.Foundation.Size availableSize)
		{
			if (_arrangedView is not null)
			{
				return _arrangedView.Measure(availableSize.Width, availableSize.Height).ToPlatform();
			}

			return base.MeasureOverride(availableSize);
		}

		protected override global::Windows.Foundation.Size ArrangeOverride(global::Windows.Foundation.Size finalSize)
		{
			if (_arrangedView is not null)
			{
				return _arrangedView.Arrange(new Microsoft.Maui.Graphics.Rect(0, 0, finalSize.Width, finalSize.Height)).ToPlatform();
			}

			return base.ArrangeOverride(finalSize);
		}

		internal FrameworkElement? Child => _children.Count > 0 ? _children[0] as FrameworkElement : null;

		internal void ReleaseChild()
		{
			_children.Clear();
			ClearValue(VisibilityProperty);
		}
	}

	void OnLoadedCreatePlatformView(object sender, RoutedEventArgs e)
	{
		Loaded -= OnLoadedCreatePlatformView;
		EnsurePlatformViewCreated();
	}

	CollectionViewHandler2? GetCollectionViewHandler()
	{
		if (VirtualView is View view &&
			view.Parent is ItemsView itemsView &&
			itemsView.Handler is CollectionViewHandler2 cvHandler)
		{
			return cvHandler;
		}
		return null;
	}
	protected override global::Windows.Foundation.Size MeasureOverride(global::Windows.Foundation.Size availableSize)
	{
		EnsurePlatformViewCreated();
		var handler = GetCollectionViewHandler();
		// Check if we should use cached first item size.
		// Headers and footers always measure at their natural size — never pin them to the
		// cached regular-item extent (e.g. a 100px FlexLayout would bloat every header).
		var cachedSize = handler?.GetCachedFirstItemSize() ?? global::Windows.Foundation.Size.Empty;
		if (!cachedSize.IsEmpty && !IsHeaderOrFooter)
		{
			// For MeasureFirstItem: pin ONLY the along-axis (scroll direction) to the
			// cached first-item size so every item is uniform in that direction. Measure
			// the child with the current cross-axis availableSize so its internal layout
			// (e.g. MAUI Grid column widths) is computed against the real arrange width —
			// without this, right-aligned content in the template would position against
			// the cached narrow width and get truncated on later items. See #25191.
			bool isHorizontal = handler?.PlatformView is MauiItemsView miv && miv.IsHorizontalLayout;
			double measureWidth = isHorizontal
				? cachedSize.Width
				: (double.IsInfinity(availableSize.Width) ? cachedSize.Width : availableSize.Width);
			double measureHeight = isHorizontal
				? (double.IsInfinity(availableSize.Height) ? cachedSize.Height : availableSize.Height)
				: cachedSize.Height;
			var constrainedSize = new global::Windows.Foundation.Size(measureWidth, measureHeight);
			base.MeasureOverride(constrainedSize);
			// Return the constrained size (cross-axis = current viewport, along-axis = cached)
			// so DesiredSize tracks viewport changes and the list re-flows when the viewport
			// shrinks (e.g. window minimize). Along-axis uniformity is preserved via the
			// cached value.
			return constrainedSize;
		}
		// Measure normally with the original available size
		var measuredSize = base.MeasureOverride(availableSize);
		// Cache the size if this is the first item being measured and the size is valid
		if (handler != null && !IsHeaderOrFooter && measuredSize.Width > 0 && measuredSize.Height > 0)
		{
			var currentCached = handler.GetCachedFirstItemSize();
			if (currentCached.IsEmpty)
			{
				// For first item with images: Hook into content's SizeChanged to update cache when images load
				if (VirtualView is View firstView && Content is FrameworkElement content)
				{
					void OnContentSizeChanged(object? sender, Microsoft.UI.Xaml.SizeChangedEventArgs e)
					{
						var currentCache = handler.GetCachedFirstItemSize();
						if (!currentCache.IsEmpty && (e.NewSize.Width > currentCache.Width || e.NewSize.Height > currentCache.Height))
						{
							handler.SetCachedFirstItemSize(e.NewSize);
							InvalidateMeasure();
						}
					}
					void OnContentUnloaded(object? sender, RoutedEventArgs e)
					{
						if (sender is FrameworkElement element)
						{
							element.SizeChanged -= OnContentSizeChanged;
							element.Unloaded -= OnContentUnloaded;
						}

						// A late unload from replaced content must not clear the current observer.
						if (ReferenceEquals(_observedContent, sender))
						{
							_contentSizeChangedHandler = null;
							_contentUnloadedHandler = null;
							_observedContent = null;
						}
					}
					UnwireContentSizeObserver();
					// Store delegates and content so RecycleElement can unsubscribe directly.
					_contentSizeChangedHandler = OnContentSizeChanged;
					_contentUnloadedHandler = OnContentUnloaded;
					_observedContent = content;
					content.SizeChanged += OnContentSizeChanged;
					content.Unloaded += OnContentUnloaded;
				}
				handler.SetCachedFirstItemSize(measuredSize);
			}
		}
		return measuredSize;
	}

	protected override global::Windows.Foundation.Size ArrangeOverride(global::Windows.Foundation.Size finalSize)
	{
		var handler = GetCollectionViewHandler();
		var cachedSize = handler?.GetCachedFirstItemSize() ?? global::Windows.Foundation.Size.Empty;
		if (!cachedSize.IsEmpty && !IsHeaderOrFooter)
		{
			// For MeasureFirstItem: Enforce uniformity on the along-axis (scroll direction)
			// only. The cross-axis uses finalSize so items continue to stretch across the
			// viewport (matching non-MeasureFirstItem behavior and Android/iOS parity).
			// Without this, items whose template has no explicit cross-axis size (e.g. a
			// Border with only HeightRequest) would be clipped to their natural content
			// width, producing a narrow column instead of full-width rows.
			// See: https://github.com/dotnet/maui/issues/25191
			bool isHorizontal = handler?.PlatformView is MauiItemsView miv && miv.IsHorizontalLayout;
			var arrangeSize = isHorizontal
				? new global::Windows.Foundation.Size(cachedSize.Width, finalSize.Height)
				: new global::Windows.Foundation.Size(finalSize.Width, cachedSize.Height);
			base.ArrangeOverride(arrangeSize);
			Clip = new Microsoft.UI.Xaml.Media.RectangleGeometry
			{
				Rect = new global::Windows.Foundation.Rect(0, 0, arrangeSize.Width, arrangeSize.Height)
			};
			return arrangeSize;
		}
		// Clear any clip from a previously cached state (recycled container scenario)
		if (Clip is not null)
		{
			Clip = null;
		}
		return base.ArrangeOverride(finalSize);
	}
}
