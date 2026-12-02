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
		public Task SemanticPropertiesReplaceLegacyValuesOnReusedCell() => InvokeOnMainThreadAsync(() =>
		{
			using var nativeCell = new UITableViewCell();
			var renderer = new TextCellRenderer();
			var cell = new TextCell();
			AutomationProperties.SetIsInAccessibleTree(cell, true);
			cell.SetValue(AutomationProperties.LegacyNameProperty, "Legacy description");
			cell.SetValue(AutomationProperties.LegacyHelpTextProperty, "Legacy hint");
			renderer.SetAccessibility(nativeCell, cell);
			Assert.Equal("Legacy description", nativeCell.AccessibilityLabel);
			Assert.Equal("Legacy hint", nativeCell.AccessibilityHint);

			SemanticProperties.SetDescription(cell, "Semantic description");
			SemanticProperties.SetHint(cell, "Semantic hint");
			renderer.SetAccessibility(nativeCell, cell);
			Assert.True(nativeCell.IsAccessibilityElement);
			Assert.Equal("Semantic description", nativeCell.AccessibilityLabel);
			Assert.Equal("Semantic hint", nativeCell.AccessibilityHint);

			SemanticProperties.SetDescription(cell, null);
			SemanticProperties.SetHint(cell, null);
			renderer.SetAccessibility(nativeCell, cell);
			Assert.Equal("Legacy description", nativeCell.AccessibilityLabel);
			Assert.Equal("Legacy hint", nativeCell.AccessibilityHint);

			renderer.SetAccessibility(nativeCell, new TextCell());
			Assert.Null(nativeCell.AccessibilityLabel);
			Assert.Null(nativeCell.AccessibilityHint);
		});
	}
}
