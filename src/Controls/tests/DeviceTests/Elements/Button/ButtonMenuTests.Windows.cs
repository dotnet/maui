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
		[InlineData(false)]
		[InlineData(true)]
		public Task NativeActivationUsesReplacementMenu(bool imageButton)
		{
			var commandCount = 0;
			var clickCount = 0;
			var firstCount = 0;
			var replacementCount = 0;
			var itemClickCount = 0;
			var command = new Command(() => commandCount++);
			View button;
			if (imageButton)
			{
				var image = new ImageButton { Command = command };
				image.Clicked += (_, _) => clickCount++;
				button = image;
			}
			else
			{
				var text = new Button { Text = "Menu", Command = command };
				text.Clicked += (_, _) => clickCount++;
				button = text;
			}

			FlyoutBase.SetMenu(button, new MenuFlyout
			{
				new MenuFlyoutItem { Text = "First", Command = new Command(() => firstCount++) }
			});

			return imageButton
				? CreateHandlerAndAddToWindow<ImageButtonHandler>(button, CheckPrimaryFlyout)
				: CreateHandlerAndAddToWindow<ButtonHandler>(button, CheckPrimaryFlyout);

			async Task CheckPrimaryFlyout(IViewHandler handler)
			{
				var nativeButton = Assert.IsAssignableFrom<NativeButton>(handler.PlatformView);
				var buttonPeer = new ButtonAutomationPeer(nativeButton);
				var invokeButton = Assert.IsAssignableFrom<IInvokeProvider>(buttonPeer.GetPattern(PatternInterface.Invoke));
				var first = Assert.IsType<NativeMenuFlyout>(nativeButton.Flyout);
				NativeMenuFlyout replacement = null;

				try
				{
					var firstItem = Assert.IsType<NativeMenuFlyoutItem>(Assert.Single(first.Items));
					Assert.False(first.IsOpen);
					invokeButton.Invoke();
					await AssertEventually(() => first.IsOpen && firstItem.IsLoaded, message: "Activating the button did not open the primary flyout.");
					Assert.Equal("First", firstItem.Text);

					var replacementItem = new MenuFlyoutItem
					{
						Text = "Replacement",
						Command = new Command(() => replacementCount++)
					};
					replacementItem.Clicked += (_, _) => itemClickCount++;
					FlyoutBase.SetMenu(button, new MenuFlyout { replacementItem });
					await AssertEventually(() => !first.IsOpen, message: "Replacing the menu did not close the previous flyout.");
					replacement = Assert.IsType<NativeMenuFlyout>(nativeButton.Flyout);
					Assert.NotSame(first, replacement);

					Assert.False(replacement.IsOpen);
					invokeButton.Invoke();
					var item = Assert.IsType<NativeMenuFlyoutItem>(Assert.Single(replacement.Items));
					await AssertEventually(() => replacement.IsOpen && item.IsLoaded, message: "Activating the button did not present the replacement item.");
					Assert.Equal("Replacement", item.Text);
					var itemPeer = FrameworkElementAutomationPeer.CreatePeerForElement(item);
					Assert.IsAssignableFrom<IInvokeProvider>(itemPeer.GetPattern(PatternInterface.Invoke)).Invoke();
					await AssertEventually(() => replacementCount > 0 && !replacement.IsOpen);
					Assert.Equal(1, replacementCount);
					Assert.Equal(1, itemClickCount);
					Assert.Equal(0, firstCount);
					Assert.Equal(0, commandCount);
					Assert.Equal(0, clickCount);

					button.ClearValue(FlyoutBase.MenuProperty);
					Assert.Null(nativeButton.Flyout);
					invokeButton.Invoke();
					await AssertEventually(() => commandCount > 0 && clickCount > 0);
					Assert.Equal(1, commandCount);
					Assert.Equal(1, clickCount);
				}
				finally
				{
					button.ClearValue(FlyoutBase.MenuProperty);
					first.Hide();
					replacement?.Hide();
					await AssertEventually(() => !first.IsOpen && replacement?.IsOpen != true);
				}
			}
		}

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
