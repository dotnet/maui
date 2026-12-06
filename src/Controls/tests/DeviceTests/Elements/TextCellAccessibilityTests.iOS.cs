using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public class TextCellAccessibilityTests : ControlsHandlerTestBase
	{
		[Fact]
		public Task AttachedCellUpdatesAndClearsSemanticProperties() => InvokeOnMainThreadAsync(() =>
		{
			using var table = new UITableView();
			var renderer = new TextCellRenderer();
			var cell = new TextCell { TableView = table };
			AutomationProperties.SetIsInAccessibleTree(cell, true);
			renderer.SetVirtualView(cell);
			var nativeCell = renderer.PlatformView;

			SemanticProperties.SetDescription(cell, "Semantic description");
			SemanticProperties.SetHint(cell, "Semantic hint");
			Assert.True(nativeCell.IsAccessibilityElement);
			Assert.Equal("Semantic description", nativeCell.AccessibilityLabel);
			Assert.Equal("Semantic hint", nativeCell.AccessibilityHint);

			cell.SetValue(AutomationProperties.LegacyNameProperty, "Legacy description");
			cell.SetValue(AutomationProperties.LegacyHelpTextProperty, "Legacy hint");
			Assert.Equal("Legacy description", nativeCell.AccessibilityLabel);
			Assert.Equal("Legacy hint", nativeCell.AccessibilityHint);

			cell.ClearValue(AutomationProperties.LegacyNameProperty);
			cell.ClearValue(AutomationProperties.LegacyHelpTextProperty);
			cell.ClearValue(SemanticProperties.DescriptionProperty);
			cell.ClearValue(SemanticProperties.HintProperty);
			Assert.Null(nativeCell.AccessibilityLabel);
			Assert.Null(nativeCell.AccessibilityHint);
			renderer.DisconnectHandler();
		});
	}
}
