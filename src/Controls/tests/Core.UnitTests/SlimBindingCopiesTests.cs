#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// A Setter, a MultiBinding and Picker.ItemDisplayBinding apply a slim binding that the generators create for them: a setter
	// applies a copy to each target, and the others take it through BindingSlimAdapter.
	public class SlimBindingCopiesTests : BaseTestFixture
	{
		sealed class Person : INotifyPropertyChanged
		{
			PropertyChangedEventHandler? _changed;
			string _first = "";
			string _last = "";

			public string First
			{
				get => _first;
				set { _first = value; _changed?.Invoke(this, new PropertyChangedEventArgs(nameof(First))); }
			}

			public string Last
			{
				get => _last;
				set { _last = value; _changed?.Invoke(this, new PropertyChangedEventArgs(nameof(Last))); }
			}

			public int SubscriberCount { get; private set; }

			public event PropertyChangedEventHandler? PropertyChanged
			{
				add { _changed += value; SubscriberCount++; }
				remove { _changed -= value; SubscriberCount--; }
			}
		}

		sealed class JoinConverter : IMultiValueConverter
		{
			public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) => string.Join(" ", values);

			public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => ((string)value).Split(' ');
		}

		static OneWayBindingSlim<Person, string> First() => new(static person => person.First, 1, ListenToFirst);

		static void ListenToFirst(Person person, ref TypedBindingListeners listeners) => listeners.Listen(person, nameof(Person.First));

		static void ListenToLast(Person person, ref TypedBindingListeners listeners) => listeners.Listen(person, nameof(Person.Last));

		// The bindings of a MultiBinding update its properties of type object, and write back an instance of the source's type.
		static BindingSlimAdapter FirstOf(BindingMode mode) => new(mode == BindingMode.TwoWay
			? new TwoWayBindingSlim<Person, object?>(static person => person.First, static (person, value) => { if (value is string first) person.First = first; }, 1, ListenToFirst)
			: new OneWayBindingSlim<Person, object?>(static person => person.First, 1, ListenToFirst));

		static BindingSlimAdapter LastOf(BindingMode mode) => new(mode == BindingMode.TwoWay
			? new TwoWayBindingSlim<Person, object?>(static person => person.Last, static (person, value) => { if (value is string last) person.Last = last; }, 1, ListenToLast)
			: new OneWayBindingSlim<Person, object?>(static person => person.Last, 1, ListenToLast));

		sealed class UpperConverter : IValueConverter
		{
			public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => $"{value}".ToUpperInvariant() + parameter;

			public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
		}

		// A copy of a binding with a converter keeps the converter and its parameter.
		[Fact]
		public void StyleSetterAppliesACopyOfAConverterBindingToEachTarget()
		{
			var binding = new ConverterBindingSlim<Person, string, string>(BindingMode.OneWay, new UpperConverter(), "!", static person => person.First, null, 1, ListenToFirst);
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = binding } } };
			var ann = new Person { First = "Ann" };
			var bob = new Person { First = "Bob" };
			var first = new Label { Style = style, BindingContext = ann };
			var second = new Label { Style = style, BindingContext = bob };

			Assert.Equal(("ANN!", "BOB!"), (first.Text, second.Text));
			ann.First = "Amy";
			Assert.Equal(("AMY!", "BOB!"), (first.Text, second.Text));
		}

		[Fact]
		public void StyleSetterAppliesACopyOfTheBindingToEachTarget()
		{
			var binding = First();
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = binding } } };
			var ann = new Person { First = "Ann" };
			var bob = new Person { First = "Bob" };
			var first = new Label { BindingContext = ann, Style = style };
			var second = new Label { BindingContext = bob, Style = style };
			Assert.Equal("Ann", first.Text);
			Assert.Equal("Bob", second.Text);

			ann.First = "Anna";
			bob.First = "Bobby";
			Assert.Equal("Anna", first.Text);
			Assert.Equal("Bobby", second.Text);

			first.Style = null;
			Assert.Equal(0, ann.SubscriberCount);
			Assert.Equal(1, bob.SubscriberCount);
			// The setter's binding is never applied itself, so it can still be assigned.
			var third = new Label { BindingContext = ann };
			third.SetBinding(Label.TextProperty, binding);
			Assert.Equal("Anna", third.Text);
		}

		[Fact]
		public void TriggerSetterAppliesItsBindingWhileActive()
		{
			var person = new Person { First = "Ann" };
			var label = new Label { BindingContext = person, Text = "local" };
			label.Triggers.Add(new Trigger(typeof(Label))
			{
				Property = VisualElement.IsEnabledProperty,
				Value = false,
				Setters = { new Setter { Property = Label.TextProperty, Value = First() } },
			});
			Assert.Equal("local", label.Text);

			label.IsEnabled = false;
			Assert.Equal("Ann", label.Text);
			person.First = "Anna";
			Assert.Equal("Anna", label.Text);

			label.IsEnabled = true;
			Assert.Equal("local", label.Text);
			Assert.Equal(0, person.SubscriberCount);

			label.IsEnabled = false;
			Assert.Equal("Anna", label.Text);
		}

		[Fact]
		public void VisualStateSetterAppliesItsBindingInItsState()
		{
			var person = new Person { First = "Ann" };
			var label = new Label { BindingContext = person };
			var selected = new VisualState { Name = "Selected", Setters = { new Setter { Property = Label.TextProperty, Value = First() } } };
			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList
			{
				new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = "Normal" }, selected } },
			});

			Assert.True(VisualStateManager.GoToState(label, "Selected"));
			Assert.Equal("Ann", label.Text);
			person.First = "Anna";
			Assert.Equal("Anna", label.Text);

			Assert.True(VisualStateManager.GoToState(label, "Normal"));
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
			Assert.Equal(0, person.SubscriberCount);
		}

		[Fact]
		public void SourcedBindingOfASetterReadsItsSourceForEachTarget()
		{
			var person = new Person { First = "Ann" };
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = new SourcedBindingSlim(First(), person) } } };
			var first = new Label { Style = style };
			var second = new Label { Style = style, BindingContext = new Person { First = "Bob" } };

			person.First = "Anna";
			Assert.Equal("Anna", first.Text);
			Assert.Equal("Anna", second.Text);
			Assert.Equal(2, person.SubscriberCount);
		}

		[Fact]
		public void MultiBindingCombinesSlimBindingsWithItsConverter()
		{
			var person = new Person { First = "Ann", Last = "Lee" };
			var label = new Label { BindingContext = person };
			label.SetBinding(Label.TextProperty, new MultiBinding
			{
				Converter = new JoinConverter(),
				Bindings = { FirstOf(BindingMode.OneWay), LastOf(BindingMode.OneWay) },
			});
			Assert.Equal("Ann Lee", label.Text);

			person.Last = "Li";
			Assert.Equal("Ann Li", label.Text);

			label.BindingContext = new Person { First = "Bob", Last = "Ray" };
			Assert.Equal("Bob Ray", label.Text);
			Assert.Equal(0, person.SubscriberCount);
		}

		[Fact]
		public void MultiBindingRefreshesAfterAReentrantSlimSourceUpdate()
		{
			var person = new Person { First = "Ann", Last = "Lee" };
			var label = new Label { BindingContext = person };
			label.SetBinding(Label.TextProperty, new MultiBinding
			{
				Converter = new JoinConverter(),
				Bindings = { FirstOf(BindingMode.OneWay), LastOf(BindingMode.OneWay) },
			});
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Text) && label.Text == "Ann Li")
					person.Last = "Lin";
			};

			person.Last = "Li";

			Assert.Equal("Ann Lin", label.Text);
		}

		[Fact]
		public void TwoWayMultiBindingWritesTheConvertedValuesBack()
		{
			var person = new Person { First = "Ann", Last = "Lee" };
			var entry = new Entry { BindingContext = person };
			entry.SetBinding(Entry.TextProperty, new MultiBinding
			{
				Converter = new JoinConverter(),
				Mode = BindingMode.TwoWay,
				Bindings = { FirstOf(BindingMode.TwoWay), LastOf(BindingMode.TwoWay) },
			});
			Assert.Equal("Ann Lee", entry.Text);

			entry.Text = "Bob Ray";
			Assert.Equal("Bob", person.First);
			Assert.Equal("Ray", person.Last);

			person.First = "Ted";
			Assert.Equal("Ted Ray", entry.Text);
		}

		[Fact]
		public void MultiBindingOfAStyleAppliesCopiesOfItsBindings()
		{
			var style = new Style(typeof(Label))
			{
				Setters =
				{
					new Setter
					{
						Property = Label.TextProperty,
						Value = new MultiBinding { StringFormat = "{0} {1}", Bindings = { FirstOf(BindingMode.OneWay), LastOf(BindingMode.OneWay) } },
					},
				},
			};
			var ann = new Person { First = "Ann", Last = "Lee" };
			var bob = new Person { First = "Bob", Last = "Ray" };
			var first = new Label { BindingContext = ann, Style = style };
			var second = new Label { BindingContext = bob, Style = style };

			ann.First = "Anna";
			Assert.Equal("Anna Lee", first.Text);
			Assert.Equal("Bob Ray", second.Text);
		}

		[Fact]
		public void PickerDisplaysEachItemWithTheSlimBinding()
		{
			var people = new List<Person> { new() { First = "Ann" }, new() { First = "Bob" } };
			var picker = new Picker
			{
				ItemDisplayBinding = new BindingSlimAdapter(new OneTimeBindingSlim<Person, string>(static person => person.First)),
				ItemsSource = people,
			};

			Assert.Equal(new[] { "Ann", "Bob" }, picker.Items);
			Assert.Equal(0, people[0].SubscriberCount);

			picker.SelectedIndex = 1;
			Assert.Equal("Bob", ((IPicker)picker).GetItem(1));
		}

		[Fact]
		public void AdapterTakesTheModeOfTheSlimBindingAndRejectsABindingBase()
		{
			Assert.Equal(BindingMode.OneTime, new BindingSlimAdapter(new OneTimeBindingSlim<Person, string>(static person => person.First)).Mode);
			Assert.Throws<ArgumentException>(() => new BindingSlimAdapter(new Binding("First")));
		}
	}
}
