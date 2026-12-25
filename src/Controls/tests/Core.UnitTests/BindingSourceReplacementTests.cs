using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class BindingSourceReplacementTests : BaseTestFixture
	{
		[Theory]
		[InlineData("Reflection", "Context")]
		[InlineData("Typed", "Context")]
		[InlineData("Lambda", "Context")]
		[InlineData("Reflection", "Binding")]
		[InlineData("Reflection", "Path")]
		[InlineData("Typed", "Path")]
		[InlineData("Lambda", "Path")]
		public void Issue42275_SourceUpdateDoesNotWriteToReplacement(string bindingKind, string replacement)
		{
			var oldSource = new Source(new Item("initial"));
			var newItem = new Item("new");
			var newSource = new Source(newItem);
			var entry = new Entry { BindingContext = oldSource };
			entry.SetBinding(Entry.TextProperty, CreateBinding(bindingKind));

			entry.PropertyChanging += ReplaceSource;
			oldSource.Item.UpdateName("old");
			AssertReplacementAndEdit(entry, newItem);

			void ReplaceSource(object sender, PropertyChangingEventArgs e)
			{
				if (e.PropertyName != nameof(Entry.Text))
					return;

				entry.PropertyChanging -= ReplaceSource;
				switch (replacement)
				{
					case "Context":
						entry.BindingContext = newSource;
						break;
					case "Binding":
						entry.SetBinding(Entry.TextProperty, new Binding("Item.Name", BindingMode.TwoWay, source: newSource));
						break;
					case "Path":
						oldSource.ReplaceItem(newItem);
						break;
					default:
						throw new ArgumentOutOfRangeException(nameof(replacement));
				}
			}
		}

		[Fact]
		public void Issue42275_QueuedSourceUpdateDoesNotWriteToReplacement()
		{
			var oldSource = new Source(new Item("initial"));
			var newItem = new Item("new");
			var entry = new Entry { BindingContext = oldSource };
			entry.SetBinding(Entry.TextProperty, CreateBinding("Reflection"));

			entry.PropertyChanged += QueueUpdates;
			oldSource.Item.UpdateName("first update");
			AssertReplacementAndEdit(entry, newItem);

			void QueueUpdates(object sender, PropertyChangedEventArgs e)
			{
				if (e.PropertyName != nameof(Entry.Text))
					return;

				entry.PropertyChanged -= QueueUpdates;
				oldSource.Item.UpdateName("old");
				entry.BindingContext = new Source(newItem);
			}
		}

		[Theory]
		[InlineData("Reflection", false)]
		[InlineData("Typed", false)]
		[InlineData("Lambda", false)]
		[InlineData("Reflection", true)]
		[InlineData("Typed", true)]
		[InlineData("Lambda", true)]
		public void Issue42275_SourceUpdateDoesNotWriteToUnnotifiedReplacement(string bindingKind, bool queueUpdate)
		{
			var oldItem = new Item("initial");
			var newItem = new Item("new");
			var source = new Source(oldItem);
			var entry = new Entry { BindingContext = source };
			entry.SetBinding(Entry.TextProperty, CreateBinding(bindingKind));

			entry.PropertyChanging += ReplaceItem;
			oldItem.UpdateName("old");

			Assert.Empty(newItem.Writes);
			Assert.Equal(queueUpdate ? "old-queued" : "old", entry.Text);
			entry.Text = "edit";
			Assert.Equal("edit", Assert.Single(newItem.Writes));

			void ReplaceItem(object sender, PropertyChangingEventArgs e)
			{
				if (e.PropertyName != nameof(Entry.Text))
					return;

				entry.PropertyChanging -= ReplaceItem;
				if (queueUpdate)
					oldItem.UpdateName("old-queued");
				source.Item = newItem;
			}
		}

		[Fact]
		public void Issue42275_MultiBindingUpdateDoesNotWriteToReplacementBinding()
		{
			var oldItem = new Item("initial");
			var newItem = new Item("new");
			var entry = new Entry { BindingContext = new Source(oldItem) };
			entry.SetBinding(Entry.TextProperty, new MultiBinding
			{
				Mode = BindingMode.TwoWay,
				Bindings = [CreateBinding("Reflection")],
				Converter = new SingleValueConverter()
			});

			entry.PropertyChanging += ReplaceBinding;
			oldItem.UpdateName("old");

			AssertReplacementAndEdit(entry, newItem);

			void ReplaceBinding(object sender, PropertyChangingEventArgs e)
			{
				if (e.PropertyName != nameof(Entry.Text))
					return;

				entry.PropertyChanging -= ReplaceBinding;
				entry.SetBinding(Entry.TextProperty, new Binding(nameof(Item.Name), BindingMode.TwoWay, source: newItem));
			}
		}

		[Theory]
		[InlineData("Reflection")]
		[InlineData("Typed")]
		[InlineData("Lambda")]
		public void CoercedSliderValueWritesBackOnlyToItsOriginalSource(string bindingKind)
		{
			var item = new NumericItem { Value = 0.25 };
			var source = new NumericSource { Item = item };
			var slider = new Slider { BindingContext = source };
			slider.SetBinding(Slider.ValueProperty, CreateNumericBinding(bindingKind));

			item.Value = 2;
			Assert.Equal(1d, slider.Value);
			Assert.Equal(1d, item.Value);

			var replacement = new NumericItem { Value = 0.75 };
			slider.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Slider.Value))
					source.Item = replacement;
			};
			item.Value = -1;

			Assert.Equal(0d, slider.Value);
			Assert.Equal(0.75, replacement.Value);
		}

		[Theory]
		[InlineData("Reflection", 0.5, 0.5)]
		[InlineData("Typed", 0.5, 0.5)]
		[InlineData("Lambda", 0.5, 0.5)]
		[InlineData("Reflection", -1, 0)]
		[InlineData("Typed", -1, 0)]
		[InlineData("Lambda", -1, 0)]
		public void CoercedSliderValueDoesNotOverwriteNewerSourceUpdate(string bindingKind, double newerValue, double expected)
		{
			var item = new NumericItem { Value = 0.25 };
			var slider = new Slider { BindingContext = new NumericSource { Item = item } };
			slider.SetBinding(Slider.ValueProperty, CreateNumericBinding(bindingKind));
			slider.PropertyChanging += UpdateSource;
			var wroteStaleValue = false;
			item.PropertyChanged += (_, _) => wroteStaleValue |= item.Value == 1;

			item.Value = 2;

			Assert.False(wroteStaleValue);
			Assert.Equal(expected, item.Value);
			Assert.Equal(expected, slider.Value);

			void UpdateSource(object sender, PropertyChangingEventArgs e)
			{
				if (e.PropertyName != nameof(Slider.Value))
					return;

				slider.PropertyChanging -= UpdateSource;
				item.Value = newerValue;
			}
		}

		static BindingBase CreateNumericBinding(string kind) => kind switch
		{
			"Reflection" => new Binding("Item.Value", BindingMode.TwoWay),
			"Typed" => new TypedBinding<NumericSource, double>(
				source => (source.Item.Value, true),
				(source, value) => source.Item.Value = value,
				[new(source => source, nameof(NumericSource.Item)), new(source => source.Item, nameof(NumericItem.Value))])
			{ Mode = BindingMode.TwoWay },
			"Lambda" => Binding.Create(static (NumericSource source) => source.Item.Value, BindingMode.TwoWay),
			_ => throw new ArgumentOutOfRangeException(nameof(kind))
		};

		internal sealed class NumericSource
		{
			public NumericItem Item { get; set; }
		}

		internal sealed class NumericItem : INotifyPropertyChanged
		{
			double _value;

			public event PropertyChangedEventHandler PropertyChanged;

			public double Value
			{
				get => _value;
				set
				{
					if (_value == value)
						return;

					_value = value;
					PropertyChanged?.Invoke(this, new(nameof(Value)));
				}
			}
		}

		sealed class SingleValueConverter : IMultiValueConverter
		{
			public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) => values[0];

			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => [value];
		}

		static BindingBase CreateBinding(string kind) => kind switch
		{
			"Reflection" => new Binding("Item.Name", BindingMode.TwoWay),
			"Typed" => new TypedBinding<Source, string>(
				source => (source.Item.Name, true),
				(source, value) => source.Item.Name = value,
				new Tuple<Func<Source, object>, string>[]
				{
					new(source => source, nameof(Source.Item)),
					new(source => source.Item, nameof(Item.Name))
				})
				{ Mode = BindingMode.TwoWay },
			"Lambda" => Binding.Create(static (Source source) => source.Item.Name, BindingMode.TwoWay),
			_ => throw new ArgumentOutOfRangeException(nameof(kind))
		};

		static void AssertReplacementAndEdit(Entry entry, Item newItem)
		{
			Assert.DoesNotContain("old", newItem.Writes);
			Assert.Equal("new", entry.Text);
			Assert.Equal("new", newItem.Name);

			newItem.Writes.Clear();
			entry.Text = "edit on new source";
			Assert.Equal("edit on new source", Assert.Single(newItem.Writes));
		}

		public sealed class Source(Item item) : INotifyPropertyChanged
		{
			public Item Item { get; set; } = item;

			public event PropertyChangedEventHandler PropertyChanged;

			public void ReplaceItem(Item value)
			{
				Item = value;
				PropertyChanged?.Invoke(this, new(nameof(Item)));
			}
		}

		public sealed class Item(string name) : INotifyPropertyChanged
		{
			string _name = name;

			public List<string> Writes { get; } = new();

			public string Name
			{
				get => _name;
				set
				{
					Writes.Add(value);
					if (value != _name)
						UpdateName(value);
				}
			}

			public event PropertyChangedEventHandler PropertyChanged;

			public void UpdateName(string value)
			{
				_name = value;
				PropertyChanged?.Invoke(this, new(nameof(Name)));
			}
		}
	}
}
