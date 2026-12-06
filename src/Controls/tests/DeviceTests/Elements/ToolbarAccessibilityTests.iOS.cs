using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Compatibility.Platform.iOS;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public class ToolbarAccessibilityTests : ControlsHandlerTestBase
	{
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

			item.ClearValue(SemanticProperties.DescriptionProperty);
			item.ClearValue(SemanticProperties.HintProperty);
			Assert.Equal("Open", button.AccessibilityLabel);
			Assert.Null(button.AccessibilityHint);
		});
	}
}
