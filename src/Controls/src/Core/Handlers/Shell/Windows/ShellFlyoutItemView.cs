#nullable disable
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WRect = Windows.Foundation.Rect;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.Controls.Platform
{
	public partial class ShellFlyoutItemView : ContentControl
	{
		public static readonly DependencyProperty IsSelectedProperty = DependencyProperty.Register(
			nameof(IsSelected), typeof(bool), typeof(ShellFlyoutItemView),
			new PropertyMetadata(default(bool), IsSelectedChanged));

		View _content;
		object _previousDataContext;
		Shell _shell;
		bool _updatingVisualState;
		ShellView ShellView => _shell?.Handler?.PlatformView as ShellView;

		public ShellFlyoutItemView()
		{
			this.DataContextChanged += OnDataContextChanged;
		}

		public bool IsSelected
		{
			get => (bool)GetValue(IsSelectedProperty);
			set => SetValue(IsSelectedProperty, value);
		}

		void OnDataContextChanged(Microsoft.UI.Xaml.FrameworkElement sender, Microsoft.UI.Xaml.DataContextChangedEventArgs args)
		{
			if (_previousDataContext == args.NewValue)
				return;

			_previousDataContext = args.NewValue;
			ReleaseContent();

			BindableObject bo = null;

			if (args.NewValue is NavigationViewItemViewModel vm && vm.Data is BindableObject bindableObject)
				bo = bindableObject;
			else
				bo = (BindableObject)args.NewValue;

			var element = bo as Element;
			_shell = element?.FindParentOfType<Shell>();

			// WinUI can prepare flyout items in a queued callback that runs after the shell's handler disconnected
			var mauiContext = _shell?.Handler?.MauiContext;
			if (_shell != null && mauiContext == null)
			{
				Disconnect();
				return;
			}

			// Resolve the application supplied template through the same public contract external backends use.
			// A null result means the application did not supply one, so fall back to the default flyout item cell.
			DataTemplate dataTemplate = null;

			if (bo != null && _shell != null)
				dataTemplate = Shell.ResolveFlyoutItemTemplate(_shell, bo) ?? BaseShellItem.CreateDefaultFlyoutItemCell(bo);

			if (bo != null)
				bo.PropertyChanged += ShellElementPropertyChanged;

			if (dataTemplate != null)
			{
				_content = (View)dataTemplate.CreateContent();

				// Set binding context before calling AddLogicalChild so parent binding context doesn't propagate to view
				_content.BindingContext = bo;

				if (bo is BaseShellItem bsi)
					bsi.AddLogicalChild(_content);
				else
					_shell.AddLogicalChild(_content);

				// Listen for resource changes to re-apply visual state when DynamicResources change at runtime
				if (_content is IElementDefinition contentDef)
					contentDef.AddResourcesChangedListener(OnResourcesChanged);
				var platformView = _content.ToPlatform(mauiContext);

				Content = platformView;
				UpdateVisualState();
			}
		}

		// Called when the shell's handler disconnects. The DataContext does not change then, and WinUI keeps
		// this view alive past that, so without it the view would keep the shell and its pages alive too.
		internal void Disconnect()
		{
			ReleaseContent();
			Content = null;
			_shell = null;
			_previousDataContext = null;
		}

		void ReleaseContent()
		{
			if (_content == null)
				return;

			if (_content.BindingContext is INotifyPropertyChanged inpc)
				inpc.PropertyChanged -= ShellElementPropertyChanged;

			if (_content.Parent is BaseShellItem bsi)
				bsi.RemoveLogicalChild(_content);
			else
				_shell?.RemoveLogicalChild(_content);

			// Remove resource listener from previous content
			if (_content is IElementDefinition contentDef)
				contentDef.RemoveResourcesChangedListener(OnResourcesChanged);
			_content.Cleanup();
			_content.BindingContext = null;
			_content.Parent = null;
			_content = null;
		}

		void ShellElementPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.Is(BaseShellItem.IsCheckedProperty))
				UpdateVisualState();
		}

		protected override global::Windows.Foundation.Size MeasureOverride(global::Windows.Foundation.Size availableSize)
		{
			if (ShellView == null)
				return base.MeasureOverride(availableSize);

			if (ShellView.OpenPaneLength < availableSize.Width)
				return base.MeasureOverride(availableSize);

			if (_content is IView view)
			{
				if (Parent is FrameworkElement fe)
				{
					if (!_content.IsVisible)
					{
						fe.Visibility = WVisibility.Collapsed;
					}
					else
					{
						fe.Visibility = WVisibility.Visible;
					}
				}
				base.MeasureOverride(availableSize);
				var request = view.Measure(availableSize.Width, availableSize.Height);
				return request.ToPlatform();
			}

			return base.MeasureOverride(availableSize);
		}

		protected override global::Windows.Foundation.Size ArrangeOverride(global::Windows.Foundation.Size finalSize)
		{
			base.ArrangeOverride(finalSize);

			// Replaced ActualWidth with finalSize.Width since ActualWidth updates only after ArrangeOverride completes, 
			// ensuring accurate layout during the initial arrangement phase.
			if (finalSize.Width > 0 && _content is IView view)
			{
				view.Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));
				// Clip to the final arranged size so any layout that expands to fill available
				// width (e.g. Grid with star columns, FlexLayout, custom panels) is not
				// clipped to its minimum measured width.
				Clip = new RectangleGeometry { Rect = new WRect(0, 0, finalSize.Width, finalSize.Height) };
			}

			return finalSize;
		}

		void UpdateVisualState()
		{
			if (_updatingVisualState || _content?.BindingContext is not BaseShellItem baseShellItem)
			{
				return;
			}

			try
			{
				_updatingVisualState = true;
				VisualStateManager.GoToState(_content, baseShellItem.IsChecked ? "Selected" : "Normal", force: true);
			}
			finally
			{
				_updatingVisualState = false;
			}
		}

		void OnResourcesChanged(object sender, ResourcesChangedEventArgs e)
		{
			UpdateVisualState();
		}

		static void IsSelectedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			((ShellFlyoutItemView)d).UpdateVisualState();
		}
	}
}
