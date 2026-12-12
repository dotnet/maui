using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Android.OS;
using Android.Views;
using AndroidX.Core.View;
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

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NativeMenuItemPreservesAppContentDescription(bool updateBeforeClear) => InvokeOnMainThreadAsync(() =>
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
			if (updateBeforeClear)
			{
				SemanticProperties.SetDescription(item, "Open profile");
				nativeItem.SetTitleOrContentDescription(item);
				AssertDescription("Open. Open profile");
			}
			item.ClearValue(SemanticProperties.DescriptionProperty);
			nativeItem.SetTitleOrContentDescription(item);
			AssertDescription("Custom override");

			void AssertDescription(string expected) =>
				Assert.Equal(expected, AndroidX.Core.View.MenuItemCompat.GetContentDescription(nativeItem)?.ToString());
		});

		[Fact]
		public Task MaskedSemanticDescriptionPreservesSecondaryMenuDescription() => InvokeOnMainThreadAsync(() =>
		{
			var item = new ToolbarItem { Text = "Open", Order = ToolbarItemOrder.Secondary };
			item.SetValue(AutomationProperties.LegacyNameProperty, "Account");
			using var toolbar = new AToolbar(MauiContext.Context);
			List<IMenuItem> nativeItems = [];
			List<ToolbarItem> toolbarItems = [];
			void OnItemChanged(object sender, PropertyChangedEventArgs e) =>
				toolbar.OnToolbarItemPropertyChanged(e, item, toolbarItems, MauiContext, null, OnItemChanged, nativeItems, toolbarItems);

			try
			{
				toolbar.UpdateMenuItems([item], MauiContext, null, OnItemChanged, nativeItems, toolbarItems);
				var nativeItem = Assert.Single(nativeItems);
				AndroidX.Core.View.MenuItemCompat.SetContentDescription(nativeItem, "Native description");

				SemanticProperties.SetDescription(item, "Open settings");
				Assert.Equal("Native description", AndroidX.Core.View.MenuItemCompat.GetContentDescription(nativeItem)?.ToString());

				item.ClearValue(AutomationProperties.LegacyNameProperty);
				Assert.Equal("Open. Open settings", AndroidX.Core.View.MenuItemCompat.GetContentDescription(nativeItem)?.ToString());
			}
			finally
			{
				item.PropertyChanged -= OnItemChanged;
			}
		});

		[Fact]
		public Task PrimaryToolbarButtonKeepsAppAccessibilityDelegate() => InvokeOnMainThreadAsync(() =>
		{
			var item = new ToolbarItem { Text = "Open", Order = ToolbarItemOrder.Primary };
			using var toolbar = new AToolbar(MauiContext.Context);
			List<IMenuItem> nativeItems = [];
			List<ToolbarItem> toolbarItems = [];
			void OnItemChanged(object sender, PropertyChangedEventArgs e) =>
				toolbar.OnToolbarItemPropertyChanged(e, item, toolbarItems, MauiContext, null, OnItemChanged, nativeItems, toolbarItems);

			try
			{
				toolbar.UpdateMenuItems([item], MauiContext, null, OnItemChanged, nativeItems, toolbarItems);
				var button = Assert.IsAssignableFrom<AView>(toolbar.FindViewById(Assert.Single(nativeItems).ItemId));
				using var appDelegate = new AppAccessibilityDelegate();
				ViewCompat.SetAccessibilityDelegate(button, appDelegate);

				item.SetValue(AutomationProperties.LegacyNameProperty, "Open account");
				Assert.Same(appDelegate, ViewCompat.GetAccessibilityDelegate(button));
				item.ClearValue(AutomationProperties.LegacyNameProperty);

				SemanticProperties.SetDescription(item, "Open settings");
				SemanticProperties.SetHint(item, "Shows settings");
				using (var node = AccessibilityNodeInfoCompat.Wrap(button.CreateAccessibilityNodeInfo()))
				{
					Assert.Equal("Open settings", node.ContentDescription);
					Assert.Equal("Shows settings", node.HintText);
				}
				Assert.True(button.PerformAccessibilityAction(AppAccessibilityDelegate.Action, null));

				item.ClearValue(SemanticProperties.DescriptionProperty);
				item.ClearValue(SemanticProperties.HintProperty);
				Assert.Same(appDelegate, ViewCompat.GetAccessibilityDelegate(button));
				Assert.True(button.PerformAccessibilityAction(AppAccessibilityDelegate.Action, null));

				SemanticProperties.SetDescription(item, "Open settings");
				SemanticProperties.SetHint(item, "Shows settings");
				ViewCompat.SetAccessibilityDelegate(button, appDelegate);
				item.SetValue(AutomationProperties.LegacyHelpTextProperty, "Legacy help text");
				using (var node = AccessibilityNodeInfoCompat.Wrap(button.CreateAccessibilityNodeInfo()))
				{
					Assert.Equal("App description", node.ContentDescription);
					Assert.Equal("App hint", node.HintText);
				}

				item.ClearValue(SemanticProperties.DescriptionProperty);
				using (var node = AccessibilityNodeInfoCompat.Wrap(button.CreateAccessibilityNodeInfo()))
					Assert.Equal("Shows settings", node.HintText);
				Assert.True(button.PerformAccessibilityAction(AppAccessibilityDelegate.Action, null));

				// Clear the last semantic value with the app delegate installed, not MAUI's wrapper.
				ViewCompat.SetAccessibilityDelegate(button, appDelegate);
				item.ClearValue(SemanticProperties.HintProperty);
				Assert.Same(appDelegate, ViewCompat.GetAccessibilityDelegate(button));
				Assert.True(button.PerformAccessibilityAction(AppAccessibilityDelegate.Action, null));
			}
			finally
			{
				toolbar.UpdateMenuItems([], MauiContext, null, OnItemChanged, nativeItems, toolbarItems);
			}
		});

		sealed class AppAccessibilityDelegate : AccessibilityDelegateCompat
		{
			public const global::Android.Views.Accessibility.Action Action = (global::Android.Views.Accessibility.Action)0x10000000;

			public override void OnInitializeAccessibilityNodeInfo(AView host, AccessibilityNodeInfoCompat info)
			{
				base.OnInitializeAccessibilityNodeInfo(host, info);
				if (info is not null)
				{
					info.ContentDescription = "App description";
					info.HintText = "App hint";
				}
			}

			public override bool PerformAccessibilityAction(AView host, int action, Bundle args) =>
				action == (int)Action || base.PerformAccessibilityAction(host, action, args);
		}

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
