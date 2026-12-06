using System.IO;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ButtonMenuTests
	{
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
						var nestedSection = Assert.IsType<UIMenu>(Assert.Single(more.Children));
						var open = Assert.IsType<UIAction>(Assert.Single(nestedSection.Children));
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

				handler.DisconnectHandler();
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
