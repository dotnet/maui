using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class LateRadioGroupTests : BaseTestFixture
	{
		[Fact]
		public void LateGroupNameAppliesExistingSelection()
		{
			var layout = new VerticalStackLayout();
			var dog = new RadioButton { Value = "Dog" };
			RadioButtonGroup.SetSelectedValue(layout, "Dog");
			layout.Children.Add(dog);
			RadioButtonGroup.SetGroupName(layout, "animals");

			Assert.True(dog.IsChecked);
			Assert.Equal("Dog", RadioButtonGroup.GetSelectedValue(layout));
		}

		[Fact]
		public void LateGroupNamePublishesCheckedValue()
		{
			var layout = new VerticalStackLayout();
			var dog = new RadioButton { Value = "Dog", IsChecked = true };
			layout.Children.Add(dog);
			RadioButtonGroup.SetGroupName(layout, "animals");
			Assert.Equal("Dog", RadioButtonGroup.GetSelectedValue(layout));
		}
	}
}
