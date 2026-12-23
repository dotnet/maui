using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Compatibility.Platform.iOS;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public class ToolbarAccessibilityTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(ToolbarItemOrder.Primary)]
		[InlineData(ToolbarItemOrder.Secondary)]
		public Task WorkerThreadSemanticUpdatesAreAppliedOnMainThread(ToolbarItemOrder order) => InvokeOnMainThreadAsync(async () =>
		{
			var item = new ToolbarItem { Order = order, Text = "Open" };
			using var button = item.ToUIBarButtonItem();

			await Task.Run(() =>
			{
				SemanticProperties.SetDescription(item, "Worker description");
				SemanticProperties.SetHint(item, "Worker hint");
			});

			await AssertHelpers.AssertEventually(() =>
				button.AccessibilityLabel == "Worker description" && button.AccessibilityHint == "Worker hint");
		});

		[Theory]
		[InlineData(ToolbarItemOrder.Primary)]
		[InlineData(ToolbarItemOrder.Secondary)]
		public Task TextAndSemanticUpdatesPreserveNativeAccessibility(ToolbarItemOrder order) => InvokeOnMainThreadAsync(() =>
		{
			var item = new ToolbarItem { Order = order, Text = "Open" };
			if (order == ToolbarItemOrder.Primary)
				item.IconImageSource = "red.png";
			using var button = item.ToUIBarButtonItem(false, false, false);
			button.AccessibilityLabel = "Native label";
			button.AccessibilityHint = "Native hint";
			button.AccessibilityTraits |= UIAccessibilityTrait.Header;

			item.Text = "New text";
			Assert.Equal("Native label", button.AccessibilityLabel);
			Assert.Equal("Native hint", button.AccessibilityHint);
			Assert.True(button.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Header));

			SemanticProperties.SetDescription(item, "Semantic label");
			Assert.Equal("Semantic label", button.AccessibilityLabel);
			Assert.Equal("Native hint", button.AccessibilityHint);
			Assert.True(button.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Header));

			SemanticProperties.SetHint(item, "Semantic hint");
			Assert.Equal("Semantic hint", button.AccessibilityHint);
			item.ClearValue(SemanticProperties.HintProperty);
			Assert.Equal("Native hint", button.AccessibilityHint);

			button.AccessibilityLabel = "Replacement label";
			SemanticProperties.SetDescription(item, "Updated semantic label");
			Assert.Equal("Updated semantic label", button.AccessibilityLabel);
			item.ClearValue(SemanticProperties.DescriptionProperty);
			Assert.Equal("Replacement label", button.AccessibilityLabel);

			SemanticProperties.SetHeadingLevel(item, SemanticHeadingLevel.Level1);
			Assert.True(button.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Header));
			item.ClearValue(SemanticProperties.HeadingLevelProperty);
			Assert.True(button.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Header));

			button.AccessibilityTraits &= ~UIAccessibilityTrait.Header;
			SemanticProperties.SetHeadingLevel(item, SemanticHeadingLevel.Level1);
			Assert.True(button.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Header));
			item.ClearValue(SemanticProperties.HeadingLevelProperty);
			Assert.False(button.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Header));
		});

		[Theory]
		[InlineData(ToolbarItemOrder.Primary)]
		[InlineData(ToolbarItemOrder.Secondary)]
		public Task LegacyAccessibilityChangesPreserveIndependentNativeText(ToolbarItemOrder order) => InvokeOnMainThreadAsync(() =>
		{
			var item = new ToolbarItem { Order = order };
			using var button = item.ToUIBarButtonItem();
			button.AccessibilityHint = "Native hint";
			item.SetValue(AutomationProperties.LegacyNameProperty, "Legacy name");
			Assert.Equal("Legacy name", button.AccessibilityLabel);
			Assert.Equal("Native hint", button.AccessibilityHint);

			button.AccessibilityLabel = "Native label";
			item.ClearValue(AutomationProperties.LegacyNameProperty);
			Assert.Equal("Native label", button.AccessibilityLabel);
			item.SetValue(AutomationProperties.LegacyHelpTextProperty, "Legacy hint");
			Assert.Equal("Native label", button.AccessibilityLabel);
			Assert.Equal("Legacy hint", button.AccessibilityHint);

			button.AccessibilityHint = "Replacement hint";
			item.ClearValue(AutomationProperties.LegacyHelpTextProperty);
			Assert.Equal("Replacement hint", button.AccessibilityHint);

			item.Text = "Open";
			SemanticProperties.SetHint(item, "Semantic hint");
			button.AccessibilityLabel = "Replacement label";
			button.AccessibilityHint = "Replacement hint";
			item.SetValue(AutomationProperties.LegacyNameProperty, "Ignored name");
			Assert.Equal("Open", button.AccessibilityLabel);
			Assert.Equal("Replacement hint", button.AccessibilityHint);

			item.ClearValue(SemanticProperties.HintProperty);
			SemanticProperties.SetDescription(item, "Semantic label");
			button.AccessibilityLabel = "Replacement label";
			button.AccessibilityHint = "Replacement hint";
			item.SetValue(AutomationProperties.LegacyHelpTextProperty, "Ignored hint");
			Assert.Equal("Replacement label", button.AccessibilityLabel);
			Assert.Null(button.AccessibilityHint);
		});

		[Theory]
		[InlineData(ToolbarItemOrder.Primary)]
		[InlineData(ToolbarItemOrder.Secondary)]
		public Task NativeItemUpdatesAndClearsSemanticProperties(ToolbarItemOrder order) => InvokeOnMainThreadAsync(() =>
		{
			var item = new ToolbarItem { Order = order, Text = "Open" };
			using var button = item.ToUIBarButtonItem();
			Assert.Equal("Open", button.AccessibilityLabel);

			SemanticProperties.SetDescription(item, "Open menu");
			SemanticProperties.SetHint(item, "Shows available pages");
			Assert.Equal("Open menu", button.AccessibilityLabel);
			Assert.Equal("Shows available pages", button.AccessibilityHint);

			item.Text = "Updated text";
			item.ClearValue(SemanticProperties.DescriptionProperty);
			item.ClearValue(SemanticProperties.HintProperty);
			Assert.Equal("Updated text", button.AccessibilityLabel);
			Assert.Null(button.AccessibilityHint);
		});
	}
}
