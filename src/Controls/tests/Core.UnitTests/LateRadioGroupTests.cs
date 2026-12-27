using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class LateRadioGroupTests : BaseTestFixture
	{
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void LateGroupNameKeepsBoundSelectionWhenChildBindingsChange(bool initiallyChecked)
		{
			var oldModel = new SelectionModel { DogValue = "Dog", DogIsChecked = initiallyChecked };
			var newModel = new SelectionModel
			{
				GroupName = "animals",
				SelectedValue = "Cat",
				DogValue = "Puppy",
				DogIsChecked = true
			};
			var layout = new VerticalStackLayout { BindingContext = oldModel };
			layout.SetBinding(RadioButtonGroup.GroupNameProperty, nameof(SelectionModel.GroupName));
			layout.SetBinding(RadioButtonGroup.SelectedValueProperty, nameof(SelectionModel.SelectedValue));
			var dog = new RadioButton();
			dog.SetBinding(RadioButton.ValueProperty, nameof(SelectionModel.DogValue));
			dog.SetBinding(RadioButton.IsCheckedProperty, nameof(SelectionModel.DogIsChecked));
			var cat = new RadioButton { Value = "Cat" };
			layout.Children.Add(dog);
			layout.Children.Add(cat);
			object contextWhenChecked = null;
			cat.CheckedChanged += (_, e) =>
			{
				if (e.Value)
					contextWhenChecked ??= cat.BindingContext;
			};

			layout.BindingContext = newModel;

			Assert.Null(oldModel.SelectedValue);
			Assert.Equal("Cat", newModel.SelectedValue);
			Assert.Equal("Cat", RadioButtonGroup.GetSelectedValue(layout));
			Assert.False(dog.IsChecked);
			Assert.True(cat.IsChecked);
			Assert.Same(newModel, contextWhenChecked);

			dog.IsChecked = true;

			Assert.Equal("Puppy", newModel.SelectedValue);
			Assert.False(cat.IsChecked);
		}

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

		[Theory]
		[InlineData("Dog")]
		[InlineData("Puppy")]
		public void LateGroupNameWaitsForChildBindingsWithPresetSelection(string oldValue)
		{
			var oldModel = new SelectionModel { DogValue = oldValue };
			var newModel = new SelectionModel { GroupName = "animals", DogValue = "Dog" };
			var layout = new VerticalStackLayout { BindingContext = oldModel };
			layout.SetBinding(RadioButtonGroup.GroupNameProperty, nameof(SelectionModel.GroupName));
			RadioButtonGroup.SetSelectedValue(layout, "Dog");
			var dog = new RadioButton();
			dog.SetBinding(RadioButton.ValueProperty, nameof(SelectionModel.DogValue));
			dog.SetBinding(RadioButton.IsCheckedProperty, nameof(SelectionModel.DogIsChecked));
			layout.Children.Add(dog);
			object contextWhenChecked = null;
			dog.CheckedChanged += (_, e) =>
			{
				if (e.Value)
					contextWhenChecked ??= dog.BindingContext;
			};

			layout.BindingContext = newModel;

			Assert.False(oldModel.DogIsChecked);
			Assert.True(newModel.DogIsChecked);
			Assert.True(dog.IsChecked);
			Assert.Same(newModel, contextWhenChecked);
		}

		[Fact]
		public void LateGroupNameSetByChildWaitsForSiblingBindings()
		{
			var oldModel = new SelectionModel();
			var newModel = new SelectionModel();
			var layout = new VerticalStackLayout { BindingContext = oldModel };
			RadioButtonGroup.SetSelectedValue(layout, "Dog");
			var firstChild = new Label();
			var dog = new RadioButton { Value = "Dog" };
			dog.SetBinding(RadioButton.IsCheckedProperty, nameof(SelectionModel.DogIsChecked));
			layout.Children.Add(firstChild);
			layout.Children.Add(dog);
			firstChild.BindingContextChanged += (_, _) => RadioButtonGroup.SetGroupName(layout, "animals");

			layout.BindingContext = newModel;

			Assert.False(oldModel.DogIsChecked);
			Assert.True(newModel.DogIsChecked);
			Assert.True(dog.IsChecked);
		}

		[Fact]
		public void LateGroupNameSetByBindingContextPropertyChangedWaitsForChildBindings()
		{
			var oldModel = new SelectionModel();
			var newModel = new SelectionModel();
			var layout = new VerticalStackLayout { BindingContext = oldModel };
			RadioButtonGroup.SetSelectedValue(layout, "Dog");
			var dog = new RadioButton { Value = "Dog" };
			dog.SetBinding(RadioButton.IsCheckedProperty, nameof(SelectionModel.DogIsChecked));
			layout.Children.Add(dog);
			layout.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(BindableObject.BindingContext))
					RadioButtonGroup.SetGroupName(layout, "animals");
			};

			layout.BindingContext = newModel;

			Assert.False(oldModel.DogIsChecked);
			Assert.True(newModel.DogIsChecked);
			Assert.True(dog.IsChecked);
		}

		[Fact]
		public void LateGroupNamePreservesSelectionMadeInChildBindingContextChanged()
		{
			var oldModel = new SelectionModel();
			var newModel = new SelectionModel { GroupName = "animals", SelectedValue = "Cat" };
			var layout = new VerticalStackLayout { BindingContext = oldModel };
			layout.SetBinding(RadioButtonGroup.GroupNameProperty, nameof(SelectionModel.GroupName));
			layout.SetBinding(RadioButtonGroup.SelectedValueProperty, nameof(SelectionModel.SelectedValue));
			var dog = new RadioButton { Value = "Dog" };
			var cat = new RadioButton { Value = "Cat" };
			layout.Children.Add(dog);
			layout.Children.Add(cat);
			dog.BindingContextChanged += (_, _) => dog.IsChecked = true;

			layout.BindingContext = newModel;

			Assert.Null(oldModel.SelectedValue);
			Assert.Equal("Dog", newModel.SelectedValue);
			Assert.Equal("Dog", RadioButtonGroup.GetSelectedValue(layout));
			Assert.True(dog.IsChecked);
			Assert.False(cat.IsChecked);
		}

		[Fact]
		public void LateGroupNamePreservesSelectionMadeInBindingContextChanged()
		{
			var oldModel = new SelectionModel();
			var newModel = new SelectionModel { GroupName = "animals", SelectedValue = "Cat" };
			var layout = new VerticalStackLayout { BindingContext = oldModel };
			layout.SetBinding(RadioButtonGroup.GroupNameProperty, nameof(SelectionModel.GroupName));
			layout.SetBinding(RadioButtonGroup.SelectedValueProperty, nameof(SelectionModel.SelectedValue));
			var dog = new RadioButton { Value = "Dog" };
			var cat = new RadioButton { Value = "Cat" };
			layout.Children.Add(dog);
			layout.Children.Add(cat);
			var catWasCheckedInHandler = false;
			layout.BindingContextChanged += (_, _) =>
			{
				catWasCheckedInHandler = cat.IsChecked;
				dog.IsChecked = true;
			};

			layout.BindingContext = newModel;

			Assert.Equal("Dog", newModel.SelectedValue);
			Assert.True(catWasCheckedInHandler);
			Assert.Equal("Dog", RadioButtonGroup.GetSelectedValue(layout));
			Assert.True(dog.IsChecked);
			Assert.False(cat.IsChecked);
			Assert.Null(oldModel.SelectedValue);
		}

		[Theory]
		[InlineData(false, "animals")]
		[InlineData(true, "animals")]
		[InlineData(true, null)]
		public void PendingGroupNameDoesNotWriteSelectionToOldChildContext(bool bindSelectionFirst, string groupName)
		{
			var oldModel = new SelectionModel();
			var newModel = new SelectionModel { GroupName = groupName, SelectedValue = "Dog" };
			var layout = new VerticalStackLayout { BindingContext = oldModel };
			if (bindSelectionFirst)
				layout.SetBinding(RadioButtonGroup.SelectedValueProperty, nameof(SelectionModel.SelectedValue));
			layout.SetBinding(RadioButtonGroup.GroupNameProperty, nameof(SelectionModel.GroupName));
			if (!bindSelectionFirst)
				layout.SetBinding(RadioButtonGroup.SelectedValueProperty, nameof(SelectionModel.SelectedValue));
			var dog = new RadioButton { Value = "Dog" };
			dog.SetBinding(RadioButton.IsCheckedProperty, nameof(SelectionModel.DogIsChecked));
			layout.Children.Add(dog);

			layout.BindingContext = newModel;

			Assert.False(oldModel.DogIsChecked);
			Assert.True(newModel.DogIsChecked);
			Assert.True(dog.IsChecked);
		}

		[Theory]
		[InlineData("Dog", false)]
		[InlineData("Puppy", false)]
		[InlineData("Puppy", true)]
		public void LateGroupNameWaitsForAncestorContextBindings(string oldValue, bool useTypedBinding)
		{
			var oldModel = new SelectionModel { DogValue = oldValue };
			var newModel = new SelectionModel { GroupName = "animals", DogValue = "Dog" };
			var layout = new VerticalStackLayout { BindingContext = oldModel };
			layout.SetBinding(RadioButtonGroup.GroupNameProperty, nameof(SelectionModel.GroupName));
			RadioButtonGroup.SetSelectedValue(layout, "Dog");
			var dog = new RadioButton { BindingContext = new object() };
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(SelectionModel));
			if (useTypedBinding)
			{
				dog.SetBinding(RadioButton.ValueProperty, Internals.TypedBinding.ForSingleNestingLevel(
					nameof(SelectionModel.DogValue), static (SelectionModel model) => model.DogValue, source: source));
				dog.SetBinding(RadioButton.IsCheckedProperty, Internals.TypedBinding.ForSingleNestingLevel(
					nameof(SelectionModel.DogIsChecked), static (SelectionModel model) => model.DogIsChecked,
					static (model, value) => model.DogIsChecked = value, source: source));
			}
			else
			{
				dog.SetBinding(RadioButton.ValueProperty, new Binding(nameof(SelectionModel.DogValue), source: source));
				dog.SetBinding(RadioButton.IsCheckedProperty, new Binding(nameof(SelectionModel.DogIsChecked), source: source));
			}
			layout.Children.Add(dog);
			Assert.Equal(oldValue, dog.Value);

			layout.BindingContext = newModel;

			Assert.False(oldModel.DogIsChecked);
			Assert.True(newModel.DogIsChecked);
			Assert.True(dog.IsChecked);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void AncestorBoundRadioJoinsNewGroupBeforeChecking(bool useTypedBinding)
		{
			var layout = new VerticalStackLayout
			{
				BindingContext = new SelectionModel { GroupName = "old" }
			};
			var dog = new RadioButton { BindingContext = new object() };
			var cat = new RadioButton { GroupName = "new", IsChecked = true };
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(SelectionModel));
			if (useTypedBinding)
			{
				dog.SetBinding(RadioButton.GroupNameProperty, Internals.TypedBinding.ForSingleNestingLevel(
					nameof(SelectionModel.GroupName), static (SelectionModel model) => model.GroupName, source: source));
				dog.SetBinding(RadioButton.IsCheckedProperty, Internals.TypedBinding.ForSingleNestingLevel(
					nameof(SelectionModel.DogIsChecked), static (SelectionModel model) => model.DogIsChecked, source: source));
			}
			else
			{
				dog.SetBinding(RadioButton.GroupNameProperty, new Binding(nameof(SelectionModel.GroupName), source: source));
				dog.SetBinding(RadioButton.IsCheckedProperty, new Binding(nameof(SelectionModel.DogIsChecked), source: source));
			}
			layout.Children.Add(dog);
			layout.Children.Add(cat);
			Assert.Equal("old", dog.GroupName);
			Assert.False(dog.IsChecked);

			layout.BindingContext = new SelectionModel { GroupName = "new", DogIsChecked = true };

			Assert.Equal("new", dog.GroupName);
			Assert.True(dog.IsChecked);
			Assert.False(cat.IsChecked);
		}

		[Fact]
		public void AncestorBoundRadioInExistingGroupReadsAfterEarlierSubscriber()
		{
			var layout = new VerticalStackLayout { BindingContext = new SelectionModel() };
			RadioButtonGroup.SetGroupName(layout, "animals");
			layout.BindingContextChanged += (_, _) => ((SelectionModel)layout.BindingContext).DogIsChecked = false;
			var dog = new RadioButton { BindingContext = new object() };
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(SelectionModel));
			dog.SetBinding(RadioButton.IsCheckedProperty, new Binding(nameof(SelectionModel.DogIsChecked), source: source));
			var cat = new RadioButton { IsChecked = true };
			layout.Children.Add(dog);
			layout.Children.Add(cat);

			layout.BindingContext = new SelectionModel { DogIsChecked = true };

			Assert.False(dog.IsChecked);
			Assert.True(cat.IsChecked);
		}

		class SelectionModel : BindableObject
		{
			string _selectedValue;

			public string GroupName { get; init; }
			public string DogValue { get; init; }
			public bool DogIsChecked { get; set; }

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
