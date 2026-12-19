using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Collection(RunInNewWindowCollection)]
	public partial class CheckBoxTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RemovingCheckBoxDisconnectsHostedSwitchUnlessDisconnectIsManual(bool manualDisconnect)
		{
			var content = new Switch();
			if (manualDisconnect)
				HandlerProperties.SetDisconnectPolicy(content, HandlerDisconnectPolicy.Manual);

			var checkBox = new CheckBox { Content = content };
			var layout = new VerticalStackLayout { Children = { checkBox } };

			return AttachAndRun(layout, _ =>
			{
				for (var i = 0; i < 3; i++)
				{
					var oldHandler = Assert.IsType<SwitchHandler>(content.Handler);
					var oldRoot = Assert.IsAssignableFrom<UIView>(oldHandler.ContainerView);
					Assert.NotNull(oldRoot.Superview);

					Assert.True(layout.Remove(checkBox));
					Assert.Same(checkBox, content.Parent);
					if (manualDisconnect)
					{
						Assert.Same(oldHandler, content.Handler);
						Assert.NotNull(oldHandler.PlatformView);
					}
					else
					{
						Assert.Null(content.Handler);
						Assert.Null(oldHandler.PlatformView);
						Assert.Null(oldRoot.Superview);
					}

					layout.Add(checkBox);
					var currentHandler = Assert.IsType<SwitchHandler>(content.Handler);
					Assert.NotNull(Assert.IsAssignableFrom<UIView>(currentHandler.ContainerView).Superview);
					if (!manualDisconnect)
						Assert.NotSame(oldHandler, currentHandler);
				}

				if (manualDisconnect)
					HandlerProperties.SetDisconnectPolicy(content, HandlerDisconnectPolicy.Automatic);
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