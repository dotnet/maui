using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using NativeButton = Microsoft.UI.Xaml.Controls.Button;
using NativeMenuFlyout = Microsoft.UI.Xaml.Controls.MenuFlyout;
using NativeMenuFlyoutItem = Microsoft.UI.Xaml.Controls.MenuFlyoutItem;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ButtonMenuTests
	{
		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task ClearingOrReplacingPrimaryMenuKeepsSharedContextFlyoutConnected(bool imageButton, bool replaceMenu)
		{
			View button = imageButton ? new ImageButton() : new Button();
			var selected = 0;
			var item = new MenuFlyoutItem { Text = "Action", Command = new Command(() => selected++) };
			var menu = new MenuFlyout { item };
			FlyoutBase.SetContextFlyout(button, menu);
			FlyoutBase.SetMenu(button, menu);

			return imageButton
				? CreateHandlerAndAddToWindow<ImageButtonHandler>(button, CheckContextFlyout)
				: CreateHandlerAndAddToWindow<ButtonHandler>(button, CheckContextFlyout);

			async Task CheckContextFlyout(IViewHandler handler)
			{
				var nativeButton = Assert.IsAssignableFrom<NativeButton>(handler.PlatformView);
				var nativeMenu = Assert.IsType<NativeMenuFlyout>(nativeButton.ContextFlyout);
				var nativeItem = Assert.IsType<NativeMenuFlyoutItem>(Assert.Single(nativeMenu.Items));
				Assert.Same(nativeMenu, nativeButton.Flyout);

				try
				{
					if (replaceMenu)
					{
						FlyoutBase.SetMenu(button, new MenuFlyout { new MenuFlyoutItem { Text = "Replacement" } });
						var replacement = Assert.IsType<NativeMenuFlyout>(nativeButton.Flyout);
						Assert.Equal("Replacement", Assert.IsType<NativeMenuFlyoutItem>(Assert.Single(replacement.Items)).Text);
					}
					else
					{
						button.ClearValue(FlyoutBase.MenuProperty);
						Assert.NotSame(nativeMenu, nativeButton.Flyout);
					}

					Assert.Same(nativeMenu, nativeButton.ContextFlyout);
					Assert.Same(nativeMenu, menu.Handler?.PlatformView);
					Assert.Same(nativeItem, item.Handler?.PlatformView);

					FlyoutBase.ShowContextFlyout(button);
					await AssertEventually(() => nativeMenu.IsOpen && nativeItem.IsLoaded);
					var peer = FrameworkElementAutomationPeer.CreatePeerForElement(nativeItem);
					Assert.IsAssignableFrom<IInvokeProvider>(peer).Invoke();
					await AssertEventually(() => selected > 0);
					Assert.Equal(1, selected);
				}
				finally
				{
					nativeMenu.Hide();
					await AssertEventually(() => !nativeMenu.IsOpen);
					button.ClearValue(FlyoutBase.MenuProperty);
					FlyoutBase.SetContextFlyout(button, null);
					menu.Handler?.DisconnectHandler();
				}
			}
		}
	}
}
