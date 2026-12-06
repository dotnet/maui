using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Xunit;
using AToolbar = AndroidX.AppCompat.Widget.Toolbar;

namespace Microsoft.Maui.DeviceTests
{
	public class ToolbarAccessibilityTests : ControlsHandlerTestBase
	{
		[Fact]
		public Task ImageSemanticTextSuppliesShellContentDescriptions() => InvokeOnMainThreadAsync(() =>
		{
			var image = new FileImageSource { File = "menu.png" };
			SemanticProperties.SetDescription(image, "Open menu");
			SemanticProperties.SetHint(image, "Shows available pages");

			using var toolbar = new AToolbar(global::Android.App.Application.Context);
			toolbar.SetNavigationContentDescription(image, "Default drawer description");
			Assert.Equal("Open menu. Shows available pages", toolbar.NavigationContentDescription);
			Assert.Equal("Open menu. Shows available pages", AutomationPropertiesProvider.ConcatenateNameAndHelpText(image));

			image.SetValue(AutomationProperties.LegacyNameProperty, "Legacy name");
			SemanticProperties.SetDescription(image, "");
			toolbar.SetNavigationContentDescription(image, "Default drawer description");
			Assert.Equal("Legacy name. Shows available pages", toolbar.NavigationContentDescription);
			Assert.Equal("Legacy name. Shows available pages", AutomationPropertiesProvider.ConcatenateNameAndHelpText(image));

			image.SetValue(AutomationProperties.LegacyHelpTextProperty, "Legacy hint");
			Assert.Equal("Legacy name. Legacy hint", AutomationPropertiesProvider.ConcatenateNameAndHelpText(image));
		});

		[Fact]
		public void OrdinaryViewKeepsLegacyAccessibilityText()
		{
			var label = new Label();
			SemanticProperties.SetDescription(label, "Semantic description");
			SemanticProperties.SetHint(label, "Semantic hint");
			Assert.Null(AutomationPropertiesProvider.ConcatenateNameAndHelpText(label));

			label.SetValue(AutomationProperties.LegacyNameProperty, "Legacy name");
			label.SetValue(AutomationProperties.LegacyHelpTextProperty, "Legacy hint");
			Assert.Equal("Legacy name. Legacy hint", AutomationPropertiesProvider.ConcatenateNameAndHelpText(label));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NativeMenuItemUsesSemanticText(bool secondaryToolbarItem) => InvokeOnMainThreadAsync(() =>
		{
			MenuItem item = secondaryToolbarItem ? new ToolbarItem { Order = ToolbarItemOrder.Secondary } : new MenuItem();
			item.Text = "Open";
			SemanticProperties.SetDescription(item, "Open menu");
			SemanticProperties.SetHint(item, "Shows available pages");

			using var toolbar = new AToolbar(global::Android.App.Application.Context);
			using var nativeTitle = new Java.Lang.String(item.Text);
			using var nativeItem = toolbar.Menu.Add(0, 0, 0, nativeTitle);
			nativeItem.SetTitleOrContentDescription(item);
			Assert.Equal("Open. Open menu. Shows available pages", AndroidX.Core.View.MenuItemCompat.GetContentDescription(nativeItem)?.ToString());
		});
	}
}
