#nullable disable
using System;
using System.Collections.Generic;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using UwpApp = Microsoft.UI.Xaml.Application;
using UwpBorder = Microsoft.UI.Xaml.Controls.Border;
using UwpContentPresenter = Microsoft.UI.Xaml.Controls.ContentPresenter;
using UwpControlTemplate = Microsoft.UI.Xaml.Controls.ControlTemplate;
using UwpScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility;
using WRect = global::Windows.Foundation.Rect;
using WSize = global::Windows.Foundation.Size;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;
using WThickness = Microsoft.UI.Xaml.Thickness;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.Controls.Platform
{
	internal partial class FormsListView : Microsoft.UI.Xaml.Controls.ListView, IEmptyView
	{
		/// <summary>
		/// By default, Windows CV1 reserves header and footer space even for a non-null empty ItemsSource,
		/// which can shift centered MAUI view content. Set this AppContext switch to true before creating
		/// the CollectionView to restore viewport-relative placement for non-null sources only.
		/// </summary>
		internal const string UseLegacyNonNullSourceEmptyViewLayoutSwitch = "Microsoft.Maui.Controls.Windows.UseLegacyNonNullSourceEmptyViewLayout";

		internal bool UsesLegacyGroupFooterBehavior { get; } = GroupFooterItemTemplateContext.UseLegacyBehavior;
		ContentControl _emptyViewContentControl;
		ScrollViewer _scrollViewer;
		readonly EmptyViewLayout _emptyViewLayout = new();

		public FormsListView()
		{
			Template = (UwpControlTemplate)UwpApp.Current.Resources["FormsListViewTemplate"];

			ScrollViewer.SetHorizontalScrollBarVisibility(this, UwpScrollBarVisibility.Disabled);
			ScrollViewer.SetVerticalScrollBarVisibility(this, UwpScrollBarVisibility.Auto);
		}

		public static readonly DependencyProperty EmptyViewVisibilityProperty =
			DependencyProperty.Register(nameof(EmptyViewVisibility), typeof(Visibility),
				typeof(FormsListView), new PropertyMetadata(WVisibility.Collapsed, EmptyViewVisibilityChanged));

		static void EmptyViewVisibilityChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			if (d is FormsListView listView)
			{
				// Update this manually; normally we'd just bind this, but TemplateBinding doesn't seem to work
				// for WASDK right now.
				listView.UpdateEmptyViewVisibility((WVisibility)e.NewValue);
			}
		}

		public WVisibility EmptyViewVisibility
		{
			get
			{
				return (WVisibility)GetValue(EmptyViewVisibilityProperty);
			}
			set
			{
				SetValue(EmptyViewVisibilityProperty, value);
			}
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
			_emptyViewLayout.TrimPaintObservers(0);
			base.OnApplyTemplate();

			if (_emptyViewContentControl is not null)
			{
				_emptyViewContentControl.Content = null;
			}

			_emptyViewContentControl = GetTemplateChild("EmptyViewContentControl") as ContentControl;
			_emptyViewLayout.DefaultListHost = ReferenceEquals(Template, UwpApp.Current.Resources["FormsListViewTemplate"])
				? _emptyViewContentControl
				: null;

			_scrollViewer = GetTemplateChild("ScrollViewer") as ScrollViewer;

			if (_emptyViewLayout.HasContent && _emptyViewContentControl != null)
			{
				_emptyViewContentControl.Content = _emptyViewLayout;
				UpdateEmptyViewVisibility(EmptyViewVisibility);
			}
		}

		protected override WSize ArrangeOverride(WSize finalSize)
		{
			UpdateEmptyViewInset(this, _scrollViewer, _emptyViewContentControl, _emptyViewLayout);

			var arrangedSize = base.ArrangeOverride(finalSize);
			_emptyViewLayout.UpdatePaintOrder(this, _scrollViewer?.Content as ItemsPresenter);
			return arrangedSize;
		}

		void OnPaintPropertyChanged(DependencyObject sender, DependencyProperty property) => InvalidateArrange();

		internal static void UpdateEmptyViewInset(ListViewBase listView, ScrollViewer scrollViewer, ContentControl emptyViewContentControl,
			EmptyViewLayout emptyViewLayout)
		{
			var inset = new WThickness();
			bool horizontal = ScrollViewer.GetVerticalScrollMode(listView) == Microsoft.UI.Xaml.Controls.ScrollMode.Disabled;
			bool hasItemsSource = listView.ItemsSource is not null;

			if (emptyViewContentControl is not null
				&& emptyViewContentControl.Visibility == WVisibility.Visible
				&& scrollViewer?.Content is ItemsPresenter presenter
				&& listView.ItemsPanelRoot is Panel panel
				&& (listView.Header is not null || listView.Footer is not null)
				&& !(hasItemsSource && AppContext.TryGetSwitch(UseLegacyNonNullSourceEmptyViewLayoutSwitch, out bool legacy) && legacy)
				&& TryGetHeaderFooterExtents(presenter, panel, horizontal, out double header, out double footer))
			{
				var padding = presenter.Padding;

				if (horizontal)
				{
					inset.Left = padding.Left + header;
					inset.Right = padding.Right + footer;
				}
				else
				{
					inset.Top = padding.Top + header;
					inset.Bottom = padding.Bottom + footer;
				}
			}

			// Keep the inset separate from the template host, whose Margin may be bound.
			emptyViewLayout.SetInset(inset);
		}

		// EmptyView is an overlay outside the ItemsPresenter. Reserve its native header/footer extents,
		// including templates, without moving their content or changing the items panel.
		static bool TryGetHeaderFooterExtents(ItemsPresenter presenter, Panel panel, bool horizontal, out double header, out double footer)
		{
			header = footer = 0;
			bool foundPanel = false;
			int count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(presenter);

			for (int i = 0; i < count; i++)
			{
				if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(presenter, i) is not UIElement child)
				{
					continue;
				}

				if (ReferenceEquals(child, panel))
				{
					foundPanel = true;
					continue;
				}

				double extent = horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;

				if (foundPanel)
				{
					footer += extent;
				}
				else
				{
					header += extent;
				}
			}

			return foundPanel;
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
				_scrollViewer.IsHitTestVisible = visibility != WVisibility.Visible;
			}

			_emptyViewContentControl.Visibility = visibility;
			if (visibility != WVisibility.Visible)
			{
				_emptyViewLayout.TrimPaintObservers(0);
			}
		}

		internal sealed partial class EmptyViewLayout : MauiPanel
		{
			FrameworkElement _content;
			View _formsContent;
			WThickness _inset;
			List<(FrameworkElement Element, DependencyProperty Property, long Token)> _paintObservers;
			DependencyPropertyChangedCallback _onPaintPropertyChanged;

			internal bool HasContent => _content != null;
			internal ContentControl DefaultListHost { get; set; }

			internal void SetContent(FrameworkElement content, View formsContent)
			{
				_formsContent = formsContent;
				if (_content != content)
				{
					TrimPaintObservers(0);
					CachedChildren.Clear();
					_content = content;
					if (content != null)
					{
						CachedChildren.Add(content);
					}
				}
			}

			internal void SetInset(WThickness inset)
			{
				if (_inset != inset)
				{
					_inset = inset;
					InvalidateMeasure();
				}
			}

			protected override WSize MeasureOverride(WSize availableSize)
			{
				if (_content is null)
				{
					return default;
				}

				_content.Measure(availableSize);
				var desired = _content.DesiredSize;
				double horizontalInset = _inset.Left + _inset.Right;
				double verticalInset = _inset.Top + _inset.Bottom;
				bool horizontal = horizontalInset > 0;
				double inset = horizontal ? horizontalInset : verticalInset;
				double gap = (horizontal ? availableSize.Width : availableSize.Height) - inset;
				if (inset > 0 && gap > 0 && (horizontal ? desired.Width : desired.Height) > gap
					&& !((horizontal ? _content.Width : _content.Height) > gap)
					&& (horizontal ? _content.MinWidth : _content.MinHeight) <= gap
					&& HasRoomForLabelText(gap, horizontal))
				{
					// Constrain the scroll axis only, so clipping on the other axis cannot masquerade as a fit.
					_content.Measure(horizontal ? new WSize(gap, double.PositiveInfinity) : new WSize(double.PositiveInfinity, gap));
					var fitted = _content.DesiredSize;
					double fittedExtent = horizontal ? fitted.Width : fitted.Height;
					double fittedCrossExtent = horizontal ? fitted.Height : fitted.Width;
					double desiredCrossExtent = horizontal ? desired.Height : desired.Width;
					double availableCrossExtent = horizontal ? availableSize.Height : availableSize.Width;
					if (fittedExtent <= gap && fittedCrossExtent <= availableCrossExtent
						&& FitsStackChildren(gap, horizontal)
						&& (fittedExtent < gap || fittedCrossExtent != desiredCrossExtent || FitsUnclippedLayout(gap, horizontal)))
					{
						desired = fitted;
					}
					else
					{
						_content.Measure(availableSize);
					}
				}

				return new WSize(
					Math.Min(availableSize.Width, desired.Width + horizontalInset),
					Math.Min(availableSize.Height, desired.Height + verticalInset));
			}

			bool HasRoomForLabelText(double gap, bool horizontal)
			{
				if (!horizontal || _formsContent is not ILabel label)
				{
					return true;
				}

				// WinUI can report a clipped desired width even when the gap cannot hold the label's padding.
				var margin = _content.Margin;
				return gap - margin.Left - margin.Right > label.Padding.HorizontalThickness;
			}

			bool FitsStackChildren(double gap, bool horizontal)
			{
				bool stacksAlongInset = _formsContent switch
				{
					HorizontalStackLayout => horizontal,
					VerticalStackLayout => !horizontal,
					StackLayout stackLayout => horizontal == (stackLayout.Orientation == StackOrientation.Horizontal),
					_ => false,
				};
				if (!stacksAlongInset || _formsContent is not IStackLayout stack)
				{
					return true;
				}

				// A stack caps its own desired size, but arranges children at their full measured extent.
				var margin = _content.Margin;
				double extent = horizontal ? stack.Padding.HorizontalThickness + margin.Left + margin.Right
					: stack.Padding.VerticalThickness + margin.Top + margin.Bottom;
				int visibleChildren = 0;
				for (int i = 0; i < stack.Count; i++)
				{
					var child = stack[i];
					if (child.Visibility == Microsoft.Maui.Visibility.Collapsed)
					{
						continue;
					}

					extent += horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;
					visibleChildren++;
				}

				return extent + Math.Max(0, visibleChildren - 1) * stack.Spacing <= gap;
			}

			bool FitsUnclippedLayout(double gap, bool horizontal)
			{
				if (_content is not LayoutPanel { CrossPlatformLayout: { } layout } panel)
				{
					return false;
				}

				// WinUI can cap DesiredSize at the gap. If the cross axis stayed unchanged,
				// check the MAUI layout's own measurement to tell a fit from a clipped layout.
				var margin = panel.Margin;
				double axisSpace = gap - (horizontal ? margin.Left + margin.Right : margin.Top + margin.Bottom);
				double axisRequest = horizontal ? panel.Width : panel.Height;
				if (axisSpace <= 0 || axisRequest > axisSpace || (horizontal ? panel.MinWidth : panel.MinHeight) > axisSpace)
				{
					return false;
				}

				double crossRequest = horizontal ? panel.Height : panel.Width;
				double crossMaximum = horizontal ? panel.MaxHeight : panel.MaxWidth;
				double crossSpace = double.IsNaN(crossRequest) ? crossMaximum : Math.Min(crossRequest, crossMaximum);
				crossSpace = Math.Max(crossSpace, horizontal ? panel.MinHeight : panel.MinWidth);
				double axisConstraint = Math.Min(double.IsNaN(axisRequest) ? axisSpace : axisRequest,
					horizontal ? panel.MaxWidth : panel.MaxHeight);
				var measured = horizontal ? layout.CrossPlatformMeasure(axisConstraint, crossSpace)
					: layout.CrossPlatformMeasure(crossSpace, axisConstraint);
				return (horizontal ? measured.Width : measured.Height) <= axisSpace;
			}

			protected override WSize ArrangeOverride(WSize finalSize)
			{
				if (_content is not null)
				{
					var desired = _content.DesiredSize;
					var inset = _inset;
					// Keep the legacy viewport centering for a string that already clears the decorations.
					if (_formsContent is null && _content is TextBlock
						&& Math.Max(inset.Left, inset.Right) <= (finalSize.Width - desired.Width) / 2
						&& Math.Max(inset.Top, inset.Bottom) <= (finalSize.Height - desired.Height) / 2)
					{
						inset = default;
					}

					var (x, width) = GetContentSlot(finalSize.Width, desired.Width, inset.Left, inset.Right);
					var (y, height) = GetContentSlot(finalSize.Height, desired.Height, inset.Top, inset.Bottom);

					_formsContent?.Arrange(new Rect(0, 0, width, height));
					_content.Arrange(new WRect(x, y, width, height));
				}

				return finalSize;
			}

			internal void UpdatePaintOrder(FormsListView list, ItemsPresenter presenter)
			{
				if (DefaultListHost is not { } host)
				{
					return;
				}

				int zIndex = 0;
				int observed = 0;
				if (host.Visibility == WVisibility.Visible && _content is not null
					&& presenter is not null && list.ItemsPanelRoot is { } itemsPanel)
				{
					var desired = _content.DesiredSize;
					var viewport = RenderSize;
					bool widthFallback = NeedsFallback(viewport.Width, desired.Width, _inset.Left + _inset.Right);
					bool heightFallback = NeedsFallback(viewport.Height, desired.Height, _inset.Top + _inset.Bottom);
					bool useFallback = (widthFallback && desired.Width < viewport.Width)
						|| (heightFallback && desired.Height < viewport.Height);
					var viewportLayout = !useFallback && (widthFallback || heightFallback) && _formsContent is Maui.ILayout { Count: > 0 }
						? _content as LayoutPanel : null;

					if (useFallback || viewportLayout is not null)
					{
						if (_onPaintPropertyChanged is null)
						{
							_onPaintPropertyChanged = list.OnPaintPropertyChanged;
							list.Loaded += static (sender, _) => ((FormsListView)sender).InvalidateArrange();
							list.Unloaded += static (sender, _) => ((FormsListView)sender)._emptyViewLayout.TrimPaintObservers(0);
						}

						if (viewportLayout is not null)
						{
							// Observe opaque layouts too: clearing the background can let covered children paint in front.
							if (list.IsLoaded)
							{
								ObservePaintProperty(viewportLayout, Panel.BackgroundProperty, observed++);
							}

							useFallback = viewportLayout.Background is null or WSolidColorBrush { Color.A: 0 } or WSolidColorBrush { Opacity: 0 };
						}
					}

					if (useFallback)
					{
						if (list.IsLoaded)
						{
							ObserveContentOpacity(_formsContent, _content, ref observed);
						}

						int count = VisualTreeHelper.GetChildrenCount(presenter);
						for (int i = 0; i < count; i++)
						{
							if (VisualTreeHelper.GetChild(presenter, i) is FrameworkElement decoration
								&& !ReferenceEquals(decoration, itemsPanel) && CoversContent(decoration, list, ref observed))
							{
								zIndex = 1;
								break;
							}
						}
					}
				}

				TrimPaintObservers(observed);
				if (Canvas.GetZIndex(host) != zIndex)
				{
					Canvas.SetZIndex(host, zIndex);
				}
			}

			static bool NeedsFallback(double available, double desired, double inset) =>
				inset > 0 && desired > 0 && desired > available - inset && desired <= available;

			void ObserveContentOpacity(IView view, FrameworkElement nativeView, ref int observed)
			{
				if (nativeView.Visibility != WVisibility.Visible)
				{
					return;
				}

				ObservePaintProperty(nativeView, UIElement.OpacityProperty, observed++);
				if (nativeView.Opacity != 0 && view is Maui.ILayout layout)
				{
					for (int i = 0; i < layout.Count; i++)
					{
						var child = layout[i];
						if (child.Handler?.PlatformView is FrameworkElement nativeChild)
						{
							ObserveContentOpacity(child, nativeChild, ref observed);
						}
					}
				}
			}

			static bool IsContentCovered(IView view, FrameworkElement nativeView, FormsListView list, WRect decorationBounds)
			{
				if (nativeView.Visibility != WVisibility.Visible || nativeView.Opacity == 0)
				{
					return false;
				}

				// For a layout, consider its content rather than its background. An empty gap
				// in the layout does not help a message or button that is entirely hidden.
				if (view is Maui.ILayout { Count: > 0 } layout)
				{
					for (int i = 0; i < layout.Count; i++)
					{
						var child = layout[i];
						if (child.Handler?.PlatformView is FrameworkElement nativeChild
							&& IsContentCovered(child, nativeChild, list, decorationBounds))
						{
							return true;
						}
					}

					return false;
				}

				var bounds = GetBounds(nativeView, list);
				return bounds.Width > 0 && bounds.Height > 0
					&& decorationBounds.Left <= bounds.Left && decorationBounds.Right >= bounds.Right
					&& decorationBounds.Top <= bounds.Top && decorationBounds.Bottom >= bounds.Bottom;
			}

			bool CoversContent(FrameworkElement element, FormsListView list, ref int observed)
			{
				if (element.Visibility != WVisibility.Visible)
				{
					return false;
				}

				bool observe = list.IsLoaded;
				if (observe)
				{
					ObservePaintProperty(element, UIElement.OpacityProperty, observed++);
				}

				if (element.Opacity < 1)
				{
					return false;
				}

				var backgroundProperty = element switch
				{
					Panel => Panel.BackgroundProperty,
					UwpBorder => UwpBorder.BackgroundProperty,
					UwpContentPresenter => UwpContentPresenter.BackgroundProperty,
					_ => null,
				};
				if (backgroundProperty is not null)
				{
					if (observe)
					{
						ObservePaintProperty(element, backgroundProperty, observed++);
					}

					if (element.GetValue(backgroundProperty) is WSolidColorBrush { Color.A: 255, Opacity: 1 }
						&& IsContentCovered(_formsContent, _content, list, GetBounds(element, list)))
					{
						return true;
					}
				}

				int count = VisualTreeHelper.GetChildrenCount(element);
				for (int i = 0; i < count; i++)
				{
					if (VisualTreeHelper.GetChild(element, i) is FrameworkElement child && CoversContent(child, list, ref observed))
					{
						return true;
					}
				}

				return false;
			}

			void ObservePaintProperty(FrameworkElement element, DependencyProperty property, int index)
			{
				_paintObservers ??= new();
				if (index < _paintObservers.Count)
				{
					var existing = _paintObservers[index];
					if (ReferenceEquals(existing.Element, element) && existing.Property == property)
					{
						return;
					}

					TrimPaintObservers(index);
				}

				var token = element.RegisterPropertyChangedCallback(property, _onPaintPropertyChanged);
				_paintObservers.Add((element, property, token));
			}

			internal void TrimPaintObservers(int count)
			{
				if (_paintObservers is not { } observers)
				{
					return;
				}

				// Reuse the unchanged prefix of the visual tree walk and release the rest.
				for (int i = observers.Count - 1; i >= count; i--)
				{
					var (element, property, token) = observers[i];
					element.UnregisterPropertyChangedCallback(property, token);
					observers.RemoveAt(i);
				}
			}

			static WRect GetBounds(FrameworkElement element, FormsListView list) =>
				element.TransformToVisual(list).TransformBounds(new WRect(0, 0, element.ActualWidth, element.ActualHeight));

			static (double Start, double Extent) GetContentSlot(double available, double desired, double leading, double trailing)
			{
				// A non-scrolling overlay must leave room for its content, even when decorations do not fit.
				double budget = Math.Max(0, available - desired);
				if (desired == 0 && leading + trailing >= available)
				{
					budget = 0;
				}

				leading = Math.Min(leading, budget);
				trailing = Math.Min(trailing, budget - leading);
				return (leading, available - leading - trailing);
			}
		}
	}
}