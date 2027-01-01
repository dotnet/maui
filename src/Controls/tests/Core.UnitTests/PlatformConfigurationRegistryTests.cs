using System.Reflection;
using Microsoft.Maui.Controls.PlatformConfiguration;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class PlatformConfigurationRegistryTests : BaseTestFixture
	{
		[Fact]
		public void AttachedLabelCreatesConfigurationOnlyOnFirstUse()
		{
			var label = new Label { Text = "Test" };
			var layout = new VerticalStackLayout { label };
			var field = typeof(Label).GetField("_platformConfigurationRegistry", BindingFlags.Instance | BindingFlags.NonPublic);

			Assert.Same(layout, label.Parent);
			Assert.NotNull(field);
			Assert.Null(field.GetValue(label));

			var android = label.On<Android>();
			var ios = label.On<iOS>();
			Assert.Same(label, android.Element);
			Assert.Same(label, ios.Element);
			Assert.Same(android, label.On<Android>());
			Assert.Same(ios, label.On<iOS>());
			Assert.NotSame(android, new Label().On<Android>());
		}

		[Fact]
		public void CellReusesConfigurationWithoutImplementingElementConfiguration()
		{
			var cell = new TestCell();
			var configuration = cell.On<Android>();

			Assert.False(typeof(IElementConfiguration<Cell>).IsAssignableFrom(typeof(TestCell)));
			Assert.Same(cell, configuration.Element);
			Assert.Same(configuration, cell.On<Android>());
		}

		class TestCell : Cell
		{
		}
	}
}
