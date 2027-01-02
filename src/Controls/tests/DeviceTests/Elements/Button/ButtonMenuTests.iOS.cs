#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ButtonMenuTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ContextMenuActionStillResetsAttributesWhenEnabledChanges(bool sharedWithPrimaryMenu) =>
			InvokeOnMainThreadAsync(() =>
			{
				var item = new MenuFlyoutItem { Text = "Open" };
				var menu = new MenuFlyout { item };
				var button = new Button();
				FlyoutBase.SetContextFlyout(button, menu);
				if (sharedWithPrimaryMenu)
					FlyoutBase.SetMenu(button, menu);

				var handler = item.ToHandler(MauiContext);
				try
				{
					var action = Assert.IsType<UIAction>(handler.PlatformView);
					action.Attributes = UIMenuElementAttributes.Hidden;
					item.IsEnabled = false;
					Assert.Equal(UIMenuElementAttributes.Disabled, action.Attributes);
					item.IsEnabled = true;
					Assert.Equal((UIMenuElementAttributes)0, action.Attributes);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			});

		[Fact]
		public Task FreshAppleSubmenuSnapshotsHandlerlessItem() =>
			InvokeOnMainThreadAsync(() =>
			{
				var item = new HandlerlessMenuItem();
				var submenu = new MenuFlyoutSubItem { Text = "More" };
				submenu.Add(item);
				var menu = new MenuFlyout { submenu };
				var button = new Button();
				FlyoutBase.SetMenu(button, menu);
				Assert.Null(submenu.Handler);

				IMenuElement? selected = null;
				var section = Assert.IsType<UIMenu>(Assert.Single(
					ButtonMenu.CreateElements(menu, MauiContext, true, value => selected = value)));
				var snapshot = Assert.IsType<UIMenu>(Assert.Single(section.Children));
				var action = Assert.IsType<UIAction>(Assert.Single(snapshot.Children));
				Assert.Equal("Open", action.Title);
				Assert.IsType<MenuFlyoutSubItemHandler>(submenu.Handler);
				Assert.Null(item.Handler);
				using var sender = new UIButton();
				sender.SendAction(action);
				Assert.Same(item, selected);
				GC.KeepAlive(button);
			});

		[Fact]
		public Task FreshAppleContextSubmenuStillRequiresChildHandlers() =>
			InvokeOnMainThreadAsync(() =>
			{
				var submenu = new MenuFlyoutSubItem { new HandlerlessMenuItem() };
				var button = new Button();
				FlyoutBase.SetContextFlyout(button, new MenuFlyout { submenu });
				Assert.Throws<HandlerNotFoundException>(() => submenu.ToHandler(MauiContext));
				GC.KeepAlive(button);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task AppleMenuSnapshotSurvivesRemovalDuringHandlerAttachment(bool nested) =>
			InvokeOnMainThreadAsync(() =>
			{
				var removed = new MenuFlyoutItem { Text = "Remove" };
				var kept = new MenuFlyoutItem { Text = "Keep" };
				var menu = new MenuFlyout();
				var submenu = new MenuFlyoutSubItem { Text = "More" };
				System.Collections.Generic.IList<IMenuElement> items = nested ? submenu : menu;
				items.Add(removed);
				items.Add(kept);
				if (nested)
					menu.Add(submenu);
				FlyoutBase.SetMenu(new Button(), menu);
				removed.HandlerChanged += (_, _) =>
				{
					if (removed.Handler is not null)
						Assert.True(items.Remove(removed));
				};

				IMenuElement? selected = null;
				var first = GetSnapshotActions();
				Assert.Equal(new[] { "Remove", "Keep" }, first.Select(action => action.Title));
				using var sender = new UIButton();
				sender.SendAction(first[0]);
				Assert.Null(selected);
				sender.SendAction(first[1]);
				Assert.Same(kept, selected);
				Assert.Equal("Keep", Assert.Single(GetSnapshotActions()).Title);
				GC.KeepAlive(menu);

				UIAction[] GetSnapshotActions()
				{
					var section = Assert.IsType<UIMenu>(Assert.Single(
						ButtonMenu.CreateElements(menu, MauiContext, true, item => selected = item)));
					return (nested ? Assert.IsType<UIMenu>(Assert.Single(section.Children)).Children : section.Children)
						.Cast<UIAction>().ToArray();
				}
			});

		[Fact]
		public Task AppleMenuSnapshotOmitsUnsupportedIcons() =>
			InvokeOnMainThreadAsync(() =>
			{
				var submenu = new MenuFlyoutSubItem { Text = "More" };
				submenu.Add(new MenuFlyoutItem
				{
					Text = "Open",
					IconImageSource = ImageSource.FromStream(() => Stream.Null)
				});
				var menu = new MenuFlyout
				{
					submenu,
					new MenuFlyoutItem
					{
						Text = "Disabled",
						IsEnabled = false,
						IconImageSource = new UriImageSource { Uri = new System.Uri("https://example.invalid/icon.png") }
					}
				};

				var section = Assert.IsType<UIMenu>(Assert.Single(ButtonMenu.CreateElements(menu, MauiContext, true, static _ => { })));
				Assert.Collection(section.Children,
					element =>
					{
						var more = Assert.IsType<UIMenu>(element);
						var open = Assert.IsType<UIAction>(Assert.Single(more.Children));
						Assert.Equal("Open", open.Title);
						Assert.Null(open.Image);
					},
					element =>
					{
						var disabled = Assert.IsType<UIAction>(element);
						Assert.Equal("Disabled", disabled.Title);
						Assert.Null(disabled.Image);
						Assert.Equal(UIMenuElementAttributes.Disabled, disabled.Attributes);
					});
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task AppleMenuSnapshotsKeepSourceMappingAttributes(bool imageButton) =>
			InvokeOnMainThreadAsync(() =>
			{
				var originalMapper = MenuFlyoutItemHandler.Mapper;
				var mapper = new PropertyMapper<IMenuFlyoutItem, IMenuFlyoutItemHandler>(originalMapper);
				mapper.AppendToMapping(nameof(IMenuElement.Source), (handler, _) =>
					Assert.IsType<UIAction>(handler.PlatformView).Attributes |= UIMenuElementAttributes.Destructive);
				MenuFlyoutItemHandler.Mapper = mapper;
				try
				{
					var clicks = 0;
					View button = imageButton ? new ImageButton() : new Button();
					var item = new MenuFlyoutItem { Text = "Delete", IsEnabled = false };
					var menu = new MenuFlyout { item };
					FlyoutBase.SetMenu(button, menu);
					var first = GetAction();
					item.Text = "Remove";
					item.IsEnabled = true;
					var second = GetAction();

					Assert.Equal("Delete", first.Title);
					Assert.Equal("Remove", second.Title);
					Assert.Equal(UIMenuElementAttributes.Destructive | UIMenuElementAttributes.Disabled, first.Attributes);
					Assert.Equal(UIMenuElementAttributes.Destructive, second.Attributes);
					Assert.NotEqual(Assert.IsType<UIAction>(item.Handler.PlatformView).Handle, second.Handle);

					using var sender = new UIButton();
					sender.SendAction(second);
					Assert.Equal(1, clicks);
					menu.Remove(item);
					sender.SendAction(second);
					Assert.Equal(1, clicks);
					GC.KeepAlive(item);
					GC.KeepAlive(menu);

					UIAction GetAction()
					{
						var section = Assert.IsType<UIMenu>(Assert.Single(ButtonMenu.CreateElements(menu, MauiContext, true, _ => clicks++)));
						return Assert.IsType<UIAction>(Assert.Single(section.Children));
					}
				}
				finally
				{
					MenuFlyoutItemHandler.Mapper = originalMapper;
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task AppleMenuSnapshotsFollowIsDestructive(bool imageButton) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				var item = new MenuFlyoutItem { Text = "Delete", IsDestructive = true, IsEnabled = false };
				var menu = new MenuFlyout { item };
				FlyoutBase.SetMenu(button, menu);

				Assert.Equal(UIMenuElementAttributes.Destructive | UIMenuElementAttributes.Disabled, GetAction().Attributes);
				item.IsEnabled = true;
				Assert.Equal(UIMenuElementAttributes.Destructive, GetAction().Attributes);
				item.IsDestructive = false;
				Assert.Equal((UIMenuElementAttributes)0, GetAction().Attributes);
				GC.KeepAlive(button);

				UIAction GetAction()
				{
					var section = Assert.IsType<UIMenu>(Assert.Single(ButtonMenu.CreateElements(menu, MauiContext, true, _ => { })));
					return Assert.IsType<UIAction>(Assert.Single(section.Children));
				}
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task AppleMenuSnapshotsApplySubmenuMappings(bool imageButton, bool withSeparator) =>
			InvokeOnMainThreadAsync(() =>
			{
				var originalMapper = MenuFlyoutSubItemHandler.Mapper;
				var mapper = new PropertyMapper<IMenuFlyoutSubItem, IMenuFlyoutSubItemHandler>(originalMapper);
				mapper.AppendToMapping("DisableDeleteAction", (handler, _) =>
				{
					var children = handler.PlatformView.Children;
					var actions = withSeparator ? children.Cast<UIMenu>().SelectMany(section => section.Children) : children;
					foreach (var action in actions.OfType<UIAction>().Where(action => action.Title == "Delete"))
						action.Attributes |= UIMenuElementAttributes.Disabled;
				});
				MenuFlyoutSubItemHandler.Mapper = mapper;
				try
				{
					View button = imageButton ? new ImageButton() : new Button();
					var delete = new MenuFlyoutItem { Text = "Delete" };
					var open = new MenuFlyoutItem { Text = "Open" };
					var submenu = new MenuFlyoutSubItem { Text = "More" };
					submenu.Add(delete);
					if (withSeparator)
						submenu.Add(new MenuFlyoutSeparator());
					submenu.Add(open);
					var menu = new MenuFlyout { submenu };
					FlyoutBase.SetMenu(button, menu);

					IMenuElement? selected = null;
					using var sender = new UIButton();
					var first = GetActions();
					sender.SendAction(first.Delete);
					Assert.Null(selected);
					sender.SendAction(first.Open);
					Assert.Same(open, selected);

					delete.IsEnabled = false;
					delete.IsEnabled = true;
					selected = null;
					var reopened = GetActions();
					Assert.NotEqual(first.Delete.Handle, reopened.Delete.Handle);
					sender.SendAction(reopened.Delete);
					Assert.Null(selected);
					sender.SendAction(reopened.Open);
					Assert.Same(open, selected);
					GC.KeepAlive(menu);

					(UIAction Delete, UIAction Open) GetActions()
					{
						var section = Assert.IsType<UIMenu>(Assert.Single(
							ButtonMenu.CreateElements(menu, MauiContext, true, item => selected = item)));
						var snapshot = Assert.IsType<UIMenu>(Assert.Single(section.Children));
						var children = snapshot.Children;
						var actions = children.SelectMany(child => child is UIMenu group ? group.Children : new[] { child })
							.Cast<UIAction>().ToArray();
						Assert.Equal(2, actions.Length);
						Assert.True(delete.IsEnabled);
						Assert.Equal(UIMenuElementAttributes.Disabled, actions[0].Attributes);
						Assert.Equal((UIMenuElementAttributes)0, actions[1].Attributes);
						Assert.NotEqual(Assert.IsType<UIMenu>(submenu.Handler.PlatformView).Handle, snapshot.Handle);
						Assert.NotEqual(Assert.IsType<UIAction>(delete.Handler.PlatformView).Handle, actions[0].Handle);
						return (actions[0], actions[1]);
					}
				}
				finally
				{
					MenuFlyoutSubItemHandler.Mapper = originalMapper;
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task AppleDeferredMenuActionsDispatchWithoutInvokingButtonCommand(bool imageButton) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				var buttonCommands = 0;
				var buttonClicks = 0;
				button.SetValue(Button.CommandProperty, new Command(() => buttonCommands++));
				if (button is Button text)
					text.Clicked += (_, _) => buttonClicks++;
				else if (button is ImageButton image)
					image.Clicked += (_, _) => buttonClicks++;

				var selections = 0;
				var disabledSelections = 0;
				var submenu = new MenuFlyoutSubItem { Text = "More" };
				var openItem = new MenuFlyoutItem { Text = "Open", Command = new Command(() => selections++) };
				var itemClicks = 0;
				openItem.Clicked += (_, _) => itemClicks++;
				submenu.Add(openItem);
				submenu.Add(new MenuFlyoutItem
				{
					Text = "Unavailable",
					IsEnabled = false,
					Command = new Command(() => disabledSelections++)
				});
				var menu = new MenuFlyout { submenu };
				FlyoutBase.SetMenu(button, menu);
				IViewHandler handler = imageButton ? CreateHandler<ImageButtonHandler>(button) : CreateHandler<ButtonHandler>(button);
				try
				{
					var native = Assert.IsAssignableFrom<UIButton>(handler.PlatformView);
					native.SendActionForControlEvents(UIControlEvent.TouchUpInside);
					var section = Assert.IsType<UIMenu>(Assert.Single(ButtonMenu.ResolveElements(new(menu), new(handler))));
					var snapshot = Assert.IsType<UIMenu>(Assert.Single(section.Children));
					var open = Assert.IsType<UIAction>(snapshot.Children[0]);
					var unavailable = Assert.IsType<UIAction>(snapshot.Children[1]);
					Assert.True(unavailable.Attributes.HasFlag(UIMenuElementAttributes.Disabled));
					native.SendAction(open);
					native.SendAction(unavailable);
					Assert.Equal(1, selections);
					Assert.Equal(1, itemClicks);
					Assert.Equal(0, disabledSelections);
					Assert.Equal(0, buttonCommands);
					Assert.Equal(0, buttonClicks);

					button.IsEnabled = false;
					Assert.Same(menu, FlyoutBase.GetMenu(button));
					Assert.True(openItem.IsEnabled);
					native.SendAction(open);
					Assert.Equal(1, selections);
					Assert.Equal(1, itemClicks);

					button.IsEnabled = true;
					native.SendAction(open);
					Assert.Equal(2, selections);
					Assert.Equal(2, itemClicks);

					var replacement = new MenuFlyout { new MenuFlyoutItem { Text = "Replacement" } };
					FlyoutBase.SetMenu(button, replacement);
					Assert.Empty(ButtonMenu.ResolveElements(new(menu), new(handler)));
					native.SendAction(open);
					Assert.Equal(2, selections);
					Assert.Equal(2, itemClicks);
					var newSection = Assert.IsType<UIMenu>(Assert.Single(ButtonMenu.ResolveElements(new(replacement), new(handler))));
					Assert.Equal("Replacement", Assert.IsType<UIAction>(Assert.Single(newSection.Children)).Title);

					button.ClearValue(FlyoutBase.MenuProperty);
					native.SendActionForControlEvents(UIControlEvent.TouchUpInside);
					Assert.Equal(1, buttonCommands);
					Assert.Equal(1, buttonClicks);
					GC.KeepAlive(menu);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task AppleDisabledSubmenuIsNotNavigable(bool imageButton) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				var selections = 0;
				var submenu = new MenuFlyoutSubItem { Text = "More", IsEnabled = false };
				submenu.Add(new MenuFlyoutItem { Text = "Open", Command = new Command(() => selections++) });
				var menu = new MenuFlyout { submenu };
				FlyoutBase.SetMenu(button, menu);
				IViewHandler handler = imageButton ? CreateHandler<ImageButtonHandler>(button) : CreateHandler<ButtonHandler>(button);
				try
				{
					var native = Assert.IsAssignableFrom<UIButton>(handler.PlatformView);
					var section = Assert.IsType<UIMenu>(Assert.Single(ButtonMenu.ResolveElements(new(menu), new(handler))));
					var disabled = Assert.IsType<UIAction>(Assert.Single(section.Children));
					Assert.Equal("More", disabled.Title);
					Assert.True(disabled.Attributes.HasFlag(UIMenuElementAttributes.Disabled));
					native.SendAction(disabled);
					Assert.Equal(0, selections);

					submenu.IsEnabled = true;
					section = Assert.IsType<UIMenu>(Assert.Single(ButtonMenu.ResolveElements(new(menu), new(handler))));
					var enabled = Assert.IsType<UIMenu>(Assert.Single(section.Children));
					var open = Assert.IsType<UIAction>(Assert.Single(enabled.Children));
					Assert.False(open.Attributes.HasFlag(UIMenuElementAttributes.Disabled));
					native.SendAction(open);
					Assert.Equal(1, selections);
					GC.KeepAlive(menu);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task AppleStaleChildActionDoesNotDispatchWhileSubmenuIsDisabled(bool imageButton) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				var clicks = 0;
				var item = new HandlerlessMenuItem(() => clicks++);
				var submenu = new MenuFlyoutSubItem { Text = "More" };
				submenu.Add(item);
				var menu = new MenuFlyout { submenu };
				FlyoutBase.SetMenu(button, menu);
				IViewHandler handler = imageButton ? CreateHandler<ImageButtonHandler>(button) : CreateHandler<ButtonHandler>(button);
				try
				{
					var native = Assert.IsAssignableFrom<UIButton>(handler.PlatformView);
					var section = Assert.IsType<UIMenu>(Assert.Single(ButtonMenu.ResolveElements(new(menu), new(handler))));
					var snapshot = Assert.IsType<UIMenu>(Assert.Single(section.Children));
					var action = Assert.IsType<UIAction>(Assert.Single(snapshot.Children));
					Assert.False(action.Attributes.HasFlag(UIMenuElementAttributes.Disabled));

					submenu.IsEnabled = false;
					Assert.True(item.IsEnabled);
					Assert.Same(menu, FlyoutBase.GetMenu(button));
					native.SendAction(action);
					Assert.Equal(0, clicks);

					submenu.IsEnabled = true;
					native.SendAction(action);
					Assert.Equal(1, clicks);
					GC.KeepAlive(menu);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			});

#if IOS && !MACCATALYST
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NativePrimaryActivationPresentsDeferredSubmenu(bool imageButton) =>
			InvokeOnMainThreadAsync(async () =>
			{
				Assert.SkipUnless(OperatingSystem.IsIOSVersionAtLeast(17, 4),
					"Programmatic native menu presentation is tested on iOS 17.4 and later.");

				View button = imageButton ? new ImageButton() : new Button { Text = "Menu" };
				var submenu = new MenuFlyoutSubItem { Text = "More" };
				submenu.Add(new MenuFlyoutItem { Text = "Open" });
				FlyoutBase.SetMenu(button, new MenuFlyout { submenu });
				IViewHandler handler = imageButton ? CreateHandler<ImageButtonHandler>(button) : CreateHandler<ButtonHandler>(button);
				var native = Assert.IsAssignableFrom<UIButton>(handler.PlatformView);
				native.Frame = new CoreGraphics.CGRect(20, 20, 160, 44);
				try
				{
					await native.AttachAndRun(async () =>
					{
						UIContextMenuInteraction? interaction = null;
						bool hasSubmenu = false;
						try
						{
							Assert.Null(submenu.Handler);
							native.PerformPrimaryAction();
							interaction = Assert.IsAssignableFrom<UIContextMenuInteraction>(native.ContextMenuInteraction);
							await AssertHelpers.AssertEventually(() =>
							{
								if (hasSubmenu)
									return true;

								interaction.UpdateVisibleMenu(menu =>
								{
									hasSubmenu = ContainsSubmenu(menu);
									return menu;
								});
								return hasSubmenu;
							}, timeout: 5000, message: "Primary activation did not present the deferred submenu.");
						}
						finally
						{
							try
							{
								interaction?.DismissMenu();
								if (interaction is not null && hasSubmenu)
								{
									await AssertHelpers.AssertEventually(() =>
									{
										bool visible = false;
										interaction.UpdateVisibleMenu(menu =>
										{
											visible = true;
											return menu;
										});
										return !visible;
									}, timeout: 5000, message: "The native primary menu did not dismiss.");
								}
							}
							finally
							{
								button.ClearValue(FlyoutBase.MenuProperty);
							}
						}
					});
				}
				finally
				{
					handler.DisconnectHandler();
				}

				static bool ContainsSubmenu(UIMenu menu) =>
					(menu.Title == "More" && menu.Children.OfType<UIAction>().Any(action => action.Title == "Open")) ||
					menu.Children.OfType<UIMenu>().Any(ContainsSubmenu);
			});
#endif

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AppleMenuSnapshotIsCollectedAfterTeardown(bool imageButton)
		{
			var references = await InvokeOnMainThreadAsync(() => CreateAndDetachAppleMenuSnapshot(imageButton));
			await AssertionExtensions.WaitForGC(references);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		WeakReference[] CreateAndDetachAppleMenuSnapshot(bool imageButton)
		{
			using var pool = new NSAutoreleasePool();
			View button = imageButton ? new ImageButton() : new Button();
			var menu = new MenuFlyout { new MenuFlyoutItem { Text = "Open" } };
			FlyoutBase.SetMenu(button, menu);
			IViewHandler handler = imageButton
				? CreateHandler<ImageButtonHandler>(button)
				: CreateHandler<ButtonHandler>(button);
			var native = Assert.IsAssignableFrom<UIButton>(handler.PlatformView);
			WeakReference[] references;
			try
			{
				// The callback target stays alive as long as the native action retains its block,
				// even if the managed wrapper for the action is collected first.
				var callbackTarget = new object();
				var elements = ButtonMenu.CreateElements(menu, MauiContext, true, _ => GC.KeepAlive(callbackTarget));
				var section = Assert.IsType<UIMenu>(Assert.Single(elements));
				var action = Assert.IsType<UIAction>(Assert.Single(section.Children));
				var snapshot = UIMenu.Create(children: elements);
				native.Menu = snapshot;
				Assert.NotNull(native.Menu);

				references =
				[
					new WeakReference(snapshot),
					new WeakReference(section),
					new WeakReference(action),
					new WeakReference(callbackTarget),
				];
			}
			finally
			{
				try
				{
					button.ClearValue(FlyoutBase.MenuProperty);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			}

			Assert.Null(native.Menu);
			return references;
		}

		[Fact]
		public Task AppleMenuSnapshotPreservesRegisteredFactoryAction() =>
			InvokeOnMainThreadAsync(() =>
			{
				EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
					handlers.AddHandler<MenuFlyoutSubItem, ButtonMenuNativeActionSubmenuHandler>()));
				var submenu = new MenuFlyoutSubItem { Text = "More" };
				var item = new MenuFlyoutItem { Text = "Open" };
				submenu.Add(item);
				var menu = new MenuFlyout { submenu };
				FlyoutBase.SetMenu(new Button(), menu);

				IMenuElement? selected = null;
				var section = Assert.IsType<UIMenu>(Assert.Single(
					ButtonMenu.CreateElements(menu, MauiContext, true, value => selected = value)));
				var snapshot = Assert.IsType<UIMenu>(Assert.Single(section.Children));
				Assert.Equal(2, snapshot.Children.Length);
				var native = Assert.IsType<UIAction>(snapshot.Children[0]);
				var open = Assert.IsType<UIAction>(snapshot.Children[1]);
				Assert.Equal(open.Title, native.Title);
				Assert.True(native.Attributes.HasFlag(UIMenuElementAttributes.Destructive));
				Assert.False(open.Attributes.HasFlag(UIMenuElementAttributes.Destructive));
				using var sender = new UIButton();
				sender.SendAction(open);
				Assert.Same(item, selected);
				submenu.Remove(item);
				selected = null;
				sender.SendAction(open);
				Assert.Null(selected);
				GC.KeepAlive(menu);
			});

		sealed class ButtonMenuNativeActionSubmenuHandler : MenuFlyoutSubItemHandler
		{
			protected override UIMenu CreatePlatformElement()
			{
				using var menu = base.CreatePlatformElement();
				using var action = UIAction.Create("Open", null, null, static _ => { });
				action.Attributes = UIMenuElementAttributes.Destructive;
				return menu.GetMenuByReplacingChildren(menu.Children.Prepend(action).ToArray());
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ImageButtonTouchCancelReleasesWithoutActivating(bool hasMenu) =>
			InvokeOnMainThreadAsync(() =>
			{
				var pressed = 0;
				var released = 0;
				var clicked = 0;
				var executed = 0;
				var button = new ImageButton { Command = new Command(() => executed++) };
				button.Pressed += (_, _) => pressed++;
				button.Released += (_, _) => released++;
				button.Clicked += (_, _) => clicked++;
				if (hasMenu)
					FlyoutBase.SetMenu(button, new MenuFlyout { new MenuFlyoutItem { Text = "Open" } });

				var handler = CreateHandler<ImageButtonHandler>(button);
				var native = handler.PlatformView;
				native.SendActionForControlEvents(UIControlEvent.TouchDown);
				Assert.Equal(1, pressed);
				Assert.True(button.IsPressed);

				native.SendActionForControlEvents(UIControlEvent.TouchCancel);
				Assert.Equal(1, released);
				Assert.False(button.IsPressed);
				Assert.Equal(0, clicked);
				Assert.Equal(0, executed);

				((IElementHandler)handler).DisconnectHandler();
				native.SendActionForControlEvents(UIControlEvent.TouchDown);
				Assert.Equal(1, pressed);
				Assert.False(button.IsPressed);

				button.SetIsPressed(true);
				native.SendActionForControlEvents(UIControlEvent.TouchCancel);
				Assert.Equal(1, released);
				Assert.True(button.IsPressed);
				button.SetIsPressed(false);
			});
	}
}
