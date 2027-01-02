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

			var colors = new VerticalStackLayout();
			RadioButtonGroup.SetGroupName(colors, "color");
			RadioButtonGroup.SetSelectedValue(colors, "red");
			layout.Children.Add(colors);

			var red = new RadioButton { Value = "red" };
			colors.Children.Add(red);

			Assert.Equal("small", RadioButtonGroup.GetSelectedValue(layout));
			Assert.True(small.IsChecked);
			Assert.True(red.IsChecked);
			Assert.Equal("color", red.GroupName);
		}

		[Fact]
		public void MatchingSelectedValueDoesNotCheckForeignButton()
		{
			var layout = new VerticalStackLayout();
			RadioButtonGroup.SetGroupName(layout, "from");
			RadioButtonGroup.SetSelectedValue(layout, "Paris");

			var to = new RadioButton { GroupName = "to", Value = "Paris" };
			layout.Children.Add(to);

			Assert.False(to.IsChecked);
		}
	}
}
