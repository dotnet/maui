using System;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CheckBoxHandlerTests
	{
		[Fact]
		public Task MinimumRequestsSurviveContentTransitions()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CheckBoxStub { MinimumWidth = 180, MinimumHeight = 75 };
				var handler = CreateHandler(checkBox);
				var native = GetNativeCheckBox(handler);
				native.Style = new Style(typeof(CheckBox))
				{
					Setters =
					{
						new Setter(FrameworkElement.MinWidthProperty, 120d),
						new Setter(FrameworkElement.MinHeightProperty, 40d),
					},
				};
				Assert.Equal(180d, native.MinWidth);
				Assert.Equal(75d, native.MinHeight);

				checkBox.Content = "Text";
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.Equal(180d, native.MinWidth);
				Assert.Equal(75d, native.MinHeight);

				checkBox.Content = null;
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.Equal(180d, native.MinWidth);
				Assert.Equal(75d, native.MinHeight);

				checkBox.MinimumWidth = double.NaN;
				checkBox.MinimumHeight = double.NaN;
				handler.UpdateValue(nameof(IView.MinimumWidth));
				handler.UpdateValue(nameof(IView.MinimumHeight));
				Assert.Equal(120d, native.MinWidth);
				Assert.Equal(40d, native.MinHeight);
			});
		}

		[Fact]
		public Task GlyphOnlyCheckBoxInheritsStyleMinimums()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var native = GetNativeCheckBox(CreateHandler(new CheckBoxStub
				{
					MinimumWidth = double.NaN,
					MinimumHeight = double.NaN,
				}));
				native.Style = new Style(typeof(CheckBox))
				{
					Setters =
					{
						new Setter(FrameworkElement.MinWidthProperty, 120d),
						new Setter(FrameworkElement.MinHeightProperty, 40d),
					},
				};
				Assert.Equal(120d, native.MinWidth);
				Assert.Equal(40d, native.MinHeight);
			});
		}

		[Fact]
		public Task NativeCheckBoxStartsAtGlyphOnlySize()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var native = new NativeCheckBoxFactory().CreateNative();
				Assert.Equal(0d, native.MinWidth);
				Assert.Equal(0d, native.MinHeight);
				Assert.Equal(new Microsoft.UI.Xaml.Thickness(0), native.Padding);
			});
		}

		sealed class NativeCheckBoxFactory : CheckBoxHandler
		{
			public CheckBox CreateNative() => base.CreatePlatformView();
		}

		[Fact]
		public Task ClearingContentClipRestoresNativeChildToCheckBoxHost()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var content = new LabelStub { Text = "Content" };
				var handler = CreateHandler(new CheckBoxStub { Content = content });
				var checkBox = GetNativeCheckBox(handler);
				return checkBox.AttachAndRun(() =>
				{
					var native = Assert.IsAssignableFrom<FrameworkElement>(content.Handler.PlatformView);
					var host = Assert.IsAssignableFrom<Panel>(checkBox.Content);
					Assert.Same(host, VisualTreeHelper.GetParent(native));

					content.Clip = new RectangleShapeStub(10, 10);
					content.Handler.UpdateValue(nameof(IView.Clip));
					var wrapper = Assert.IsAssignableFrom<FrameworkElement>(content.Handler.ContainerView);
					Assert.Same(host, VisualTreeHelper.GetParent(wrapper));
					Assert.Same(wrapper, VisualTreeHelper.GetParent(native));

					content.Clip = null;
					content.Handler.UpdateValue(nameof(IView.Clip));
					Assert.Null(content.Handler.ContainerView);
					Assert.Null(VisualTreeHelper.GetParent(wrapper));
					Assert.Same(host, VisualTreeHelper.GetParent(native));
				}, handler.MauiContext);
			});
		}

		[Fact]
		public Task StateBackgroundOverridesOnlyApplyWithContent()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				const string hoverKey = "CheckBoxBackgroundUncheckedPointerOver";
				const string pressedKey = "CheckBoxBackgroundUncheckedPressed";
				var checkBox = new CheckBoxStub { Background = new SolidPaint(Colors.Red) };
				var handler = CreateHandler(checkBox);
				var native = GetNativeCheckBox(handler);

				Assert.Equal(Colors.Red, Assert.IsType<SolidColorBrush>(native.Background).Color.ToColor());
				Assert.DoesNotContain(native.Resources, entry => hoverKey.Equals(entry.Key));
				var originalHover = new SolidColorBrush(Colors.Green.ToWindowsColor());
				native.Resources[hoverKey] = originalHover;

				checkBox.Content = "Label";
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				checkBox.Background = new SolidPaint(Colors.Blue);
				handler.UpdateValue(nameof(IView.Background));
				Assert.Equal(Colors.Blue, Assert.IsType<SolidColorBrush>(native.Resources[hoverKey]).Color.ToColor());
				Assert.Equal(Colors.Blue, Assert.IsType<SolidColorBrush>(native.Resources[pressedKey]).Color.ToColor());

				checkBox.Content = null;
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.Same(originalHover, native.Resources[hoverKey]);
				Assert.DoesNotContain(native.Resources, entry => pressedKey.Equals(entry.Key));
				Assert.Equal(Colors.Blue, Assert.IsType<SolidColorBrush>(native.Background).Color.ToColor());
			});
		}

		[Fact]
		public Task ForegroundFollowsGlyphOnlyContent()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CheckBoxStub { Foreground = new SolidPaint(Colors.Red) };
				var handler = CreateHandler(checkBox);
				var native = GetNativeCheckBox(handler);

				Assert.Equal(Colors.Red, Assert.IsType<SolidColorBrush>(native.Foreground).Color.ToColor());

				checkBox.Content = "Label";
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				checkBox.Foreground = new SolidPaint(Colors.Blue);
				handler.UpdateValue(nameof(ICheckBox.Foreground));
				Assert.Equal(DependencyProperty.UnsetValue, native.ReadLocalValue(Control.ForegroundProperty));

				checkBox.Content = null;
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.Equal(Colors.Blue, Assert.IsType<SolidColorBrush>(native.Foreground).Color.ToColor());
			});
		}

		CheckBox GetNativeCheckBox(CheckBoxHandler checkBoxHandler) =>
			checkBoxHandler.PlatformView;

		bool GetNativeIsChecked(CheckBoxHandler checkBoxHandler) =>
			(bool)GetNativeCheckBox(checkBoxHandler).IsChecked;

		async Task ValidateColor(ICheckBox checkBoxStub, Color color, Action action = null)
		{
			var expected = await GetValueAsync(checkBoxStub, handler =>
			{
				var native = GetNativeCheckBox(handler);
				action?.Invoke();

				var foreground = native.Foreground;

				if (foreground is SolidColorBrush solidColorBrush)
					return solidColorBrush.Color.ToColor();

				return null;
			});

			Assert.Equal(expected, color);
		}
	}
}
