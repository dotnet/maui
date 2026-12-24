using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// #41308: a Picker bound to its BindingContext, which changes
	public class PickerBindingContextTests : BaseTestFixture
	{
		class ViewModel : INotifyPropertyChanged
		{
			object _selectedItem;
			int _selectedIndex = -1;

			public ViewModel(params string[] items) => Items = new ObservableCollection<string>(items);

			public event PropertyChangedEventHandler PropertyChanged;

			public IList Items { get; set; }

			public List<object> Writes { get; } = new();

			public object SelectedItem
			{
				get => _selectedItem;
				set
				{
					Writes.Add(value);
					_selectedItem = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedItem)));
				}
			}

			public int SelectedIndex
			{
				get => _selectedIndex;
				set
				{
					Writes.Add(value);
					_selectedIndex = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedIndex)));
				}
			}
		}

		static Picker CreatePicker(bool itemsFirst)
		{
			var picker = new Picker();
			if (itemsFirst)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(ViewModel.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(ViewModel.SelectedItem), BindingMode.TwoWay);
			if (!itemsFirst)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(ViewModel.Items));
			return picker;
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, false)]
		[InlineData(true, true)]
		[InlineData(false, true)]
		public void ChangingTheBindingContextKeepsEverySelection(bool itemsFirst, bool inherited)
		{
			var apple = new ViewModel("Apple", "Pear") { SelectedItem = "Apple" };
			var banana = new ViewModel("Orange", "Banana", "Kiwi") { SelectedItem = "Banana" };
			var none = new ViewModel();
			var picker = CreatePicker(itemsFirst);
			var parent = new Grid { Children = { picker } };
			BindableObject target = inherited ? parent : picker;

			foreach (var context in new[] { apple, banana, none, apple, banana, apple })
			{
				target.BindingContext = context;

				Assert.Equal(context.SelectedItem, picker.SelectedItem);
				Assert.Equal(context.SelectedItem is null ? -1 : context.Items.IndexOf(context.SelectedItem), picker.SelectedIndex);
				Assert.Equal(context.Items.Count, picker.Items.Count);
			}

			Assert.Equal("Apple", apple.SelectedItem);
			Assert.Equal("Banana", banana.SelectedItem);
			Assert.Null(none.SelectedItem);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ASelectionTheItemsDoNotHaveIsClearedInItsOwnContextOnly(bool itemsFirst)
		{
			var first = new ViewModel("a", "b") { SelectedItem = "b" };
			var second = new ViewModel("c", "d") { SelectedItem = "missing" };
			var picker = CreatePicker(itemsFirst);
			picker.BindingContext = first;

			picker.BindingContext = second;

			Assert.Equal("b", first.SelectedItem);
			Assert.Null(second.SelectedItem);
			Assert.Null(picker.SelectedItem);
			Assert.Equal(-1, picker.SelectedIndex);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ASelectionIsKeptUntilTheItemsCome(bool itemsFirst)
		{
			var first = new ViewModel("a", "b") { SelectedItem = "b" };
			var second = new ViewModel { Items = null, SelectedItem = "d" };
			var picker = CreatePicker(itemsFirst);
			picker.BindingContext = first;

			picker.BindingContext = second;
			Assert.Equal("d", second.SelectedItem);

			picker.ItemsSource = new[] { "c", "d" };
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("d", picker.SelectedItem);
			Assert.Equal("b", first.SelectedItem);
		}

		[Fact]
		public void SelectedIndexSelectsInTheNewItems()
		{
			var first = new ViewModel("a", "b") { SelectedIndex = 1 };
			var second = new ViewModel("c", "d") { SelectedIndex = 0 };
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(ViewModel.Items));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(ViewModel.SelectedIndex), BindingMode.TwoWay);
			picker.BindingContext = first;
			Assert.Equal("b", picker.SelectedItem);

			picker.BindingContext = second;

			Assert.Equal("c", picker.SelectedItem);
			Assert.Equal(1, first.SelectedIndex);
			Assert.Equal(0, second.SelectedIndex);
		}

		[Fact]
		public void SelectedIndexChangedIsRaisedOnceWithTheNewSelection()
		{
			var picker = CreatePicker(itemsFirst: true);
			picker.BindingContext = new ViewModel("a", "b") { SelectedItem = "a" };
			var selected = new List<object>();
			picker.SelectedIndexChanged += (_, _) => selected.Add(picker.SelectedItem);

			picker.BindingContext = new ViewModel("c", "d") { SelectedItem = "d" };

			Assert.Equal(new object[] { "d" }, selected);
		}

		[Fact]
		public void TheUserStillSelectsAfterTheBindingContextChanged()
		{
			var first = new ViewModel("a", "b") { SelectedItem = "b" };
			var second = new ViewModel("c", "d") { SelectedItem = "c" };
			var picker = CreatePicker(itemsFirst: true);
			picker.BindingContext = first;
			picker.BindingContext = second;

			((IPicker)picker).SelectedIndex = 1;

			Assert.Equal("d", second.SelectedItem);
			Assert.Equal("b", first.SelectedItem);
		}
	}
}
