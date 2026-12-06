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
	}
}
