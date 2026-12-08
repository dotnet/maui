#nullable disable
using System;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UwpApp = Microsoft.UI.Xaml.Application;
using UwpControlTemplate = Microsoft.UI.Xaml.Controls.ControlTemplate;
using UwpScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.Controls.Platform
{
	internal partial class FormsListView : Microsoft.UI.Xaml.Controls.ListView, IEmptyView
	{
		ContentControl _emptyViewContentControl;
		ScrollViewer _scrollViewer;
		FrameworkElement _emptyView;
		View _formsEmptyView;
		readonly Microsoft.UI.Xaml.Controls.Border _emptyViewInset = new();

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
			_emptyView = emptyView;
			_formsEmptyView = formsEmptyView;
			_emptyViewInset.Child = emptyView;

			if (_emptyViewContentControl != null)
			{
				_emptyViewContentControl.Content = _emptyViewInset;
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

			_scrollViewer = GetTemplateChild("ScrollViewer") as ScrollViewer;

			if (_emptyView != null && _emptyViewContentControl != null)
			{
				_emptyViewContentControl.Content = _emptyViewInset;
				UpdateEmptyViewVisibility(EmptyViewVisibility);
			}
		}

		protected override global::Windows.Foundation.Size ArrangeOverride(global::Windows.Foundation.Size finalSize)
		{
			ArrangeEmptyView(this, _scrollViewer, _emptyViewContentControl, _emptyViewInset, _formsEmptyView, finalSize);

			return base.ArrangeOverride(finalSize);
		}

		// The inset goes on a MAUI-owned wrapper so the template's host Margin (possibly bound) is never overwritten.
		internal static void ArrangeEmptyView(ListViewBase listView, ScrollViewer scrollViewer, ContentControl emptyViewContentControl,
			FrameworkElement emptyViewInset, View formsEmptyView, global::Windows.Foundation.Size finalSize)
		{
			var inset = new Microsoft.UI.Xaml.Thickness();
			bool horizontal = ScrollViewer.GetVerticalScrollMode(listView) == Microsoft.UI.Xaml.Controls.ScrollMode.Disabled;

			if (emptyViewContentControl is not null
				&& emptyViewContentControl.Visibility == WVisibility.Visible
				&& scrollViewer?.Content is ItemsPresenter presenter
				&& listView.ItemsPanelRoot is Panel panel
				&& (listView.Header is not null || listView.Footer is not null)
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

			if (emptyViewInset.Margin != inset)
			{
				emptyViewInset.Margin = inset;
			}

			var baseMargin = emptyViewContentControl?.Margin ?? new Microsoft.UI.Xaml.Thickness();
			var margin = new Microsoft.UI.Xaml.Thickness(
				baseMargin.Left + inset.Left,
				baseMargin.Top + inset.Top,
				baseMargin.Right + inset.Right,
				baseMargin.Bottom + inset.Bottom);

			formsEmptyView?.Arrange(new Rect(0, 0,
				Math.Max(0, finalSize.Width - margin.Left - margin.Right),
				Math.Max(0, finalSize.Height - margin.Top - margin.Bottom)));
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
			GroupFooterItemTemplateContext.EnsureSelectionDisabled(element, item);
			base.PrepareContainerForItemOverride(element, item);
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