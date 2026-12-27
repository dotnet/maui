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

		[Fact]
		public void LateGroupNamePreservesOneWaySelectionBinding()
		{
			var model = new SelectionModel();
			var layout = new VerticalStackLayout { BindingContext = model };
			layout.SetBinding(RadioButtonGroup.SelectedValueProperty, nameof(SelectionModel.SelectedValue), BindingMode.OneWay);
			var dog = new RadioButton { Value = "Dog", IsChecked = true };
			var cat = new RadioButton { Value = "Cat" };
			layout.Children.Add(dog);
			layout.Children.Add(cat);

			RadioButtonGroup.SetGroupName(layout, "animals");

			Assert.Null(RadioButtonGroup.GetSelectedValue(layout));
			Assert.False(dog.IsChecked);
			model.SelectedValue = "Cat";
			Assert.Equal("Cat", RadioButtonGroup.GetSelectedValue(layout));
			Assert.True(cat.IsChecked);
			model.SelectedValue = "Dog";
			Assert.Equal("Dog", RadioButtonGroup.GetSelectedValue(layout));
			Assert.True(dog.IsChecked);
			Assert.False(cat.IsChecked);
		}

		[Fact]
		public void LateGroupNameRespectsTwoWayNullSelection()
		{
			var model = new SelectionModel();
			var layout = new VerticalStackLayout { BindingContext = model };
			layout.SetBinding(RadioButtonGroup.SelectedValueProperty, nameof(SelectionModel.SelectedValue));
			var dog = new RadioButton { Value = "Dog", IsChecked = true };
			layout.Children.Add(dog);

			RadioButtonGroup.SetGroupName(layout, "animals");

			Assert.Null(model.SelectedValue);
			Assert.Null(RadioButtonGroup.GetSelectedValue(layout));
			Assert.False(dog.IsChecked);
		}

		[Theory]
		[InlineData(null, null)]
		[InlineData(null, "Cat")]
		[InlineData("Dog", "Cat")]
		public void LateGroupNameUsesSelectionFromNewBindingContext(string oldSelection, string selection)
		{
			var oldModel = new SelectionModel { SelectedValue = oldSelection };
			var newModel = new SelectionModel { GroupName = "animals", SelectedValue = selection };
			var layout = new VerticalStackLayout { BindingContext = oldModel };
			layout.SetBinding(RadioButtonGroup.GroupNameProperty, nameof(SelectionModel.GroupName));
			layout.SetBinding(RadioButtonGroup.SelectedValueProperty, nameof(SelectionModel.SelectedValue));
			var dog = new RadioButton { Value = "Dog", IsChecked = oldSelection is null };
			var cat = new RadioButton { Value = "Cat" };
			layout.Children.Add(dog);
			layout.Children.Add(cat);
			var dogWasChecked = false;
			dog.CheckedChanged += (_, e) => dogWasChecked |= e.Value;

			layout.BindingContext = newModel;

			Assert.Equal(oldSelection, oldModel.SelectedValue);
			Assert.Equal(selection, newModel.SelectedValue);
			Assert.Equal(selection, RadioButtonGroup.GetSelectedValue(layout));
			Assert.False(dogWasChecked);
			Assert.False(dog.IsChecked);
			Assert.Equal(selection == "Cat", cat.IsChecked);
		}

		class SelectionModel : BindableObject
		{
			string _selectedValue;

			public string GroupName { get; init; }

			public string SelectedValue
			{
				get => _selectedValue;
				set
				{
					_selectedValue = value;
					OnPropertyChanged();
				}
			}
		}
	}
}
