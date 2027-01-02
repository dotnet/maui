using System;
using System.Collections.Generic;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WApp = Microsoft.UI.Xaml.Application;
using WAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WBorder = Microsoft.UI.Xaml.Controls.Border;
using WControlTemplate = Microsoft.UI.Xaml.Controls.ControlTemplate;
using WRectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;
using WStackPanel = Microsoft.UI.Xaml.Controls.StackPanel;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.Controls.Handlers.Items2;
/// <summary>
/// Custom <see cref="UI.Xaml.Controls.ItemsView"/> subclass that adds support for
/// empty views, headers, footers, and layout orientation for the CollectionView Handler 2.
/// </summary>
internal partial class MauiItemsView : UI.Xaml.Controls.ItemsView, IEmptyView
{
	ContentControl? _emptyViewContentControl;
	FrameworkElement? _emptyView;
	View? _mauiEmptyView;
	WVisibility _emptyViewVisibility = WVisibility.Collapsed;

	ContentControl? _headerContentControl;
	FrameworkElement? _header;

	ContentControl? _footerContentControl;
	FrameworkElement? _footer;

	WStackPanel? _containerPanel;
	FrameworkElement? _itemsRepeater;
	bool _isHorizontalLayout;
	ScrollViewer? _scrollViewer;
	Canvas? _dropIndicatorCanvas;
	bool _automationSetUpdateQueued;
	int _automationDataItemCount = -1;
	List<int>? _automationExcludedIndexes;
	readonly ItemsViewAccessibilityHelper _accessibilityHelper;

	internal ScrollViewer? ScrollViewerControl => _scrollViewer;
	internal event Action<int>? ContainerPrepared;

	/// <summary>
	/// Brings the item at <paramref name="index"/> into view like <see cref="UI.Xaml.Controls.ItemsView.StartBringItemIntoView(int, BringIntoViewOptions)"/>.
	/// </summary>
	/// <remarks>
	/// When the target container is recycled during its layout pass, WinAppSDK 2.7's
	/// ItemsView.GetElementIndex restarts its ancestor walk at the same container and never returns.
	/// This template has no ScrollView part, so ItemsView's own anchoring does not apply and the
	/// remaining steps can be done here, reading the index from the repeater directly.
	/// </remarks>
	internal void BringItemIntoView(int index, BringIntoViewOptions options)
	{
		if (ItemsRepeaterControl is not { ItemsSourceView: { } source } repeater || index < 0 || index >= source.Count)
		{
			// Let ItemsView report a missing repeater, source or an invalid index.
			StartBringItemIntoView(index, options);
			return;
		}

		var element = repeater.GetOrCreateElement(index);
		element.UpdateLayout();

		if (repeater.ItemsSourceView is not { } updatedSource || index >= updatedSource.Count)
			return;

		if (repeater.GetElementIndex(element) != index)
		{
			// The element was recycled during the layout; the replacement is already positioned.
			element = repeater.GetOrCreateElement(index);
			if (repeater.GetElementIndex(element) != index)
				return;

			options.AnimationDesired = false;
		}

		element.StartBringIntoView(options);
	}

	public MauiItemsView()
	{
		Template = (WControlTemplate)WApp.Current.Resources["MauiItemsViewTemplate"];
		_accessibilityHelper = new ItemsViewAccessibilityHelper(this);

		// Keep the owner out of tab order until the handler finishes restoring its
		// selection and the item containers are ready.
		IsTabStop = false;
		XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled;

		// Disable WinUI's default ItemCollectionTransitionProvider which plays a
		// staggered top-to-bottom cascade animation as virtualized items enter the
		// viewport during scroll. This is unexpected for a data list in MAUI.
		// See also OnApplyTemplate where this is re-applied after template inflation.
		ItemTransitionProvider = null;

		ApplyItemContainerResourceOverrides();
	}

	protected override AutomationPeer OnCreateAutomationPeer() => new MauiItemsViewAutomationPeer(this);

	/// <summary>
	/// Overrides WinUI ItemContainer theme resources on this instance so that
	/// hover/press/selection visuals are suppressed in favour of MAUI's own
	/// VisualStateManager. Scoped to <c>this.Resources</c> so other
	/// <see cref="UI.Xaml.Controls.ItemContainer"/> consumers in the app are unaffected.
	/// See: https://github.com/microsoft/microsoft-ui-xaml/blob/main/src/controls/dev/ItemContainer/ItemContainer_themeresources.xaml
	/// Fixes: https://github.com/dotnet/maui/issues/13197
	/// </summary>
	void ApplyItemContainerResourceOverrides()
	{
		var transparent = new WSolidColorBrush(Microsoft.UI.Colors.Transparent);
		var zeroCornerRadius = new Microsoft.UI.Xaml.CornerRadius(0);

		CornerRadius = zeroCornerRadius;
		Resources["ControlCornerRadius"] = zeroCornerRadius;

		// Suppress hover/press overlay and border (PART_CommonVisual).
		SetResources(transparent,
			"ItemContainerBackground",
			"ItemContainerPointerOverBackground",
			"ItemContainerPressedBackground",
			"ItemContainerBorderBrush",
			"ItemContainerPointerOverBorderBrush",
			"ItemContainerPressedBorderBrush");

		// Multi-select checkbox: left-aligned, vertically centered.
		Resources["ItemContainerCheckboxHorizontalAlignment"] = UI.Xaml.HorizontalAlignment.Left;
		Resources["ItemContainerCheckboxVerticalAlignment"] = UI.Xaml.VerticalAlignment.Center;

		// Hide the 3px accent selection border (PART_SelectionVisual) and inner stroke.
		SetResources(transparent,
			"ItemContainerSelectionVisualBackground",
			"ItemContainerSelectionVisualPointerOverBackground",
			"ItemContainerSelectionVisualPressedBackground",
			"ItemContainerSelectedInnerBorderBrush");

		// Selected-state fill: use the system subtle fill brush (CV1 ListView parity).
		if (WApp.Current.Resources.TryGetValue("SubtleFillColorSecondaryBrush", out var subtleSecondary))
			SetResources(subtleSecondary, "ItemContainerSelectedBackground", "ItemContainerSelectedPressedBackground");

		if (WApp.Current.Resources.TryGetValue("SubtleFillColorTertiaryBrush", out var subtleTertiary))
			Resources["ItemContainerSelectedPointerOverBackground"] = subtleTertiary;

		// No inset margin when selected.
		Resources["ItemContainerSelectedInnerMargin"] = new Microsoft.UI.Xaml.Thickness(0);

		// NOTE: "ItemContainerDisabledOpacity" is intentionally NOT overridden here.
		// WinUI's ItemContainer template references it via {StaticResource ...} which is
		// resolved once at template parse time against the application's merged dictionaries
		// — not against per-instance Resources. Setting it here would be a silent no-op.
		// The override (1.0 instead of the default 0.3) lives in
		// src/Controls/src/Core/Platform/Windows/CollectionView/ItemsViewStyles.xaml so it
		// is visible to the StaticResource lookup when ItemContainer's template is inflated.
		// Fixes: https://github.com/dotnet/maui/issues/28343
	}

	void SetResources(object value, params string[] keys)
	{
		foreach (var key in keys)
			Resources[key] = value;
	}

	/// <summary>Gets or sets the visibility of the empty view overlay.</summary>
	public WVisibility EmptyViewVisibility
	{
		get => _emptyViewVisibility;
		set
		{
			_emptyViewVisibility = value;
			if (_emptyViewContentControl is not null)
			{
				_emptyViewContentControl.Visibility = value;

				// When transitioning to/from visible, MinHeight/MinWidth need to be
				// recomputed so the EmptyView fills (or releases) the remaining viewport.
				if (value != WVisibility.Visible)
				{
					_emptyViewContentControl.ClearValue(MinHeightProperty);
					_emptyViewContentControl.ClearValue(MinWidthProperty);
				}
				InvalidateMeasure();
			}
		}
	}

	/// <summary>Gets or sets the visibility of the header element.</summary>
	internal WVisibility HeaderVisibility
	{
		get => _headerContentControl?.Visibility ?? WVisibility.Collapsed;
		set
		{
			if (_headerContentControl is not null)
			{
				_headerContentControl.Visibility = value;
			}
		}
	}

	/// <summary>Gets or sets the visibility of the footer element.</summary>
	internal WVisibility FooterVisibility
	{
		get => _footerContentControl?.Visibility ?? WVisibility.Collapsed;
		set
		{
			if (_footerContentControl is not null)
			{
				_footerContentControl.Visibility = value;
			}
		}
	}

	/// <summary>Sets the empty view content and its MAUI view counterpart.</summary>
	public void SetEmptyView(FrameworkElement? emptyView, View? mauiEmptyView)
	{
		_mauiEmptyView = mauiEmptyView;
		SetSupplementaryContent(ref _emptyView, _emptyViewContentControl, emptyView);
	}

	/// <summary>Sets the header content.</summary>
	internal void SetHeader(FrameworkElement? header) =>
		SetSupplementaryContent(ref _header, _headerContentControl, header);

	/// <summary>Sets the footer content.</summary>
	internal void SetFooter(FrameworkElement? footer) =>
		SetSupplementaryContent(ref _footer, _footerContentControl, footer);

	static void SetSupplementaryContent(ref FrameworkElement? current, ContentControl? contentControl, FrameworkElement? next)
	{
		var previous = current;
		current = next;

		if (contentControl is not null)
		{
			contentControl.Content = next;
		}

		if (!ReferenceEquals(previous, next))
		{
			// A detached panel still owns its child. Release it so the same view can be hosted again.
			ElementWrapper.ReleaseViewHost(previous);
		}
	}

	protected override void OnApplyTemplate()
	{
		CancelPendingAccessibilityFocus();
		CleanUpAutomationEvents();

		base.OnApplyTemplate();

		// WinUI's base.OnApplyTemplate() re-assigns ItemTransitionProvider to its
		// default StackLayoutItemCollectionTransitionProvider (cascade animation).
		// Override it again here so it stays null regardless of template application order.
		ItemTransitionProvider = null;

		UpdateContentHost(ref _emptyViewContentControl, "EmptyViewContentControl", _emptyView);
		UpdateContentHost(ref _headerContentControl, "HeaderContentControl", _header);
		UpdateContentHost(ref _footerContentControl, "FooterContentControl", _footer);
		_containerPanel = GetTemplateChild("PART_ContainerStack") as WStackPanel;
		_itemsRepeater = GetTemplateChild("PART_ItemsRepeater") as FrameworkElement;
		_scrollViewer = GetTemplateChild("PART_ScrollViewer") as ScrollViewer;
		_dropIndicatorCanvas = GetTemplateChild("PART_DropIndicatorCanvas") as Canvas;
		_dropIndicatorHead = GetTemplateChild("PART_DropIndicatorHead") as WBorder;
		_dropIndicatorLine = GetTemplateChild("PART_DropIndicatorLine") as WRectangle;

		// Also null out the inner ItemsRepeater's own provider directly — the
		// TemplateBinding {x:Null} in XAML may be evaluated before WinUI assigns
		// defaults, so a direct code assignment is the reliable approach.
		if (_itemsRepeater is ItemsRepeater repeater)
		{
			repeater.ItemTransitionProvider = null;
			repeater.ElementPrepared += ItemsRepeater_AutomationElementPrepared;
			repeater.ElementIndexChanged += ItemsRepeater_AutomationElementIndexChanged;
			repeater.ElementClearing += ItemsRepeater_AutomationElementClearing;
		}

		if (_emptyViewContentControl is not null)
		{
			if (_emptyView is not null)
			{
				_emptyViewContentControl.Content = _emptyView;
			}
			_emptyViewContentControl.Visibility = _emptyViewVisibility;
		}

		if (_header is not null && _headerContentControl is not null)
		{
			_headerContentControl.Content = _header;
		}

		if (_footer is not null && _footerContentControl is not null)
		{
			_footerContentControl.Content = _footer;
		}

		// Apply orientation if it was set before template was applied
		ApplyLayoutOrientation();

		// Build the cached insertion-indicator fade-in animations now that
		// the template parts (_dropIndicatorHead / _dropIndicatorLine) are resolved.
		// Re-creating the Storyboard on every first-appearance (inside UpdateInsertionIndicator)
		// allocates a Storyboard + 2 DoubleAnimations per drag gesture; caching one instance
		// avoids the repeated allocations.
		InitInsertionFadeStoryboard();
	}

	void UpdateContentHost(ref ContentControl? host, string templatePart, FrameworkElement? content)
	{
		var newHost = GetTemplateChild(templatePart) as ContentControl;
		if (content is not null && host is not null && !ReferenceEquals(host, newHost) && ReferenceEquals(host.Content, content))
		{
			host.Content = null;
		}

		host = newHost;
	}

	void ItemsRepeater_AutomationElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
	{
		UpdateAutomationSetProperties(sender, args.Element, args.Index);
		ContainerPrepared?.Invoke(args.Index);
	}

	void ItemsRepeater_AutomationElementIndexChanged(ItemsRepeater sender, ItemsRepeaterElementIndexChangedEventArgs args) =>
		UpdateAutomationSetProperties(sender, args.Element, args.NewIndex);

	void ItemsRepeater_AutomationElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args) =>
		ClearAutomationSetProperties(args.Element);

	internal void InvalidateAutomationSetProperties()
	{
		_automationDataItemCount = -1;
		_automationExcludedIndexes = null;
		if (ItemsRepeaterControl is ItemsRepeater repeater)
		{
			QueueAutomationSetPropertiesUpdate(repeater);
		}
	}

	void QueueAutomationSetPropertiesUpdate(ItemsRepeater repeater)
	{
		if (_automationSetUpdateQueued || !ReferenceEquals(repeater, ItemsRepeaterControl))
		{
			return;
		}

		_automationSetUpdateQueued = true;
		if (!DispatcherQueue.TryEnqueue(() =>
		{
			if (!_automationSetUpdateQueued || !ReferenceEquals(repeater, ItemsRepeaterControl))
				return;

			_automationSetUpdateQueued = false;
			UpdateRealizedAutomationSetProperties(repeater);
		}))
		{
			_automationSetUpdateQueued = false;
		}
	}

	void UpdateRealizedAutomationSetProperties(ItemsRepeater repeater)
	{
		var childCount = VisualTreeHelper.GetChildrenCount(repeater);
		for (var childIndex = 0; childIndex < childCount; childIndex++)
		{
			if (VisualTreeHelper.GetChild(repeater, childIndex) is UIElement element)
			{
				UpdateAutomationSetProperties(repeater, element, repeater.GetElementIndex(element));
			}
		}
	}

	void UpdateAutomationSetProperties(ItemsRepeater repeater, UIElement element, int index)
	{
		if (index < 0 || index >= repeater.ItemsSourceView.Count)
		{
			ClearAutomationSetProperties(element);
			return;
		}

		EnsureAutomationSetCache(repeater);
		var excludedIndex = _automationExcludedIndexes?.BinarySearch(index) ?? -1;
		if (excludedIndex >= 0)
		{
			ClearAutomationSetProperties(element);
			return;
		}

		var excludedBefore = excludedIndex < -1 ? ~excludedIndex : 0;
		WAutomationProperties.SetPositionInSet(element, index + 1 - excludedBefore);
		WAutomationProperties.SetSizeOfSet(element, _automationDataItemCount);
	}

	void EnsureAutomationSetCache(ItemsRepeater repeater)
	{
		if (_automationDataItemCount >= 0)
		{
			return;
		}

		_automationDataItemCount = repeater.ItemsSourceView.Count;
		if (_mauiVirtualView is not GroupableItemsView { IsGrouped: true })
		{
			return;
		}

		for (var index = 0; index < repeater.ItemsSourceView.Count; index++)
		{
			if (IsAutomationDataItem(repeater.ItemsSourceView.GetAt(index)))
			{
				continue;
			}

			_automationDataItemCount--;
			(_automationExcludedIndexes ??= new()).Add(index);
		}
	}

	static void ClearAutomationSetProperties(UIElement element)
	{
		element.ClearValue(WAutomationProperties.PositionInSetProperty);
		element.ClearValue(WAutomationProperties.SizeOfSetProperty);
	}

	internal void CleanUpAccessibilityHelper()
	{
		_accessibilityHelper?.CleanUp();
	}

	/// <summary>
	/// Resubscribes the accessibility helper's focus events. Required after
	/// <see cref="CleanUpAccessibilityHelper"/> if this platform view is reconnected
	/// to a handler (e.g. Shell tab switch or temporary visual-tree removal); a no-op
	/// otherwise since the helper is already attached from construction.
	/// </summary>
	internal void ReattachAccessibilityHelper()
	{
		_accessibilityHelper?.Attach();
	}

	internal void CancelPendingAccessibilityFocus()
	{
		_accessibilityHelper?.CancelPendingContainerPrepared();
	}

	// Test seam: programmatic Focus() is not keyboard input, so the GettingFocus redirect
	// that normally queues container focus cannot be driven from device tests.
	internal void QueueAccessibilityFocus(ItemContainer container)
	{
		_accessibilityHelper?.QueueFocus(container);
	}

	internal void CleanUpAutomationEvents()
	{
		if (_itemsRepeater is ItemsRepeater repeater)
		{
			repeater.ElementPrepared -= ItemsRepeater_AutomationElementPrepared;
			repeater.ElementIndexChanged -= ItemsRepeater_AutomationElementIndexChanged;
			repeater.ElementClearing -= ItemsRepeater_AutomationElementClearing;
		}

		_automationSetUpdateQueued = false;
		_automationDataItemCount = -1;
		_automationExcludedIndexes = null;
	}

	static bool IsAutomationDataItem(object? item) =>
		item is not ItemTemplateContext2 context || (!context.IsHeader && !context.IsFooter);

	/// <summary>Gets whether the items are arranged horizontally (along-axis = width) or vertically (along-axis = height).</summary>
	internal bool IsHorizontalLayout => _isHorizontalLayout;

	/// <summary>Sets the layout orientation and updates the visual tree accordingly.</summary>
	internal void SetLayoutOrientation(bool isHorizontal)
	{
		_isHorizontalLayout = isHorizontal;
		ApplyLayoutOrientation();
	}

	void ApplyLayoutOrientation()
	{
		if (_containerPanel is null || _headerContentControl is null || _footerContentControl is null || _itemsRepeater is null)
		{
			return;
		}

		if (_isHorizontalLayout)
		{
			_containerPanel.Orientation = Orientation.Horizontal;
			// For horizontal layout, the container panel should stretch vertically
			_containerPanel.VerticalAlignment = UI.Xaml.VerticalAlignment.Stretch;
			_containerPanel.HorizontalAlignment = UI.Xaml.HorizontalAlignment.Left;

			// Items should stretch vertically (cross-axis)
			_itemsRepeater.VerticalAlignment = UI.Xaml.VerticalAlignment.Stretch;
			_itemsRepeater.HorizontalAlignment = UI.Xaml.HorizontalAlignment.Left;
			_headerContentControl.VerticalAlignment = UI.Xaml.VerticalAlignment.Stretch;
			_headerContentControl.VerticalContentAlignment = UI.Xaml.VerticalAlignment.Stretch;
			_headerContentControl.HorizontalContentAlignment = UI.Xaml.HorizontalAlignment.Left;
			_footerContentControl.VerticalAlignment = UI.Xaml.VerticalAlignment.Stretch;
			_footerContentControl.VerticalContentAlignment = UI.Xaml.VerticalAlignment.Stretch;
			_footerContentControl.HorizontalContentAlignment = UI.Xaml.HorizontalAlignment.Left;

			if (_scrollViewer is not null)
			{
				_scrollViewer.HorizontalScrollMode = UI.Xaml.Controls.ScrollMode.Enabled;
				_scrollViewer.VerticalScrollMode = UI.Xaml.Controls.ScrollMode.Disabled;
				_scrollViewer.HorizontalScrollBarVisibility = UI.Xaml.Controls.ScrollBarVisibility.Auto;
				_scrollViewer.VerticalScrollBarVisibility = UI.Xaml.Controls.ScrollBarVisibility.Disabled;
			}
		}
		else
		{
			_containerPanel.Orientation = Orientation.Vertical;
			// For vertical layout, the container panel should stretch horizontally
			_containerPanel.VerticalAlignment = UI.Xaml.VerticalAlignment.Top;
			_containerPanel.HorizontalAlignment = UI.Xaml.HorizontalAlignment.Stretch;

			// Items should stretch horizontally (cross-axis)
			_itemsRepeater.VerticalAlignment = UI.Xaml.VerticalAlignment.Top;
			_itemsRepeater.HorizontalAlignment = UI.Xaml.HorizontalAlignment.Stretch;
			_headerContentControl.VerticalAlignment = UI.Xaml.VerticalAlignment.Top;
			_headerContentControl.VerticalContentAlignment = UI.Xaml.VerticalAlignment.Top;
			_headerContentControl.HorizontalContentAlignment = UI.Xaml.HorizontalAlignment.Stretch;
			_footerContentControl.VerticalAlignment = UI.Xaml.VerticalAlignment.Top;
			_footerContentControl.VerticalContentAlignment = UI.Xaml.VerticalAlignment.Top;
			_footerContentControl.HorizontalContentAlignment = UI.Xaml.HorizontalAlignment.Stretch;

			if (_scrollViewer is not null)
			{
				_scrollViewer.HorizontalScrollMode = UI.Xaml.Controls.ScrollMode.Disabled;
				_scrollViewer.VerticalScrollMode = UI.Xaml.Controls.ScrollMode.Enabled;
				_scrollViewer.HorizontalScrollBarVisibility = UI.Xaml.Controls.ScrollBarVisibility.Disabled;
				_scrollViewer.VerticalScrollBarVisibility = UI.Xaml.Controls.ScrollBarVisibility.Auto;
			}
		}
	}

	protected override global::Windows.Foundation.Size MeasureOverride(global::Windows.Foundation.Size availableSize)
	{
		// Whether the EmptyView is currently driving the layout (visible AND will stretch
		// to fill the remaining viewport). When true, we skip the ItemsRepeater MinWidth
		// inflation below, because there are no items to stretch and inflating the
		// repeater to viewport width would leave 0 width for the EmptyView to fill.
		bool emptyViewWillFill = _emptyViewContentControl is not null
			&& _emptyViewVisibility == WVisibility.Visible;

		// For horizontal layouts, the ScrollViewer provides infinite width to its content,
		// which prevents UniformGridLayout's ItemsStretch=Fill from stretching items to fill
		// the viewport when there are few items. Setting MinWidth on the ItemsRepeater
		// ensures items stretch to at least the viewport width.
		// Using MinWidth (not Width) preserves horizontal scrolling when content exceeds
		// the viewport — DesiredSize = max(contentWidth, MinWidth), so the ScrollViewer
		// still sees the full content extent for many-item scenarios.
		bool itemsWidthChanged = false;
		var measured = base.MeasureOverride(availableSize);

		if (_isHorizontalLayout && _itemsRepeater is not null)
		{
			if (!emptyViewWillFill && !double.IsInfinity(availableSize.Width) && availableSize.Width > 0)
			{
				itemsWidthChanged = ApplyItemsRepeaterMinWidth(availableSize);
			}
			else
			{
				// Empty state: don't inflate the repeater — let the EmptyView take the
				// remaining viewport width.
				_itemsRepeater.ClearValue(MinWidthProperty);
			}
		}
		else if (_itemsRepeater is not null)
		{
			// Clear MinWidth for vertical layouts - width is naturally constrained
			// by the ScrollViewer when horizontal scroll is disabled.
			_itemsRepeater.ClearValue(MinWidthProperty);
		}

		// When the EmptyView is visible, stretch it to fill the remaining viewport
		// space (after Header/Footer/Items) so it occupies the entire available area.
		// The EmptyView is laid out inside the StackPanel between the items repeater
		// and the footer; setting MinHeight/MinWidth here pushes the Footer to the
		// far edge of the viewport when empty.
		bool emptyViewSizeChanged = SizeEmptyViewToFillViewport(availableSize);

		if (emptyViewSizeChanged || itemsWidthChanged)
		{
			// MinHeight/MinWidth changed — re-measure so the StackPanel picks it up.
			measured = base.MeasureOverride(availableSize);
		}

		return measured;
	}

	/// <summary>
	/// Sets the _itemsRepeater MinWidth to the available viewport width minus the
	/// Header/Footer's own widths, so items stretch to fill the remaining space.
	/// Returns true if the MinWidth value changed.
	/// </summary>
	bool ApplyItemsRepeaterMinWidth(global::Windows.Foundation.Size availableSize)
	{
		if (_itemsRepeater is null)
		{
			return false;
		}

		var headerWidth = (_headerContentControl is not null && _headerContentControl.Visibility == WVisibility.Visible)
			? _headerContentControl.DesiredSize.Width
			: 0;
		var footerWidth = (_footerContentControl is not null && _footerContentControl.Visibility == WVisibility.Visible)
			? _footerContentControl.DesiredSize.Width
			: 0;

		var remainingWidth = availableSize.Width - headerWidth - footerWidth;
		var newMinWidth = Math.Max(remainingWidth, 0);

		if (_itemsRepeater.MinWidth == newMinWidth)
		{
			return false;
		}

		_itemsRepeater.MinWidth = newMinWidth;
		return true;
	}

	bool SizeEmptyViewToFillViewport(global::Windows.Foundation.Size availableSize)
	{
		if (_emptyViewContentControl is null || _emptyViewVisibility != WVisibility.Visible)
		{
			return false;
		}

		if (_isHorizontalLayout)
		{
			_emptyViewContentControl.ClearValue(MinHeightProperty);

			if (double.IsInfinity(availableSize.Width) || availableSize.Width <= 0)
			{
				_emptyViewContentControl.ClearValue(MinWidthProperty);
				return false;
			}

			var headerWidth = _headerContentControl?.DesiredSize.Width ?? 0;
			var footerWidth = _footerContentControl?.DesiredSize.Width ?? 0;
			var itemsWidth = (_itemsRepeater is not null && _itemsRepeater.Visibility == WVisibility.Visible)
				? _itemsRepeater.DesiredSize.Width
				: 0;

			var remaining = availableSize.Width - headerWidth - footerWidth - itemsWidth;
			var newMin = remaining > 0 ? remaining : 0;
			if (_emptyViewContentControl.MinWidth == newMin)
			{
				return false;
			}
			_emptyViewContentControl.MinWidth = newMin;
			return true;
		}
		else
		{
			_emptyViewContentControl.ClearValue(MinWidthProperty);

			if (double.IsInfinity(availableSize.Height) || availableSize.Height <= 0)
			{
				_emptyViewContentControl.ClearValue(MinHeightProperty);
				return false;
			}

			var headerHeight = _headerContentControl?.DesiredSize.Height ?? 0;
			var footerHeight = _footerContentControl?.DesiredSize.Height ?? 0;
			var itemsHeight = (_itemsRepeater is not null && _itemsRepeater.Visibility == WVisibility.Visible)
				? _itemsRepeater.DesiredSize.Height
				: 0;

			var remaining = availableSize.Height - headerHeight - footerHeight - itemsHeight;
			var newMin = remaining > 0 ? remaining : 0;
			if (_emptyViewContentControl.MinHeight == newMin)
			{

				return false;
			}
			_emptyViewContentControl.MinHeight = newMin;
			return true;
		}
	}

}
