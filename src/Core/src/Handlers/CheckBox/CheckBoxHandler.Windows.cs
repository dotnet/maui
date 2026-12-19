using System;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using static Microsoft.Maui.Primitives.Dimension;

namespace Microsoft.Maui.Handlers
{
	public partial class CheckBoxHandler : ViewHandler<ICheckBox, CheckBox>
	{
		Grid? _glyphOnlyRoot;
		UI.Xaml.Thickness _defaultRootMargin;

		protected override CheckBox CreatePlatformView()
		{
			var checkBox = new CheckBox();
			SetGlyphOnlySize(checkBox);
			return checkBox;
		}

		partial void UpdateContent(object? content)
		{
			if (PlatformView is not { } native)
			{
				return;
			}

			var wasGlyphOnly = native.Content is null;
			if (wasGlyphOnly && (content is null or ""))
			{
				return;
			}

			if (native.Content is CheckBoxContentHost previous)
			{
				previous.DetachContent();
			}

			native.Content = content switch
			{
				IView view => new CheckBoxContentHost(view, MauiContext ?? throw new InvalidOperationException("CheckBox content requires a MAUI context.")),
				string { Length: > 0 } text => text,
				_ => null,
			};

			if (native.Content is null)
			{
				native.Padding = new UI.Xaml.Thickness(0);
				native.ClearValue(FrameworkElement.HorizontalAlignmentProperty);
			}
			else
			{
				native.ClearValue(Control.PaddingProperty);
				// MAUI positions the control in its layout slot; WinUI's default Left alignment narrows it again.
				native.HorizontalAlignment = UI.Xaml.HorizontalAlignment.Stretch;
			}

			if (wasGlyphOnly != (native.Content is null))
			{
				UpdateValue(nameof(IView.MinimumWidth));
				UpdateValue(nameof(IView.MinimumHeight));

				if (wasGlyphOnly)
				{
					native.ClearValue(Control.ForegroundProperty);
				}

				UpdateValue(nameof(ICheckBox.Foreground));
				UpdateValue(nameof(ICheckBox.Background));
			}

			UpdateGlyphMargin(native);
		}

		internal static void AdjustCheckBoxForNoText(CheckBox checkBox)
		{
			SetGlyphOnlySize(checkBox);
			checkBox.Loaded += ApplyGlyphOnlyMargin;

			static void ApplyGlyphOnlyMargin(object sender, RoutedEventArgs e)
			{
				if (sender is not CheckBox native)
					return;

				native.Loaded -= ApplyGlyphOnlyMargin;
				if (VisualTreeHelper.GetChildrenCount(native) > 0 && VisualTreeHelper.GetChild(native, 0) is Grid root)
					root.Margin = GetGlyphOnlyMargin();
			}
		}

		static void SetGlyphOnlySize(CheckBox native)
		{
			native.MinWidth = 0;
			native.MinHeight = 0;
			native.Padding = new UI.Xaml.Thickness(0);
		}

		static void MapMinimumWidth(ICheckBoxHandler handler, ICheckBox check)
		{
			if (handler.PlatformView is { Content: null } native && !IsMinimumSet(check.MinimumWidth))
				native.MinWidth = 0;
			else
				PropertyMapper.GetPropertyDirect(ViewMapper, nameof(IView.MinimumWidth))?.Invoke(handler, check);
		}

		static void MapMinimumHeight(ICheckBoxHandler handler, ICheckBox check)
		{
			if (handler.PlatformView is { Content: null } native && !IsMinimumSet(check.MinimumHeight))
				native.MinHeight = 0;
			else
				PropertyMapper.GetPropertyDirect(ViewMapper, nameof(IView.MinimumHeight))?.Invoke(handler, check);
		}

		void OnCheckBoxLoaded(object sender, RoutedEventArgs e)
		{
			if (sender is CheckBox native)
			{
				UpdateGlyphMargin(native);
			}
		}

		void UpdateGlyphMargin(CheckBox native)
		{
			if (VisualTreeHelper.GetChildrenCount(native) == 0 || VisualTreeHelper.GetChild(native, 0) is not Grid root)
			{
				return;
			}

			if (native.Content is not null)
			{
				if (root == _glyphOnlyRoot)
				{
					root.Margin = _defaultRootMargin;
				}

				_glyphOnlyRoot = null;
				return;
			}

			if (root != _glyphOnlyRoot)
			{
				_glyphOnlyRoot = root;
				_defaultRootMargin = root.Margin;
			}

			root.Margin = GetGlyphOnlyMargin();
		}

		static UI.Xaml.Thickness GetGlyphOnlyMargin()
		{
			var checkBoxHeight = Application.Current.Resources.TryGet<double>("CheckBoxHeight");
			var checkBoxSize = Application.Current.Resources.TryGet<double>("CheckBoxSize");
			return new UI.Xaml.Thickness((checkBoxHeight - checkBoxSize) / 2.0);
		}

		protected override void ConnectHandler(CheckBox platformView)
		{
			base.ConnectHandler(platformView);

			platformView.Loaded += OnCheckBoxLoaded;
			platformView.Checked += OnChecked;
			platformView.Unchecked += OnChecked;
		}

		protected override void DisconnectHandler(CheckBox platformView)
		{
			base.DisconnectHandler(platformView);

			platformView.Loaded -= OnCheckBoxLoaded;
			platformView.Checked -= OnChecked;
			platformView.Unchecked -= OnChecked;

			if (platformView.Content is CheckBoxContentHost host)
			{
				host.DetachContent();
			}

			platformView.Content = null;
			platformView.UpdateBackgroundStateResources(null);
			_glyphOnlyRoot = null;
		}

		static void MapBackground(ICheckBoxHandler handler, ICheckBox check)
		{
			ViewHandler.MapBackground(handler, check);
			if (handler.PlatformView is { } native)
			{
				var paint = check.Background;
				native.UpdateBackgroundStateResources(native.Content is not null && native.Background is not null &&
					!paint.IsNullOrEmpty() && paint is not ImageSourcePaint
					? paint : null);
			}
		}

		public static partial void MapIsChecked(ICheckBoxHandler handler, ICheckBox check)
		{
			handler.PlatformView?.UpdateIsChecked(check);
		}

		public static partial void MapForeground(ICheckBoxHandler handler, ICheckBox check)
		{
			handler.PlatformView?.UpdateForeground(check);
		}

		void OnChecked(object sender, RoutedEventArgs e)
		{
			if (sender is CheckBox platformView && VirtualView != null)
				VirtualView.IsChecked = platformView.IsChecked == true;
		}

		internal override bool PreventGestureBubbling => true;

		sealed partial class CheckBoxContentHost : MauiPanel, ICrossPlatformLayout
		{
			readonly IView _view;

			public CheckBoxContentHost(IView view, IMauiContext context)
			{
				_view = view;
				CrossPlatformLayout = this;
				Background = new SolidColorBrush(Colors.Transparent.ToWindowsColor());
				CachedChildren.Add(view.ToPlatform(context));
			}

			public void DetachContent() => CachedChildren.Clear();

			public Size CrossPlatformMeasure(double widthConstraint, double heightConstraint) =>
				_view.Measure(widthConstraint, heightConstraint);

			public Size CrossPlatformArrange(Rect bounds) => _view.Arrange(bounds);
		}
	}
}