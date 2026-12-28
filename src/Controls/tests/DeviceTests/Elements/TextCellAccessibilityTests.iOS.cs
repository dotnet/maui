using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public class TextCellAccessibilityTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task CellUpdatesDoNotAllocateAccessibilityCallbacks(bool accessibilityUpdate) => InvokeOnMainThreadAsync(() =>
		{
			using var table = new UITableView();
			var renderer = new CellRenderer();
			var cell = new TextCell { TableView = table };
			cell.SetValue(AutomationProperties.LegacyNameProperty, "Legacy description");
			renderer.SetVirtualView(cell);
			using var nativeCell = renderer.PlatformView;

			var property = accessibilityUpdate ? SemanticProperties.DescriptionProperty.PropertyName : nameof(TextCell.Text);
			const int iterations = 256;
			for (int i = 0; i < iterations; i++)
				renderer.UpdateValue(property);

			var before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < iterations; i++)
				renderer.UpdateValue(property);
			var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			renderer.DisconnectHandler();
			// Allow the existing PropertyChangedEventArgs, but not a display class per update.
			Assert.InRange(allocated, 0, iterations * 32L);
		});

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

			nativeCell.AccessibilityLabel = "Native description";
			nativeCell.AccessibilityHint = "Native hint";
			SemanticProperties.SetDescription(cell, "New semantic description");
			SemanticProperties.SetHint(cell, "New semantic hint");
			Assert.Equal("Native description", nativeCell.AccessibilityLabel);
			Assert.Equal("Native hint", nativeCell.AccessibilityHint);

			cell.ClearValue(AutomationProperties.LegacyNameProperty);
			Assert.Equal("New semantic description", nativeCell.AccessibilityLabel);
			Assert.Equal("Native hint", nativeCell.AccessibilityHint);
			cell.ClearValue(AutomationProperties.LegacyHelpTextProperty);
			Assert.Equal("New semantic hint", nativeCell.AccessibilityHint);
			cell.ClearValue(SemanticProperties.DescriptionProperty);
			cell.ClearValue(SemanticProperties.HintProperty);
			Assert.Null(nativeCell.AccessibilityLabel);
			Assert.Null(nativeCell.AccessibilityHint);
			renderer.DisconnectHandler();
		});

		[Fact]
		public Task HintUpdatePreservesNativeCellAccessibility() => InvokeOnMainThreadAsync(() =>
		{
			using var table = new UITableView();
			var cell = new TextCell { TableView = table };
			var renderer = new TextCellRenderer();
			renderer.SetVirtualView(cell);
			using var nativeCell = renderer.PlatformView;
			nativeCell.IsAccessibilityElement = true;
			nativeCell.AccessibilityLabel = "Native label";

			SemanticProperties.SetHint(cell, "Updated hint");

			Assert.True(nativeCell.IsAccessibilityElement);
			Assert.Equal("Native label", nativeCell.AccessibilityLabel);
			Assert.Equal("Updated hint", nativeCell.AccessibilityHint);
			renderer.DisconnectHandler();
		});

		[Fact]
		public Task RecycledTextCellIgnoresPreviousOwnersSemanticChanges() => InvokeOnMainThreadAsync(() =>
		{
			using var table = new UITableView();
			var previous = new TextCell { TableView = table };
			SemanticProperties.SetDescription(previous, "Previous label");
			SemanticProperties.SetHint(previous, "Previous hint");
			var previousRenderer = new TextCellRenderer();
			previousRenderer.SetVirtualView(previous);
			using var nativeCell = previousRenderer.PlatformView;

			var current = new TextCell { TableView = table, ReusableCell = nativeCell };
			SemanticProperties.SetDescription(current, "Current label");
			SemanticProperties.SetHint(current, "Current hint");
			var currentRenderer = new TextCellRenderer();
			currentRenderer.SetVirtualView(current);
			Assert.Same(nativeCell, currentRenderer.PlatformView);
			Assert.Same(nativeCell, previousRenderer.PlatformView);
			Assert.Same(previousRenderer, previous.Handler);
			Assert.Same(current, Assert.IsType<CellTableViewCell>(nativeCell).Cell);
			Assert.Equal("Current label", nativeCell.AccessibilityLabel);
			Assert.Equal("Current hint", nativeCell.AccessibilityHint);

			SemanticProperties.SetDescription(previous, "Stale update");
			Assert.Equal("Current label", nativeCell.AccessibilityLabel);
			previous.ClearValue(SemanticProperties.HintProperty);
			Assert.Equal("Current label", nativeCell.AccessibilityLabel);
			Assert.Equal("Current hint", nativeCell.AccessibilityHint);

			previousRenderer.DisconnectHandler();
			currentRenderer.DisconnectHandler();
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RecycledEditableCellClearsPreviousOwnersAccessibility(bool entryCell) => InvokeOnMainThreadAsync(() =>
		{
			using var table = new UITableView();
			Cell previous = entryCell ? new EntryCell() : new SwitchCell();
			previous.TableView = table;
			previous.Parent = new ContentPage();
			CellRenderer previousRenderer = entryCell ? new EntryCellRenderer() : new SwitchCellRenderer();
			previousRenderer.SetVirtualView(previous);
			using var nativeCell = previousRenderer.PlatformView;

			AutomationProperties.SetIsInAccessibleTree(previous, true);
			SemanticProperties.SetDescription(previous, "Previous label");
			SemanticProperties.SetHint(previous, "Previous hint");
			Assert.True(nativeCell.IsAccessibilityElement);
			Assert.Equal("Previous label", nativeCell.AccessibilityLabel);
			Assert.Equal("Previous hint", nativeCell.AccessibilityHint);

			Cell current = entryCell ? new EntryCell() : new SwitchCell();
			current.TableView = table;
			current.ReusableCell = nativeCell;
			current.Parent = new ContentPage();
			CellRenderer currentRenderer = entryCell ? new EntryCellRenderer() : new SwitchCellRenderer();
			currentRenderer.SetVirtualView(current);

			Assert.Same(nativeCell, currentRenderer.PlatformView);
			Assert.False(nativeCell.IsAccessibilityElement);
			Assert.Null(nativeCell.AccessibilityLabel);
			Assert.Null(nativeCell.AccessibilityHint);

			previousRenderer.DisconnectHandler();
			currentRenderer.DisconnectHandler();
		});

		[Fact]
		public Task AttachedViewCellUpdatesAndClearsSemanticProperties() => InvokeOnMainThreadAsync(() =>
		{
			using var table = new UITableView();
			var view = new Label { Text = "Content" };
			view.ToHandler(MauiContext);
			var cell = new ViewCell { View = view, TableView = table };
			AutomationProperties.SetIsInAccessibleTree(cell, true);
			var renderer = new ViewCellRenderer();
			renderer.SetMauiContext(MauiContext);
			renderer.SetVirtualView(cell);
			using var nativeCell = renderer.PlatformView;

			SemanticProperties.SetDescription(cell, "Updated label");
			SemanticProperties.SetHint(cell, "Updated hint");
			Assert.True(nativeCell.IsAccessibilityElement);
			Assert.Equal("Updated label", nativeCell.AccessibilityLabel);
			Assert.Equal("Updated hint", nativeCell.AccessibilityHint);

			cell.ClearValue(SemanticProperties.DescriptionProperty);
			cell.ClearValue(SemanticProperties.HintProperty);
			Assert.Null(nativeCell.AccessibilityLabel);
			Assert.Null(nativeCell.AccessibilityHint);
			renderer.DisconnectHandler();
		});
	}
}
