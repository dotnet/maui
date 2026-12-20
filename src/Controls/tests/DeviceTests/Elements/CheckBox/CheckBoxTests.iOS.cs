using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Collection(RunInNewWindowCollection)]
	public partial class CheckBoxTests
	{
		[Fact]
		public Task HostedSwitchStopsObservingWindowNotificationsWhenItsLayoutIsRemoved()
		{
			var content = new Switch();
			var checkBox = new CheckBox { Content = content };
			var inner = new VerticalStackLayout { Children = { checkBox } };
			var layout = new VerticalStackLayout { Children = { inner } };

			return AttachAndRun(layout, _ =>
			{
				var handler = Assert.IsType<SwitchHandler>(content.Handler);
				for (var i = 0; i < 3; i++)
				{
					Assert.True(handler.IsObservingWindowNotifications);
					Assert.True(layout.Remove(inner));
					Assert.Same(inner, checkBox.Parent);
					Assert.False(handler.IsObservingWindowNotifications);

					layout.Add(inner);
					Assert.Same(handler, content.Handler);
				}

				Assert.True(handler.IsObservingWindowNotifications);
				checkBox.Content = null;
				Assert.Null(content.Handler);
				Assert.False(handler.IsObservingWindowNotifications);
			});
		}

		[Fact]
		public Task MovingCheckBoxBetweenLayoutsPreservesHostedWebView()
		{
			var content = new WebView { Source = new HtmlWebViewSource { Html = "<p>Content</p>" } };
			var checkBox = new CheckBox { Content = content };
			var source = new VerticalStackLayout { Children = { checkBox } };
			var destination = new VerticalStackLayout();
			var layout = new VerticalStackLayout { Children = { source, destination } };

			return AttachAndRun(layout, _ =>
			{
				var native = Assert.IsAssignableFrom<WebKit.WKWebView>(content.Handler.PlatformView);
				Assert.NotNull(native.Window);

				Assert.True(source.Remove(checkBox));
				destination.Add(checkBox);

				Assert.Same(checkBox, content.Parent);
				Assert.Same(destination, checkBox.Parent);
				Assert.Same(native, content.Handler.PlatformView);
				Assert.NotNull(native.Window);
			});
		}

		MauiCheckBox GetNativeCheckBox(CheckBoxHandler checkBoxHandler) =>
			checkBoxHandler.PlatformView;

		Task<float> GetPlatformOpacity(CheckBoxHandler checkBoxHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetNativeCheckBox(checkBoxHandler);
				return (float)nativeView.Alpha;
			});
		}

		[Fact("The IsEnabled of a CheckBox should match with native IsEnabled")]
		public async Task CheckBoxIsEnabled()
		{
			var checkBox = new CheckBox();
			checkBox.IsEnabled = false;
			var expectedValue = checkBox.IsEnabled;

			var handler = await CreateHandlerAsync<CheckBoxHandler>(checkBox);
			var nativeView = GetNativeCheckBox(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				var isEnabled = nativeView.Enabled;
				Assert.Equal(expectedValue, isEnabled);
			});
		}

		Task<bool> GetPlatformIsVisible(CheckBoxHandler checkBoxHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetNativeCheckBox(checkBoxHandler);
				return !nativeView.Hidden;
			});
		}
	}
}