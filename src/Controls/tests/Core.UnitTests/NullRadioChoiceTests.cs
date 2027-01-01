using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class NullRadioChoiceTests : BaseTestFixture
	{
		[Fact]
		public void NullValueCanBeSelectedAfterNonNullValue()
		{
			var layout = new VerticalStackLayout();
			RadioButtonGroup.SetGroupName(layout, "answer");
			var yes = new RadioButton { Value = "yes" };
			var unknown = new RadioButton { Value = null };
			layout.Children.Add(yes);
			layout.Children.Add(unknown);
			yes.IsChecked = true;
			Assert.Equal("yes", RadioButtonGroup.GetSelectedValue(layout));

			unknown.IsChecked = true;
			Assert.True(unknown.IsChecked);
			Assert.False(yes.IsChecked);
			Assert.Null(RadioButtonGroup.GetSelectedValue(layout));
		}
	}
}
