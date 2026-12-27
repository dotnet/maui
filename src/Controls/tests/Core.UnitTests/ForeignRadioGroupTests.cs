using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ForeignRadioGroupTests : BaseTestFixture
	{
		[Fact]
		public void ForeignSelectionDoesNotReplaceGroupValue()
		{
			var layout = new VerticalStackLayout();
			RadioButtonGroup.SetGroupName(layout, "size");
			var small = new RadioButton { Value = "small" };
			layout.Children.Add(small);
			small.IsChecked = true;
			var red = new RadioButton { GroupName = "color", Value = "red", IsChecked = true };
			layout.Children.Add(red);

			Assert.Equal("small", RadioButtonGroup.GetSelectedValue(layout));
			Assert.True(small.IsChecked);
			Assert.True(red.IsChecked);
			Assert.Equal("color", red.GroupName);
		}
	}
}
