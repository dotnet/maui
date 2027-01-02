using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using WinRT;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using NativeButton = Microsoft.UI.Xaml.Controls.Button;
using NativeMenuFlyout = Microsoft.UI.Xaml.Controls.MenuFlyout;
using NativeMenuFlyoutItem = Microsoft.UI.Xaml.Controls.MenuFlyoutItem;
using NativeMenuFlyoutSubItem = Microsoft.UI.Xaml.Controls.MenuFlyoutSubItem;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ButtonMenuTests
	{
		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(true, false, true)]
		[InlineData(true, true, true)]
		public Task MenuItemMappingSeesPreviouslyMappedSiblings(bool primary, bool nested, bool removeFirstDuringMapping) =>
			InvokeOnMainThreadAsync(() =>
			{
				var button = new Button();
				var menu = new MenuFlyout();
				var submenu = new MenuFlyoutSubItem { Text = "More" };
				if (nested)
					menu.Add(submenu);
				IList<IMenuElement> items = nested ? submenu : menu;
				var removed = new MenuFlyoutItem { Text = "Remove me" };
				if (removeFirstDuringMapping)
					items.Add(removed);
				for (var i = 0; i < 3; i++)
					items.Add(new MenuFlyoutItem { Text = "Action" });

				var original = MenuFlyoutItemHandler.Mapper;
				var mapper = new PropertyMapper<IMenuFlyoutItem, IMenuFlyoutItemHandler>(original);
				mapper.AppendToMapping(nameof(IMenuElement.Text), (handler, item) =>
				{
					var nativeItems = nested
						? Assert.IsType<NativeMenuFlyoutSubItem>(item.Parent.Handler.PlatformView).Items
						: Assert.IsType<NativeMenuFlyout>(item.Parent.Handler.PlatformView).Items;
					handler.PlatformView.Text = $"{nativeItems.Count + 1}: {item.Text}";
					if (ReferenceEquals(item, removed))
						Assert.True(items.Remove(removed));
				});
				MenuFlyoutItemHandler.Mapper = mapper;
				try
				{
					if (primary)
						FlyoutBase.SetMenu(button, menu);
					else
						FlyoutBase.SetContextFlyout(button, menu);

					var handler = CreateHandler<ButtonHandler>(button);
					try
					{
						var nativeFlyout = Assert.IsType<NativeMenuFlyout>(
							primary ? handler.PlatformView.Flyout : handler.PlatformView.ContextFlyout);
						var nativeItems = nested ? Assert.IsType<NativeMenuFlyoutSubItem>(Assert.Single(nativeFlyout.Items)).Items : nativeFlyout.Items;
						Assert.Collection(nativeItems,
							item => Assert.Equal("1: Action", Assert.IsType<NativeMenuFlyoutItem>(item).Text),
							item => Assert.Equal("2: Action", Assert.IsType<NativeMenuFlyoutItem>(item).Text),
							item => Assert.Equal("3: Action", Assert.IsType<NativeMenuFlyoutItem>(item).Text));
						if (removeFirstDuringMapping)
							Assert.Null(removed.Handler);
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
						menu.Handler?.DisconnectHandler();
					}
				}
				finally
				{
					MenuFlyoutItemHandler.Mapper = original;
				}
			});

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, false, true)]
		[InlineData(false, true, false)]
		[InlineData(false, true, true)]
		[InlineData(true, false, false)]
		[InlineData(true, false, true)]
		[InlineData(true, true, false)]
		[InlineData(true, true, true)]
		public Task RemovingItemDuringDisconnectDoesNotInterruptTeardown(bool imageButton, bool nested, bool disconnectOwner) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				var first = new MenuFlyoutItem { Text = "First" };
				var remaining = new MenuFlyoutItem { Text = "Remaining" };
				var menu = new MenuFlyout();
				var submenu = new MenuFlyoutSubItem { Text = "More" };
				if (nested)
					menu.Add(submenu);
				IList<IMenuElement> items = nested ? submenu : menu;
				items.Add(first);
				items.Add(remaining);
				var removed = disconnectOwner ? remaining : first;
				first.HandlerChanged += (_, _) =>
				{
					if (first.Handler is null)
						Assert.True(items.Remove(removed));
				};

				FlyoutBase.SetMenu(button, menu);
				IViewHandler handler = imageButton ? CreateHandler<ImageButtonHandler>(button) : CreateHandler<ButtonHandler>(button);
				try
				{
					Assert.NotNull(first.Handler);
					Assert.NotNull(remaining.Handler);
					if (disconnectOwner)
					{
						handler.DisconnectHandler();
						Assert.Null(button.Handler);
					}
					else
					{
						button.ClearValue(FlyoutBase.MenuProperty);
					}
					Assert.DoesNotContain(removed, items);
					Assert.Null(first.Handler);
					Assert.Null(remaining.Handler);
					Assert.Null(menu.Handler);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task OpenFlyoutDoesNotDispatchWhileOwnerIsDisabled(bool imageButton, bool useCanExecute)
		{
			var commands = 0;
			var clicks = 0;
			var canExecute = true;
			var ownerCommand = new Command(() => { }, () => canExecute);
			View button = imageButton ? new ImageButton { Command = ownerCommand } : new Button { Command = ownerCommand };
			var item = new MenuFlyoutItem { Text = "Open", Command = new Command(() => commands++) };
			item.Clicked += (_, _) => clicks++;
			var menu = new MenuFlyout { item };
			FlyoutBase.SetMenu(button, menu);
			return imageButton
				? CreateHandlerAndAddToWindow<ImageButtonHandler>(button, CheckFlyout)
				: CreateHandlerAndAddToWindow<ButtonHandler>(button, CheckFlyout);

			async Task CheckFlyout(IViewHandler handler)
			{
				var native = Assert.IsAssignableFrom<NativeButton>(handler.PlatformView);
				var invokeButton = Assert.IsAssignableFrom<IInvokeProvider>(
					new ButtonAutomationPeer(native).GetPattern(PatternInterface.Invoke));
				var flyout = Assert.IsType<NativeMenuFlyout>(native.Flyout);
				var nativeItem = Assert.IsType<NativeMenuFlyoutItem>(Assert.Single(flyout.Items));
				var nativeClicks = 0;
				var closed = 0;
				nativeItem.Click += (_, _) => nativeClicks++;
				flyout.Closed += (_, _) => closed++;
				try
				{
					invokeButton.Invoke();
					await AssertEventually(() => flyout.IsOpen && nativeItem.IsLoaded);
					var peer = FrameworkElementAutomationPeer.CreatePeerForElement(nativeItem);
					SetEnabled(false);
					Assert.False(button.IsEnabled);
					Assert.True(item.IsEnabled);
					Assert.True(peer.IsEnabled());
					Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();
					// WinUI can report IsOpen == false before completing the native close.
					await AssertEventually(() => nativeClicks == 1 && closed == 1);
					Assert.Equal(0, commands);
					Assert.Equal(0, clicks);

					SetEnabled(true);
					Assert.True(native.IsEnabled);
					invokeButton.Invoke();
					await AssertEventually(() => flyout.IsOpen && nativeItem.IsLoaded);
					peer = FrameworkElementAutomationPeer.CreatePeerForElement(nativeItem);
					Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();
					await AssertEventually(() => nativeClicks == 2 && closed == 2);
					Assert.Equal(1, commands);
					Assert.Equal(1, clicks);
				}
				finally
				{
					flyout.Hide();
					await AssertEventually(() => !flyout.IsOpen);
					button.ClearValue(FlyoutBase.MenuProperty);
				}
			}

			void SetEnabled(bool value)
			{
				if (useCanExecute)
				{
					canExecute = value;
					ownerCommand.ChangeCanExecute();
				}
				else
				{
					button.IsEnabled = value;
				}
			}
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		[InlineData(false, true, true)]
		public Task RemovingItemDuringHandlerAttachmentKeepsOnlyRemainingItem(bool imageButton, bool nested, bool removeSibling) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				IViewHandler handler = imageButton ? CreateHandler<ImageButtonHandler>(button) : CreateHandler<ButtonHandler>(button);
				var native = Assert.IsAssignableFrom<NativeButton>(handler.PlatformView);
				var menu = new MenuFlyout();
				var submenu = new MenuFlyoutSubItem { Text = "More" };
				if (nested)
					menu.Add(submenu);

				IList<IMenuElement> items = nested ? submenu : menu;
				var removed = new MenuFlyoutItem { Text = "Remove me" };
				var remaining = new MenuFlyoutItem { Text = "Keep me" };
				items.Add(removed);
				items.Add(remaining);
				var attaching = removeSibling ? remaining : removed;
				attaching.HandlerChanged += (_, _) =>
				{
					if (attaching.Handler is not null)
						Assert.True(items.Remove(removed));
				};

				try
				{
					FlyoutBase.SetMenu(button, menu);
					var nativeMenu = Assert.IsType<NativeMenuFlyout>(native.Flyout);
					var nativeItems = nested ? Assert.IsType<NativeMenuFlyoutSubItem>(Assert.Single(nativeMenu.Items)).Items : nativeMenu.Items;
					Assert.Equal("Keep me", Assert.IsType<NativeMenuFlyoutItem>(Assert.Single(nativeItems)).Text);
					Assert.Null(removed.Handler);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ClearingMenuDuringFlyoutAttachmentPreservesOriginalFlyout(bool imageButton) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				IViewHandler handler = imageButton ? CreateHandler<ImageButtonHandler>(button) : CreateHandler<ButtonHandler>(button);
				var native = Assert.IsAssignableFrom<NativeButton>(handler.PlatformView);
				var original = new NativeMenuFlyout();
				native.Flyout = original;

				var obsolete = new MenuFlyout { new MenuFlyoutItem { Text = "Obsolete" } };
				obsolete.HandlerChanged += (_, _) =>
				{
					if (obsolete.Handler is not null)
						button.ClearValue(FlyoutBase.MenuProperty);
				};

				try
				{
					FlyoutBase.SetMenu(button, obsolete);
					Assert.Null(FlyoutBase.GetMenu(button));
					Assert.Same(original, native.Flyout);
					Assert.Null(obsolete.Handler);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ReplacingMenuDuringInitialHandlerMappingKeepsReplacementFlyout(bool imageButton) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				var obsolete = new MenuFlyout { new MenuFlyoutItem { Text = "Obsolete" } };
				var replacement = new MenuFlyout { new MenuFlyoutItem { Text = "Replacement" } };
				FlyoutBase.SetMenu(button, obsolete);
				obsolete.HandlerChanged += (_, _) =>
				{
					if (obsolete.Handler is not null)
						FlyoutBase.SetMenu(button, replacement);
				};

				IViewHandler handler = imageButton ? CreateHandler<ImageButtonHandler>(button) : CreateHandler<ButtonHandler>(button);
				try
				{
					var native = Assert.IsAssignableFrom<NativeButton>(handler.PlatformView);
					Assert.Same(replacement, FlyoutBase.GetMenu(button));
					Assert.Same(replacement.Handler.PlatformView, native.Flyout);
					Assert.Null(obsolete.Handler);

					button.ClearValue(FlyoutBase.MenuProperty);
					Assert.Null(native.Flyout);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task NativeActivationUsesReplacementMenu(bool imageButton, bool useSubmenu)
		{
			var commandCount = 0;
			var clickCount = 0;
			var firstCount = 0;
			var replacementCount = 0;
			var disabledCount = 0;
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
					var replacementMenu = new MenuFlyout();
					if (useSubmenu)
					{
						var submenu = new MenuFlyoutSubItem { Text = "More" };
						submenu.Add(replacementItem);
						var disabledSubmenu = new MenuFlyoutSubItem { Text = "Unavailable submenu", IsEnabled = false };
						disabledSubmenu.Add(new MenuFlyoutItem { Text = "Unavailable child", Command = new Command(() => disabledCount++) });
						replacementMenu.Add(submenu);
						replacementMenu.Add(new MenuFlyoutItem
						{
							Text = "Unavailable action",
							IsEnabled = false,
							Command = new Command(() => disabledCount++)
						});
						replacementMenu.Add(disabledSubmenu);
					}
					else
					{
						replacementMenu.Add(replacementItem);
					}

					FlyoutBase.SetMenu(button, replacementMenu);
					await AssertEventually(() => !first.IsOpen, message: "Replacing the menu did not close the previous flyout.");
					replacement = Assert.IsType<NativeMenuFlyout>(nativeButton.Flyout);
					Assert.NotSame(first, replacement);

					Assert.False(replacement.IsOpen);
					invokeButton.Invoke();
					NativeMenuFlyoutItem item;
					if (useSubmenu)
					{
						Assert.Equal(3, replacement.Items.Count);
						var submenu = Assert.IsType<NativeMenuFlyoutSubItem>(replacement.Items[0]);
						var disabledItem = Assert.IsType<NativeMenuFlyoutItem>(replacement.Items[1]);
						var disabledSubmenu = Assert.IsType<NativeMenuFlyoutSubItem>(replacement.Items[2]);
						await AssertEventually(() => replacement.IsOpen && submenu.IsLoaded &&
							disabledItem.IsLoaded && disabledSubmenu.IsLoaded);
						Assert.Equal("More", submenu.Text);
						var disabledItemPeer = FrameworkElementAutomationPeer.CreatePeerForElement(disabledItem);
						Assert.False(disabledItemPeer.IsEnabled());
						var invokeDisabled = Assert.IsAssignableFrom<IInvokeProvider>(disabledItemPeer.GetPattern(PatternInterface.Invoke));
						var error = Record.Exception(() => invokeDisabled.Invoke());
						Assert.NotNull(error);
						const int elementNotEnabled = unchecked((int)0x80040200);
						Assert.Equal(elementNotEnabled, error.HResult);

						var disabledSubmenuPeer = FrameworkElementAutomationPeer.CreatePeerForElement(disabledSubmenu);
						Assert.False(disabledSubmenuPeer.IsEnabled());
						// WinRT can project the submenu peer as its base automation peer type.
						var disabledExpand = disabledSubmenuPeer.GetPattern(PatternInterface.ExpandCollapse).As<IExpandCollapseProvider>();
						Assert.Equal(ExpandCollapseState.Collapsed, disabledExpand.ExpandCollapseState);
						Assert.False(Assert.Single(disabledSubmenu.Items).IsLoaded);

						item = Assert.IsType<NativeMenuFlyoutItem>(Assert.Single(submenu.Items));
						var submenuPeer = FrameworkElementAutomationPeer.CreatePeerForElement(submenu);
						var expand = submenuPeer.GetPattern(PatternInterface.ExpandCollapse).As<IExpandCollapseProvider>();
						expand.Expand();
						await AssertEventually(() => expand.ExpandCollapseState == ExpandCollapseState.Expanded && item.IsLoaded);
					}
					else
					{
						item = Assert.IsType<NativeMenuFlyoutItem>(Assert.Single(replacement.Items));
					}

					await AssertEventually(() => replacement.IsOpen && item.IsLoaded, message: "Activating the button did not present the replacement item.");
					Assert.Equal("Replacement", item.Text);
					var itemPeer = FrameworkElementAutomationPeer.CreatePeerForElement(item);
					Assert.IsAssignableFrom<IInvokeProvider>(itemPeer.GetPattern(PatternInterface.Invoke)).Invoke();
					await AssertEventually(() => replacementCount > 0 && !replacement.IsOpen);
					Assert.Equal(1, replacementCount);
					Assert.Equal(1, itemClickCount);
					Assert.Equal(0, firstCount);
					Assert.Equal(0, disabledCount);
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
