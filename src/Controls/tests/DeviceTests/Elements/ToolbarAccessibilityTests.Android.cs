using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Android.Views;
using AndroidX.Core.View.Accessibility;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Xunit;
using AToolbar = AndroidX.AppCompat.Widget.Toolbar;
using AView = Android.Views.View;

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

		[Fact]
		public Task NativeMenuItemPreservesAppContentDescription() => InvokeOnMainThreadAsync(() =>
		{
			var item = new ToolbarItem { Text = "Open", Order = ToolbarItemOrder.Secondary };
			using var toolbar = new AToolbar(MauiContext.Context);
			using var nativeTitle = new Java.Lang.String(item.Text);
			using var nativeItem = toolbar.Menu.Add(0, 0, 0, nativeTitle);

			AndroidX.Core.View.MenuItemCompat.SetContentDescription(nativeItem, "Account actions");
			nativeItem.SetTitleOrContentDescription(item);
			AssertDescription("Account actions");

			SemanticProperties.SetDescription(item, "Open settings");
			nativeItem.SetTitleOrContentDescription(item);
			AssertDescription("Open. Open settings");
			item.ClearValue(SemanticProperties.DescriptionProperty);
			nativeItem.SetTitleOrContentDescription(item);
			AssertDescription("Account actions");

			SemanticProperties.SetDescription(item, "Open settings");
			nativeItem.SetTitleOrContentDescription(item);
			AndroidX.Core.View.MenuItemCompat.SetContentDescription(nativeItem, "Custom override");
			item.ClearValue(SemanticProperties.DescriptionProperty);
			nativeItem.SetTitleOrContentDescription(item);
			AssertDescription("Custom override");

			void AssertDescription(string expected) =>
				Assert.Equal(expected, AndroidX.Core.View.MenuItemCompat.GetContentDescription(nativeItem)?.ToString());
		});

		[Fact]
		public Task PrimaryToolbarButtonUpdatesAndClearsSemanticText() => InvokeOnMainThreadAsync(() =>
		{
			var item = new ToolbarItem { Text = "Open", Order = ToolbarItemOrder.Primary, AutomationId = "OpenButton" };
			SemanticProperties.SetDescription(item, "Old description");
			SemanticProperties.SetHint(item, "Old hint");

			using var toolbar = new AToolbar(MauiContext.Context);
			List<IMenuItem> nativeItems = [];
			List<ToolbarItem> toolbarItems = [];
			void OnItemChanged(object sender, PropertyChangedEventArgs e) =>
				toolbar.OnToolbarItemPropertyChanged(e, item, toolbarItems, MauiContext, null, OnItemChanged, nativeItems, toolbarItems);

			try
			{
				toolbar.UpdateMenuItems([item], MauiContext, null, OnItemChanged, nativeItems, toolbarItems);
				var nativeItem = Assert.Single(nativeItems);
				var button = Assert.IsAssignableFrom<AView>(toolbar.FindViewById(nativeItem.ItemId));

				AssertNode("Old description", "Old hint");
				SemanticProperties.SetDescription(item, "New description");
				SemanticProperties.SetHint(item, "New hint");
				AssertNode("New description", "New hint");
				SemanticProperties.SetDescription(item, null);
				SemanticProperties.SetHint(item, null);
				AssertNode("OpenButton", null);

				void AssertNode(string description, string hint)
				{
					using var node = AccessibilityNodeInfoCompat.Wrap(button.CreateAccessibilityNodeInfo());
					Assert.Equal(description, node.ContentDescription);
					Assert.Equal(hint, node.HintText);
				}
			}
			finally
			{
				toolbar.UpdateMenuItems([], MauiContext, null, OnItemChanged, nativeItems, toolbarItems);
			}
		});
	}
}
