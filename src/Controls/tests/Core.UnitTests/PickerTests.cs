using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class PickerTests : BaseTestFixture
	{
		class PickerTestsContextFixture
		{
			public class PickerTestsNestedClass
			{
				public string Nested { get; set; }
			}

			public PickerTestsNestedClass Nested { get; set; }

			public string DisplayName { get; set; }

			public string ComplexName { get; set; }

			public PickerTestsContextFixture(string displayName, string complexName)
			{
				DisplayName = displayName;
				ComplexName = complexName;
			}

			public PickerTestsContextFixture()
			{
			}
		}

		class PickerTestsBindingContext
		{
			public ObservableCollection<object> Items { get; set; }

			public object SelectedItem { get; set; }
		}

		class PickerTestValueConverter : IValueConverter
		{
			public bool ConvertCalled { get; private set; }

			public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
			{
				ConvertCalled = true;
				var cf = (PickerTestsContextFixture)value;
				return cf.DisplayName;
			}

			public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
			{
				throw new NotImplementedException();
			}
		}

		class ObservableRangeCollection<T> : ObservableCollection<T>
		{
			static readonly PropertyChangedEventArgs CountChangedArgs = new(nameof(Count));
			static readonly PropertyChangedEventArgs IndexerChangedArgs = new("Item[]");

			public void InsertRange(int index, IEnumerable<T> items)
			{
				CheckReentrancy();
				int currIndex = index;
				foreach (T item in items)
				{
					Items.Insert(currIndex++, item);
				}

				OnPropertyChanged(CountChangedArgs);
				OnPropertyChanged(IndexerChangedArgs);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, items.ToList(), index));
			}

			public void RemoveRange(int index, int count)
			{
				CheckReentrancy();
				T[] removeItems = new T[count];
				for (int i = 0; i < count; i++)
				{
					// Always remove at index, since removing each item at index shifts the next item to that spot
					removeItems[i] = Items[index];
					Items.RemoveAt(index);
				}

				OnPropertyChanged(CountChangedArgs);
				OnPropertyChanged(IndexerChangedArgs);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removeItems, index));
			}
		}

		[Fact]
		public void TestSetSelectedIndexOnNullRows()
		{
			var picker = new Picker();

			Assert.Empty(picker.Items);
			Assert.Equal(-1, picker.SelectedIndex);

			picker.SelectedIndex = 2;

			Assert.Equal(-1, picker.SelectedIndex);
		}

		// Confirms SelectedIndexProperty's coerceValue reuses the original boxed value instead of
		// reboxing when the index is already in range, and still reboxes when it's clamped.
		[Fact]
		public void SelectedIndexCoerceValueReusesBoxWhenAlreadyInRange()
		{
			var picker = new Picker();
			picker.Items.Add("John");
			picker.Items.Add("Paul");
			picker.Items.Add("George");
			object boxedValue = 1;

			var result = Picker.SelectedIndexProperty.CoerceValue(picker, boxedValue);

			Assert.Same(boxedValue, result);
			Assert.Equal(1, (int)result);
		}

		[Fact]
		public void SelectedIndexCoerceValueReboxesWhenOutOfRange()
		{
			var picker = new Picker();
			picker.Items.Add("John");
			picker.Items.Add("Paul");
			picker.Items.Add("George");
			object boxedValue = 5;

			var result = Picker.SelectedIndexProperty.CoerceValue(picker, boxedValue);

			Assert.NotSame(boxedValue, result);
			Assert.Equal(2, (int)result);
		}

		[Fact]
		public void SelectedIndexSetBeforeItemsSourceAppliesAfterItemsSource()
		{
			var selectedIndexChangedCount = 0;
			var picker = new Picker();
			picker.SelectedIndexChanged += (sender, args) => selectedIndexChangedCount++;

			picker.SelectedIndex = 1;

			Assert.Equal(-1, picker.SelectedIndex);

			picker.ItemsSource = new ObservableCollection<string>
			{
				"John",
				"Paul",
				"George"
			};

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("Paul", picker.SelectedItem);
			Assert.Equal(0, selectedIndexChangedCount);
		}

		[Fact]
		public void SelectedIndexSetBeforeInlineItemsAppliesWhenIndexBecomesValid()
		{
			var selectedIndexChangedCount = 0;
			var picker = new Picker();
			picker.SelectedIndexChanged += (sender, args) => selectedIndexChangedCount++;

			picker.SelectedIndex = 2;

			picker.Items.Add("John");
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);

			picker.Items.Add("Paul");
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);

			picker.Items.Add("George");

			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("George", picker.SelectedItem);
			Assert.Equal(0, selectedIndexChangedCount);
		}

		[Fact]
		public void SelectedIndexSetBeforeInlineItemsSurvivesParentSetUntilIndexBecomesValid()
		{
			var selectedIndexChangedCount = 0;
			var picker = new Picker();
			picker.SelectedIndexChanged += (sender, args) => selectedIndexChangedCount++;

			picker.SelectedIndex = 2;
			picker.Items.Add("John");

			var layout = new VerticalStackLayout();
			layout.Children.Add(picker);

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);

			picker.Items.Add("Paul");
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);

			picker.Items.Add("George");

			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("George", picker.SelectedItem);
			Assert.Equal(0, selectedIndexChangedCount);
		}

		[Fact]
		public void SelectedIndexSetBeforeInlineItemsSurvivesHandlerAttachmentUntilIndexBecomesValid()
		{
			var selectedIndexChangedCount = 0;
			var picker = new Picker();
			picker.SelectedIndexChanged += (sender, args) => selectedIndexChangedCount++;

			picker.SelectedIndex = 2;
			picker.Items.Add("John");

			picker.Handler = Substitute.For<IViewHandler>();

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);

			picker.Items.Add("Paul");
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);

			picker.Items.Add("George");

			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("George", picker.SelectedItem);
			Assert.Equal(0, selectedIndexChangedCount);
		}

		[Fact]
		public void SelectedIndexSetBeforeItemsSourceClampsAfterItemsSource()
		{
			var selectedIndexChangedCount = 0;
			var picker = new Picker();
			picker.SelectedIndexChanged += (sender, args) => selectedIndexChangedCount++;

			picker.SelectedIndex = 42;
			picker.ItemsSource = new ObservableCollection<string>
			{
				"John",
				"Paul",
				"George"
			};

			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("George", picker.SelectedItem);
			Assert.Equal(0, selectedIndexChangedCount);
		}

		[Fact]
		public void PendingSelectedIndexCanBeClearedBeforeItemsLoad()
		{
			var picker = new Picker();

			picker.SelectedIndex = 2;
			picker.SelectedIndex = -1;
			picker.ItemsSource = new ObservableCollection<string>
			{
				"John",
				"Paul",
				"George"
			};

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
		}

		[Fact]
		public void SelectedItemSetBeforeItemsSourceIsSelected()
		{
			// https://github.com/dotnet/maui/issues/30644
			var selectedIndexChangedCount = 0;
			var picker = new Picker();
			picker.SelectedIndexChanged += (sender, args) => selectedIndexChangedCount++;

			picker.SelectedItem = "Paul";
			picker.ItemsSource = new ObservableCollection<string>
			{
				"John",
				"Paul",
				"George"
			};

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("Paul", picker.SelectedItem);
			// Same as when ItemsSource is set first and SelectedItem second
			Assert.Equal(1, selectedIndexChangedCount);
		}

		[Fact]
		public void SelectedItemBoundBeforeItemsSourceKeepsBoundValue()
		{
			// https://github.com/dotnet/maui/issues/30644
			var paul = new PickerTestsContextFixture("Paul", "Paul");
			var bindingContext = new PickerTestsBindingContext
			{
				Items = new ObservableCollection<object>
				{
					new PickerTestsContextFixture("John", "John"),
					paul
				},
				SelectedItem = paul
			};
			var picker = new Picker
			{
				BindingContext = bindingContext,
				ItemDisplayBinding = new Binding("DisplayName"),
			};

			picker.SetBinding(Picker.SelectedItemProperty, "SelectedItem");
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Same(paul, picker.SelectedItem);
			Assert.Same(paul, bindingContext.SelectedItem);
		}

		[Fact]
		public void SelectedItemNotInItemsSourceSetBeforeItemsSourceIsCleared()
		{
			var picker = new Picker();

			picker.SelectedItem = "Ringo";
			picker.ItemsSource = new ObservableCollection<string>
			{
				"John",
				"Paul",
				"George"
			};

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
		}

		[Fact]
		public void SelectedItemSetAfterPendingSelectedIndexClearsPendingIndex()
		{
			var items = new ObservableCollection<string>();
			var picker = new Picker
			{
				ItemsSource = items
			};

			picker.SelectedIndex = 2;

			Assert.Equal(-1, picker.SelectedIndex);

			picker.SelectedItem = "Paul";

			items.Add("John");
			items.Add("Paul");
			items.Add("George");

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("Paul", picker.SelectedItem);
		}

		[Fact]
		public void SelectedIndexSetBeforeEmptyItemsSourceAppliesWhenIndexBecomesValid()
		{
			var selectedIndexChangedCount = 0;
			var items = new ObservableCollection<string>();
			var picker = new Picker();
			picker.SelectedIndexChanged += (sender, args) => selectedIndexChangedCount++;

			picker.SelectedIndex = 2;
			picker.ItemsSource = items;

			items.Add("John");
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);

			items.Add("Paul");
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);

			items.Add("George");

			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("George", picker.SelectedItem);
			Assert.Equal(0, selectedIndexChangedCount);
		}

		[Fact]
		public void TestSelectedIndexInRange()
		{
			var picker = new Picker
			{
				Items = { "John", "Paul", "George", "Ringo" },
				SelectedIndex = 2
			};

			Assert.Equal(2, picker.SelectedIndex);

			picker.SelectedIndex = 42;
			Assert.Equal(3, picker.SelectedIndex);

			picker.SelectedIndex = -1;
			Assert.Equal(-1, picker.SelectedIndex);

			picker.SelectedIndex = -42;
			Assert.Equal(-1, picker.SelectedIndex);
		}

		[Fact]
		public void TestSelectedIndexInRangeDefaultSelectedIndex()
		{
			var picker = new Picker
			{
				Items = { "John", "Paul", "George", "Ringo" }
			};

			Assert.Equal(-1, picker.SelectedIndex);

			picker.SelectedIndex = -5;
			Assert.Equal(-1, picker.SelectedIndex);

			picker.SelectedIndex = 2;
			Assert.Equal(2, picker.SelectedIndex);

			picker.SelectedIndex = 42;
			Assert.Equal(3, picker.SelectedIndex);

			picker.SelectedIndex = -1;
			Assert.Equal(-1, picker.SelectedIndex);

			picker.SelectedIndex = -42;
			Assert.Equal(-1, picker.SelectedIndex);
		}

		[Fact]
		public void TestSelectedIndexChangedOnCollectionShrink()
		{
			var picker = new Picker { Items = { "John", "Paul", "George", "Ringo" }, SelectedIndex = 3 };

			Assert.Equal(3, picker.SelectedIndex);

			picker.Items.RemoveAt(3);
			picker.Items.RemoveAt(2);

			Assert.Equal(1, picker.SelectedIndex);

			picker.Items.Clear();
			Assert.Equal(-1, picker.SelectedIndex);
		}

		[Fact]
		public void TestSelectedIndexOutOfRangeUpdatesSelectedItem()
		{
			var picker = new Picker
			{
				ItemsSource = new ObservableCollection<string>
				{
					"Monkey",
					"Banana",
					"Lemon"
				},
				SelectedIndex = 0
			};
			Assert.Equal("Monkey", picker.SelectedItem);
			picker.SelectedIndex = 42;
			Assert.Equal("Lemon", picker.SelectedItem);
			picker.SelectedIndex = -42;
			Assert.Null(picker.SelectedItem);
		}

		[Fact]
		public void TestUnsubscribeINotifyCollectionChanged()
		{
			var list = new ObservableCollection<string>();
			var picker = new Picker
			{
				ItemsSource = list
			};
			Assert.Empty(picker.Items);
			var newList = new ObservableCollection<string>();
			picker.ItemsSource = newList;
			list.Add("item");
			Assert.Empty(picker.Items);
		}

		[Fact]
		public void TestEmptyCollectionResetItems()
		{
			var list = new ObservableCollection<string>
			{
				"John",
				"George",
				"Ringo"
			};
			var picker = new Picker
			{
				ItemsSource = list
			};
			Assert.Equal(3, picker.Items.Count);
			picker.ItemsSource = new ObservableCollection<string>();
			Assert.Empty(picker.Items);
		}

		[Fact]
		public void TestSetItemsSourceProperty()
		{
			var items = new ObservableCollection<object>
			{
				new { Name = "John" },
				"Paul",
				"Ringo",
				0,
				new DateTime(1970, 1, 1),
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items
			};
			Assert.Equal(5, picker.Items.Count);
			Assert.Equal("John", picker.Items[0]);
			Assert.Null(picker.Items[3]);
		}

		[Fact]
		public void TestDisplayConverter()
		{
			var obj = new PickerTestsContextFixture("John", "John Doe");
			var converter = new PickerTestValueConverter();
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding(Binding.SelfPath, converter: converter),
				ItemsSource = new ObservableCollection<object>
				{
					obj
				}
			};
			Assert.True(converter.ConvertCalled);
			Assert.Equal("John", picker.Items[0]);
		}

		[Fact]
		public void TestItemsSourceCollectionChangedAppend()
		{
			var items = new ObservableCollection<object>
			{
				new { Name = "John" },
				"Paul",
				"Ringo"
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items,
				SelectedIndex = 0
			};
			Assert.Equal(3, picker.Items.Count);
			Assert.Equal("John", picker.Items[0]);
			items.Add(new { Name = "George" });
			Assert.Equal(4, picker.Items.Count);
			Assert.Equal("George", picker.Items[picker.Items.Count - 1]);
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task PickerDoesNotLeakWhenItemsSourceIsLongLivedCollection()
		{
			var sharedRoot = new ObservableCollection<string> { "a", "b", "c" };

			WeakReference CreatePickerReference()
			{
				var picker = new Picker
				{
					ItemsSource = sharedRoot
				};

				return new WeakReference(picker);
			}

			var reference = CreatePickerReference();

			Assert.False(await reference.WaitForCollect(), "Picker should be collected, but it was retained by the shared ObservableCollection's CollectionChanged subscription.");

			GC.KeepAlive(sharedRoot);
		}

		[Fact]
		public void TestItemsSourceCollectionChangedClear()
		{
			var items = new ObservableCollection<object>
			{
				new { Name = "John" },
				"Paul",
				"Ringo"
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items,
				SelectedIndex = 0
			};
			Assert.Equal(3, picker.Items.Count);
			items.Clear();
			Assert.Empty(picker.Items);
		}

		[Fact]
		public void TestItemsSourceCollectionChangedInsert()
		{
			var items = new ObservableCollection<object>
			{
				new { Name = "John" },
				"Paul",
				"Ringo"
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items,
				SelectedIndex = 0
			};
			Assert.Equal(3, picker.Items.Count);
			Assert.Equal("John", picker.Items[0]);
			items.Insert(1, new { Name = "George" });
			Assert.Equal(4, picker.Items.Count);
			Assert.Equal("George", picker.Items[1]);
		}

		[Fact]
		public void TestItemsSourceCollectionChangedReAssign()
		{
			var items = new ObservableCollection<object>
			{
				new { Name = "John" },
				"Paul",
				"Ringo"
			};
			var bindingContext = new { Items = items };
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				BindingContext = bindingContext
			};
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			Assert.Equal(3, picker.Items.Count);
			items = new ObservableCollection<object>
			{
				"Peach",
				"Orange"
			};
			picker.BindingContext = new { Items = items };
			picker.ItemDisplayBinding = null;
			Assert.Equal(2, picker.Items.Count);
			Assert.Equal("Peach", picker.Items[0]);
		}

		[Fact]
		public void TestItemsSourceCollectionChangedRemove()
		{
			var items = new ObservableCollection<object>
			{
				new { Name = "John" },
				new { Name = "Paul" },
				new { Name = "Ringo"},
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items,
				SelectedIndex = 0
			};
			Assert.Equal(3, picker.Items.Count);
			Assert.Equal("John", picker.Items[0]);
			items.RemoveAt(1);
			Assert.Equal(2, picker.Items.Count);
			Assert.Equal("Ringo", picker.Items[1]);
		}

		[Theory]
		[InlineData(0, new string[] { "George" })]
		[InlineData(1, new string[] { "George" })]
		[InlineData(2, new string[] { "George" })]
		[InlineData(3, new string[] { "George" })]
		[InlineData(0, new string[] { "George", "Pete" })]
		[InlineData(1, new string[] { "George", "Pete" })]
		[InlineData(2, new string[] { "George", "Pete" })]
		[InlineData(3, new string[] { "George", "Pete" })]
		public void TestItemsSourceCollectionChangedInsertBeforeSelected(int insertionIndex, string[] insertNames)
		{
			var items = new ObservableRangeCollection<object>
			{
				new { Name = "John" },
				new { Name = "Paul" },
				new { Name = "Ringo" }
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items,
				SelectedIndex = 1
			};
			var originalSelectedItem = picker.SelectedItem;
			items.InsertRange(insertionIndex, insertNames.Select(name => new { Name = name }));
			Assert.Equal(3 + insertNames.Length, picker.Items.Count);
			// The selected item should remain the same, but the index should update
			Assert.Equal(originalSelectedItem, picker.SelectedItem);
			Assert.Equal(items.IndexOf(originalSelectedItem), picker.SelectedIndex);
		}

		[Theory]
		// Cases where removed items do NOT include the selected item (Paul at index 1)
		[InlineData(0, 1, true)]  // Remove John - Paul should be preserved
		[InlineData(2, 1, true)]  // Remove Ringo - Paul should be preserved
		[InlineData(2, 2, true)]  // Remove Ringo and George - Paul should be preserved
		// Cases where removed items include the selected item
		[InlineData(1, 1, false)] // Remove Paul - selection changes
		[InlineData(0, 2, false)] // Remove John and Paul - selection changes
		[InlineData(1, 2, false)] // Remove Paul and Ringo - selection changes
		public void TestItemsSourceCollectionChangedRemoveBeforeSelected(int removeIndex, int removeCount, bool selectedItemPreserved)
		{
			var items = new ObservableRangeCollection<object>
			{
				new { Name = "John" },
				new { Name = "Paul" },
				new { Name = "Ringo" },
				new { Name = "George" }
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items,
				SelectedIndex = 1
			};
			var originalSelectedItem = picker.SelectedItem;
			items.RemoveRange(removeIndex, removeCount);

			Assert.Equal(4 - removeCount, picker.Items.Count);
			if (selectedItemPreserved)
			{
				// The selected item should remain the same, but the index should update
				Assert.Equal(originalSelectedItem, picker.SelectedItem);
				Assert.Equal(items.IndexOf(originalSelectedItem), picker.SelectedIndex);
			}
			else
			{
				// The selected item was removed, so a different item is now selected
				Assert.NotEqual(originalSelectedItem, picker.SelectedItem);
			}
		}

		[Theory]
		[InlineData(1)]
		[InlineData(2)]
		public void TestItemsSourceCollectionChangedRemoveAtEndSelected(int removeCount)
		{
			var items = new ObservableRangeCollection<object>
			{
				new { Name = "John" },
				new { Name = "Paul" },
				new { Name = "Ringo" },
				new { Name = "George" }
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items,
				SelectedIndex = 4 - removeCount
			};
			items.RemoveRange(4 - removeCount, removeCount);

			Assert.Equal(4 - removeCount, picker.Items.Count);
			// When the selected item is removed, selection should be cleared
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
		}

		[Fact]
		public void TestSelectedIndexAssignedItemsSourceCollectionChangedAppend()
		{
			var items = new ObservableCollection<object>
			{
				new { Name = "John" },
				new { Name = "Paul" },
				"Ringo"
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items,
			};

			picker.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == nameof(Picker.SelectedIndex))
				{
					items.Add(new { Name = "George" });
				}
			};

			picker.SelectedIndex = 1;

			Assert.Equal(4, picker.Items.Count);
			Assert.Equal("George", picker.Items[picker.Items.Count - 1]);
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal(items[1], picker.SelectedItem);
		}

		[Fact]
		public void TestSelectedIndexAssignedItemsSourceCollectionChangedClear()
		{
			var items = new ObservableCollection<object>
			{
				new { Name = "John" },
				"Paul",
				"Ringo"
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items,
			};

			picker.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == nameof(Picker.SelectedIndex))
				{
					items.Clear();
				}
			};

			picker.SelectedIndex = 1;

			Assert.Empty(picker.Items);
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
		}

		[Fact]
		public void TestSelectedIndexAssignedItemsSourceCollectionChangedInsert()
		{
			var items = new ObservableCollection<object>
			{
				new { Name = "John" },
				"Paul",
				"Ringo"
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items,
			};

			picker.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == nameof(Picker.SelectedIndex))
				{
					items.Insert(1, new { Name = "George" });
				}
			};

			picker.SelectedIndex = 2;

			Assert.Equal(4, picker.Items.Count);
			Assert.Equal("George", picker.Items[1]);
			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal(items[2], picker.SelectedItem);
		}

		[Fact]
		public void TestSelectedIndexAssignedItemsSourceCollectionChangedReAssign()
		{
			var items = new ObservableCollection<object>
			{
				new { Name = "John" },
				"Paul",
				"Ringo"
			};
			var bindingContext = new { Items = items };
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				BindingContext = bindingContext
			};
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");

			picker.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == nameof(Picker.SelectedIndex))
				{
					items = new ObservableCollection<object>
					{
						"Peach",
						"Orange"
					};
					picker.BindingContext = new { Items = items };
					picker.ItemDisplayBinding = null;
				}
			};

			picker.SelectedIndex = 1;

			Assert.Equal(2, picker.Items.Count);
			Assert.Equal("Peach", picker.Items[0]);
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("Orange", picker.SelectedItem);
		}

		[Fact]
		public void TestSelectedItemAssignedItemsSourceCollectionChangedRemove()
		{
			var items = new ObservableCollection<object>
			{
				new { Name = "John" },
				new { Name = "Paul" },
				new { Name = "Ringo"},
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Name"),
				ItemsSource = items,
			};

			picker.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == nameof(Picker.SelectedIndex))
				{
					items.RemoveAt(1);
				}
			};

			picker.SelectedIndex = 1;

			Assert.Equal(2, picker.Items.Count);
			Assert.Equal("Ringo", picker.Items[1]);
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal(items[1], picker.SelectedItem);
		}

		[Fact]
		public void SettingSelectedIndexUpdatesSelectedItem()
		{
			var source = Enum.GetNames(typeof(HorizontalAlignment));

			var picker = new Picker
			{
				WidthRequest = 200,
				ItemsSource = source,
				SelectedItem = source[0]
			};

			picker.SelectedIndex = 1;
			Assert.Equal(source[1], picker.SelectedItem);
		}


		[Fact]
		public void TestItemsSourceCollectionOfStrings()
		{
			var items = new ObservableCollection<string>
			{
				"John",
				"Paul",
				"Ringo"
			};
			var picker = new Picker
			{
				ItemsSource = items,
				SelectedIndex = 0
			};
			Assert.Equal(3, picker.Items.Count);
			Assert.Equal("John", picker.Items[0]);
		}

		[Fact]
		public void TestSelectedItemDefault()
		{
			var bindingContext = new PickerTestsBindingContext
			{
				Items = new ObservableCollection<object>
				{
					new PickerTestsContextFixture("John", "John")
				}
			};
			var picker = new Picker
			{
				BindingContext = bindingContext
			};
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			picker.SetBinding(Picker.SelectedItemProperty, "SelectedItem");
			Assert.Single(picker.Items);
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Equal(bindingContext.SelectedItem, picker.SelectedItem);
		}

		[Fact]
		public void ThrowsWhenModifyingItemsIfItemsSourceIsSet()
		{
			var picker = new Picker
			{
				ItemsSource = new System.Collections.Generic.List<object>()
			};
			Assert.Throws<InvalidOperationException>(() => picker.Items.Add("foo"));
		}

		[Fact]
		public void TestNestedDisplayMemberPathExpression()
		{
			var obj = new PickerTestsContextFixture
			{
				Nested = new PickerTestsContextFixture.PickerTestsNestedClass
				{
					Nested = "NestedProperty"
				}
			};
			var picker = new Picker
			{
				ItemDisplayBinding = new Binding("Nested.Nested"),
				ItemsSource = new ObservableCollection<object>
				{
					obj
				},
				SelectedIndex = 0
			};
			Assert.Equal("NestedProperty", picker.Items[0]);
		}

		[Fact]
		public void TestItemsSourceEnums()
		{
			var picker = new Picker
			{
				ItemsSource = new ObservableCollection<TextAlignment>
				{
					TextAlignment.Start,
					TextAlignment.Center,
					TextAlignment.End
				},
				SelectedIndex = 0
			};
			Assert.Equal("Start", picker.Items[0]);
		}

		[Fact]
		public void TestSelectedItemSet()
		{
			var obj = new PickerTestsContextFixture("John", "John");
			var bindingContext = new PickerTestsBindingContext
			{
				Items = new ObservableCollection<object>
				{
					obj
				},
				SelectedItem = obj
			};
			var picker = new Picker
			{
				BindingContext = bindingContext,
				ItemDisplayBinding = new Binding("DisplayName"),
			};
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			picker.SetBinding(Picker.SelectedItemProperty, "SelectedItem");
			Assert.Single(picker.Items);
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal(obj, picker.SelectedItem);
		}

		[Fact]
		public void TestSelectedItemChangeSelectedIndex()
		{
			var obj = new PickerTestsContextFixture("John", "John");
			var bindingContext = new PickerTestsBindingContext
			{
				Items = new ObservableCollection<object>
				{
					obj
				},
			};
			var picker = new Picker
			{
				BindingContext = bindingContext,
				ItemDisplayBinding = new Binding("DisplayName"),
			};
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			picker.SetBinding(Picker.SelectedItemProperty, "SelectedItem");
			Assert.Single(picker.Items);
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);

			picker.SelectedItem = obj;
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal(obj, picker.SelectedItem);
		}

		[Fact]
		public void NullItemReturnsEmptyStringFromInterface()
		{
			var picker = new Picker
			{
				ItemsSource = new ObservableCollection<object>
				{
					(string)null, "John Doe"
				}
			};

			var thing = (picker as IPicker).GetItem(0);
			Assert.NotNull(thing);
		}

		// https://github.com/dotnet/maui/issues/29235
		[Fact]
		public void PickerPreservesSelectedItemAfterRemovingItemBeforeSelection()
		{
			// Arrange: Create a picker with items and select "Item2" (index 2)
			var items = new ObservableCollection<string> { "Item0", "Item1", "Item2" };
			var picker = new Picker
			{
				ItemsSource = items,
				SelectedIndex = 2 // Select "Item2"
			};

			Assert.Equal("Item2", picker.SelectedItem);
			Assert.Equal(2, picker.SelectedIndex);

			// Act: Remove the first item (before the selection)
			items.RemoveAt(0);

			// Assert: SelectedItem should still be "Item2", but index should now be 1
			Assert.Equal("Item2", picker.SelectedItem);
			Assert.Equal(1, picker.SelectedIndex);
		}

		// https://github.com/dotnet/maui/issues/29235
		[Fact]
		public void PickerPreservesSelectedItemAfterInsertingItemBeforeSelection()
		{
			// Arrange: Create a picker with items and select "Dog" (index 1)
			var items = new ObservableCollection<string> { "Cat", "Dog", "Rabbit" };
			var picker = new Picker
			{
				ItemsSource = items,
				SelectedIndex = 1 // Select "Dog"
			};

			Assert.Equal("Dog", picker.SelectedItem);
			Assert.Equal(1, picker.SelectedIndex);

			// Act: Insert an item at the beginning
			items.Insert(0, "Goat");

			// Assert: SelectedItem should still be "Dog", and index should now be 2
			Assert.Equal("Dog", picker.SelectedItem);
			Assert.Equal(2, picker.SelectedIndex);
		}

		// https://github.com/dotnet/maui/issues/33307
		[Fact]
		public void PickerClearsSelectionWhenSelectedItemIsRemovedFromItemsSource()
		{
			// Arrange
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var picker = new Picker
			{
				ItemsSource = items,
				SelectedItem = "B"
			};

			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(1, picker.SelectedIndex);

			// Act: Remove the selected item
			items.Remove("B");

			// Assert: Selection should be cleared
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
		}

		// https://github.com/dotnet/maui/issues/33307
		[Fact]
		public void PickerRetainsSelectionWhenUnselectedItemIsRemovedFromItemsSource()
		{
			// Arrange
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var picker = new Picker
			{
				ItemsSource = items,
				SelectedItem = "C"
			};

			Assert.Equal("C", picker.SelectedItem);
			Assert.Equal(2, picker.SelectedIndex);

			// Act: Remove an item that is not selected
			items.Remove("A");

			// Assert: SelectedItem should still be "C", index adjusted
			Assert.Equal("C", picker.SelectedItem);
			Assert.Equal(1, picker.SelectedIndex);
		}

		// https://github.com/dotnet/maui/issues/33307
		[Fact]
		public void PickerRetainsSelectionWhenItemsAreInsertedBeforeAndAfterSelection()
		{
			// Arrange
			var items = new ObservableCollection<string> { "X", "Y", "Z" };
			var picker = new Picker
			{
				ItemsSource = items,
				SelectedItem = "Y"
			};

			Assert.Equal("Y", picker.SelectedItem);
			Assert.Equal(1, picker.SelectedIndex);

			// Act: Insert an item before the selected item
			items.Insert(0, "W");

			// Assert: SelectedItem should still be "Y", index shifted
			Assert.Equal("Y", picker.SelectedItem);
			Assert.Equal(2, picker.SelectedIndex);

			// Act: Insert an item after the selected item
			items.Insert(4, "V");

			// Assert: SelectedItem and index remain unchanged
			Assert.Equal("Y", picker.SelectedItem);
			Assert.Equal(2, picker.SelectedIndex);
		}

		// https://github.com/dotnet/maui/issues/33307
		[Fact]
		public void PickerRetainsSelectionWhenDuplicateSelectedItemIsRemoved()
		{
			// Arrange
			var items = new ObservableCollection<string> { "A", "B", "B" };

			var picker = new Picker
			{
				ItemsSource = items,
				SelectedItem = "B"
			};

			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(1, picker.SelectedIndex);

			// Act: Remove the first matching selected item
			items.RemoveAt(1);

			// Assert: Selection should remain because another equal item still exists
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(1, picker.SelectedIndex);
		}

		// https://github.com/dotnet/maui/issues/33307
		[Fact]
		public void PickerRetainsSelectionWhenSelectedItemIsMoved()
		{
			// Arrange
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var picker = new Picker
			{
				ItemsSource = items,
				SelectedItem = "B"
			};

			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(1, picker.SelectedIndex);

			// Act: Move the selected item
			items.Move(1, 2);

			// Assert: SelectedItem should still be "B", index updated
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(2, picker.SelectedIndex);
		}

		class PickerChoice
		{
			public PickerChoice(string text) => Text = text;

			public string Text { get; }
		}

		class PickerChoicesViewModel : INotifyPropertyChanged
		{
			PickerChoice _selectedItem;

			public PickerChoicesViewModel(string selected)
			{
				Items = new ObservableCollection<PickerChoice> { new("Apple"), new("Banana"), new("Cherry") };
				_selectedItem = Items.FirstOrDefault(i => i.Text == selected);
			}

			public ObservableCollection<PickerChoice> Items { get; }

			// Writes that changed the selection
			public List<PickerChoice> Changes { get; } = new();

			public PickerChoice SelectedItem
			{
				get => _selectedItem;
				set
				{
					if (_selectedItem == value)
						return;
					Changes.Add(value);
					_selectedItem = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedItem)));
				}
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		// https://github.com/dotnet/maui/issues/41308
		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public void ChangingBindingContextDoesNotWriteSelectionIntoViewModels(bool bindSelectedItemFirst, bool inheritContext)
		{
			var apple = new PickerChoicesViewModel("Apple");
			var banana = new PickerChoicesViewModel("Banana");
			var none = new PickerChoicesViewModel(null);

			var picker = new Picker { ItemDisplayBinding = new Binding(nameof(PickerChoice.Text)) };
			if (bindSelectedItemFirst)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerChoicesViewModel.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerChoicesViewModel.Items));
			if (!bindSelectedItemFirst)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerChoicesViewModel.SelectedItem), BindingMode.TwoWay);

			BindableObject contextOwner = inheritContext ? new ContentView { Content = picker } : picker;
			foreach (var context in new[] { apple, banana, none, apple, banana, none, banana, apple })
			{
				contextOwner.BindingContext = context;

				Assert.Same(context.SelectedItem, picker.SelectedItem);
				Assert.Equal(context.SelectedItem is null ? -1 : context.Items.IndexOf(context.SelectedItem), picker.SelectedIndex);
			}

			Assert.Equal("Apple", apple.SelectedItem?.Text);
			Assert.Equal("Banana", banana.SelectedItem?.Text);
			Assert.Null(none.SelectedItem);
			Assert.Empty(apple.Changes);
			Assert.Empty(banana.Changes);
			Assert.Empty(none.Changes);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void HandlerAttachedDuringRebindingReplaysUnchangedSelectedItemMapping(bool interfaceOnlyHandler)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.BindingContext = new PickerSelectionContext(["A"], "A") { Caption = "First" };

			var observations = new List<string>();
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName != nameof(Picker.Title) || picker.Handler is not null)
					return;

				string displayed = null;
				string[] nativeItems = [];
				void UpdateDisplay(IPicker view) =>
					displayed = view.SelectedIndex >= 0 && view.SelectedIndex < nativeItems.Length
						? nativeItems[view.SelectedIndex]
						: null;
				var mapper = new PropertyMapper<IPicker>
				{
					[nameof(IPicker.Items)] = (_, view) =>
					{
						nativeItems = view.Items.ToArray();
						UpdateDisplay(view);
					},
					[nameof(IPicker.SelectedIndex)] = (_, view) => UpdateDisplay(view),
					[nameof(Picker.SelectedItem)] = (_, _) => observations.Add(displayed)
				};
				if (interfaceOnlyHandler)
				{
					var handler = Substitute.For<IViewHandler>();
					handler.When(h => h.SetVirtualView(picker)).Do(_ => mapper.UpdateProperties(handler, picker));
					handler.When(h => h.UpdateValue(Arg.Any<string>())).Do(call => mapper.UpdateProperty(handler, picker, call.Arg<string>()));
					picker.Handler = handler;
				}
				else
					new IndependentPickerHandler(mapper).SetVirtualView(picker);
			};

			picker.BindingContext = new PickerSelectionContext(["B", "A"], "A") { Caption = "Second" };

			Assert.Equal(["B", "A"], observations);
			Assert.Equal((1, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ChangingBindingContextWithAttachedHandlerDoesNotWriteToPreviousSelection(bool bindSelectedItemFirst)
		{
			var previous = new PickerChoicesViewModel("Cherry");
			var next = new PickerChoicesViewModel("Apple");
			next.Items.RemoveAt(2);
			next.Items.RemoveAt(1);
			var picker = new Picker { ItemDisplayBinding = new Binding(nameof(PickerChoice.Text)) };
			if (bindSelectedItemFirst)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerChoicesViewModel.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerChoicesViewModel.Items));
			if (!bindSelectedItemFirst)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerChoicesViewModel.SelectedItem), BindingMode.TwoWay);
			picker.BindingContext = previous;
			Assert.Equal(2, picker.SelectedIndex);

			var handler = AttachPickerReloadHandler(picker, mapItemsSource: true);

			picker.BindingContext = next;

			handler.Received().UpdateValue(nameof(IPicker.Items));
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Same(next.Items[0], picker.SelectedItem);
			Assert.Same(previous.Items[2], previous.SelectedItem);
			Assert.Empty(previous.Changes);
			Assert.Empty(next.Changes);
		}

		static IViewHandler AttachPickerReloadHandler(Picker picker, bool mapItemsSource = false, bool echoIndexOnReload = true)
		{
			IViewHandler handler = mapItemsSource ? Substitute.For<PickerHandler>() : Substitute.For<IViewHandler>();
			if (mapItemsSource)
			{
				Picker.RemapForControls();
				handler.When(h => h.UpdateValue(nameof(Picker.ItemsSource))).Do(_ =>
					PickerHandler.Mapper.UpdateProperty(handler, picker, nameof(Picker.ItemsSource)));
			}
			var pickerView = (IPicker)picker;
			if (echoIndexOnReload)
				handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ =>
				{
					var currentIndex = pickerView.SelectedIndex;
					pickerView.SelectedIndex = currentIndex;
				});
			picker.Handler = handler;
			handler.ClearReceivedCalls();
			return handler;
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		public void RebindingMapsItemsBeforeSelection(bool replaceItemsInTitleCallback, bool sameIndex, bool bindItemFirst = false)
		{
			var picker = new Picker();
			void BindSelectedItem() => picker.SetBinding(Picker.SelectedItemProperty, "Choice", BindingMode.OneWay);
			if (bindItemFirst)
				BindSelectedItem();
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			if (!bindItemFirst)
				BindSelectedItem();
			picker.SetBinding(Picker.TitleProperty, "Caption");
			picker.BindingContext = new { Items = new[] { "A" }, Choice = "A", Caption = "First" };

			var handler = AttachPickerReloadHandler(picker, mapItemsSource: true);
			var nativeItems = new[] { "A" };
			int nativeIndex = 0;
			handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ => nativeItems = picker.Items.ToArray());
			handler.When(h => h.UpdateValue(nameof(IPicker.SelectedIndex))).Do(_ =>
			{
				nativeIndex = picker.SelectedIndex;
				Assert.Equal(picker.SelectedItem, nativeItems[nativeIndex]);
			});
			string selectionAtTitle = null;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					selectionAtTitle = nativeItems[nativeIndex];
					if (replaceItemsInTitleCallback)
						picker.ItemsSource = new[] { "C", "B" };
				}
			};

			var nextItems = sameIndex ? new[] { "B" } : new[] { "A", "B" };
			picker.BindingContext = new { Items = nextItems, Choice = "B", Caption = "Second" };

			Assert.Equal(bindItemFirst ? "A" : "B", selectionAtTitle);
			Assert.Equal(replaceItemsInTitleCallback ? new[] { "C", "B" } : nextItems, nativeItems);
			Assert.Equal("B", nativeItems[nativeIndex]);
		}

		[Theory]
		[InlineData(0, "B")]
		[InlineData(1, "C")]
		public void RebindingMapsReplacementItemsBeforeInputOnlyIndex(int index, string selection)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			picker.SetBinding(Picker.SelectedIndexProperty, "Index", BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, "Caption");
			picker.BindingContext = new { Items = new[] { "A" }, Index = 0, Caption = "First" };

			var handler = AttachPickerReloadHandler(picker);
			var nativeItems = new[] { "A" };
			var nativeIndex = 0;
			handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ => nativeItems = picker.Items.ToArray());
			handler.When(h => h.UpdateValue(nameof(IPicker.SelectedIndex))).Do(_ =>
			{
				nativeIndex = picker.SelectedIndex;
				Assert.InRange(nativeIndex, 0, nativeItems.Length - 1);
			});
			string selectionAtTitle = null;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					selectionAtTitle = nativeItems[nativeIndex];
			};

			picker.BindingContext = new { Items = new[] { "B", "C" }, Index = index, Caption = "Second" };

			Assert.Equal(selection, selectionAtTitle);
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false, true)]
		[InlineData(false, true, true)]
		public void ItemsSourceMappingUpdatesNativeItemsBeforeAppCallback(bool bindItem, bool explicitIndexSource, bool shrink = false)
		{
			var oldItems = shrink ? new[] { "Z", "Y", "A" } : new[] { "A" };
			var oldIndex = oldItems.Length - 1;
			var indexSource = new PickerSelectionContext(null, selectedIndex: oldIndex);
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			if (explicitIndexSource)
				picker.SetBinding(Picker.SelectedIndexProperty, new Binding(nameof(PickerSelectionContext.SelectedIndex),
					BindingMode.TwoWay, source: indexSource));
			else
				picker.SetBinding(bindItem ? Picker.SelectedItemProperty : Picker.SelectedIndexProperty,
					bindItem ? "Choice" : "Index", BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, "Caption");
			picker.BindingContext = new { Items = oldItems, Choice = "A", Index = oldIndex, Caption = "First" };

			var handler = AttachPickerReloadHandler(picker, mapItemsSource: true, echoIndexOnReload: !explicitIndexSource);
			string nativeSelection = "A";
			var selectionsAtItemsSourceMapping = new List<string>();
			handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ =>
				nativeSelection = picker.SelectedIndex >= 0 && picker.SelectedIndex < picker.Items.Count ? picker.Items[picker.SelectedIndex] : null);
			handler.When(h => h.UpdateValue(nameof(Picker.ItemsSource))).Do(_ => selectionsAtItemsSourceMapping.Add(nativeSelection));
			var selectionAtTitle = (-1, (object)null, -1);
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					selectionAtTitle = (picker.SelectedIndex, picker.SelectedItem, indexSource.SelectedIndex);
			};

			picker.BindingContext = new { Items = new[] { "B" }, Choice = "B", Index = 0, Caption = "Second" };

			Assert.Equal("B", Assert.Single(selectionsAtItemsSourceMapping));
			if (explicitIndexSource && shrink)
				Assert.Equal((0, (object)"B", 0), selectionAtTitle);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(false, false, true, true)]
		[InlineData(false, false, true, true, true)]
		[InlineData(false, false, true, true, true, BindingMode.TwoWay)]
		[InlineData(false, false, true, false, true, BindingMode.OneWayToSource)]
		[InlineData(false, false, true, false, false, BindingMode.OneWay, true)]
		[InlineData(false, false, true, false, false, BindingMode.OneWay, true, true)]
		public void IndependentPickerHandlerRefreshesItemsBeforeItemsSourceMapping(
			bool echoIndex, bool interfaceOnly = false, bool bindStableItem = false, bool outputOnlyItem = false,
			bool explicitInputIndex = false, BindingMode explicitIndexMode = BindingMode.OneWay, bool compositeInputIndex = false,
			bool contextRelativeComposite = false)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			if (bindStableItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem),
					outputOnlyItem ? BindingMode.OneWayToSource : BindingMode.TwoWay);
			else
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex),
					echoIndex ? BindingMode.TwoWay : BindingMode.OneWay);
			bool growItems = explicitInputIndex && explicitIndexMode == BindingMode.OneWayToSource;
			var previous = new PickerSelectionContext(growItems ? ["A"] : ["A", "old"], bindStableItem ? "A" : null, selectedIndex: 0);
			picker.BindingContext = previous;
			if (explicitInputIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, new Binding(nameof(PickerSelectionContext.SelectedIndex),
					explicitIndexMode, source: previous));
			else if (compositeInputIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, new MultiBinding
				{
					Bindings = [new Binding(nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay,
						source: contextRelativeComposite ? null : previous)],
					Converter = new PickerItemConverter(),
					Mode = BindingMode.OneWay
				});
			else if (outputOnlyItem)
				picker.SelectedIndex = 0;

			var snapshot = "";
			bool reloading = false;
			var calls = new List<(string Mapping, string Snapshot)>();
			var mapper = new PropertyMapper<IPicker>
			{
				[nameof(IPicker.Items)] = (_, view) =>
				{
					snapshot = view.Items[^1];
					calls.Add((nameof(IPicker.Items), snapshot));
					if (reloading && echoIndex)
						view.SelectedIndex = 1;
				},
				[nameof(Picker.ItemsSource)] = (_, _) => calls.Add((nameof(Picker.ItemsSource), snapshot))
			};
			if (interfaceOnly)
			{
				var handler = Substitute.For<IViewHandler>();
				handler.When(h => h.UpdateValue(Arg.Any<string>())).Do(call => mapper.UpdateProperty(handler, picker, call.Arg<string>()));
				picker.Handler = handler;
				handler.UpdateValue(nameof(IPicker.Items));
			}
			else
				new IndependentPickerHandler(mapper).SetVirtualView(picker);
			Assert.Equal(growItems ? "A" : "old", snapshot);
			calls.Clear();
			reloading = true;
			var previousWrites = previous.IndexWrites;
			var previousItemWrites = previous.ItemWrites;

			var selectedItem = echoIndex || bindStableItem ? "A" : "B";
			var next = new PickerSelectionContext([selectedItem, "new"],
				bindStableItem && !outputOnlyItem ? selectedItem : null, selectedIndex: 0);
			picker.BindingContext = next;

			Assert.Equal(new[] { (nameof(IPicker.Items), "new"), (nameof(Picker.ItemsSource), "new") }, calls);
			Assert.Equal(previousWrites, previous.IndexWrites);
			Assert.Equal((0, (object)selectedItem), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(0, next.SelectedIndex);
			if (outputOnlyItem)
			{
				Assert.Equal(previousItemWrites, previous.ItemWrites);
				Assert.Equal("A", next.SelectedItem);
			}
		}

		sealed class IndependentPickerHandler(IPropertyMapper mapper) : ViewHandler<IPicker, object>(mapper)
		{
			protected override object CreatePlatformView() => new object();
		}

		[Theory]
		[InlineData("B", 0)]
		[InlineData("C", 1)]
		public void SelectedItemMapperSeesReconciledSelectionAfterReplacingItems(string selection, int index)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.BindingContext = new PickerSelectionContext(["A"], "A");

			string displayed = null;
			var observations = new List<string>();
			string[] nativeItems = [];
			void UpdateDisplay(IPicker view) =>
				displayed = view.SelectedIndex >= 0 && view.SelectedIndex < nativeItems.Length ? nativeItems[view.SelectedIndex] : null;
			new IndependentPickerHandler(new PropertyMapper<IPicker>
			{
				[nameof(IPicker.Items)] = (_, view) =>
				{
					nativeItems = view.Items.ToArray();
					UpdateDisplay(view);
				},
				[nameof(IPicker.SelectedIndex)] = (_, view) => UpdateDisplay(view),
				[nameof(Picker.SelectedItem)] = (_, _) => observations.Add(displayed)
			}).SetVirtualView(picker);
			observations.Clear();
			Assert.Equal("A", displayed);

			picker.BindingContext = new PickerSelectionContext(["B", "C"], selection);

			Assert.Equal(selection, Assert.Single(observations));
			Assert.Equal((index, (object)selection), (picker.SelectedIndex, picker.SelectedItem));
		}

		[Fact]
		public void PerViewSelectedItemMapperRefreshesAfterHandlerAttachesDuringRebinding()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.BindingContext = new PickerSelectionContext(["A"], "A") { Caption = "First" };
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));

			var observations = new List<string>();
			picker.GetRendererOverrides<Picker>().AppendToMapping(nameof(Picker.SelectedItem),
				(_, view) => observations.Add(view.Items[view.SelectedIndex]));
			var handler = new IndependentPickerHandler(new PropertyMapper<IPicker>());
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					handler.SetVirtualView(picker);
			};

			picker.BindingContext = new PickerSelectionContext(["B", "A"], "A") { Caption = "Second" };

			Assert.Equal(["B", "A"], observations);
			Assert.Equal((1, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		public void ShrinkingItemsDoesNotEchoStaleInputOnlyIndexBeforeLaterBindings(bool echoIndex, bool useFixedIndex = false, bool bindItem = false)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, "Items", BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, "Caption", BindingMode.OneWay);
			if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, "Choice", BindingMode.OneWay);
			BindingBase indexBinding = useFixedIndex
				? new MultiBinding
				{
					Mode = BindingMode.OneWay,
					Bindings = [new Binding("Index", source: new { Index = 2 })],
					Converter = new PickerItemConverter()
				}
				: new Binding("Index", BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedIndexProperty, indexBinding);
			picker.BindingContext = new { Items = new[] { "A", "B", "C" }, Caption = "First", Index = 2, Choice = "C" };
			var handler = AttachPickerReloadHandler(picker, mapItemsSource: true, echoIndexOnReload: echoIndex);
			var mappedIndexes = new List<int>();
			handler.When(h => h.UpdateValue(nameof(Picker.ItemsSource))).Do(_ => mappedIndexes.Add(picker.SelectedIndex));
			handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ => Assert.InRange(picker.SelectedIndex, -1, picker.Items.Count - 1));
			var observed = new List<(string Notification, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					observed.Add(("Title", picker.SelectedIndex, picker.Items[picker.SelectedIndex]));
			};

			picker.BindingContext = new { Items = new[] { "X" }, Caption = "Second", Index = bindItem ? 0 : -1, Choice = "X" };

			if (useFixedIndex || bindItem)
				Assert.Equal(new[] { ("Index", 0, (object)"X"), ("Title", 0, (object)"X") }, observed);
			else
				Assert.Equal(new[] { ("Index", 0, (object)"X"), ("Title", 0, (object)"X"), ("Index", -1, null) }, observed);
			Assert.Equal(0, Assert.Single(mappedIndexes));
		}

		[Fact]
		public void StableTwoWaySelectionMapsReplacementItemsBeforeTitle()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			var previousItem = new string('A', 1);
			var nextItem = new string('A', 1);
			var previous = new PickerSelectionContext(new[] { previousItem, "B" }, previousItem) { Caption = "First" };
			picker.BindingContext = previous;
			var writes = previous.ItemWrites;

			var handler = AttachPickerReloadHandler(picker, mapItemsSource: true);
			var notifications = new List<string>();
			handler.When(h => h.UpdateValue(nameof(Picker.ItemsSource))).Do(_ => notifications.Add(nameof(Picker.ItemsSource)));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					notifications.Add(args.PropertyName);
			};

			picker.BindingContext = new PickerSelectionContext(new[] { nextItem, "B" }, nextItem) { Caption = "Second" };

			Assert.Equal(new[] { nameof(Picker.ItemsSource), nameof(Picker.Title) }, notifications);
			Assert.Equal(writes, previous.ItemWrites);
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("A", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false, 0)]
		[InlineData(false, 1)]
		[InlineData(true, 0)]
		public void TwoWayIndexMapsEquivalentReplacementItemsBeforeTitle(bool echoClearedIndex, int nextIndex)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			var previous = new PickerSelectionContext(new[] { "A", "B" }, selectedIndex: 0) { Caption = "First" };
			picker.BindingContext = previous;
			var writes = previous.IndexWrites;
			var handler = AttachPickerReloadHandler(picker, mapItemsSource: true);
			var notifications = new List<string>();
			int? indexAtTitle = null;
			if (echoClearedIndex)
				handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ => ((IPicker)picker).SelectedIndex = -1);
			handler.When(h => h.UpdateValue(nameof(Picker.ItemsSource))).Do(_ => notifications.Add(nameof(Picker.ItemsSource)));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					notifications.Add(args.PropertyName);
					indexAtTitle = picker.SelectedIndex;
				}
			};

			var next = new PickerSelectionContext(new[] { "A", "B" }, selectedIndex: nextIndex) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal(new[] { nameof(Picker.ItemsSource), nameof(Picker.Title) }, notifications);
			Assert.Equal(writes, previous.IndexWrites);
			Assert.Equal(echoClearedIndex ? -1 : 0, indexAtTitle);
			Assert.Equal(nextIndex, next.SelectedIndex);
			Assert.Equal(nextIndex, picker.SelectedIndex);
			Assert.Equal(next.Items[nextIndex], picker.SelectedItem);
		}

		[Fact]
		public void AttachingHandlerDuringRebindingDoesNotCoerceOutgoingBoundIndex()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			var previous = new PickerSelectionContext(new[] { "A", "B", "C" }, selectedIndex: 2) { Caption = "First" };
			picker.BindingContext = previous;
			var writes = previous.IndexWrites;
			var notifiedIndexes = new List<int>();
			picker.SelectedIndexChanged += (_, _) => notifiedIndexes.Add(picker.SelectedIndex);

			var handler = Substitute.For<IViewHandler>();
			handler.When(h => h.SetVirtualView(picker)).Do(_ =>
			{
				var view = (IPicker)picker;
				view.SelectedIndex = view.SelectedIndex;
			});
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.Handler = handler;
			};

			picker.BindingContext = new PickerSelectionContext(new[] { "D", "E" }, selectedIndex: 0) { Caption = "Second" };

			handler.Received(1).SetVirtualView(picker);
			Assert.Equal(writes, previous.IndexWrites);
			Assert.Equal(2, previous.SelectedIndex);
			Assert.Equal(0, Assert.Single(notifiedIndexes));
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("D", picker.SelectedItem);
		}

		[Fact]
		public void ItemsSourceMappingPreservesAlreadyAppliedItemWhenListShrinks()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedItemProperty, "Choice", BindingMode.OneWay);
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			picker.BindingContext = new { Choice = "C", Items = new[] { "A", "B", "C" } };
			Assert.Equal(2, picker.SelectedIndex);
			AttachPickerReloadHandler(picker, mapItemsSource: true);

			picker.BindingContext = new { Choice = "X", Items = new[] { "X", "Y" } };

			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("X", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void NestedInheritedContextDoesNotWriteSelectionToIntermediateBindings(bool bindIndex)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			picker.SetBinding(SemanticProperties.DescriptionProperty, nameof(PickerSelectionContext.Caption));
			var previous = new PickerSelectionContext(new[] { "A", "X", "Y" }, "Y", 2) { Caption = "First" };
			var intermediate = new PickerSelectionContext(new[] { "B", "C" }, "C", 1) { Caption = "Second" };
			var latest = new PickerSelectionContext(new[] { "D", "E", "F" }, "F", 2) { Caption = "Third" };
			BindableObject.SetInheritedBindingContext(picker, previous);
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == SemanticProperties.DescriptionProperty.PropertyName &&
					ReferenceEquals(picker.BindingContext, intermediate))
					BindableObject.SetInheritedBindingContext(picker, latest);
				else if (args.PropertyName == nameof(Picker.Title) && ReferenceEquals(picker.BindingContext, latest))
					picker.SelectedIndex = 0;
			};

			BindableObject.SetInheritedBindingContext(picker, intermediate);

			Assert.Equal("Y", previous.SelectedItem);
			Assert.Equal("C", intermediate.SelectedItem);
			Assert.Equal(0, intermediate.ChangedItemWrites);
			Assert.Equal(1, intermediate.SelectedIndex);
			Assert.Equal(0, intermediate.IndexWrites);
			Assert.Same(latest, picker.BindingContext);
			Assert.Equal((2, (object)"F"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal("F", latest.SelectedItem);
			Assert.Equal(2, latest.SelectedIndex);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		public void RebindingTwoWayItemRefreshesNativeItemsBeforeLaterNotification(int index)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(SemanticProperties.DescriptionProperty, nameof(PickerSelectionContext.Caption));
			var previous = new PickerSelectionContext(new[] { "A" }, "A") { Caption = "First" };
			picker.BindingContext = previous;
			var previousWrites = previous.ItemWrites;

			var handler = AttachPickerReloadHandler(picker, mapItemsSource: true);
			string nativeSelection = "A";
			var observed = new List<(int Index, object Item, string NativeItem)>();
			handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ => nativeSelection = picker.Items[picker.SelectedIndex]);
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == SemanticProperties.DescriptionProperty.PropertyName)
					observed.Add((picker.SelectedIndex, picker.SelectedItem, nativeSelection));
			};

			var next = new PickerSelectionContext(index == 0 ? new[] { "B" } : new[] { "C", "B" }, "B") { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal((index, (object)"B", "B"), Assert.Single(observed));
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal(0, next.ChangedItemWrites);
		}

		[Theory]
		[InlineData(true, null, true)]
		[InlineData(true, "X", true)]
		[InlineData(true, "X", false)]
		[InlineData(false, "X", false)]
		[InlineData(false, null, false)]
		public void ShrinkingBoundItemsPreserveManagedSelectionOrder(bool attachHandler, string choice, bool echoIndexOnReload)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.BindingContext = new PickerSelectionContext(new[] { "A", "B", "C" }, "C") { Caption = "First" };
			Assert.Equal(2, picker.SelectedIndex);
			string selectionAtItemsSourceMapping = null;
			if (attachHandler)
			{
				var nativeItems = picker.Items.ToArray();
				var handler = AttachPickerReloadHandler(picker, mapItemsSource: true, echoIndexOnReload: false);
				handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ =>
				{
					nativeItems = picker.Items.ToArray();
					if (echoIndexOnReload)
						((IPicker)picker).SelectedIndex = picker.SelectedIndex;
				});
				handler.When(h => h.UpdateValue(nameof(IPicker.SelectedIndex))).Do(_ =>
				{
					if (picker.SelectedIndex >= 0)
						Assert.Equal(picker.SelectedItem, nativeItems[picker.SelectedIndex]);
				});
				handler.When(h => h.UpdateValue(nameof(Picker.ItemsSource))).Do(_ =>
					selectionAtItemsSourceMapping = picker.SelectedIndex < 0 ? null : nativeItems[picker.SelectedIndex]);
			}
			var notifications = new List<(string Property, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => notifications.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					notifications.Add(("Title", picker.SelectedIndex, picker.SelectedItem));
			};

			picker.BindingContext = new PickerSelectionContext(new[] { "X" }, choice) { Caption = "Second" };

			if (attachHandler)
				Assert.Equal("X", selectionAtItemsSourceMapping);
			if (choice is null)
				Assert.Equal(new[] { ("Index", 0, (object)"X"), ("Title", 0, (object)"X"), ("Index", -1, (object)null) }, notifications);
			else
				Assert.Equal(new[] { ("Index", 0, (object)"X"), ("Title", 0, (object)"X") }, notifications);
		}

		[Theory]
		[InlineData(false, "X")]
		[InlineData(true, "X")]
		[InlineData(true, "Y")]
		[InlineData(false, "X", true)]
		[InlineData(false, "Y", true)]
		[InlineData(true, "X", true)]
		[InlineData(true, "Y", true)]
		[InlineData(false, "Y", true, true)]
		[InlineData(true, "X", true, true)]
		[InlineData(true, "Y", true, true)]
		public void BoundItemsReconcileBeforeLaterInputOnlyBindings(bool attachHandler, string nextChoice, bool bindIndex = false,
			bool growItems = false)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.BindingContext = new PickerSelectionContext(new[] { "A", "B" }, "A", 0) { Caption = "First" };
			Assert.Equal("A", picker.SelectedItem);
			var handler = attachHandler ? AttachPickerReloadHandler(picker, mapItemsSource: true, echoIndexOnReload: false) : null;
			var nativeSelection = attachHandler ? "A" : null;
			if (handler is not null)
				handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ => nativeSelection = picker.Items[picker.SelectedIndex]);
			var observed = new List<(int Index, object Item, string NativeSelection)>();
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					observed.Add((picker.SelectedIndex, picker.SelectedItem, nativeSelection));
			};

			picker.BindingContext = new PickerSelectionContext(growItems ? ["X", "Y", "Z"] : ["X", "Y"],
				nextChoice, nextChoice == "X" ? 0 : 1) { Caption = "Second" };

			Assert.Equal((0, (object)"X", attachHandler ? "X" : null), Assert.Single(observed));
			Assert.Equal(nextChoice, picker.SelectedItem);
			handler?.Received(1).UpdateValue(nameof(IPicker.Items));
		}

		[Fact]
		public void ManualIndexMapsAfterReplacementItemsWhileRebinding()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			picker.SetBinding(Picker.TitleProperty, "Caption");
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			var previous = new PickerSelectionContext(new[] { "A" }, "A") { Caption = "First" };
			picker.BindingContext = previous;

			var handler = AttachPickerReloadHandler(picker, mapItemsSource: true);
			var nativeItems = new[] { "A" };
			string mappedSelection = null;
			handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ => nativeItems = picker.Items.ToArray());
			handler.When(h => h.UpdateValue(nameof(IPicker.SelectedIndex))).Do(_ => mappedSelection = nativeItems[picker.SelectedIndex]);
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					picker.SelectedIndex = 1;
					Assert.Equal("C", mappedSelection);
				}
			};

			var next = new PickerSelectionContext(new[] { "B", "C" }, "B") { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal("A", previous.SelectedItem);
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal(0, next.ChangedItemWrites);
		}

		[Fact]
		public void RebindingRefreshesUnboundSelectionBeforeSemanticDescriptionNotification()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			picker.SetBinding(Picker.TitleProperty, "Caption");
			picker.SetBinding(SemanticProperties.DescriptionProperty, "Caption");
			picker.BindingContext = new { Items = new[] { "A" }, Caption = "First" };
			picker.SelectedIndex = 0;

			var handler = AttachPickerReloadHandler(picker, mapItemsSource: true);
			string nativeSelection = "A";
			handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ => nativeSelection = picker.Items[picker.SelectedIndex]);
			string selectionAtDescription = null;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == SemanticProperties.DescriptionProperty.PropertyName)
					selectionAtDescription = nativeSelection;
			};

			picker.BindingContext = new { Items = new[] { "B" }, Caption = "Second" };

			Assert.Equal("B", selectionAtDescription);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void FailedInheritedBindingContextChangeDoesNotWriteToFailedContextOnRetry(bool reuseFailedItems)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleColorProperty, new Binding(nameof(PickerSelectionContext.Caption),
				converter: new ThrowOnFailedCaptionConverter()));
			var previous = new PickerSelectionContext(new[] { "A", "X", "Y" }, "Y") { Caption = "First" };
			var failed = new PickerSelectionContext(new[] { "B", "C" }, "C") { Caption = "Failed" };
			var next = reuseFailedItems
				? new PickerSelectionContext(failed.Items, "C") { Caption = "Next" }
				: new PickerSelectionContext(new[] { "D", "E" }, "E") { Caption = "Next" };
			BindableObject.SetInheritedBindingContext(picker, previous);

			Assert.Throws<InvalidOperationException>(() => BindableObject.SetInheritedBindingContext(picker, failed));
			Assert.Equal("C", picker.SelectedItem);
			picker.PropertyChanged += (_, args) =>
			{
				if (!reuseFailedItems && args.PropertyName == nameof(Picker.Title))
					picker.SelectedIndex = 0;
			};
			BindableObject.SetInheritedBindingContext(picker, next);

			Assert.Equal("C", failed.SelectedItem);
			Assert.Equal(0, failed.ChangedItemWrites);
			Assert.Equal("Y", previous.SelectedItem);
			Assert.Equal(next.SelectedItem, picker.SelectedItem);
			Assert.Equal(1, picker.SelectedIndex);
		}

		sealed class ThrowOnFailedCaptionConverter : IValueConverter
		{
			public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
				Equals(value, "Failed") ? throw new InvalidOperationException() : Colors.Black;

			public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
				throw new NotSupportedException();
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MutatingIncomingPickerItemsDuringRebindingDoesNotWriteToPreviousSelection(bool attachHandler)
		{
			var previous = new PickerSelectionContext(new[] { "Apple" }, "Apple") { Caption = "First" };
			var items = new ObservableCollection<string> { "Banana", "Orange" };
			var next = new PickerSelectionContext(items, "Banana") { Caption = "Second" };
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.BindingContext = previous;
			var handler = attachHandler ? AttachPickerReloadHandler(picker) : null;

			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(1);
			};
			picker.BindingContext = next;

			Assert.Equal("Banana", Assert.Single(picker.Items));
			Assert.Equal("Banana", picker.SelectedItem);
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("Apple", previous.SelectedItem);
			Assert.Equal(0, previous.ChangedItemWrites);
			Assert.Equal(0, next.ChangedItemWrites);
			handler?.Received(1).UpdateValue(nameof(IPicker.Items));
		}

		[Fact]
		public void MovingBoundItemsDuringRebindingDoesNotWriteToPreviousIndex()
		{
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			var previous = new PickerSelectionContext(items, selectedIndex: 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal("B", picker.SelectedItem);
			var previousWrites = previous.IndexWrites;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.Move(1, 2);
			};

			picker.BindingContext = new PickerSelectionContext(items, selectedIndex: 0) { Caption = "Second" };

			Assert.Equal(new[] { "A", "C", "B" }, picker.Items);
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("A", picker.SelectedItem);
			Assert.Equal(1, previous.SelectedIndex);
			Assert.Equal(previousWrites, previous.IndexWrites);
		}

		[Fact]
		public void RemovingSelectionDuringRebindingDoesNotSelectAnAdjacentItem()
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker { ItemsSource = items };
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = new PickerSelectionContext(items) { Caption = "First" };
			picker.SelectedIndex = 0;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};

			picker.BindingContext = new PickerSelectionContext(items) { Caption = "Second" };

			Assert.Equal("B", Assert.Single(picker.Items));
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
		}

		// https://github.com/dotnet/maui/issues/41308
		[Fact]
		public void SelectionStillFlowsToViewModelAfterBindingContextChanges()
		{
			var apple = new PickerChoicesViewModel("Apple");
			var none = new PickerChoicesViewModel(null);

			var picker = new Picker { ItemDisplayBinding = new Binding(nameof(PickerChoice.Text)) };
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerChoicesViewModel.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerChoicesViewModel.SelectedItem), BindingMode.TwoWay);

			picker.BindingContext = apple;
			picker.BindingContext = none;
			picker.SelectedIndex = 2;

			Assert.Same(none.Items[2], none.SelectedItem);
			Assert.Equal("Apple", apple.SelectedItem?.Text);

			picker.BindingContext = apple;
			picker.SelectedIndex = -1;

			Assert.Null(apple.SelectedItem);
			Assert.Same(none.Items[2], none.SelectedItem);
		}

		class PickerSelectionContext
		{
			string _selectedItem;
			int _selectedIndex;

			public PickerSelectionContext(IList<string> items, string selectedItem = null, int selectedIndex = -1)
			{
				Items = items;
				_selectedItem = selectedItem;
				_selectedIndex = selectedIndex;
			}

			public IList<string> Items { get; }
			public string Caption { get; init; }
			public int IndexWrites { get; private set; }
			public int ItemWrites { get; private set; }
			public int ChangedItemWrites { get; private set; }

			public int SelectedIndex
			{
				get => _selectedIndex;
				set
				{
					IndexWrites++;
					_selectedIndex = value;
				}
			}

			public string SelectedItem
			{
				get => _selectedItem;
				set
				{
					ItemWrites++;
					if (_selectedItem != value)
						ChangedItemWrites++;
					_selectedItem = value;
				}
			}
		}

		sealed class NotifyingPickerSelectionContext(IList<string> items, string selectedItem, int selectedIndex)
			: PickerSelectionContext(items, selectedItem, selectedIndex), INotifyPropertyChanged
		{
			public event PropertyChangedEventHandler PropertyChanged;

			public void NotifyIndexChange(int index)
			{
				SelectedIndex = index;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedIndex)));
			}
		}

		static Picker CreatePickerWithSelectionBindings(BindableProperty selectionProperty, bool bindSelectionFirst, BindingMode mode = BindingMode.TwoWay)
		{
			var picker = new Picker();
			if (bindSelectionFirst)
				picker.SetBinding(selectionProperty, selectionProperty.PropertyName, mode);
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			if (!bindSelectionFirst)
				picker.SetBinding(selectionProperty, selectionProperty.PropertyName, mode);
			return picker;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingBoundItemsKeepsOrdinalSelectionWithExplicitItemSource(bool bindIndex)
		{
			var source = new PickerSelectionContext(null, "A");
			var indexSource = new PickerSelectionContext(null, selectedIndex: 0);
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			picker.SetBinding(Picker.TitleProperty, "Caption");
			picker.SetBinding(Picker.SelectedItemProperty,
				new Binding(nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay, source: source));
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty,
					new Binding(nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay, source: indexSource));
			picker.BindingContext = new { Items = new[] { "A", "B" }, Caption = "First" };
			Assert.Equal(0, picker.SelectedIndex);
			var observed = new List<(int Index, object Item)>();
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					observed.Add((picker.SelectedIndex, picker.SelectedItem));
			};

			picker.BindingContext = new { Items = new[] { "B", "A" }, Caption = "Second" };

			Assert.Equal((0, (object)"B"), Assert.Single(observed));
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal(0, indexSource.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal("B", source.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(false, false, false, true)]
		[InlineData(false, false, false, false, true)]
		[InlineData(false, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, false, true)]
		[InlineData(false, false, true, false, false, false, true)]
		[InlineData(false, false, false, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, false, false, false, BindingMode.TwoWay)]
		[InlineData(false, false, false, false, false, false, false, false, BindingMode.TwoWay, BindingMode.OneWayToSource)]
		[InlineData(true, false, false, false, false, false, false, false, BindingMode.TwoWay, BindingMode.TwoWay)]
		[InlineData(false, false, false, true, false, false, false, false, BindingMode.TwoWay)]
		[InlineData(false, false, true, false, false, false, false, false, BindingMode.TwoWay)]
		[InlineData(false, false, false, false, false, true, false, false, BindingMode.TwoWay)]
		[InlineData(false, true, false, false, false, false, false, false, BindingMode.TwoWay)]
		[InlineData(false, false, false, false, false, false, false, true, BindingMode.TwoWay)]
		[InlineData(false, false, false, false, true, false, false, false, BindingMode.TwoWay)]
		[InlineData(false, false, false, false, false, false, false, false, BindingMode.TwoWay, BindingMode.TwoWay, true)]
		[InlineData(false, false, false, false, false, false, true, false, BindingMode.TwoWay)]
		[InlineData(false, false, false, false, true, false, true, false, BindingMode.TwoWay)]
		public void ItemBindingUpdatesIndependentIndexSourceBeforeLaterTitleBinding(bool bindItems, bool useAncestor = false,
			bool useSelf = false, bool bindSelfItems = false, bool useTemplatedParent = false, bool bindAncestorItems = false,
			bool bindTemplatedItems = false, bool bindCompositeItems = false, BindingMode itemMode = BindingMode.OneWay,
			BindingMode indexMode = BindingMode.TwoWay, bool useAncestorContext = false)
		{
			var picker = new SelfSelectionPicker();
			var source = new PickerOptionsHost { Index = 0 };
			if (useTemplatedParent && !bindTemplatedItems)
				source.ControlTemplate = new ControlTemplate(() => picker);
			else if (!bindTemplatedItems)
				source.Content = picker;
			var ancestorContext = new PickerSelectionContext(null, null, 0);
			if (useAncestorContext)
				source.BindingContext = ancestorContext;
			if (bindSelfItems)
			{
				picker.Options = new ObservableCollection<string> { "A", "B" };
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options),
					BindingMode.OneWay, source: RelativeBindingSource.Self));
			}
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), itemMode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedIndexProperty, useAncestorContext
				? new Binding(nameof(PickerSelectionContext.SelectedIndex), indexMode,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext)))
				: new Binding(nameof(PickerOptionsHost.Index), indexMode, source: useAncestor
					? new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))
					: useSelf ? RelativeBindingSource.Self : useTemplatedParent ? RelativeBindingSource.TemplatedParent : source));
			if (bindItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay,
					source: new PickerSelectionContext(new[] { "A", "B" })));
			else if (bindAncestorItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			else if (bindTemplatedItems)
			{
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: RelativeBindingSource.TemplatedParent));
				source.ControlTemplate = new ControlTemplate(() => picker);
			}
			else if (bindCompositeItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new MultiBinding
				{
					Bindings = [new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay, source: source)],
					Mode = BindingMode.OneWay,
					Converter = new PickerItemConverter()
				});
			else if (!bindSelfItems)
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			var previous = new PickerSelectionContext(null, "A") { Caption = "First" };
			var next = new PickerSelectionContext(null, "B") { Caption = "Second" };
			picker.BindingContext = previous;
			var outgoingWrites = previous.ItemWrites;

			var observed = new List<(string Notification, int Index, int SourceIndex)>();
			int GetSourceIndex() => useAncestorContext ? ancestorContext.SelectedIndex : useSelf ? picker.Index : source.Index;
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, GetSourceIndex()));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					observed.Add(("Title", picker.SelectedIndex, GetSourceIndex()));
			};
			picker.BindingContext = next;

			Assert.Equal(new[] { ("Index", 1, 1), ("Title", 1, 1) }, observed);
			Assert.Equal((1, (object)"B", 1), (picker.SelectedIndex, picker.SelectedItem, GetSourceIndex()));
			Assert.Equal(outgoingWrites, previous.ItemWrites);
			Assert.Equal("B", next.SelectedItem);
		}

		[Theory]
		[InlineData("CompositeIndex")]
		[InlineData("CompositeIndex", BindingMode.TwoWay)]
		[InlineData("CompositeItems")]
		[InlineData("AncestorContextItems")]
		[InlineData("AncestorContextItems", BindingMode.TwoWay)]
		[InlineData("ExplicitItemsClear", BindingMode.TwoWay)]
		[InlineData("SharedImplicitItems", BindingMode.TwoWay)]
		[InlineData("SharedImplicitItems", BindingMode.TwoWay, true)]
		[InlineData("SharedImplicitItems", BindingMode.TwoWay, true, true)]
		[InlineData("SharedImplicitItems", BindingMode.TwoWay, true, false, true)]
		[InlineData("SharedImplicitItems", BindingMode.TwoWay, true, false, true, true)]
		[InlineData("SharedImplicitItems", BindingMode.TwoWay, true, true, true, true)]
		public void ItemBindingUpdatesIndexBeforeTitleWithIndependentBindingSources(string sourceKind, BindingMode itemMode = BindingMode.OneWay,
			bool bindItemsLast = false, bool reorderItems = false, bool attachHandler = false, bool ancestorIndex = false)
		{
			var picker = new SelfSelectionPicker();
			var owner = new PickerOptionsHost { Content = picker };
			owner.BindingContext = owner.Items;
			bool useSharedImplicitItems = sourceKind == "SharedImplicitItems";
			if (useSharedImplicitItems && !bindItemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), itemMode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			bool selfIndex = sourceKind == "AncestorContextItems" && itemMode == BindingMode.OneWay;
			var indexBinding = new Binding(nameof(PickerOptionsHost.Index), BindingMode.TwoWay,
				source: selfIndex ? RelativeBindingSource.Self : ancestorIndex
					? new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost)) : owner);
			picker.SetBinding(Picker.SelectedIndexProperty, sourceKind == "CompositeIndex"
				? new MultiBinding { Bindings = [indexBinding], Converter = new PickerItemConverter(), Mode = BindingMode.TwoWay }
				: indexBinding);
			if (sourceKind == "CompositeIndex")
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			else if (sourceKind == "CompositeItems")
				picker.SetBinding(Picker.ItemsSourceProperty, new MultiBinding
				{
					Bindings = [new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay, source: owner)],
					Converter = new PickerItemConverter(),
					Mode = BindingMode.OneWay
				});
			else if (sourceKind == "ExplicitItemsClear")
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay, source: owner));
			else if (useSharedImplicitItems && bindItemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			else if (!useSharedImplicitItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(".", BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
						typeof(ObservableCollection<string>))));
			var items = useSharedImplicitItems ? owner.Items : null;
			var previous = new PickerSelectionContext(items, "A") { Caption = "First" };
			string item = sourceKind == "ExplicitItemsClear" ? null : "B";
			int index = item is null ? -1 : 1;
			var next = new PickerSelectionContext(reorderItems ? new[] { "B", "A" } : items, item) { Caption = "Second" };
			picker.BindingContext = previous;
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			if (attachHandler)
				AttachPickerReloadHandler(picker, mapItemsSource: true);
			var previousWrites = previous.ItemWrites;

			int SourceIndex() => selfIndex ? picker.Index : owner.Index;
			var notifications = new List<(string Property, int Index, object Item, int SourceIndex)>();
			picker.SelectedIndexChanged += (_, _) =>
				notifications.Add(("Index", picker.SelectedIndex, picker.SelectedItem, SourceIndex()));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					notifications.Add(("Title", picker.SelectedIndex, picker.SelectedItem, SourceIndex()));
			};
			picker.BindingContext = next;

			int finalIndex = reorderItems ? 0 : index;
			var expected = new List<(string Property, int Index, object Item, int SourceIndex)>
			{
				("Index", index, item, index),
				("Title", index, item, index)
			};
			if (reorderItems)
				expected.Add(("Index", finalIndex, item, finalIndex));
			Assert.Equal(expected, notifications);
			Assert.Equal((finalIndex, (object)item, finalIndex), (picker.SelectedIndex, picker.SelectedItem, SourceIndex()));
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal(item, next.SelectedItem);
			Assert.Equal(0, next.ChangedItemWrites);
			GC.KeepAlive(owner);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingBoundItemsKeepsOrdinalSelectionWithIndependentItemSource(bool useAncestor)
		{
			var picker = new Picker();
			var host = new PickerOptionsHost { Content = picker, Choice = "A" };
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			var source = useAncestor ? (object)new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost)) : host;
			var binding = new Binding(nameof(PickerOptionsHost.Choice), BindingMode.TwoWay, source: source);
			picker.SetBinding(Picker.SelectedItemProperty, useAncestor ? binding : new MultiBinding
			{
				Bindings = new[] { binding },
				Mode = BindingMode.TwoWay,
				Converter = new PickerItemConverter()
			});
			picker.BindingContext = new { Items = new[] { "A", "B" } };
			Assert.Equal(0, picker.SelectedIndex);

			picker.BindingContext = new { Items = new[] { "B", "A" } };

			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal("B", host.Choice);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingBoundItemsKeepsOrdinalSelectionWithUnchangedAncestorContext(bool typed)
		{
			var owner = new PickerSelectionContext(null, "A");
			var picker = new Picker { BindingContext = new { Items = new[] { "A", "B" } } };
			var parent = new ContentView { BindingContext = owner, Content = picker };
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext));
			picker.SetBinding(Picker.SelectedItemProperty, typed
				? new TypedBinding<PickerSelectionContext, string>(model => (model.SelectedItem, true),
					(model, item) => model.SelectedItem = item, null) { Mode = BindingMode.TwoWay, Source = source }
				: new Binding(nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay, source: source));
			Assert.Equal(0, picker.SelectedIndex);

			picker.BindingContext = new { Items = new[] { "B", "A" } };

			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal("B", owner.SelectedItem);
			GC.KeepAlive(parent);
		}

		[Theory]
		[InlineData(false, BindingMode.OneWay)]
		[InlineData(true, BindingMode.OneWay)]
		[InlineData(false, BindingMode.TwoWay)]
		[InlineData(true, BindingMode.TwoWay)]
		[InlineData(false, BindingMode.OneWay, true)]
		[InlineData(false, BindingMode.TwoWay, true)]
		[InlineData(false, BindingMode.OneWay, false, true)]
		[InlineData(false, BindingMode.OneWay, false, false, true)]
		[InlineData(false, BindingMode.OneWay, false, false, false, true)]
		[InlineData(true, BindingMode.TwoWay, true)]
		[InlineData(false, BindingMode.TwoWay, false, true)]
		[InlineData(false, BindingMode.TwoWay, false, false, false, true)]
		[InlineData(false, BindingMode.TwoWay, true, false, false, false, true)]
		[InlineData(false, BindingMode.OneWay, false, false, false, false, false, true)]
		[InlineData(false, BindingMode.TwoWay, false, false, false, false, false, true)]
		[InlineData(false, BindingMode.TwoWay, true, false, false, false, false, false, true)]
		[InlineData(false, BindingMode.TwoWay, true, false, false, false, false, false, false, true)]
		[InlineData(false, BindingMode.OneWay, false, false, false, false, false, false, false, false, true)]
		public void IndexBindingUpdatesFixedItemSourceBeforeLaterTitleBinding(bool useAncestor, BindingMode indexMode, bool bindItems = false,
			bool bindSelfItems = false, bool bindAncestorItems = false, bool bindTemplatedItems = false, bool useAncestorContext = false,
			bool bindMultiItems = false, bool bindSelfItem = false, bool bindMultiItem = false, bool bindAncestorContextItems = false)
		{
			var picker = bindSelfItems || bindSelfItem
				? new SelfSelectionPicker { Choice = "A", Options = new ObservableCollection<string> { "A", "B" } }
				: new Picker();
			var host = new PickerOptionsHost { Choice = "A" };
			if (!bindTemplatedItems)
				host.Content = picker;
			object source = bindSelfItem ? RelativeBindingSource.Self : useAncestorContext
				? new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerOptionsHost))
				: useAncestor ? new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost)) : host;
			if (bindAncestorContextItems)
				host.BindingContext = new PickerOptionsHost();
			else if (useAncestorContext)
				host.BindingContext = host;
			picker.SetBinding(Picker.SelectedIndexProperty, "Index", indexMode);
			picker.SetBinding(Picker.TitleProperty, "Caption");
			var itemBinding = new Binding(nameof(PickerOptionsHost.Choice), BindingMode.TwoWay, source: source);
			picker.SetBinding(Picker.SelectedItemProperty, bindMultiItem
				? new MultiBinding { Bindings = [itemBinding], Mode = BindingMode.TwoWay, Converter = new PickerItemConverter() }
				: itemBinding);
			if (bindMultiItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new MultiBinding
				{
					Mode = BindingMode.OneWay,
					Bindings = [new Binding(nameof(PickerSelectionContext.Items), source: new PickerSelectionContext(new[] { "A", "B" }))],
					Converter = new PickerItemConverter()
				});
			else if (bindItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay,
					source: new PickerSelectionContext(new[] { "A", "B" })));
			else if (bindSelfItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options), BindingMode.OneWay,
					source: RelativeBindingSource.Self));
			else if (bindAncestorItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			else if (bindAncestorContextItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerOptionsHost))));
			else if (bindTemplatedItems)
			{
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: RelativeBindingSource.TemplatedParent));
				host.ControlTemplate = new ControlTemplate(() => picker);
			}
			else
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			picker.BindingContext = new IndexCaptionContext(null, 0, "First");

			string ReadSourceItem() => bindSelfItem ? ((SelfSelectionPicker)picker).Choice : host.Choice;
			var observed = new List<(string Notification, int Index, object Item, string SourceItem)>();
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem, ReadSourceItem()));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					observed.Add(("Title", picker.SelectedIndex, picker.SelectedItem, ReadSourceItem()));
			};
			picker.BindingContext = new IndexCaptionContext(null, 1, "Second");

			Assert.Equal(new[] { ("Index", 1, (object)"B", "B"), ("Title", 1, (object)"B", "B") }, observed);
			Assert.Equal(indexMode == BindingMode.TwoWay ? "Selected 1" : "Second", picker.Title);
		}

		[Fact]
		public void IndexBindingUpdatesTemplatedParentItemBeforeLaterTitleBinding()
		{
			var picker = new Picker();
			var host = new PickerOptionsHost { Choice = "A" };
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(IndexCaptionContext.Index), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(IndexCaptionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, new Binding(nameof(PickerOptionsHost.Choice), BindingMode.TwoWay,
				source: RelativeBindingSource.TemplatedParent));
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay, source: host));
			host.ControlTemplate = new ControlTemplate(() => picker);
			picker.BindingContext = new IndexCaptionContext(null, 0, "First");
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));

			picker.BindingContext = new IndexCaptionContext(null, 1, "Second");

			Assert.Equal((1, (object)"B", "B", "Selected 1"),
				(picker.SelectedIndex, picker.SelectedItem, host.Choice, picker.Title));
		}

		[Fact]
		public void ItemSelectionPrecedesUnchangedAncestorContextIndexBinding()
		{
			var owner = new PickerSelectionContext(null, selectedIndex: 0);
			var picker = new Picker();
			var parent = new ContentView { BindingContext = owner, Content = picker };
			picker.SetBinding(Picker.SelectedItemProperty, "Choice", BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, "Caption");
			picker.SetBinding(Picker.SelectedIndexProperty,
				new Binding(nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))));
			picker.Items.Add("A");
			picker.Items.Add("B");
			picker.BindingContext = new { Choice = "A", Caption = "First" };
			(int Index, object Item, int OwnerIndex)? atTitle = null;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					atTitle = (picker.SelectedIndex, picker.SelectedItem, owner.SelectedIndex);
			};

			picker.BindingContext = new { Choice = "B", Caption = "Second" };

			Assert.Equal((1, (object)"B", 1), atTitle);
			Assert.Equal((1, (object)"B", 1), (picker.SelectedIndex, picker.SelectedItem, owner.SelectedIndex));
			GC.KeepAlive(parent);
		}

		[Fact]
		public void IndexBindingUpdatesFixedAncestorContextItemSourceBeforeLaterTitleBinding()
		{
			var owner = new PickerSelectionContext(null, "A");
			var picker = new Picker
			{
				Items = { "A", "B" }
			};
			var parent = new ContentView { BindingContext = owner, Content = picker };
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(IndexCaptionContext.Index), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(IndexCaptionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, new Binding(nameof(PickerSelectionContext.SelectedItem),
				BindingMode.TwoWay,
				source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
					typeof(PickerSelectionContext))));
			picker.BindingContext = new IndexCaptionContext(null, 0, "First");
			var observed = new List<(string Notification, int Index, object Item, string OwnerItem)>();
			picker.SelectedIndexChanged += (_, _) =>
				observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem, owner.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					observed.Add(("Title", picker.SelectedIndex, picker.SelectedItem, owner.SelectedItem));
			};

			picker.BindingContext = new IndexCaptionContext(null, 1, "Second");

			Assert.Equal(new[]
			{
				("Index", 1, (object)"B", "B"),
				("Title", 1, (object)"B", "B")
			}, observed);
			Assert.Equal("Selected 1", picker.Title);
			GC.KeepAlive(parent);
		}

		[Fact]
		public void LaterInputOnlyItemWinsOverDeferredInitialIndex()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedIndexProperty, "Index", BindingMode.OneWay);
			picker.SetBinding(Picker.ItemsSourceProperty, "Items");
			picker.SetBinding(Picker.SelectedItemProperty, "Choice", BindingMode.OneWay);

			picker.BindingContext = new { Index = 2, Items = new[] { "A", "B", "C" }, Choice = "B" };

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false, 0)]
		[InlineData(true, 1)]
		public void DeferredIndexIsNotWrittenThroughReplacementOutputBinding(bool fixedItemsWithBoundItem, int expectedIndex)
		{
			var picker = new Picker();
			if (fixedItemsWithBoundItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (fixedItemsWithBoundItem)
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
				picker.Items.Add("C");
			}
			else
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.BindingContext = new PickerSelectionContext(new[] { "A" }, "A", 0) { Caption = "First" };
			var output = new PickerSelectionContext(null);
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName != nameof(Picker.Title))
					return;

				picker.RemoveBinding(Picker.SelectedIndexProperty);
				picker.SetBinding(Picker.SelectedIndexProperty, new Binding(nameof(PickerSelectionContext.SelectedIndex),
					BindingMode.OneWayToSource, source: output));
				Assert.Equal(0, output.SelectedIndex);
			};

			picker.BindingContext = new PickerSelectionContext(new[] { "B", "C", "D" }, "B", 2) { Caption = "Second" };

			Assert.Equal(expectedIndex, output.SelectedIndex);
			Assert.Equal(expectedIndex, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ChangingBindingContextKeepsEqualSelectedItemWhenItemsReorder(bool bindSelectionFirst)
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedItemProperty, bindSelectionFirst);
			var previous = new PickerSelectionContext(new[] { "A", "B" }, "B");
			var equalItem = new string('B', 1);
			var next = new PickerSelectionContext(new[] { equalItem, "A" }, equalItem);
			picker.BindingContext = previous;
			Assert.Equal(1, picker.SelectedIndex);

			picker.BindingContext = next;

			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(0, previous.ChangedItemWrites);
			Assert.Equal(0, next.ChangedItemWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ChangingBindingContextClearsUnavailableBoundSelectedItem(bool bindSelectionFirst)
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedItemProperty, bindSelectionFirst);
			var context = new PickerSelectionContext(new[] { "John" }, "Ringo");
			picker.BindingContext = context;

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.Null(context.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void InitialNullBoundSelectionDoesNotSelectNullItem(bool bindSelectionFirst)
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedItemProperty, bindSelectionFirst);
			var context = new PickerSelectionContext(new[] { null, "A" });
			var notifications = 0;
			picker.SelectedIndexChanged += (_, _) => notifications++;

			picker.BindingContext = context;

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.Equal(0, notifications);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public void EqualNullBoundSelectionDoesNotSelectReplacementItem(bool bindSelectionFirst, bool shrinkPastNullSlot = false)
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedItemProperty, bindSelectionFirst);
			var previous = new PickerSelectionContext(shrinkPastNullSlot ? new[] { "A", "B", null } : new[] { null, "A" });
			var next = new PickerSelectionContext(new[] { "B" });
			picker.BindingContext = previous;
			var nullIndex = shrinkPastNullSlot ? 2 : 0;
			picker.SelectedIndex = nullIndex;
			Assert.Equal(nullIndex, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			var previousWrites = previous.ItemWrites;
			var itemNotifications = new List<object>();
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.SelectedItem))
					itemNotifications.Add(picker.SelectedItem);
			};

			picker.BindingContext = next;

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.DoesNotContain("B", itemNotifications);
			Assert.Null(next.SelectedItem);
			Assert.Equal(0, next.ItemWrites);
			Assert.Equal(previousWrites, previous.ItemWrites);
		}

		[Theory]
		[InlineData("B")]
		[InlineData(null)]
		[InlineData(null, true)]
		[InlineData("B", false, true)]
		[InlineData(null, false, true)]
		[InlineData(null, true, true)]
		[InlineData("B", false, true, BindingMode.OneWayToSource)]
		[InlineData(null, false, true, BindingMode.OneWayToSource)]
		[InlineData("B", false, true, BindingMode.TwoWay, true)]
		[InlineData(null, false, true, BindingMode.TwoWay, true)]
		[InlineData(null, true, true, BindingMode.TwoWay, true)]
		[InlineData("B", false, true, BindingMode.OneWayToSource, true)]
		[InlineData("B", false, false, BindingMode.TwoWay, true)]
		[InlineData(null, false, false, BindingMode.TwoWay, true)]
		public void EqualNullBoundSelectionDoesNotSelectItemAddedAfterCollectionIsEmptied(string replacement, bool selectReplacement = false,
			bool inline = false, BindingMode itemMode = BindingMode.TwoWay, bool removeLast = false)
		{
			var items = new ObservableCollection<string> { null };
			var previous = new PickerSelectionContext(inline ? null : items) { Caption = "First" };
			var next = new PickerSelectionContext(inline ? null : items) { Caption = "Second" };
			var picker = new Picker();
			if (!inline)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), itemMode);
			if (inline)
				picker.Items.Add(null);
			var editableItems = inline ? picker.Items : items;
			picker.BindingContext = previous;
			picker.SelectedIndex = 0;
			Assert.Equal((0, (object)null), (picker.SelectedIndex, picker.SelectedItem));
			var previousWrites = previous.ItemWrites;
			var previousChangedWrites = previous.ChangedItemWrites;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title) && picker.Title == "Second")
				{
					if (removeLast)
						editableItems.RemoveAt(0);
					else
						editableItems.Clear();
					editableItems.Add(replacement);
					if (selectReplacement)
						picker.SelectedIndex = 0;
				}
			};

			picker.BindingContext = next;

			Assert.Single(picker.Items);
			Assert.Equal(selectReplacement ? 0 : -1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.Null(next.SelectedItem);
			Assert.Equal(0, itemMode == BindingMode.OneWayToSource ? next.ChangedItemWrites : next.ItemWrites);
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal(previousChangedWrites, previous.ChangedItemWrites);
		}

		[Fact]
		public void EqualNullBoundSelectionRetainsIndexWhenSlotStillContainsNull()
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedItemProperty, bindSelectionFirst: false);
			var previous = new PickerSelectionContext(new[] { null, "A", null });
			var next = new PickerSelectionContext(new[] { null, "B", null });
			picker.BindingContext = previous;
			picker.SelectedIndex = 2;

			picker.BindingContext = next;

			Assert.Equal(2, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.Equal(0, next.ItemWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ChangingBindingContextKeepsIndexWithOutputOnlyItemBinding(bool bindSelectionFirst)
		{
			var picker = CreatePickerWithSelectionBindings(
				Picker.SelectedItemProperty, bindSelectionFirst, BindingMode.OneWayToSource);
			var previous = new PickerSelectionContext(new[] { "A", "B" });
			var next = new PickerSelectionContext(new[] { "B", "A" });
			picker.BindingContext = previous;
			picker.SelectedIndex = 1;
			Assert.Equal("B", previous.SelectedItem);

			picker.BindingContext = next;

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("A", picker.SelectedItem);
			Assert.Equal("B", previous.SelectedItem);
			Assert.Equal("A", next.SelectedItem);
		}

		[Fact]
		public void InitialBindingContextAppliesPendingIndexWithoutNotification()
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, true, BindingMode.OneWay);
			var notifications = 0;
			picker.SelectedIndexChanged += (_, _) => notifications++;

			picker.BindingContext = new PickerSelectionContext(new[] { "A", "B" }, selectedIndex: 1);

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(0, notifications);

			picker.BindingContext = new PickerSelectionContext(new[] { "A", "B" }, selectedIndex: 0);
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("A", picker.SelectedItem);
			Assert.Equal(1, notifications);
		}

		[Fact]
		public void ChangingBindingContextWithFixedItemsUpdatesIndexBeforeLaterBindings()
		{
			var picker = new Picker { Items = { "A", "B" } };
			picker.SetBinding(Picker.SelectedIndexProperty, "Index", BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, "Caption", BindingMode.OneWay);
			picker.BindingContext = new { Index = 0, Caption = "First" };

			var selections = new List<(int Index, object Item)>();
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					selections.Add((picker.SelectedIndex, picker.SelectedItem));
			};
			picker.BindingContext = new { Index = 1, Caption = "Second" };

			Assert.Equal((1, (object)"B"), Assert.Single(selections));
		}

		[Theory]
		[InlineData(false, BindingMode.OneWay, 1)]
		[InlineData(false, BindingMode.TwoWay, 1)]
		[InlineData(true, BindingMode.OneWay, 1)]
		[InlineData(true, BindingMode.OneTime, 1)]
		[InlineData(true, BindingMode.TwoWay, 1)]
		[InlineData(true, BindingMode.TwoWay, 2)]
		[InlineData(false, BindingMode.TwoWay, 0)]
		public void ChangingBindingContextWithUnchangedBoundItemsUpdatesIndexBeforeLaterBindings(bool explicitSource, BindingMode mode, int requestedIndex)
		{
			var items = new[] { "A", "B" };
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), mode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption), BindingMode.OneWay);
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding("Items") { Source = explicitSource ? new { Items = items } : null });
			var previous = new PickerSelectionContext(items, selectedIndex: 0) { Caption = "First" };
			picker.BindingContext = previous;

			var notifications = new List<string>();
			picker.SelectedIndexChanged += (_, _) => notifications.Add($"Index: {picker.SelectedIndex}, {picker.SelectedItem}");
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					notifications.Add($"Title: {picker.SelectedIndex}, {picker.SelectedItem}");
			};

			var next = new PickerSelectionContext(items, selectedIndex: requestedIndex) { Caption = "Second" };
			picker.BindingContext = next;

			if (requestedIndex == 0)
				Assert.Equal(new[] { "Title: 0, A" }, notifications);
			else
				Assert.Equal(new[] { "Index: 1, B", "Title: 1, B" }, notifications);
			Assert.Equal(0, previous.SelectedIndex);
			Assert.Equal(Math.Min(requestedIndex, 1), next.SelectedIndex);
			Assert.Equal(mode == BindingMode.TwoWay && requestedIndex != 0 ? 1 : 0, next.IndexWrites);
		}

		[Theory]
		[InlineData(BindingMode.OneWay, BindingMode.OneWay)]
		[InlineData(BindingMode.OneWay, BindingMode.OneTime)]
		[InlineData(BindingMode.OneTime, BindingMode.OneWay)]
		[InlineData(BindingMode.OneTime, BindingMode.OneTime)]
		[InlineData(BindingMode.OneWay, BindingMode.OneWay, true)]
		[InlineData(BindingMode.OneWay, BindingMode.OneWay, true, true)]
		[InlineData(BindingMode.OneWay, BindingMode.OneWay, true, false, true)]
		public void ChangingBindingContextWithTwoInputOnlySelectionsUpdatesIndexBeforeTitle(BindingMode itemMode, BindingMode indexMode,
			bool bindSharedItems = false, bool bindItemsLast = false, bool replaceItems = false)
		{
			var items = new[] { "A", "B" };
			var picker = new Picker();
			if (bindSharedItems && !bindItemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			else if (!bindSharedItems)
				foreach (var item in items)
					picker.Items.Add(item);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), itemMode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), indexMode);
			if (bindItemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.BindingContext = new PickerSelectionContext(items, "A", 0) { Caption = "First" };

			var notifications = new List<(string Property, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => notifications.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					notifications.Add(("Title", picker.SelectedIndex, picker.SelectedItem));
			};

			picker.BindingContext = new PickerSelectionContext(replaceItems ? new[] { "A", "B" } : items, "B", 1) { Caption = "Second" };

			Assert.Equal(new[] { ("Index", 1, (object)"B"), ("Title", 1, (object)"B") }, notifications);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BoundItemsPreserveTwoWayItemSelectionOrder(bool replaceItems)
		{
			var items = new[] { "A", "B" };
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			var previous = new PickerSelectionContext(items, selectedIndex: 0) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal(0, picker.SelectedIndex);
			var previousWrites = previous.ChangedItemWrites;
			var notifications = new List<(string Property, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => notifications.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					notifications.Add(("Title", picker.SelectedIndex, picker.SelectedItem));
			};
			var nextItems = replaceItems ? new[] { "C", "B" } : items;
			var next = new PickerSelectionContext(nextItems, "B", replaceItems ? 0 : 1) { Caption = "Second" };

			picker.BindingContext = next;

			var expected = new List<(string Property, int Index, object Item)> { ("Index", 1, "B"), ("Title", 1, "B") };
			if (replaceItems)
				expected.Add(("Index", 0, "C"));
			Assert.Equal(expected, notifications);
			Assert.Equal(previousWrites, previous.ChangedItemWrites);
			Assert.Equal(replaceItems ? "C" : "B", next.SelectedItem);
			Assert.Equal(replaceItems ? 1 : 0, next.ChangedItemWrites);
		}

		[Fact]
		public void IncomingIndexSetterRunsBeforeSelectionObserversAndLaterBindings()
		{
			var items = new[] { "A", "B" };
			var previous = new IndexCaptionContext(items, 0, "First");
			var next = new IndexCaptionContext(items, 1, "Second");
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(IndexCaptionContext.Index), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(IndexCaptionContext.Caption));
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(IndexCaptionContext.Items));
			picker.BindingContext = previous;
			string captionAtSelection = null;
			picker.SelectedIndexChanged += (_, _) => captionAtSelection = next.Caption;

			picker.BindingContext = next;

			Assert.Equal("Selected 1", captionAtSelection);
			Assert.Equal("Selected 1", picker.Title);
		}

		sealed class IndexCaptionContext(string[] items, int index, string caption)
		{
			public string[] Items { get; } = items;
			public string Caption { get; private set; } = caption;

			public int Index
			{
				get => index;
				set
				{
					index = value;
					Caption = $"Selected {value}";
				}
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(false, false, false, true)]
		public void ChangingBindingContextWithTwoWayItemAndInputOnlyIndexPreservesSelectionOrder(bool bindIndexFirst,
			bool attachHandler = false, bool useItemsSource = false, bool clearWithBoundItems = false)
		{
			var picker = new Picker();
			if (bindIndexFirst)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption), BindingMode.OneWay);
			if (!bindIndexFirst)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			if (clearWithBoundItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay,
					source: new PickerSelectionContext(new[] { "A", "B" })));
			else if (useItemsSource)
				picker.ItemsSource = new[] { "A", "B" };
			else
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			var previous = new PickerSelectionContext(null, "A", 0) { Caption = "First" };
			picker.BindingContext = previous;
			if (attachHandler)
				AttachPickerReloadHandler(picker);

			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			var notifications = new List<(string Property, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => notifications.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					notifications.Add(("Title", picker.SelectedIndex, picker.SelectedItem));
			};
			string nextItem = clearWithBoundItems ? null : "B";
			int nextIndex = clearWithBoundItems ? -1 : 1;
			var next = new PickerSelectionContext(null, nextItem, nextIndex) { Caption = "Second" };
			picker.BindingContext = next;

			if (!bindIndexFirst)
				Assert.Equal(new[] { ("Index", nextIndex, (object)nextItem), ("Title", nextIndex, (object)nextItem) }, notifications);
			Assert.Equal(nextIndex, picker.SelectedIndex);
			Assert.Equal(nextItem, picker.SelectedItem);
			Assert.Equal("A", previous.SelectedItem);
			Assert.Equal(0, previous.ChangedItemWrites);
			Assert.Equal(0, previous.IndexWrites);
			Assert.Equal(nextItem, next.SelectedItem);
			Assert.Equal(0, next.IndexWrites);
		}

		[Fact]
		public void ChangingBindingContextWithFixedItemsDoesNotWriteItemSelectionToPreviousIndexBinding()
		{
			var picker = new Picker { Items = { "A", "B" } };
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			var previous = new PickerSelectionContext(null, "A", 0);
			picker.BindingContext = previous;
			var previousWrites = previous.IndexWrites;

			picker.BindingContext = new PickerSelectionContext(null, "B", 1);

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(0, previous.SelectedIndex);
			Assert.Equal(previousWrites, previous.IndexWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingSelectionAfterIndexBindingDuringRebindingDoesNotSelectAnAdjacentItem(bool replaceItems)
		{
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, bindSelectionFirst: false);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var previous = replaceItems
				? new PickerSelectionContext(new[] { "X", "Y", "Z" }, selectedIndex: 0) { Caption = "First" }
				: new PickerSelectionContext(items, selectedIndex: 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal(replaceItems ? "X" : "B", picker.SelectedItem);
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.Remove("B");
			};

			var next = new PickerSelectionContext(items, selectedIndex: 1) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.Equal(-1, next.SelectedIndex);
			// A changed incoming index is written in binding order, before the later removal corrects it.
			Assert.Equal(replaceItems ? 2 : 1, next.IndexWrites);
			Assert.Equal(replaceItems ? 0 : 1, previous.SelectedIndex);
		}

		[Theory]
		[InlineData("B", "E")]
		[InlineData("F", "B")]
		public void ReplacingItemsAfterLaterItemBindingDuringRebindingDoesNotReplayIndex(string replacementAtOne, string replacementAtTwo)
		{
			var picker = new Picker { ItemsSource = new[] { "A", "B", "C" } };
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = new PickerSelectionContext(null, "A", 0) { Caption = "First" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					Assert.Equal(1, picker.SelectedIndex);
					Assert.Equal("B", picker.SelectedItem);
					picker.ItemsSource = new[] { "D", replacementAtOne, replacementAtTwo };
				}
			};

			picker.BindingContext = new PickerSelectionContext(null, "B", 2) { Caption = "Second" };

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal(replacementAtOne, picker.SelectedItem);
		}

		[Fact]
		public void ReplacingItemsAfterManualItemSelectionDoesNotReplayBoundIndex()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.ItemsSource = new[] { "A", "B", "C" };
			picker.BindingContext = new PickerSelectionContext(null, "A", 0) { Caption = "First" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					Assert.Equal(2, picker.SelectedIndex);
					picker.SelectedItem = "B";
					picker.ItemsSource = new[] { "D", "B", "E" };
				}
			};

			picker.BindingContext = new PickerSelectionContext(null, "A", 2) { Caption = "Second" };

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, false)]
		[InlineData(false, false, true)]
		public void EqualManualItemSelectionOverridesOnlyEarlierDeferredBoundIndex(bool reorderItems, bool replaceItems = true,
			bool bindTitleFirst = false)
		{
			var picker = new Picker();
			var originalItems = replaceItems ? new[] { "A" } : new[] { "A", "B" };
			if (bindTitleFirst)
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			if (!bindTitleFirst)
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.BindingContext = new PickerSelectionContext(originalItems, selectedIndex: 0) { Caption = "First" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName != nameof(Picker.Title))
					return;

				if (reorderItems)
					picker.SetValue(Picker.SelectedItemProperty, "A");
				else
					picker.SelectedItem = "A";
			};

			var items = !replaceItems ? originalItems : reorderItems ? new[] { "C", "A", "D" } : new[] { "A", "C", "D" };
			var next = new PickerSelectionContext(items, selectedIndex: 2) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal(reorderItems || bindTitleFirst ? 1 : 0, picker.SelectedIndex);
			Assert.Equal(bindTitleFirst ? "B" : "A", picker.SelectedItem);
			if (!replaceItems)
				Assert.Equal(bindTitleFirst ? 1 : 0, next.IndexWrites);
		}

		[Fact]
		public void RemovingEarlierInlineItemAfterIndexBindingDuringRebindingKeepsSelectedItem()
		{
			var picker = new Picker { Items = { "A", "B", "C" } };
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = new PickerSelectionContext(null, "B", 1) { Caption = "First" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.Items.RemoveAt(0);
			};

			picker.BindingContext = new PickerSelectionContext(null, "B", 1) { Caption = "Second" };

			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingItemsSourceAfterOldCollectionMutationUsesBoundIndexWithNewList(bool mutateNewItems)
		{
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			if (mutateNewItems)
				picker.SetBinding(SemanticProperties.DescriptionProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = new PickerSelectionContext(items, selectedIndex: 1) { Caption = "First" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};
			var newItems = new ObservableCollection<string> { "D", "E", "F" };
			if (mutateNewItems)
			{
				picker.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == SemanticProperties.DescriptionProperty.PropertyName)
						newItems.RemoveAt(0);
				};
			}
			var next = new PickerSelectionContext(newItems, selectedIndex: 1) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal(mutateNewItems ? "F" : "E", picker.SelectedItem);
			Assert.Equal(0, next.IndexWrites);
		}

		[Theory]
		[InlineData(1, 0, "B")]
		[InlineData(0, 0, "B")]
		[InlineData(2, 1, "C")]
		public void MutationOfReplacementListPreservesSelectionOnlyForRepeatedBoundIndex(int requested, int expected, string item)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var previous = new PickerSelectionContext(new[] { "A", "B", "C", "D" }, "B", 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var items = new ObservableCollection<string> { "A", "B", "C" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};
			var next = new PickerSelectionContext(items, "B", requested) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal((expected, (object)item), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(item, next.SelectedItem);
			Assert.Equal(requested, next.SelectedIndex);
			Assert.Equal("B", previous.SelectedItem);
		}

		[Fact]
		public void ClearingItemsSourceAfterIndexBindingUsesRequestedIndexForInlineItems()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = new PickerSelectionContext(new[] { "A", "B" }, selectedIndex: 1) { Caption = "First" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					picker.Items.Add("B");
					picker.Items.Add("C");
				}
			};

			picker.BindingContext = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "Second" };

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("C", picker.SelectedItem);
		}

		[Theory]
		[InlineData(BindingMode.OneWay, false, false, false)]
		[InlineData(BindingMode.TwoWay, false, false, false)]
		[InlineData(BindingMode.OneWay, true, false, false)]
		[InlineData(BindingMode.OneWay, true, false, true)]
		[InlineData(BindingMode.OneWay, true, true, false)]
		public void ChangingBindingContextWithFixedItemsUpdatesItemBeforeLaterBindings(BindingMode mode, bool bindItems,
			bool explicitSource, bool attachHandler)
		{
			var items = new[] { "A", "B" };
			var picker = new Picker();
			if (bindItems && explicitSource)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding("Items") { Source = new { Items = items } });
			else if (!bindItems)
				foreach (var item in items)
					picker.Items.Add(item);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), mode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (bindItems && !explicitSource)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.BindingContext = new PickerSelectionContext(items, "A") { Caption = "First" };
			var notifications = new List<(string Property, int Index, object Item)>();
			if (attachHandler)
			{
				var handler = AttachPickerReloadHandler(picker, mapItemsSource: true);
				handler.When(h => h.UpdateValue(nameof(IPicker.SelectedIndex))).Do(_ =>
					notifications.Add(("MapIndex", picker.SelectedIndex, picker.SelectedItem)));
			}
			picker.SelectedIndexChanged += (_, _) => notifications.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					notifications.Add(("Title", picker.SelectedIndex, picker.SelectedItem));
			};
			picker.BindingContext = new PickerSelectionContext(items, "B") { Caption = "Second" };

			if (attachHandler)
				Assert.Equal(new[] { ("Index", 1, (object)"B"), ("MapIndex", 1, (object)"B"), ("Title", 1, (object)"B") }, notifications);
			else
				Assert.Equal(new[] { ("Index", 1, (object)"B"), ("Title", 1, (object)"B") }, notifications);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void ChangingBindingContextWithReplacementItemsUpdatesOneWaySelectionBeforeTitle(bool attachHandler, bool changeIndexInTitle)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption), BindingMode.OneWay);
			picker.BindingContext = new PickerSelectionContext(new[] { "A", "B" }, "A") { Caption = "First" };

			var notifications = new List<(string Property, int Index, object Item)>();
			if (attachHandler)
			{
				var handler = AttachPickerReloadHandler(picker, mapItemsSource: true);
				handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ =>
					notifications.Add(("Reload", picker.SelectedIndex, picker.SelectedItem)));
				handler.When(h => h.UpdateValue(nameof(IPicker.SelectedIndex))).Do(_ =>
					notifications.Add(("MapIndex", picker.SelectedIndex, picker.SelectedItem)));
			}
			picker.SelectedIndexChanged += (_, _) => notifications.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					notifications.Add(("Title", picker.SelectedIndex, picker.SelectedItem));
					if (changeIndexInTitle)
						picker.SelectedIndex = 0;
				}
			};

			picker.BindingContext = new PickerSelectionContext(new[] { "A", "B" }, "B") { Caption = "Second" };

			var expected = new List<(string Property, int Index, object Item)>();
			if (attachHandler)
				expected.Add(("Reload", 0, "A"));
			expected.Add(("Index", 1, "B"));
			if (attachHandler)
				expected.Add(("MapIndex", 1, "B"));
			expected.Add(("Title", 1, "B"));
			if (changeIndexInTitle)
			{
				expected.Add(("Index", 0, "A"));
				if (attachHandler)
					expected.Add(("MapIndex", 0, "A"));
			}
			Assert.Equal(expected, notifications);
		}

		sealed class PickerOptionsHost : ContentView
		{
			public string Choice { get; set; }
			public int Index { get; set; }
			public ObservableCollection<string> Items { get; private set; } = new() { "A", "B" };

			public void ReplaceItems(ObservableCollection<string> items)
			{
				Items = items;
				OnPropertyChanged(nameof(Items));
			}
		}

		[Fact]
		public void AncestorItemsRemovalDuringRebindingUpdatesSelectionBeforeCollectionObservers()
		{
			var picker = new Picker();
			var host = new PickerOptionsHost { Content = picker };
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items),
				source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			host.BindingContext = new PickerSelectionContext(null, "B") { Caption = "First" };
			Assert.Equal(1, picker.SelectedIndex);
			var observed = new List<(int Index, object Item)>();
			host.Items.CollectionChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					host.Items.RemoveAt(0);
			};

			host.BindingContext = new PickerSelectionContext(null, "B") { Caption = "Second" };

			Assert.Equal(new[] { (0, (object)"B") }, observed);
		}

		[Fact]
		public void IndependentAncestorItemReconcilesRemovalBeforeCollectionObservers()
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker();
			var owner = new PickerSelectionContext(items, "B");
			var parent = new ContentView { BindingContext = owner, Content = picker };
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Mode = BindingMode.TwoWay,
				Bindings =
				[
					new TypedBinding<PickerSelectionContext, string>(model => (model.SelectedItem, true),
						(model, item) => model.SelectedItem = item, null)
					{
						Mode = BindingMode.TwoWay,
						Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
					}
				],
				Converter = new PickerItemConverter()
			});
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay, source: owner));
			picker.BindingContext = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "First" };
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var writes = owner.ItemWrites;

			picker.BindingContext = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "Second" };

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal((0, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(writes, owner.ItemWrites);
			GC.KeepAlive(parent);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false, true)]
		[InlineData(false, false, true, BindingMode.TwoWay)]
		[InlineData(false, true, false, BindingMode.TwoWay)]
		[InlineData(true, true, false, BindingMode.TwoWay)]
		public void UnboundItemsRemovalDuringRebindingUpdatesSelectionBeforeCollectionObservers(bool useItemsSource, bool bindIndex,
			bool bindItem = false, BindingMode selectionMode = BindingMode.OneWay)
		{
			var picker = new Picker();
			IList<string> items;
			if (useItemsSource)
			{
				var source = new ObservableCollection<string> { "A", "B" };
				picker.ItemsSource = source;
				items = source;
			}
			else
			{
				items = picker.Items;
				items.Add("A");
				items.Add("B");
			}
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), selectionMode);
			else if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), selectionMode);
			else
				picker.SelectedIndex = 1;
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var previous = new PickerSelectionContext(null, "B", 1) { Caption = "First" };
			picker.BindingContext = previous;
			var previousWrites = previous.IndexWrites;
			var observed = new List<(string Notification, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			((INotifyCollectionChanged)items).CollectionChanged += (_, _) =>
				observed.Add(("Items", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};

			var next = new PickerSelectionContext(null, "B", 1) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal(new[] { ("Index", 0, (object)"B"), ("Items", 0, (object)"B") }, observed);
			if (bindIndex && selectionMode == BindingMode.TwoWay)
			{
				Assert.Equal(previousWrites, previous.IndexWrites);
				Assert.Equal(0, next.SelectedIndex);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ExplicitMultiBindingReconcilesCollectionBeforeLaterObservers(bool removeSelectedItem)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var itemSource = new PickerSelectionContext(null, "B");
			var picker = new Picker();
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items),
				source: new PickerSelectionContext(items)));
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Bindings = new[] { new Binding(nameof(PickerSelectionContext.SelectedItem), source: itemSource) },
				Mode = BindingMode.TwoWay,
				Converter = new PickerItemConverter()
			});
			picker.BindingContext = new PickerSelectionContext(null) { Caption = "First" };
			Assert.Equal(1, picker.SelectedIndex);
			var notifications = new List<(string Property, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => notifications.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			items.CollectionChanged += (_, _) => notifications.Add(("Items", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(removeSelectedItem ? 1 : 0);
			};

			picker.BindingContext = new PickerSelectionContext(null) { Caption = "Second" };

			var index = removeSelectedItem ? -1 : 0;
			object item = removeSelectedItem ? null : "B";
			Assert.Equal(new[] { ("Index", index, item), ("Items", index, item) }, notifications);
			Assert.Equal(item, itemSource.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SelfBoundItemReconcilesDirectItemsBeforeCollectionObservers(bool typed)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new SelfSelectionPicker { Choice = "B" };
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, typed
				? new TypedBinding<SelfSelectionPicker, string>(p => (p.Choice, true), (p, value) => p.Choice = value, null)
				{
					Source = RelativeBindingSource.Self,
					Mode = BindingMode.TwoWay
				}
				: new Binding(nameof(SelfSelectionPicker.Choice), BindingMode.TwoWay, source: RelativeBindingSource.Self));
			picker.ItemsSource = items;
			picker.BindingContext = new PickerSelectionContext(null) { Caption = "First" };
			Assert.Equal(1, picker.SelectedIndex);
			var observed = new List<(int, object)>();
			items.CollectionChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};

			picker.BindingContext = new PickerSelectionContext(null) { Caption = "Second" };

			Assert.Equal((0, (object)"B"), Assert.Single(observed));
			Assert.Equal("B", picker.Choice);
		}

		sealed class SelfSelectionPicker : Picker
		{
			public string Choice { get; set; }
			public int Index { get; set; }
			public ObservableCollection<string> Options { get; set; }

			public void ReplaceOptions(ObservableCollection<string> options)
			{
				Options = options;
				OnPropertyChanged(nameof(Options));
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		public void InputOnlySelectionReconcilesCollectionBeforeLaterBindings(bool selfBoundItems, bool bindIndex = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new SelfSelectionPicker { Options = items };
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (selfBoundItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options), BindingMode.OneWay,
					source: RelativeBindingSource.Self));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			if (!selfBoundItems)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			picker.BindingContext = new PickerSelectionContext(items, "B", 1) { Caption = "First" };
			Assert.Equal(1, picker.SelectedIndex);
			var selectionAtTitle = new List<(int Index, object Item)>();
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					selectionAtTitle.Add((picker.SelectedIndex, picker.SelectedItem));
			};
			var observed = ObserveRemovalDuringContextChange(picker, items);

			picker.BindingContext = new PickerSelectionContext(items, "B", 0) { Caption = "Second" };

			Assert.Equal((1, (object)"B"), Assert.Single(selectionAtTitle));
			Assert.Equal((0, "B"), Assert.Single(observed));
		}

		[Fact]
		public void RemovingSelectedNullDuringRebindingClearsIndexBeforeCollectionObservers()
		{
			var items = new ObservableCollection<string> { null };
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items),
				source: new PickerSelectionContext(items)));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = new PickerSelectionContext(null) { Caption = "First" };
			picker.SelectedIndex = 0;
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			var observed = new List<int>();
			items.CollectionChanged += (_, _) => observed.Add(picker.SelectedIndex);
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};

			picker.BindingContext = new PickerSelectionContext(null) { Caption = "Second" };

			Assert.Equal(-1, Assert.Single(observed));
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
		}

		static List<(int, string)> ObserveRemovalDuringContextChange(Picker picker, ObservableCollection<string> items)
		{
			var observed = new List<(int, string)>();
			items.CollectionChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.Items[picker.SelectedIndex]));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};
			return observed;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SharedItemsRemovalReconcilesWithReattachedOutputSelection(bool compositeItem)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			if (compositeItem)
				items.Add("C");
			var output = new PickerSelectionContext(null);
			var previous = new PickerSelectionContext(items, "B", 1) { Caption = "First" };
			var next = new PickerSelectionContext(items, "B", 1) { Caption = "Second" };
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			if (compositeItem)
			{
				picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
				{
					Mode = BindingMode.OneWayToSource,
					Bindings = [new Binding(nameof(PickerSelectionContext.SelectedItem), source: output)],
					Converter = new PickerItemConverter()
				});
			}
			else
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex),
				compositeItem ? BindingMode.TwoWay : BindingMode.OneWayToSource);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = previous;
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var previousWrites = (previous.IndexWrites, previous.ItemWrites);
			var observed = ObserveRemovalDuringContextChange(picker, items);

			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal((0, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal("B", compositeItem ? output.SelectedItem : next.SelectedItem);
			Assert.Equal(0, next.SelectedIndex);
			Assert.Equal(previousWrites, (previous.IndexWrites, previous.ItemWrites));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, BindingMode.TwoWay)]
		[InlineData(true, BindingMode.TwoWay)]
		[InlineData(true, BindingMode.TwoWay, true)]
		[InlineData(true, BindingMode.TwoWay, true, true)]
		[InlineData(true, BindingMode.TwoWay, false, false, true)]
		[InlineData(true, BindingMode.TwoWay, false, false, true, true)]
		public void ReattachedSelectionReconcilesIndependentItemsBeforeCollectionObservers(bool hasFollowingItem,
			BindingMode indexMode = BindingMode.OneWay, bool useAncestor = false, bool bindItemsFirst = false,
			bool useAncestorContext = false, bool multiItems = false)
		{
			var host = useAncestor ? new PickerOptionsHost() : null;
			var items = host?.Items ?? new ObservableCollection<string> { "A", "B" };
			if (hasFollowingItem)
				items.Add("C");
			var picker = new SelfSelectionPicker { Options = items };
			if (host is not null)
				host.Content = picker;
			var contextHost = useAncestorContext
				? new ContentView { BindingContext = new PickerSelectionContext(items), Content = picker }
				: null;
			BindingBase itemsBinding = useAncestorContext
				? new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext)))
				: useAncestor
				? new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost)))
				: new Binding(nameof(SelfSelectionPicker.Options), BindingMode.OneWay, source: RelativeBindingSource.Self);
			if (multiItems)
				itemsBinding = new MultiBinding { Mode = BindingMode.OneWay, Bindings = [itemsBinding], Converter = new PickerItemConverter() };
			if (bindItemsFirst)
				picker.SetBinding(Picker.ItemsSourceProperty, itemsBinding);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), indexMode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (!bindItemsFirst)
				picker.SetBinding(Picker.ItemsSourceProperty, itemsBinding);
			BindableObject contextOwner = host is not null ? host : picker;
			var previous = new PickerSelectionContext(null, "B", 1) { Caption = "First" };
			contextOwner.BindingContext = previous;
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var previousWrites = (previous.ItemWrites, previous.IndexWrites);
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var next = new PickerSelectionContext(null, "B", 1) { Caption = "Second" };

			contextOwner.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal((0, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal("B", previous.SelectedItem);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal(previousWrites, (previous.ItemWrites, previous.IndexWrites));
			Assert.Equal(indexMode == BindingMode.TwoWay ? 0 : 1, next.SelectedIndex);
			GC.KeepAlive(host);
			GC.KeepAlive(contextHost);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		[InlineData(false, false, true)]
		[InlineData(false, true, true)]
		[InlineData(true, false, false, true)]
		[InlineData(true, false, false, false, true)]
		[InlineData(true, true, false, false, true)]
		[InlineData(true, false, false, false, true, true)]
		public void ExplicitTwoWayIndexReconcilesRemovalBeforeCollectionObservers(bool sharedContextItems, bool useTypedIndex = false,
			bool selfItems = false, bool bindItem = false, bool bindItemsLast = false, bool replaceItems = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var indexSource = new PickerSelectionContext(null, selectedIndex: 1);
			var picker = selfItems ? new SelfSelectionPicker { Options = items } : new Picker();
			var itemsBinding = selfItems
				? new Binding(nameof(SelfSelectionPicker.Options), BindingMode.OneWay, source: RelativeBindingSource.Self)
				: new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay,
					source: sharedContextItems ? null : new PickerSelectionContext(items));
			if (!bindItemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, itemsBinding);
			if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, useTypedIndex
				? new TypedBinding<PickerSelectionContext, int>(model => (model.SelectedIndex, true),
					(model, index) => model.SelectedIndex = index, null) { Source = indexSource, Mode = BindingMode.TwoWay }
				: new Binding(nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay, source: indexSource));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (bindItemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, itemsBinding);
			var previous = new PickerSelectionContext(items, bindItem ? "B" : null) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var sourceIndexes = new List<int>();
			items.CollectionChanged += (_, _) => sourceIndexes.Add(indexSource.SelectedIndex);

			var incomingItems = replaceItems ? new ObservableCollection<string> { "C", "D" } : items;
			var next = new PickerSelectionContext(incomingItems, bindItem ? "B" : null) { Caption = "Second" };
			var previousWrites = previous.ItemWrites;
			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal(0, Assert.Single(sourceIndexes));
			if (replaceItems)
			{
				Assert.Same(incomingItems, picker.ItemsSource);
				Assert.Equal((0, (object)"C"), (picker.SelectedIndex, picker.SelectedItem));
			}
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal(0, next.ChangedItemWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		[InlineData(false, true, true, true)]
		[InlineData(true, true, true, true)]
		[InlineData(false, true, false, true)]
		public void ReattachedSelectionMultiBindingSurvivesCollectionRemoval(bool removeSelection, bool useIndependentSource = false,
			bool bindIndexInstead = false, bool independentOnly = false)
		{
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var picker = new Picker();
			var independent = useIndependentSource ? new PickerSelectionContext(null, "B", 1) : null;
			var path = bindIndexInstead ? nameof(PickerSelectionContext.SelectedIndex) : nameof(PickerSelectionContext.SelectedItem);
			var childBinding = new Binding(path);
			var multiBinding = new MultiBinding
			{
				Mode = BindingMode.TwoWay,
				Bindings = independent is null ? [childBinding] : independentOnly
					? [new Binding(path, source: independent)]
					: [childBinding, new Binding(path, source: independent)],
				Converter = new PickerItemConverter()
			};
			picker.SetBinding(Picker.SelectedItemProperty, bindIndexInstead
				? new Binding(nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay) : multiBinding);
			picker.SetBinding(Picker.SelectedIndexProperty, bindIndexInstead
				? multiBinding : new Binding(nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (independentOnly && !bindIndexInstead)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay,
					source: new PickerSelectionContext(items)));
			else
				picker.ItemsSource = items;
			var previous = new PickerSelectionContext(null, "B", 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var previousWrites = (previous.ItemWrites, previous.IndexWrites);
			var observed = new List<(int, object)>();
			items.CollectionChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(removeSelection ? 1 : 0);
			};
			var next = new PickerSelectionContext(null, "B", 1) { Caption = "Second" };

			picker.BindingContext = next;

			var expected = removeSelection ? (-1, (object)null) : (0, (object)"B");
			Assert.Equal(expected, Assert.Single(observed));
			Assert.Equal(expected, (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal((independentOnly && bindIndexInstead ? 1 : expected.Item1, independentOnly && !bindIndexInstead ? "B" : expected.Item2),
				(next.SelectedIndex, (object)next.SelectedItem));
			Assert.Equal(previousWrites, (previous.ItemWrites, previous.IndexWrites));
			if (independent is not null)
			{
				if (bindIndexInstead)
					Assert.Equal(expected.Item1, independent.SelectedIndex);
				else
					Assert.Equal(expected.Item2, independent.SelectedItem);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, BindingMode.TwoWay)]
		[InlineData(true, BindingMode.TwoWay)]
		public void IndexReconcilesSelfBoundItemsBeforeCollectionObservers(bool typed, BindingMode mode = BindingMode.OneWay)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new SelfSelectionPicker { Options = items };
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), mode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.ItemsSourceProperty, typed
				? new TypedBinding<SelfSelectionPicker, ObservableCollection<string>>(p => (p.Options, true), null, null)
				{
					Source = RelativeBindingSource.Self,
					Mode = BindingMode.OneWay
				}
				: new Binding(nameof(SelfSelectionPicker.Options), BindingMode.OneWay, source: RelativeBindingSource.Self));
			var previous = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal("B", picker.SelectedItem);
			var previousWrites = previous.IndexWrites;
			var observed = ObserveRemovalDuringContextChange(picker, items);

			var next = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(1, previous.SelectedIndex);
			Assert.Equal(previousWrites, previous.IndexWrites);
			Assert.Equal(mode == BindingMode.TwoWay ? 0 : 1, next.SelectedIndex);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		public void InputOnlyIndexReconcilesIndependentBoundItemsBeforeCollectionObservers(bool templatedParent, bool ancestorContext = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker();
			if (templatedParent)
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var mode = ancestorContext ? BindingMode.TwoWay : BindingMode.OneWay;
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), mode);
			ItemsTemplateHost parent = null;
			if (templatedParent)
			{
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(ItemsTemplateHost.Options), BindingMode.OneWay,
					source: RelativeBindingSource.TemplatedParent));
				parent = new ItemsTemplateHost { Options = items, ControlTemplate = new ControlTemplate(() => picker) };
			}
			else
			{
				var owner = new PickerSelectionContext(items);
				if (ancestorContext)
					parent = new ItemsTemplateHost { BindingContext = owner, Content = picker };
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
				picker.SetBinding(Picker.ItemsSourceProperty, new MultiBinding
				{
					Mode = BindingMode.OneWay,
					Bindings = [new Binding(nameof(PickerSelectionContext.Items), source: ancestorContext
						? new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
						: owner)],
					Converter = new PickerItemConverter()
				});
			}
			var previous = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal("B", picker.SelectedItem);
			var observed = ObserveRemovalDuringContextChange(picker, items);

			var next = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(1, previous.SelectedIndex);
			Assert.Equal(mode == BindingMode.TwoWay ? 0 : 1, next.SelectedIndex);
			GC.KeepAlive(parent);
		}

		sealed class ItemsTemplateHost : ContentView
		{
			public ObservableCollection<string> Options { get; set; }
		}

		[Theory]
		[InlineData(false, BindingMode.OneWayToSource)]
		[InlineData(true, BindingMode.OneWayToSource)]
		[InlineData(true, BindingMode.TwoWay)]
		public void StableRelativeItemsReconcileBeforeCollectionObservers(bool templatedParent, BindingMode mode)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), mode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var host = new ItemsTemplateHost { Options = items, BindingContext = new PickerSelectionContext(items) };
			if (templatedParent)
				host.ControlTemplate = new ControlTemplate(() => picker);
			else
				host.Content = picker;
			picker.SetBinding(Picker.ItemsSourceProperty, templatedParent
				? new Binding(nameof(ItemsTemplateHost.Options), BindingMode.OneWay, source: RelativeBindingSource.TemplatedParent)
				: new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))));
			var previous = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "First" };
			picker.BindingContext = previous;
			if (mode == BindingMode.OneWayToSource)
				picker.SelectedIndex = 1;
			Assert.Equal("B", picker.SelectedItem);
			var previousWrites = previous.IndexWrites;
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var next = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal(0, next.SelectedIndex);
			Assert.Equal(previousWrites, previous.IndexWrites);
			GC.KeepAlive(host);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TemplatedItemsRemovalReconcilesAfterTwoWaySelectionsReattach(bool hasFollowingItem)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			if (hasFollowingItem)
				items.Add("C");
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(ItemsTemplateHost.Options), BindingMode.OneWay,
				source: RelativeBindingSource.TemplatedParent));
			var host = new ItemsTemplateHost { Options = items, ControlTemplate = new ControlTemplate(() => picker) };

			var previous = new PickerSelectionContext(items, "B", 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var writes = (previous.ItemWrites, previous.IndexWrites);
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var next = new PickerSelectionContext(items, "B", 1) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal((0, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal((0, "B"), (next.SelectedIndex, next.SelectedItem));
			Assert.Equal(writes, (previous.ItemWrites, previous.IndexWrites));
			GC.KeepAlive(host);
		}

		[Theory]
		[InlineData(BindingMode.TwoWay, false, true)]
		[InlineData(BindingMode.TwoWay, true, true)]
		[InlineData(BindingMode.OneWayToSource, true, false)]
		[InlineData(BindingMode.TwoWay, true, true, true)]
		public void ReattachedSelectionReconcilesRemovalBeforeCollectionObservers(
			BindingMode itemMode, bool bindIndex, bool bindItems, bool contextDependentItems = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			if (bindIndex)
				items.Add("C");
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), itemMode);
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (bindItems)
			{
				var source = new PickerSelectionContext(items);
				picker.SetBinding(Picker.ItemsSourceProperty, new MultiBinding
				{
					Mode = BindingMode.OneWay,
					Bindings = new[]
					{
						new Binding(nameof(PickerSelectionContext.Items), source: source),
						contextDependentItems
							? new Binding(nameof(PickerSelectionContext.Items))
							: new Binding(nameof(PickerSelectionContext.Caption), source: source)
					},
					Converter = new PickerItemConverter(contextDependentItems ? 1 : 0)
				});
			}
			else
				picker.ItemsSource = items;

			var previous = new PickerSelectionContext(contextDependentItems ? items : null, "B", 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var previousWrites = (previous.ItemWrites, previous.IndexWrites);
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var next = new PickerSelectionContext(contextDependentItems ? new[] { "A", "B", "C" } : null,
				itemMode == BindingMode.TwoWay ? "B" : null, 1) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal(contextDependentItems ? (1, "C") : (0, "B"), Assert.Single(observed));
			int expectedIndex = contextDependentItems ? 1 : 0;
			Assert.Equal((expectedIndex, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(previousWrites, (previous.ItemWrites, previous.IndexWrites));
			if (bindIndex)
				Assert.Equal(expectedIndex, next.SelectedIndex);
			Assert.Equal("B", next.SelectedItem);
		}

		[Theory]
		[InlineData("A", 0, false)]
		[InlineData("C", 2, false)]
		[InlineData("C", 2, true)]
		[InlineData("C", 2, false, true)]
		public void CollectionEditDuringRebindingKeepsTheNewlySelectedItem(string outgoingItem, int outgoingIndex, bool move,
			bool compositeIndex = false)
		{
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var previous = new PickerSelectionContext(items, outgoingItem, outgoingIndex) { Caption = "First" };
			var next = new PickerSelectionContext(items, "B", 1) { Caption = "Second" };
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			var indexBinding = new Binding(nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, compositeIndex
				? new MultiBinding { Bindings = [indexBinding], Converter = new PickerItemConverter(), Mode = BindingMode.TwoWay }
				: indexBinding);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = previous;
			var previousWrites = (previous.ItemWrites, previous.IndexWrites);
			var observed = new List<(int Index, string Item)>();
			items.CollectionChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.Items[picker.SelectedIndex]));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					if (move)
						items.Move(1, 0);
					else
						items.RemoveAt(0);
				}
			};

			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal((0, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal((0, "B"), (next.SelectedIndex, next.SelectedItem));
			Assert.Equal((outgoingIndex, outgoingItem), (previous.SelectedIndex, previous.SelectedItem));
			Assert.Equal(previousWrites, (previous.ItemWrites, previous.IndexWrites));
		}

		[Theory]
		[InlineData(false, BindingMode.OneWay)]
		[InlineData(true, BindingMode.OneWay)]
		[InlineData(true, BindingMode.OneTime)]
		[InlineData(true, BindingMode.OneWay, true)]
		[InlineData(true, BindingMode.OneTime, true)]
		[InlineData(true, BindingMode.OneWay, false, true)]
		[InlineData(false, BindingMode.OneWay, false, false, true)]
		public void AppliedIndependentItemReconcilesRemovalBeforeCollectionObservers(bool useDirectItems, BindingMode indexMode,
			bool selfItem = false, bool ancestorItem = false, bool explicitItems = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var itemSource = new PickerSelectionContext(null, "B");
			var previous = new PickerSelectionContext(items, selectedIndex: 1) { Caption = "First" };
			var next = new PickerSelectionContext(items, selectedIndex: 1) { Caption = "Second" };
			var picker = new SelfSelectionPicker { Choice = "B" };
			var parent = ancestorItem ? new ContentView { Content = picker, StyleId = "B" } : null;
			if (useDirectItems || explicitItems)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), indexMode);
			else
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			if (explicitItems)
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, selfItem
				? new Binding(nameof(SelfSelectionPicker.Choice), BindingMode.TwoWay, source: RelativeBindingSource.Self)
				: ancestorItem ? new Binding(nameof(ContentView.StyleId), BindingMode.TwoWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(ContentView)))
				: new Binding(nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay, source: itemSource));
			if (!useDirectItems && !explicitItems)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), indexMode);
			if (!explicitItems)
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			else
				picker.SetBinding(Picker.ItemsSourceProperty,
					new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay, source: new PickerSelectionContext(items)));
			if (useDirectItems)
				picker.ItemsSource = items;
			picker.BindingContext = previous;
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var itemWrites = itemSource.ItemWrites;

			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal((0, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(1, next.SelectedIndex);
			Assert.Equal(itemWrites, itemSource.ItemWrites);
			Assert.Equal("B", picker.Choice);
			if (ancestorItem)
				Assert.Equal("B", parent.StyleId);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void ClearingBoundItemsSourceWithInputOnlySelectionClearsBeforeTitleChanges(bool bindIndex, bool bindItem)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.BindingContext = new PickerSelectionContext(new[] { "A", "B" }, "B", 1) { Caption = "First" };
			if (!bindIndex && !bindItem)
				picker.SelectedItem = "B";
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var indexChanges = 0;
			var titleChanges = 0;
			picker.SelectedIndexChanged += (_, _) => indexChanges++;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName != nameof(Picker.Title))
					return;

				titleChanges++;
				Assert.Empty(picker.Items);
				Assert.Equal(-1, picker.SelectedIndex);
				Assert.Null(picker.SelectedItem);
				Assert.Equal(1, indexChanges);
			};

			picker.BindingContext = new PickerSelectionContext(null) { Caption = "Second" };

			Assert.Equal(1, titleChanges);
			Assert.Equal(1, indexChanges);
		}

		[Theory]
		[InlineData(false, null)]
		[InlineData(true, null)]
		[InlineData(false, BindingMode.OneWay)]
		[InlineData(false, BindingMode.TwoWay)]
		[InlineData(false, BindingMode.TwoWay, true)]
		[InlineData(false, BindingMode.TwoWay, true, true)]
		[InlineData(true, null, false, false, BindingMode.TwoWay)]
		public void ExplicitItemsSourceRemovalDuringRebindingUpdatesSelectionBeforeCollectionObservers(bool bindIndex, BindingMode? itemMode,
			bool attachHandler = false, bool removeSelection = false, BindingMode indexMode = BindingMode.OneWay)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var source = new PickerSelectionContext(items);
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items), source: source));
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), indexMode);
			else if (itemMode is { } mode)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), mode);
			else
				picker.SelectedIndex = 1;
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = new PickerSelectionContext(null, "B", 1) { Caption = "First" };
			if (attachHandler)
				AttachPickerReloadHandler(picker, mapItemsSource: true);

			var observed = new List<(string Notification, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			items.CollectionChanged += (_, _) => observed.Add(("Items", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(removeSelection ? 1 : 0);
			};

			var next = new PickerSelectionContext(null, "B", 1) { Caption = "Second" };
			picker.BindingContext = next;

			int index = removeSelection ? -1 : 0;
			string item = removeSelection ? null : "B";
			Assert.Equal(new[] { ("Index", index, (object)item), ("Items", index, (object)item) }, observed);
			Assert.Equal(index, picker.SelectedIndex);
			Assert.Equal(item, picker.SelectedItem);
			Assert.Equal(item, next.SelectedItem);
			if (bindIndex && indexMode == BindingMode.TwoWay)
				Assert.Equal(index, next.SelectedIndex);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(false, false, false, true)]
		[InlineData(false, false, false, false, false, true)]
		[InlineData(false, true, false, false, true)]
		[InlineData(false, false, false, false, true)]
		[InlineData(false, false, true, false, false, false, true)]
		public void FixedItemsReconcileBeforeObserversAfterOutputIndexReattaches(bool inlineItems, bool explicitSource = false,
			bool bindItems = false, bool selfBoundItems = false, bool multiBinding = false, bool ancestorBoundItems = false,
			bool itemsMultiBinding = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new SelfSelectionPicker { Options = items };
			var host = new ItemsTemplateHost { Options = items, Content = picker };
			if (inlineItems)
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			else if (bindItems)
			{
				var itemsBinding = new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay, source: new PickerSelectionContext(items));
				picker.SetBinding(Picker.ItemsSourceProperty, itemsMultiBinding
					? new MultiBinding { Bindings = [itemsBinding], Mode = BindingMode.OneWay, Converter = new PickerItemConverter() }
					: itemsBinding);
			}
			else if (selfBoundItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options), BindingMode.OneWay,
					source: RelativeBindingSource.Self));
			else if (ancestorBoundItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(ItemsTemplateHost.Options), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(ItemsTemplateHost))));
			else
				picker.ItemsSource = items;

			var source = explicitSource ? new PickerSelectionContext(null) : null;
			var binding = new Binding(nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWayToSource, source: source);
			picker.SetBinding(Picker.SelectedIndexProperty, multiBinding
				? new MultiBinding { Bindings = new[] { binding }, Mode = BindingMode.OneWayToSource, Converter = new PickerItemConverter() }
				: binding);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var previous = new PickerSelectionContext(null) { Caption = "First" };
			picker.BindingContext = previous;
			picker.SelectedIndex = 1;
			var previousWrites = previous.IndexWrites;
			var observed = new List<(string Notification, int Index, string Item)>();
			var collection = (INotifyCollectionChanged)(inlineItems ? picker.Items : items);
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.Items[picker.SelectedIndex]));
			collection.CollectionChanged += (_, _) => observed.Add(("Items", picker.SelectedIndex, picker.Items[picker.SelectedIndex]));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					(inlineItems ? picker.Items : items).RemoveAt(0);
			};

			var next = new PickerSelectionContext(null) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal(new[] { ("Index", 0, "B"), ("Items", 0, "B") }, observed);
			Assert.Equal(previousWrites, previous.IndexWrites);
			if (!explicitSource)
				Assert.Equal(1, previous.SelectedIndex);
			Assert.Equal(0, (source ?? next).SelectedIndex);
			GC.KeepAlive(host);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		public void FixedItemsReconcileBeforeObserversWithRelativeOutputIndex(bool useAncestor, bool useTemplatedParent = false, bool useAncestorContext = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new SelfSelectionPicker { ItemsSource = items };
			var host = new PickerOptionsHost();
			if (useTemplatedParent)
				host.ControlTemplate = new ControlTemplate(() => picker);
			else
				host.Content = picker;
			var owner = new PickerSelectionContext(null);
			host.BindingContext = owner;
			picker.SetBinding(Picker.SelectedIndexProperty, new Binding(useAncestorContext
				? nameof(PickerSelectionContext.SelectedIndex) : nameof(PickerOptionsHost.Index),
				BindingMode.OneWayToSource, source: useAncestorContext
					? new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
					: useTemplatedParent ? RelativeBindingSource.TemplatedParent : useAncestor
					? new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))
					: RelativeBindingSource.Self));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = new PickerSelectionContext(null) { Caption = "First" };
			picker.SelectedIndex = 1;
			if (useAncestorContext)
				Assert.Equal(1, owner.SelectedIndex);
			var observed = ObserveRemovalDuringContextChange(picker, items);

			picker.BindingContext = new PickerSelectionContext(null) { Caption = "Second" };

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal(0, useAncestorContext ? owner.SelectedIndex : useAncestor || useTemplatedParent ? host.Index : picker.Index);
			GC.KeepAlive(host);
		}

		[Theory]
		[InlineData(BindingMode.TwoWay)]
		[InlineData(BindingMode.OneWay)]
		[InlineData(BindingMode.OneWayToSource)]
		[InlineData(BindingMode.OneWayToSource, false, false, true)]
		[InlineData(BindingMode.TwoWay, true)]
		[InlineData(BindingMode.TwoWay, true, true)]
		public void SharedBoundItemsReconcileBeforeObserversAfterIndexReattaches(BindingMode mode, bool itemsLast = false,
			bool typedItems = false, bool typedIndex = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker();
			if (!itemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedIndexProperty, typedIndex
				? new TypedBinding<PickerSelectionContext, int>(model => (model.SelectedIndex, true),
					(model, index) => model.SelectedIndex = index, null) { Mode = mode }
				: new Binding(nameof(PickerSelectionContext.SelectedIndex), mode));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (itemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, typedItems
					? new TypedBinding<PickerSelectionContext, IList<string>>(p => (p.Items, true), null, null)
					: new Binding(nameof(PickerSelectionContext.Items)));
			var previous = new PickerSelectionContext(items, selectedIndex: 1) { Caption = "First" };
			picker.BindingContext = previous;
			if (mode == BindingMode.OneWayToSource)
				picker.SelectedIndex = 1;
			Assert.Equal("B", picker.SelectedItem);
			var writes = previous.IndexWrites;
			var observed = new List<(int Index, string Item)>();
			items.CollectionChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.Items[picker.SelectedIndex]));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};

			var next = new PickerSelectionContext(items, selectedIndex: 1) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(mode == BindingMode.OneWay ? 1 : 0, next.SelectedIndex);
			Assert.Equal(writes, previous.IndexWrites);
			if (mode == BindingMode.OneWay)
				Assert.Equal(0, next.IndexWrites);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void FixedItemsSourceRemovalReconcilesBeforeBothInputBindings(bool bindItems, bool removeSelection)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker();
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (bindItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items),
					source: new PickerSelectionContext(items)));
			else
				picker.ItemsSource = items;
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			var previous = new PickerSelectionContext(null, "B", 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);

			var observed = new List<(string Notification, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			items.CollectionChanged += (_, _) => observed.Add(("Items", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(removeSelection ? 1 : 0);
			};

			var expectedIndex = removeSelection ? -1 : 0;
			var expectedItem = removeSelection ? null : "B";
			var next = new PickerSelectionContext(null, expectedItem, expectedIndex) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal(new[] { ("Index", expectedIndex, (object)expectedItem), ("Items", expectedIndex, (object)expectedItem) }, observed);
			Assert.Equal(0, previous.IndexWrites + previous.ItemWrites + next.IndexWrites + next.ItemWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, BindingMode.TwoWay)]
		[InlineData(true, BindingMode.TwoWay)]
		public void SharedBoundItemsRemovalUpdatesSelectionBeforeCollectionObservers(bool attachHandler, BindingMode itemMode = BindingMode.OneWay)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedItemProperty, bindSelectionFirst: false, mode: itemMode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = new PickerSelectionContext(items, "B") { Caption = "First" };
			Assert.Equal(1, picker.SelectedIndex);

			if (attachHandler)
				AttachPickerReloadHandler(picker, mapItemsSource: true);

			var observed = new List<(int Index, object Item)>();
			items.CollectionChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.Items[picker.SelectedIndex]));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};

			picker.BindingContext = new PickerSelectionContext(items, "B") { Caption = "Second" };

			Assert.Equal(new[] { (0, (object)"B") }, observed);
		}

		[Fact]
		public void TemplatedParentSelectionReconcilesCollectionBeforeObservers()
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker();
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, new Binding(nameof(ContentView.StyleId), BindingMode.TwoWay,
				source: RelativeBindingSource.TemplatedParent));
			picker.ItemsSource = items;
			var parent = new ContentView { StyleId = "B", ControlTemplate = new ControlTemplate(() => picker) };
			picker.BindingContext = new PickerSelectionContext(null) { Caption = "First" };
			Assert.Equal(1, picker.SelectedIndex);
			var observed = ObserveRemovalDuringContextChange(picker, items);

			picker.BindingContext = new PickerSelectionContext(null) { Caption = "Second" };

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal("B", parent.StyleId);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, BindingMode.OneWay)]
		public void SharedItemsRemovalReconcilesIndexWithTemplatedItem(bool assignItemsSource, BindingMode indexMode = BindingMode.TwoWay)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			if (!assignItemsSource)
				items.Add("C");
			var picker = new Picker();
			if (!assignItemsSource)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			if (indexMode == BindingMode.OneWay)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), indexMode);
			picker.SetBinding(Picker.SelectedItemProperty, new Binding(nameof(ContentView.StyleId), BindingMode.TwoWay,
				source: RelativeBindingSource.TemplatedParent));
			if (indexMode == BindingMode.TwoWay)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), indexMode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (assignItemsSource)
				picker.ItemsSource = items;
			var parent = new ContentView { StyleId = "B", ControlTemplate = new ControlTemplate(() => picker) };
			var modelItems = assignItemsSource ? null : items;
			var previous = new PickerSelectionContext(modelItems, selectedIndex: 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var next = new PickerSelectionContext(modelItems, selectedIndex: 1) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal((0, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal("B", parent.StyleId);
			Assert.Equal(indexMode == BindingMode.TwoWay ? 0 : 1, next.SelectedIndex);
			Assert.Equal(1, previous.SelectedIndex);
		}

		[Fact]
		public void ExplicitItemsSourceRemovalReconcilesBeforeLaterIndexBinding()
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker();
			// Applying the explicit ItemsSource can create the SelectedIndex property context.
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items),
				source: new PickerSelectionContext(items)));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.BindingContext = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "First" };
			Assert.Equal("B", picker.SelectedItem);

			var observed = new List<(string Notification, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			items.CollectionChanged += (_, _) => observed.Add(("Items", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};

			picker.BindingContext = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "Second" };

			Assert.Equal(new[] { ("Index", 0, (object)"B"), ("Items", 0, (object)"B") }, observed);
		}

		[Fact]
		public void DirectItemsRemovalDoesNotWriteIndexToPreviousBindingContext()
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker { ItemsSource = items };
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			var previous = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal("B", picker.SelectedItem);
			var previousWrites = previous.IndexWrites;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};

			var next = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(1, previous.SelectedIndex);
			Assert.Equal(previousWrites, previous.IndexWrites);
			Assert.Equal(0, next.SelectedIndex);
		}

		[Fact]
		public void ChangingBindingContextKeepsBoundIndexPendingWhenOnlyIndexIsBound()
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, bindSelectionFirst: false);
			picker.BindingContext = new PickerSelectionContext(new[] { "A" }, selectedIndex: 0);
			Assert.Equal("A", picker.SelectedItem);
			var items = new ObservableCollection<string>();
			var next = new PickerSelectionContext(items, selectedIndex: 2);

			picker.BindingContext = next;

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.Equal(0, next.IndexWrites);
			items.Add("B");
			items.Add("C");
			Assert.Equal(-1, picker.SelectedIndex);
			items.Add("D");
			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("D", picker.SelectedItem);
			Assert.Equal(2, next.SelectedIndex);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		public void EmptyReboundItemsClearEffectiveIndexOverrideButKeepPendingRequest(bool visualState, bool requestIndexOnClear = false)
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, false, BindingMode.OneWay);
			picker.BindingContext = new PickerSelectionContext(new[] { "A", "B", "C" }, selectedIndex: 0);
			OverridePickerIndex(picker, visualState);
			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("C", picker.SelectedItem);
			var items = new ObservableCollection<string>();
			var next = new PickerSelectionContext(items, selectedIndex: 1);
			if (requestIndexOnClear)
			{
				picker.SelectedIndexChanged += (_, _) =>
				{
					if (picker.SelectedIndex == -1)
						picker.SelectedIndex = 2;
				};
			}

			picker.BindingContext = next;

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			items.Add("X");
			Assert.Equal(-1, picker.SelectedIndex);
			items.Add("Y");
			if (requestIndexOnClear)
			{
				Assert.Equal(-1, picker.SelectedIndex);
				items.Add("Z");
			}
			Assert.Equal(requestIndexOnClear ? 2 : 1, picker.SelectedIndex);
			Assert.Equal(requestIndexOnClear ? "Z" : "Y", picker.SelectedItem);
			Assert.Equal(0, next.IndexWrites);
		}

		[Theory]
		[InlineData(3, nameof(Picker.SelectedIndexChanged))]
		[InlineData(-1, nameof(Picker.SelectedIndexChanged))]
		[InlineData(3, nameof(Picker.PropertyChanged))]
		[InlineData(3, nameof(Picker.PropertyChanging))]
		public void ReentrantIndexRequestTakesPrecedenceOverPendingBoundIndex(int index, string notification)
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, bindSelectionFirst: false);
			picker.BindingContext = new PickerSelectionContext(new[] { "A" }, selectedIndex: 0);
			var items = new ObservableCollection<string>();
			void SetIndexWhileClearing()
			{
				if (items.Count == 0)
					picker.SelectedIndex = index;
			}
			if (notification == nameof(Picker.PropertyChanged))
			{
				picker.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == nameof(Picker.SelectedIndex))
						SetIndexWhileClearing();
				};
			}
			else if (notification == nameof(Picker.PropertyChanging))
			{
				picker.PropertyChanging += (_, args) =>
				{
					if (args.PropertyName == nameof(Picker.SelectedIndex))
						SetIndexWhileClearing();
				};
			}
			else
				picker.SelectedIndexChanged += (_, _) => SetIndexWhileClearing();

			picker.BindingContext = new PickerSelectionContext(items, selectedIndex: 2);
			Assert.Equal(-1, picker.SelectedIndex);

			foreach (var item in new[] { "B", "C", "D" })
				items.Add(item);
			Assert.Equal(-1, picker.SelectedIndex);
			items.Add("E");
			Assert.Equal(index, picker.SelectedIndex);
			Assert.Equal(index == -1 ? null : "E", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void ReentrantSelectionOrPopulationCanChangePendingBoundIndex(bool selectItem, bool duringItemClear)
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, bindSelectionFirst: false);
			picker.BindingContext = new PickerSelectionContext(new[] { "A" }, selectedIndex: 0);
			var items = new ObservableCollection<string>();
			void Populate()
			{
				items.Add("John");
				items.Add("Paul");
				items.Add("George");
			}
			var observedIndices = new List<int>();
			picker.SelectedIndexChanged += (_, _) =>
			{
				observedIndices.Add(picker.SelectedIndex);
				if (picker.SelectedIndex != -1 || duringItemClear)
					return;

				if (selectItem)
					picker.SelectedItem = "Paul";
				else
					Populate();
			};
			if (duringItemClear)
			{
				picker.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == nameof(Picker.SelectedItem) && picker.SelectedItem is null)
						picker.SelectedItem = "Paul";
				};
			}

			picker.BindingContext = new PickerSelectionContext(items, selectedIndex: 2);

			if (selectItem)
				Populate();
			else
				Assert.Equal(-1, Assert.Single(observedIndices));
			Assert.Equal(selectItem ? 1 : 2, picker.SelectedIndex);
			Assert.Equal(selectItem ? "Paul" : "George", picker.SelectedItem);
		}

		[Fact]
		public void ChangingBindingContextUsesLaterEqualBoundIndexWhenItemsReorder()
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedItemProperty, bindSelectionFirst: false, BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.BindingContext = new PickerSelectionContext(new[] { "A", "B" }, "B", selectedIndex: 1);
			Assert.Equal("B", picker.SelectedItem);

			picker.BindingContext = new PickerSelectionContext(new[] { "B", "A" }, "B", selectedIndex: 1);

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("A", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ChangingBindingContextKeepsIndexPendingOnlyWhenItFollowsItemChange(bool bindIndexFirst)
		{
			var first = bindIndexFirst ? Picker.SelectedIndexProperty : Picker.SelectedItemProperty;
			var second = bindIndexFirst ? Picker.SelectedItemProperty : Picker.SelectedIndexProperty;
			var picker = CreatePickerWithSelectionBindings(first, bindSelectionFirst: false);
			picker.SetBinding(second, second.PropertyName, BindingMode.TwoWay);
			var previous = new PickerSelectionContext(new[] { "A" }, "A", selectedIndex: 0);
			picker.BindingContext = previous;
			Assert.Equal("A", picker.SelectedItem);

			var items = new ObservableCollection<string>();
			var next = new PickerSelectionContext(items, selectedIndex: 2);
			picker.BindingContext = next;

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.Equal(bindIndexFirst ? -1 : 2, next.SelectedIndex);
			items.Add("B");
			items.Add("C");
			Assert.Equal(-1, picker.SelectedIndex);
			items.Add("D");

			Assert.Equal(bindIndexFirst ? -1 : 2, picker.SelectedIndex);
			Assert.Equal(bindIndexFirst ? null : "D", picker.SelectedItem);
			Assert.Equal(picker.SelectedItem, next.SelectedItem);

			picker.SelectedItem = "B";
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal(0, next.SelectedIndex);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal("A", previous.SelectedItem);
			Assert.Equal(0, previous.SelectedIndex);
		}

		[Theory]
		[InlineData("B", false, 2)]
		[InlineData(null, true, 2)]
		[InlineData("B", false, 0)]
		public void ChangingBindingContextUsesLaterBoundIndexWithPopulatedItems(string item, bool bindItemsSource, int index)
		{
			var items = new[] { "A", "B", "C" };
			var picker = new Picker();
			if (bindItemsSource)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			if (!bindItemsSource)
				foreach (var value in items)
					picker.Items.Add(value);
			picker.BindingContext = new PickerSelectionContext(items, "A", selectedIndex: 0);
			Assert.Equal("A", picker.SelectedItem);

			picker.BindingContext = new PickerSelectionContext(items, item, selectedIndex: index);

			Assert.Equal(index, picker.SelectedIndex);
			Assert.Equal(items[index], picker.SelectedItem);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void InlineItemsAddedDuringBindingContextChangeKeepIndexPending(bool bindIndex, bool populateAllDuringRebind)
		{
			var picker = new Picker();
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			else
				picker.SelectedIndex = 2;
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (bindIndex)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					picker.Items.Add("John");
					if (populateAllDuringRebind)
					{
						picker.Items.Add("Paul");
						picker.Items.Add("George");
					}
				}
			};
			int notifications = 0;
			picker.SelectedIndexChanged += (_, _) => notifications++;

			picker.BindingContext = new PickerSelectionContext(null, selectedIndex: 2) { Caption = "First" };

			if (!populateAllDuringRebind)
			{
				Assert.Equal(-1, picker.SelectedIndex);
				picker.Items.Add("Paul");
				Assert.Equal(-1, picker.SelectedIndex);
				picker.Items.Add("George");
			}

			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("George", picker.SelectedItem);
			Assert.Equal(0, notifications);
		}

		[Fact]
		public void ChangingBindingContextDoesNotWriteIndexSelectionToPreviousOutputOnlyItemBinding()
		{
			var items = new[] { "A", "B" };
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, false, BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWayToSource);
			var previous = new PickerSelectionContext(items, selectedIndex: 0);
			picker.BindingContext = previous;
			Assert.Equal("A", previous.SelectedItem);
			var previousWrites = previous.ChangedItemWrites;

			var next = new PickerSelectionContext(items, selectedIndex: 1);
			picker.BindingContext = next;

			Assert.Equal("A", previous.SelectedItem);
			Assert.Equal(previousWrites, previous.ChangedItemWrites);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal(1, picker.SelectedIndex);
		}

		[Fact]
		public void ChangingBindingContextDoesNotWriteTwoWayIndexSelectionToPreviousItemBinding()
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, false);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			var previous = new PickerSelectionContext(new[] { "A", "B", "C" }, "C", selectedIndex: 2);
			picker.BindingContext = previous;
			Assert.Equal(2, picker.SelectedIndex);

			var next = new PickerSelectionContext(new[] { "D" }, "D", selectedIndex: 0);
			picker.BindingContext = next;

			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("D", picker.SelectedItem);
			Assert.Equal("C", previous.SelectedItem);
			Assert.Equal(0, previous.ChangedItemWrites);
			Assert.Equal(0, next.ChangedItemWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ChangingBindingContextUpdatesIndexFallbackWhenLaterItemBindingWins(bool visualState)
		{
			var items = new[] { "A", "B", "C" };
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, bindSelectionFirst: true, BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.BindingContext = new PickerSelectionContext(items, "A", selectedIndex: 0);
			OverridePickerIndex(picker, visualState);
			Assert.Equal(2, picker.SelectedIndex);

			picker.BindingContext = new PickerSelectionContext(items, "B", selectedIndex: 1);
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			ClearPickerIndexOverride(picker, visualState);

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
		}

		[Fact]
		public void ChangingBindingContextUpdatesIndexFallbackBeforeLaterLocalOverride()
		{
			var items = new[] { "A", "B", "C" };
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, bindSelectionFirst: false, BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.BindingContext = new PickerSelectionContext(items, "A", selectedIndex: 0);

			picker.BindingContext = new PickerSelectionContext(items, "B", selectedIndex: 2);

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			picker.SelectedIndex = 0;
			picker.ClearValue(Picker.SelectedIndexProperty);
			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("C", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ChangingBindingContextPreservesIndexOverrideAndUpdatesBindingFallback(bool visualState)
		{
			var items = new[] { "A", "B", "C" };
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, true, BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWayToSource);
			picker.BindingContext = new PickerSelectionContext(items, selectedIndex: 0);

			OverridePickerIndex(picker, visualState);
			Assert.Equal(2, picker.SelectedIndex);

			picker.BindingContext = new PickerSelectionContext(items, selectedIndex: 1);

			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("C", picker.SelectedItem);
			ClearPickerIndexOverride(picker, visualState);
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
		}

		static void OverridePickerIndex(Picker picker, bool visualState)
		{
			if (visualState)
			{
				VisualStateManager.SetVisualStateGroups(picker, new VisualStateGroupList
				{
					new VisualStateGroup
					{
						States =
						{
							new VisualState { Name = "Normal" },
							new VisualState
							{
								Name = "Override",
								Setters = { new Setter { Property = Picker.SelectedIndexProperty, Value = 2 } }
							}
						}
					}
				});
				Assert.True(VisualStateManager.GoToState(picker, "Override"));
			}
			else
				picker.SelectedIndex = 2;
		}

		static void ClearPickerIndexOverride(Picker picker, bool visualState)
		{
			if (visualState)
				Assert.True(VisualStateManager.GoToState(picker, "Normal"));
			else
				picker.ClearValue(Picker.SelectedIndexProperty);
		}

		[Fact]
		public void ChangingBindingContextWithBoundIndexNotifiesAfterItemIsUpdated()
		{
			var picker = new Picker { Items = { "A", "B" } };
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex));
			picker.BindingContext = new PickerSelectionContext(null, selectedIndex: 0);
			Assert.Equal("A", picker.SelectedItem);

			var selections = new List<(int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => selections.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.BindingContext = new PickerSelectionContext(null, selectedIndex: 1);

			Assert.Equal((1, (object)"B"), Assert.Single(selections));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ChangingBindingContextClampsBoundIndexToFinalItems(bool bindSelectionFirst)
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, bindSelectionFirst);
			var previous = new PickerSelectionContext(new[] { "A", "B", "C" });
			picker.BindingContext = previous;
			Assert.Equal(-1, picker.SelectedIndex);

			var next = new PickerSelectionContext(new[] { "D" }, selectedIndex: 2);
			picker.BindingContext = next;

			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("D", picker.SelectedItem);
			Assert.Equal(-1, previous.SelectedIndex);
			Assert.Equal(0, next.SelectedIndex);
			// An index applied before the list replacement writes the request, then the final clamp.
			Assert.Equal(bindSelectionFirst ? 2 : 1, next.IndexWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ManualIndexDuringRebindingWritesOnlyToAnAttachedItemSource(bool explicitSource)
		{
			var picker = new Picker();
			var previous = new PickerSelectionContext(new[] { "A", "X", "Y" }, "Y") { Caption = "First" };
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, new Binding(nameof(PickerSelectionContext.SelectedItem),
				BindingMode.TwoWay, source: explicitSource ? previous : null));
			picker.BindingContext = previous;
			Assert.Equal(2, picker.SelectedIndex);
			var previousWrites = previous.ChangedItemWrites;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					Assert.Equal(explicitSource ? "C" : "Y", previous.SelectedItem);
					picker.SelectedIndex = 0;
				}
			};

			var next = new PickerSelectionContext(new[] { "B", "C" }, "B") { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal(explicitSource ? "B" : "Y", previous.SelectedItem);
			Assert.Equal(previousWrites + (explicitSource ? 2 : 0), previous.ChangedItemWrites);
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
		}

		[Fact]
		public void SharedBoundItemsReconcileBeforeObserversAfterOutputItemReattaches()
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWayToSource);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var previous = new PickerSelectionContext(items) { Caption = "First" };
			picker.BindingContext = previous;
			picker.SelectedIndex = 1;
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var next = new PickerSelectionContext(items) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal("B", previous.SelectedItem);
			Assert.Equal("B", next.SelectedItem);
		}

		[Theory]
		[InlineData(BindingMode.OneWay, 1)]
		[InlineData(BindingMode.TwoWay, 0)]
		[InlineData(BindingMode.TwoWay, 0, true)]
		[InlineData(BindingMode.TwoWay, 0, false, false)]
		public void SharedItemsRemovalPreservesSelectionWithIndependentOutputItem(BindingMode indexMode, int expectedSourceIndex,
			bool useSelf = false, bool bindItems = true)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var output = new PickerSelectionContext(null);
			var picker = new SelfSelectionPicker();
			if (bindItems)
			{
				items.Add("C");
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			}
			picker.SetBinding(Picker.SelectedItemProperty, useSelf
				? new Binding(nameof(SelfSelectionPicker.Choice), BindingMode.OneWayToSource, source: RelativeBindingSource.Self)
				: new Binding(nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWayToSource, source: output));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), indexMode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (!bindItems)
				picker.ItemsSource = items;
			picker.BindingContext = new PickerSelectionContext(items, selectedIndex: 1) { Caption = "First" };
			Assert.Equal((1, "B"), (picker.SelectedIndex, useSelf ? picker.Choice : output.SelectedItem));
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var outputWrites = output.ItemWrites;

			var next = new PickerSelectionContext(items, selectedIndex: 1) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal((0, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(expectedSourceIndex, next.SelectedIndex);
			Assert.Equal("B", useSelf ? picker.Choice : output.SelectedItem);
			Assert.Equal(outputWrites, output.ItemWrites);
		}

		[Fact]
		public void DirectItemsRemovalReconcilesWithUnchangedAncestorItem()
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var itemOwner = new PickerSelectionContext(null, "B");
			var previous = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "First" };
			var picker = new Picker { BindingContext = previous };
			var parent = new ContentView { BindingContext = itemOwner, Content = picker };
			picker.SetBinding(Picker.SelectedItemProperty, new Binding(nameof(PickerSelectionContext.SelectedItem),
				BindingMode.TwoWay, source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
					typeof(PickerSelectionContext))));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.ItemsSource = items;
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var next = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal(0, next.SelectedIndex);
			Assert.Equal(1, previous.SelectedIndex);
			Assert.Equal("B", itemOwner.SelectedItem);
			GC.KeepAlive(parent);
		}

		[Fact]
		public void OutputItemMultiBindingReconcilesRemovalAfterReattaching()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Mode = BindingMode.OneWayToSource,
				Bindings = [new Binding(nameof(PickerSelectionContext.SelectedItem))],
				Converter = new PickerItemConverter()
			});
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var items = new ObservableCollection<string> { "A", "B", "C" };
			picker.ItemsSource = items;
			var previous = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal("B", previous.SelectedItem);
			var observed = ObserveRemovalDuringContextChange(picker, items);
			var next = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal((0, "B"), (next.SelectedIndex, next.SelectedItem));
			Assert.Equal((1, "B"), (previous.SelectedIndex, previous.SelectedItem));
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, true)]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, true, true)]
		[InlineData(false, true, false, true)]
		[InlineData(false, false, false, true, BindingMode.OneWayToSource)]
		[InlineData(false, false, false, false, BindingMode.OneWay)]
		[InlineData(false, false, true, false, BindingMode.TwoWay, true)]
		[InlineData(false, false, true, false, BindingMode.TwoWay, true, BindingMode.OneWay)]
		[InlineData(false, false, true, false, BindingMode.TwoWay, true, BindingMode.OneTime)]
		public void SharedItemsRemovalReconcilesIndexWithIndependentItem(bool bindSelf, bool leaveExtraItem,
			bool bindItems = true, bool bindAncestor = false, BindingMode itemMode = BindingMode.TwoWay,
			bool bindAncestorContext = false, BindingMode indexMode = BindingMode.TwoWay)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			if (leaveExtraItem)
				items.Add("C");
			var picker = new SelfSelectionPicker { Choice = "B" };
			var explicitItem = new PickerSelectionContext(null, "B");
			var ancestor = bindAncestor || bindAncestorContext
				? new ContentView { Content = picker, StyleId = "B", BindingContext = explicitItem }
				: null;
			if (bindItems)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			else if (!bindSelf && itemMode == BindingMode.TwoWay)
				picker.ItemsSource = items;
			picker.SetBinding(Picker.SelectedItemProperty, bindSelf
				? new Binding(nameof(SelfSelectionPicker.Choice), itemMode, source: RelativeBindingSource.Self)
				: bindAncestor
					? new Binding(nameof(Element.StyleId), itemMode,
						source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(ContentView)))
					: bindAncestorContext
						? new TypedBinding<PickerSelectionContext, string>(model => (model.SelectedItem, true),
							(model, item) => model.SelectedItem = item, null)
						{
							Mode = itemMode,
							Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
								typeof(PickerSelectionContext))
						}
						: new Binding(nameof(PickerSelectionContext.SelectedItem), itemMode, source: explicitItem));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), indexMode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (!bindItems && (bindSelf || itemMode != BindingMode.TwoWay))
				picker.ItemsSource = items;
			var previous = new PickerSelectionContext(items, selectedIndex: 1) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var previousIndexWrites = previous.IndexWrites;
			var explicitItemWrites = explicitItem.ItemWrites;
			var observed = ObserveRemovalDuringContextChange(picker, items);
			if (!bindItems && leaveExtraItem && !bindAncestor)
			{
				var handler = AttachPickerReloadHandler(picker);
				var nativeItems = picker.Items.ToArray();
				handler.When(h => h.UpdateValue(nameof(IPicker.Items))).Do(_ => nativeItems = picker.Items.ToArray());
				handler.When(h => h.UpdateValue(nameof(IPicker.SelectedIndex))).Do(_ => Assert.Equal(items, nativeItems));
				items.CollectionChanged += (_, _) => Assert.Equal(items, nativeItems);
			}
			var next = new PickerSelectionContext(items, selectedIndex: 1) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal((0, "B"), Assert.Single(observed));
			Assert.Equal((0, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(indexMode == BindingMode.TwoWay ? 0 : 1, next.SelectedIndex);
			Assert.Equal(1, previous.SelectedIndex);
			Assert.Equal("B", bindSelf ? picker.Choice : explicitItem.SelectedItem);
			if (bindAncestor)
				Assert.Equal("B", ancestor.StyleId);
			Assert.Equal(previousIndexWrites, previous.IndexWrites);
			Assert.Equal(explicitItemWrites, explicitItem.ItemWrites);
			Assert.Equal(indexMode == BindingMode.TwoWay ? 1 : 0, next.IndexWrites);
			GC.KeepAlive(ancestor);
		}

		[Fact]
		public void ManualIndexDuringRebindingWritesToAlreadyAttachedOutputOnlyItemBinding()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWayToSource);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var previous = new PickerSelectionContext(new[] { "A" }) { Caption = "First" };
			picker.BindingContext = previous;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.SelectedIndex = 0;
			};

			var next = new PickerSelectionContext(new[] { "B" }) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal("B", next.SelectedItem);
			Assert.Null(previous.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void IndexWriteDuringRebindingDoesNotWriteToOutgoingIndexSource(bool fromHandler)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			var previous = new PickerSelectionContext(new[] { "A", "B", "C" }, selectedIndex: 2) { Caption = "First" };
			picker.BindingContext = previous;
			var writes = previous.IndexWrites;
			if (fromHandler)
			{
				var handler = AttachPickerReloadHandler(picker, mapItemsSource: false, echoIndexOnReload: false);
				handler.When(h => h.UpdateValue(nameof(Picker.Title))).Do(_ => ((IPicker)picker).SelectedIndex = 0);
			}
			else
			{
				picker.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == nameof(Picker.Title))
						picker.SelectedIndex = 0;
				};
			}
			var next = new PickerSelectionContext(new[] { "D", "E" }, selectedIndex: 1) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal(2, previous.SelectedIndex);
			Assert.Equal(writes, previous.IndexWrites);
			Assert.Equal((1, (object)"E"), (picker.SelectedIndex, picker.SelectedItem));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		public void HandlerIndexWriteDuringSelectionMappingUpdatesIncomingIndexSource(bool replaceItems, bool bindItem = false)
		{
			var picker = new Picker();
			if (replaceItems)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			else
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
				picker.Items.Add("C");
			}
			if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex),
				bindItem ? BindingMode.OneWay : BindingMode.TwoWay);
			if (replaceItems)
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var previous = new PickerSelectionContext(new[] { "A", "B", "C" }, bindItem ? "C" : null, selectedIndex: 2) { Caption = "First" };
			picker.BindingContext = previous;
			var writes = previous.IndexWrites;
			var handler = AttachPickerReloadHandler(picker, mapItemsSource: false, echoIndexOnReload: false);
			handler.When(h => h.UpdateValue(replaceItems ? nameof(Picker.Title) : nameof(IPicker.SelectedIndex))).Do(_ =>
			{
				if (picker.SelectedIndex == 1)
					((IPicker)picker).SelectedIndex = 0;
			});
			var next = new PickerSelectionContext(new[] { "D", "E" }, bindItem ? "D" : null, selectedIndex: 1) { Caption = "Second" };

			picker.BindingContext = next;

			Assert.Equal(writes, previous.IndexWrites);
			Assert.Equal(bindItem ? 1 : 0, next.SelectedIndex);
			Assert.Equal((0, (object)(replaceItems ? "D" : "A")), (picker.SelectedIndex, picker.SelectedItem));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ManualIndexInIncomingIndexCallbackUpdatesIncomingSource(bool typed)
		{
			var items = new[] { "A", "B", "C" };
			var previous = new PickerSelectionContext(items, selectedIndex: 0);
			var next = new PickerSelectionContext(items, selectedIndex: 1);
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedIndexProperty, typed
				? new TypedBinding<PickerSelectionContext, int>(model => (model.SelectedIndex, true),
					(model, index) => model.SelectedIndex = index, null) { Mode = BindingMode.TwoWay }
				: new Binding(nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay));
			picker.BindingContext = previous;
			picker.SelectedIndexChanged += (_, _) =>
			{
				if (picker.SelectedIndex == 1)
					picker.SelectedIndex = 2;
			};

			picker.BindingContext = next;

			Assert.Equal((2, (object)"C"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(2, next.SelectedIndex);
			Assert.Equal(0, previous.SelectedIndex);
		}

		[Theory]
		[InlineData(0, 2, 2)]
		[InlineData(-1, 2, -1)]
		[InlineData(0, 1, 0)]
		[InlineData(-1, 1, -1)]
		public void ExplicitIndexSetDuringRebindingSupersedesBoundIndex(int manualIndex, int requestedIndex, int expectedSourceIndex)
		{
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.BindingContext = new PickerSelectionContext(new[] { "A", "X" }, selectedIndex: 0) { Caption = "First" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.SelectedIndex = manualIndex;
			};

			var next = new PickerSelectionContext(new[] { "B", "C", "D" }, selectedIndex: requestedIndex) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal(manualIndex, picker.SelectedIndex);
			Assert.Equal(manualIndex == 0 ? "B" : null, picker.SelectedItem);
			Assert.Equal(expectedSourceIndex, next.SelectedIndex);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TypedAncestorTitleRetainsBindingContextChangedOrder(bool useMultiBinding)
		{
			var picker = new Picker();
			var parent = new ContentView
			{
				BindingContext = new PickerSelectionContext(null) { Caption = "First" },
				Content = picker
			};
			string titleAtContextChange = null;
			picker.BindingContextChanged += (_, _) => titleAtContextChange = picker.Title;
			BindingBase titleBinding = new TypedBinding<PickerSelectionContext, string>(
				model => (model.Caption, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			};
			if (useMultiBinding)
				titleBinding = new MultiBinding { Bindings = new[] { titleBinding }, Converter = new PickerItemConverter() };
			picker.SetBinding(Picker.TitleProperty, titleBinding);
			Assert.Equal("First", picker.Title);

			parent.BindingContext = new PickerSelectionContext(null) { Caption = "Second" };

			Assert.Equal("First", titleAtContextChange);
			Assert.Equal("Second", picker.Title);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		public void AutomaticItemClearDoesNotCancelManualPendingIndexDuringRebinding(bool bindItem, bool clearItemAfterIndex = false)
		{
			var picker = CreatePickerWithSelectionBindings(bindItem ? Picker.SelectedItemProperty : Picker.SelectedIndexProperty,
				bindSelectionFirst: false);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = new PickerSelectionContext(new[] { "A" }, selectedItem: "A", selectedIndex: 0) { Caption = "First" };
			Assert.Equal("A", picker.SelectedItem);
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					picker.SelectedIndex = 3;
					if (clearItemAfterIndex)
					{
						picker.SelectedItem = "Missing";
						picker.SelectedItem = null;
					}
				}
			};
			var items = new ObservableCollection<string>();

			picker.BindingContext = new PickerSelectionContext(items, selectedIndex: 2) { Caption = "Second" };

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			foreach (var item in new[] { "B", "C", "D" })
				items.Add(item);
			Assert.Equal(-1, picker.SelectedIndex);
			items.Add("E");
			Assert.Equal(clearItemAfterIndex ? -1 : 3, picker.SelectedIndex);
			Assert.Equal(clearItemAfterIndex ? null : "E", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, BindingMode.TwoWay)]
		[InlineData(false, BindingMode.Default)]
		[InlineData(false, BindingMode.TwoWay, true)]
		[InlineData(false, BindingMode.Default, true)]
		[InlineData(false, BindingMode.TwoWay, false, true)]
		[InlineData(false, BindingMode.TwoWay, false, false, true)]
		[InlineData(false, BindingMode.TwoWay, false, false, false, true)]
		[InlineData(false, BindingMode.TwoWay, false, true, false, false, true)]
		[InlineData(false, BindingMode.TwoWay, false, false, false, false, false, true)]
		public void TypedAncestorInputIndexRetainsBindingContextChangedOrder(bool bindOutputOnlyItem, BindingMode mode = BindingMode.OneWay,
			bool assignedItemsSource = false, bool bindExplicitItems = false, bool bindSelfItems = false, bool bindAncestorItems = false,
			bool useItemsMultiBinding = false, bool bindTemplatedItems = false)
		{
			var picker = bindSelfItems
				? new SelfSelectionPicker { Options = new ObservableCollection<string> { "A", "B" } }
				: assignedItemsSource
				? new Picker { ItemsSource = new[] { "A", "B" } }
				: new Picker();
			if (bindSelfItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options), BindingMode.OneWay,
					source: RelativeBindingSource.Self));
			else if (bindExplicitItems)
			{
				var itemsBinding = new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay,
					source: new PickerSelectionContext(new[] { "A", "B" }));
				picker.SetBinding(Picker.ItemsSourceProperty, useItemsMultiBinding
					? new MultiBinding { Bindings = [itemsBinding], Mode = BindingMode.OneWay, Converter = new PickerItemConverter() }
					: itemsBinding);
			}
			else if (!assignedItemsSource && !bindAncestorItems && !bindTemplatedItems)
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			var parent = new PickerOptionsHost
			{
				BindingContext = new PickerSelectionContext(null, selectedIndex: 0),
			};
			if (bindTemplatedItems)
			{
				parent.ControlTemplate = new ControlTemplate(() => picker);
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: RelativeBindingSource.TemplatedParent));
			}
			else
				parent.Content = picker;
			if (bindAncestorItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			var observed = new List<(object Context, int Index, object Item)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.BindingContext, picker.SelectedIndex, picker.SelectedItem));
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<PickerSelectionContext, int>(
				model => (model.SelectedIndex, true), (model, index) => model.SelectedIndex = index, null)
			{
				Mode = mode,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			if (bindOutputOnlyItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWayToSource);
			Assert.Equal(0, picker.SelectedIndex);

			var next = new PickerSelectionContext(null, selectedIndex: 1);
			parent.BindingContext = next;

			Assert.Equal((next, 0, (object)"A"), Assert.Single(observed));
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(false, false, true, true)]
		[InlineData(false, false, false, false, true)]
		[InlineData(false, true, false, false, false, true)]
		public void LateRemovalDoesNotWriteToOutgoingTypedAncestorIndex(bool assignedItemsSource, bool bindExplicitItems = false,
			bool bindSelfItems = false, bool replaceSelfItems = false, bool bindAncestorItems = false, bool bindExplicitItem = false)
		{
			var previous = new PickerSelectionContext(null, selectedIndex: 1) { Caption = "First" };
			var next = new PickerSelectionContext(null, selectedIndex: 0) { Caption = "Second" };
			var parent = new PickerOptionsHost { BindingContext = previous };
			var items = parent.Items;
			var selfPicker = bindSelfItems ? new SelfSelectionPicker { Options = items } : null;
			var picker = selfPicker ?? new Picker();
			if (bindSelfItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options), BindingMode.OneWay,
					source: RelativeBindingSource.Self));
			else if (bindExplicitItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay,
					source: new PickerSelectionContext(items)));
			else if (assignedItemsSource)
				picker.ItemsSource = items;
			else if (!bindAncestorItems)
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			parent.Content = picker;
			if (bindAncestorItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			var itemOwner = bindExplicitItem ? new PickerSelectionContext(null, "B") : null;
			var observed = new List<(int, object, string)>();
			if (itemOwner is not null)
			{
				picker.SetBinding(Picker.SelectedItemProperty, new Binding(nameof(PickerSelectionContext.SelectedItem),
					BindingMode.TwoWay, source: itemOwner));
				picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem, itemOwner.SelectedItem));
			}
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<PickerSelectionContext, int>(
				model => (model.SelectedIndex, true), (model, index) => model.SelectedIndex = index, null)
			{
				Mode = BindingMode.TwoWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var previousWrites = previous.IndexWrites;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName != nameof(Picker.Title))
					return;

				if (replaceSelfItems)
					selfPicker.ReplaceOptions(new ObservableCollection<string> { "B" });
				else if (assignedItemsSource || bindExplicitItems || bindSelfItems || bindAncestorItems)
					items.RemoveAt(0);
				else
					picker.Items.RemoveAt(0);
			};

			parent.BindingContext = next;

			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(1, previous.SelectedIndex);
			Assert.Equal(previousWrites, previous.IndexWrites);
			if (itemOwner is not null)
			{
				Assert.Equal((0, (object)"B", "B"), Assert.Single(observed));
				Assert.Equal("B", itemOwner.SelectedItem);
			}
		}

		[Theory]
		[InlineData(BindingMode.OneWay, true)]
		[InlineData(BindingMode.TwoWay, true)]
		[InlineData(BindingMode.TwoWay, false)]
		[InlineData(BindingMode.TwoWay, false, "Insert")]
		[InlineData(BindingMode.TwoWay, false, "RemoveSelected")]
		[InlineData(BindingMode.TwoWay, false, "RemoveDuplicate")]
		[InlineData(BindingMode.TwoWay, false, "Replace")]
		public void ChangingInlineItemsWithTwoInputBindingsUpdatesSelectionBeforeCollectionObservers(
			BindingMode itemMode, bool bindIndexFirst, string mutation = "RemoveBefore")
		{
			var picker = new Picker();
			if (bindIndexFirst)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), itemMode);
			if (!bindIndexFirst)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.Items.Add("A");
			picker.Items.Add("B");
			if (mutation == "RemoveDuplicate")
				picker.Items.Add("B");
			if (mutation is not ("RemoveSelected" or "Replace"))
				picker.Items.Add("C");
			var startIndex = mutation == "RemoveDuplicate" ? 2 : 1;
			var previous = new PickerSelectionContext(null, "B", startIndex) { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal(startIndex, picker.SelectedIndex);
			var previousWrites = previous.ItemWrites;

			var observed = new List<(string Notification, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			((INotifyCollectionChanged)picker.Items).CollectionChanged += (_, _) =>
				observed.Add(("Items", picker.SelectedIndex, picker.Items[picker.SelectedIndex]));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName != nameof(Picker.Title))
					return;

				if (mutation == "Insert")
				{
					picker.Items.Insert(0, "X");
					picker.Items.Insert(0, "Y");
				}
				else if (mutation == "Replace")
				{
					picker.Items[0] = "B";
					picker.Items[1] = "A";
				}
				else
					picker.Items.RemoveAt(mutation is "RemoveSelected" or "RemoveDuplicate" ? startIndex : 0);
			};

			var next = new PickerSelectionContext(null, "B", startIndex) { Caption = "Second" };
			picker.BindingContext = next;

			(string, int, object)[] expected = mutation switch
			{
				"Insert" => [("Index", 2, "B"), ("Items", 2, "B"), ("Index", 3, "B"), ("Items", 3, "B")],
				"RemoveDuplicate" => [("Index", 1, "B"), ("Items", 1, "B")],
				"RemoveSelected" => [("Index", 0, "A"), ("Items", 0, "A")],
				"Replace" => [("Index", 0, "B"), ("Items", 0, "B"), ("Items", 0, "B")],
				_ => [("Index", 0, "B"), ("Items", 0, "B")]
			};
			Assert.Equal(expected, observed);
			var (_, expectedIndex, expectedItem) = expected[^1];
			Assert.Equal(expectedIndex, picker.SelectedIndex);
			Assert.Equal(expectedItem, picker.SelectedItem);
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal(startIndex, next.SelectedIndex);
			Assert.Equal(0, next.IndexWrites);
			Assert.Equal(expectedItem, next.SelectedItem);
			Assert.Equal(mutation == "RemoveSelected" ? 1 : 0, next.ItemWrites);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void SharedImplicitItemsReconcileBeforeOneWaySelectionBindingsReattach(bool bindItem)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker();
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			var previous = new PickerSelectionContext(items, "B", 1) { Caption = "First" };
			picker.BindingContext = previous;

			var previousWrites = previous.ItemWrites;
			var observed = new List<(string Notification, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			items.CollectionChanged += (_, _) =>
				observed.Add(("Items", picker.SelectedIndex, picker.Items[picker.SelectedIndex]));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};

			picker.BindingContext = new PickerSelectionContext(items, "B", 1) { Caption = "Second" };

			Assert.Equal(new[] { ("Index", 0, (object)"B"), ("Items", 0, (object)"B") }, observed);
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal(previousWrites, previous.ItemWrites);
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(true, false)]
		[InlineData(true, true, true)]
		[InlineData(true, false, true)]
		[InlineData(false, false, false, BindingMode.TwoWay)]
		[InlineData(false, true, false, BindingMode.TwoWay)]
		[InlineData(false, true, false, BindingMode.TwoWay, true)]
		[InlineData(true, false, false, BindingMode.TwoWay)]
		[InlineData(true, true, false, BindingMode.TwoWay)]
		[InlineData(true, false, true, BindingMode.TwoWay)]
		[InlineData(true, true, true, BindingMode.TwoWay)]
		[InlineData(true, false, false, BindingMode.TwoWay, false, BindingMode.OneWay)]
		[InlineData(true, true, false, BindingMode.TwoWay, false, BindingMode.OneWay)]
		[InlineData(true, true, false, BindingMode.OneWay, false, BindingMode.TwoWay, true)]
		public void AssignedOrBoundItemsRemovalAfterMixedBindingsReattachPreservesIncomingItem(
			bool bindItems, bool thirdItem, bool explicitSource = false, BindingMode indexMode = BindingMode.OneWay,
			bool keepIndexBindingFallback = false, BindingMode itemMode = BindingMode.TwoWay, bool changeDisplayBinding = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			if (thirdItem)
				items.Add("C");
			var picker = new Picker();
			if (bindItems && !explicitSource)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), itemMode);
			if (keepIndexBindingFallback)
				picker.SetBinding(Picker.SelectedIndexProperty, new Binding(nameof(PickerSelectionContext.SelectedIndex), indexMode),
					SetterSpecificity.FromBinding);
			else
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), indexMode);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (explicitSource)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding("Items", BindingMode.OneWay, source: new { Items = items }));
			if (!bindItems)
				picker.ItemsSource = items;
			var previous = new PickerSelectionContext(items, "B", 1) { Caption = "First" };
			picker.BindingContext = previous;
			var previousWrites = previous.ItemWrites;
			var previousIndexWrites = previous.IndexWrites;

			var observed = new List<(string Notification, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			items.CollectionChanged += (_, _) =>
				observed.Add(("Items", picker.SelectedIndex, picker.Items[picker.SelectedIndex]));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					if (changeDisplayBinding)
						picker.ItemDisplayBinding = new Binding(".");
					items.RemoveAt(0);
				}
			};

			var next = new PickerSelectionContext(items, "B", 1) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal(new[] { ("Index", 0, (object)"B"), ("Items", 0, (object)"B") }, observed);
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal(indexMode == BindingMode.TwoWay ? 0 : 1, next.SelectedIndex);
			Assert.Equal(indexMode == BindingMode.TwoWay ? 1 : 0, next.IndexWrites);
			Assert.Equal(previousIndexWrites, previous.IndexWrites);
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal(0, next.ItemWrites);
			if (keepIndexBindingFallback)
			{
				picker.SelectedIndex = 0;
				picker.ClearValue(Picker.SelectedIndexProperty);

				Assert.Equal(0, picker.SelectedIndex);
				Assert.Equal("B", picker.SelectedItem);
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void DisplayBindingChangePreservesIncomingItemAndIndex(bool changeSelection, bool removeItem)
		{
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var previous = new PickerSelectionContext(items, "C", 2) { Caption = "First" };
			var next = new PickerSelectionContext(items, changeSelection ? "B" : "C", changeSelection ? 1 : 2) { Caption = "Second" };
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = previous;
			Assert.Equal((2, (object)"C"), (picker.SelectedIndex, picker.SelectedItem));
			var observed = new List<(int Index, object Item)>();
			items.CollectionChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.Items[picker.SelectedIndex]));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					picker.ItemDisplayBinding = new Binding(".");
					if (removeItem)
						items.RemoveAt(0);
				}
			};

			picker.BindingContext = next;

			var expected = changeSelection ? (removeItem ? 0 : 1, (object)"B") : (2, (object)"C");
			if (removeItem)
				Assert.Equal(expected, Assert.Single(observed));
			Assert.Equal(expected, (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(expected, (next.SelectedIndex, (object)next.SelectedItem));
			Assert.Equal((2, "C"), (previous.SelectedIndex, previous.SelectedItem));
			Assert.Equal(0, next.ChangedItemWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearDuringMixedRebindingCancelsDeferredIndex(bool assignedItemsSource)
		{
			var assigned = new ObservableCollection<string> { "A", "B", "C" };
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			if (assignedItemsSource)
				picker.ItemsSource = assigned;
			else
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
				picker.Items.Add("C");
			}
			picker.BindingContext = new PickerSelectionContext(null, "B", 1) { Caption = "First" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					if (assignedItemsSource)
						assigned.Clear();
					else
						picker.Items.Clear();
				}
			};

			var next = new PickerSelectionContext(null, "B", 1) { Caption = "Second" };
			picker.BindingContext = next;
			Assert.Equal(-1, picker.SelectedIndex);
			if (assignedItemsSource)
			{
				assigned.Add("X");
				assigned.Add("Y");
			}
			else
			{
				picker.Items.Add("X");
				picker.Items.Add("Y");
			}

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.Null(next.SelectedItem);
		}

		[Fact]
		public void InlineMutationKeepsPreMutationBoundIndexFallback()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.Items.Add("A");
			picker.Items.Add("B");
			picker.BindingContext = new PickerSelectionContext(null, "B", 1) { Caption = "First" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.Items.RemoveAt(0);
			};

			picker.BindingContext = new PickerSelectionContext(null, "B", 1) { Caption = "Second" };
			picker.Items.Add("C");
			picker.SelectedIndex = 0;
			picker.ClearValue(Picker.SelectedIndexProperty);

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("C", picker.SelectedItem);
		}

		[Fact]
		public void ManualItemDuringRebindingKeepsDeferredBoundIndexFallback()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.Items.Add("A");
			picker.Items.Add("B");
			picker.Items.Add("C");
			picker.BindingContext = new PickerSelectionContext(null, "A", 0) { Caption = "First" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.SelectedItem = "B";
			};

			picker.BindingContext = new PickerSelectionContext(null, "A", 2) { Caption = "Second" };

			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			picker.SelectedIndex = 0;
			picker.ClearValue(Picker.SelectedIndexProperty);
			Assert.Equal((2, (object)"C"), (picker.SelectedIndex, picker.SelectedItem));
		}

		[Fact]
		public void InlineInsertionDoesNotDiscardDifferingDeferredIndex()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			foreach (var item in new[] { "A", "B", "C", "D" })
				picker.Items.Add(item);
			var previous = new PickerSelectionContext(null, "B", 1) { Caption = "First" };
			picker.BindingContext = previous;
			var previousWrites = previous.ItemWrites;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.Items.Insert(0, "X");
			};

			var next = new PickerSelectionContext(null, "B", 3) { Caption = "Second" };
			picker.BindingContext = next;

			Assert.Equal(3, picker.SelectedIndex);
			Assert.Equal("C", picker.SelectedItem);
			Assert.Equal(previousWrites, previous.ItemWrites);
		}

		[Fact]
		public void RemovingBoundItemsWithTwoInputBindingsUpdatesSelectionBeforeCollectionObservers()
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.BindingContext = new PickerSelectionContext(items, "B", 1) { Caption = "First" };

			var observed = new List<(string Notification, int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => observed.Add(("Index", picker.SelectedIndex, picker.SelectedItem));
			items.CollectionChanged += (_, _) => observed.Add(("Items", picker.SelectedIndex, picker.SelectedItem));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					items.RemoveAt(0);
			};

			picker.BindingContext = new PickerSelectionContext(items, "B", 1) { Caption = "Second" };

			Assert.Equal(new[] { ("Index", 0, (object)"B"), ("Items", 0, (object)"B") }, observed);
			Assert.Equal("B", picker.Items[picker.SelectedIndex]);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		[InlineData(false, true, true)]
		[InlineData(false, false, true, true)]
		public void TypedAncestorInputItemRetainsBindingContextChangedOrder(bool bindExplicitItems, bool bindSelfItems = false,
			bool bindIndex = false, bool bindAncestorItems = false)
		{
			var picker = new SelfSelectionPicker { Options = new ObservableCollection<string> { "A", "B" } };
			var parent = new PickerOptionsHost
			{
				BindingContext = new PickerSelectionContext(null, "A", 0),
				Content = picker
			};
			if (bindSelfItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options), BindingMode.OneWay,
					source: RelativeBindingSource.Self));
			else if (bindExplicitItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay,
					source: new PickerSelectionContext(new[] { "A", "B" })));
			else if (bindAncestorItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			else
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			var observed = new List<(int Index, object Item)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.SetBinding(Picker.SelectedItemProperty, new TypedBinding<PickerSelectionContext, string>(
				model => (model.SelectedItem, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<PickerSelectionContext, int>(
					model => (model.SelectedIndex, true), null, null)
				{
					Mode = BindingMode.OneWay,
					Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
				});
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));

			parent.BindingContext = new PickerSelectionContext(null, "B", 1);

			Assert.Equal(new[] { (0, (object)"A"), (1, (object)"B") }, observed);
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(true, true, "D")]
		[InlineData(false, false, "B", true)]
		[InlineData(false, true, "B", true)]
		[InlineData(false, false, "B", true, true)]
		[InlineData(false, false, "B", false, false, true)]
		public void TypedAncestorTwoWayItemRetainsNotificationOrderWithStableImplicitItems(bool replaceItems,
			bool bindItemsLast = false, string nextChoice = "B", bool replaceWithEquivalentItems = false, bool editItems = false,
			bool composite = false)
		{
			string[] items = ["A", "B"];
			var previous = new PickerSelectionContext(items, "A");
			var equivalentItems = new ObservableCollection<string> { "A", "B" };
			var next = new PickerSelectionContext(replaceItems ? new[] { nextChoice, "C" } :
				replaceWithEquivalentItems ? equivalentItems : items, nextChoice) { Caption = "Next" };
			var picker = new Picker();
			var parent = new ContentView { BindingContext = previous, Content = picker };
			if (!bindItemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			if (editItems)
			{
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
				picker.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == nameof(Picker.Title))
						equivalentItems.RemoveAt(0);
				};
			}
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			TypedBinding<PickerSelectionContext, string> BindItem() => new(
				model => (model.SelectedItem, true), (model, item) => model.SelectedItem = item, null)
			{
				Mode = BindingMode.TwoWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			};
			picker.SetBinding(Picker.SelectedItemProperty, composite
				? new MultiBinding { Bindings = [BindItem(), BindItem()], Converter = new PickerItemConverter(), Mode = BindingMode.TwoWay }
				: BindItem());
			if (bindItemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			var writes = previous.ItemWrites;

			parent.BindingContext = next;

			var incoming = (replaceItems || editItems ? 0 : 1, (object)nextChoice);
			Assert.Equal(new[] { replaceItems || editItems ? incoming : (0, (object)"A"), incoming }, observed);
			Assert.Equal(incoming, (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(writes, previous.ItemWrites);
			Assert.Equal(nextChoice, next.SelectedItem);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(true, false, true)]
		[InlineData(true, false, false, true)]
		[InlineData(false, false, false, true)]
		[InlineData(false, false, true, true)]
		[InlineData(true, false, false, false, true)]
		[InlineData(true, false, false, false, false, true)]
		[InlineData(false, false, false, true, false, false, true)]
		[InlineData(false, false, false, false, true, false, true)]
		[InlineData(true, false, false, false, false, false, false, true)]
		public void WritableTypedAncestorItemPreservesUnboundItemsSelectionNotificationOrder(bool composite, bool editItems,
			bool echoSelection = false, bool assignItemsSource = false, bool bindExplicitItems = false, bool bindSelfItems = false,
			bool mapItems = false, bool bindAncestorItems = false)
		{
			var previous = new PickerSelectionContext(null, "A") { Caption = "Previous" };
			var next = new PickerSelectionContext(null, "B") { Caption = "Next" };
			var picker = bindSelfItems
				? new SelfSelectionPicker { Options = new ObservableCollection<string> { "A", "B" } }
				: new Picker();
			if (bindSelfItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options),
					BindingMode.OneWay, source: RelativeBindingSource.Self));
			else if (bindExplicitItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items),
					BindingMode.OneWay, source: new PickerSelectionContext(["A", "B"])));
			else if (assignItemsSource)
				picker.ItemsSource = new[] { "A", "B" };
			else if (!bindAncestorItems)
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			var parent = new PickerOptionsHost { Content = picker, BindingContext = previous };
			if (bindAncestorItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			var owner = composite && echoSelection
				? new ContentView { Content = parent, BindingContext = new PickerSelectionContext(null, "A") }
				: null;
			if (!composite)
			{
				var mapper = new PropertyMapper<IPicker, IViewHandler>();
				if (mapItems)
					mapper.AppendToMapping(nameof(IPicker.Items), static (_, _) => { });
				if (editItems || echoSelection)
					mapper.AppendToMapping(nameof(Picker.Title), (_, view) =>
					{
						if (view.Title != "Next")
							return;
						if (echoSelection)
							view.SelectedIndex = -1;
						if (editItems)
							((Picker)view).Items.RemoveAt(0);
					});
				new IndependentPickerHandler(mapper).SetVirtualView(picker);
			}

			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			TypedBinding<PickerSelectionContext, string> BindItem(int ancestorLevel = 1) => new(
				model => (model.SelectedItem, true), (model, item) => model.SelectedItem = item, null)
			{
				Mode = BindingMode.TwoWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
					typeof(PickerSelectionContext), ancestorLevel)
			};
			picker.SetBinding(Picker.SelectedItemProperty, composite
				? new MultiBinding
				{
					Bindings = [BindItem(owner is null ? 1 : 2), BindItem()],
					Converter = new PickerItemConverter(sourceIndex: owner is null ? 0 : 1, skipOtherSources: owner is not null),
					Mode = BindingMode.TwoWay
				}
				: BindItem());
			if (editItems || echoSelection)
			{
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
				if (composite)
					picker.PropertyChanged += (_, args) =>
					{
						if (args.PropertyName != nameof(Picker.Title))
							return;
						if (echoSelection)
							picker.SelectedIndex = -1;
						if (editItems)
							picker.Items.RemoveAt(0);
					};
			}

			var outgoingWrites = previous.ItemWrites;
			parent.BindingContext = next;

			var incoming = (editItems ? 0 : 1, (object)"B");
			Assert.Equal(editItems ? incoming : echoSelection ? (-1, null) : (0, (object)"A"), Assert.Single(observed));
			Assert.Equal(incoming, (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(outgoingWrites, previous.ItemWrites);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal(0, next.ChangedItemWrites);
			GC.KeepAlive(owner);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void WritableTypedAncestorItemWithImplicitAuxiliaryPreservesObserverOrder(bool changeCaption)
		{
			var previous = new PickerSelectionContext(null, "A") { Caption = "A" };
			var next = new PickerSelectionContext(null, "B") { Caption = changeCaption ? "C" : "A" };
			var picker = new Picker { Items = { "A", "B", "C" } };
			var parent = new ContentView { Content = picker, BindingContext = previous };
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Bindings =
				[
					new TypedBinding<PickerSelectionContext, string>(model => (model.SelectedItem, true),
						(model, item) => model.SelectedItem = item, null)
					{
						Mode = BindingMode.TwoWay,
						Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
					},
					new Binding(nameof(PickerSelectionContext.Caption), BindingMode.OneWay)
				],
				Mode = BindingMode.TwoWay,
				Converter = new PickerItemConverter(sourceIndex: changeCaption ? 1 : 0, skipOtherSources: true)
			});
			var previousWrites = previous.ItemWrites;

			parent.BindingContext = next;

			Assert.Equal(changeCaption ? (2, (object)"C") : (0, (object)"A"), Assert.Single(observed));
			Assert.Equal(changeCaption ? (2, (object)"C") : (1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal(0, next.ChangedItemWrites);
		}

		[Theory]
		[InlineData(BindingMode.TwoWay)]
		[InlineData(BindingMode.Default)]
		[InlineData(BindingMode.Default, true)]
		[InlineData(BindingMode.TwoWay, false, true)]
		[InlineData(BindingMode.TwoWay, false, false, true)]
		public void WritableTypedAncestorItemWithIndependentWritableAuxiliaryPreservesObserverOrder(
			BindingMode auxiliaryMode, bool useSelf = false, bool useAncestorElement = false, bool useTemplatedParent = false)
		{
			var previous = new PickerSelectionContext(null, "A");
			var next = new PickerSelectionContext(null, "B");
			var auxiliary = new PickerSelectionContext(null, "Auxiliary");
			var picker = new Picker { Items = { "A", "B" }, Title = "Auxiliary" };
			var parent = new ContentView { BindingContext = previous, AutomationId = "Auxiliary" };
			if (useTemplatedParent)
				parent.ControlTemplate = new ControlTemplate(() => picker);
			else
				parent.Content = picker;
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Bindings =
				[
					new TypedBinding<PickerSelectionContext, string>(model => (model.SelectedItem, true),
						(model, item) => model.SelectedItem = item, null)
					{
						Mode = BindingMode.TwoWay,
						Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
					},
					useSelf ? new Binding(nameof(Picker.Title), auxiliaryMode, source: RelativeBindingSource.Self)
						: useTemplatedParent ? new Binding(nameof(Element.AutomationId), auxiliaryMode, source: RelativeBindingSource.TemplatedParent)
						: useAncestorElement ? new Binding(nameof(Element.AutomationId), auxiliaryMode,
							source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(ContentView)))
						: new Binding(nameof(PickerSelectionContext.SelectedItem), auxiliaryMode, source: auxiliary)
				],
				Mode = BindingMode.TwoWay,
				Converter = new PickerItemConverter(skipOtherSources: true)
			});
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			var previousWrites = previous.ItemWrites;
			var auxiliaryWrites = auxiliary.ItemWrites;

			parent.BindingContext = next;

			Assert.Equal((0, (object)"A"), Assert.Single(observed));
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal(0, next.ChangedItemWrites);
			Assert.Equal(auxiliaryWrites, auxiliary.ItemWrites);
			Assert.Equal("Auxiliary", picker.Title);
			Assert.Equal("Auxiliary", parent.AutomationId);
		}

		[Theory]
		[InlineData(SelectionItemSource.Explicit)]
		[InlineData(SelectionItemSource.Self)]
		[InlineData(SelectionItemSource.Ancestor)]
		[InlineData(SelectionItemSource.TemplatedParent)]
		public void AncestorItemRefreshesAfterContextInitializerWithIndependentOutputAuxiliary(SelectionItemSource source)
		{
			var previous = new PickerSelectionContext(null, "A");
			var next = new PickerSelectionContext(null, "B");
			var auxiliary = new PickerSelectionContext(null, "Auxiliary");
			var picker = new Picker { Items = { "A", "B", "C" } };
			var parent = new ContentView { BindingContext = previous, AutomationId = "Auxiliary" };
			if (source == SelectionItemSource.TemplatedParent)
				parent.ControlTemplate = new ControlTemplate(() => picker);
			else
				parent.Content = picker;
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) =>
			{
				observed.Add((picker.SelectedIndex, picker.SelectedItem));
				next.SelectedItem = "C";
			};
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Bindings =
				[
					new TypedBinding<PickerSelectionContext, string>(model => (model.SelectedItem, true),
						(model, item) => model.SelectedItem = item, null)
					{
						Mode = BindingMode.TwoWay,
						Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
					},
					source switch
					{
						SelectionItemSource.Self => new Binding(nameof(Picker.Title), BindingMode.OneWayToSource, source: RelativeBindingSource.Self),
						SelectionItemSource.Ancestor => new Binding(nameof(Element.AutomationId), BindingMode.OneWayToSource,
							source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(ContentView))),
						SelectionItemSource.TemplatedParent => new Binding(nameof(Element.AutomationId), BindingMode.OneWayToSource,
							source: RelativeBindingSource.TemplatedParent),
						_ => new Binding(nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWayToSource, source: auxiliary)
					}
				],
				Mode = BindingMode.TwoWay,
				Converter = new PickerItemConverter(skipOtherSources: true)
			});
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			var auxiliaryWrites = auxiliary.ItemWrites;

			parent.BindingContext = next;

			Assert.Equal((0, (object)"A"), Assert.Single(observed));
			Assert.Equal((2, (object)"C"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(1, next.ChangedItemWrites);
			Assert.Equal(auxiliaryWrites, auxiliary.ItemWrites);
			Assert.Equal("Auxiliary", parent.AutomationId);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void AncestorMultiBindingRestoresEqualIncomingSelectionOnlyAfterSuppressedWrite(bool stableAncestor)
		{
			var previous = new PickerSelectionContext(null, "B") { Caption = "Previous" };
			var next = new PickerSelectionContext(null, "B") { Caption = "Next" };
			var picker = new Picker { Items = { "A", "B", "C" } };
			var parent = new ContentView { Content = picker, BindingContext = stableAncestor ? previous.Caption : previous };
			var outer = stableAncestor ? new ContentView { Content = parent, BindingContext = previous } : null;
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Mode = BindingMode.TwoWay,
				Converter = new PickerItemConverter(),
				Bindings =
				[
					new TypedBinding<PickerSelectionContext, string>(model => (model.SelectedItem, true),
						(model, item) => model.SelectedItem = item, null)
					{
						Mode = BindingMode.TwoWay,
						Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
					}
				]
			});
			picker.SetBinding(Picker.TitleProperty, stableAncestor ? "." : nameof(PickerSelectionContext.Caption));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.SelectedIndex = 2;
			};
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var outgoingWrites = previous.ItemWrites;

			parent.BindingContext = stableAncestor ? next.Caption : next;

			Assert.Equal((2, (object)"C"), Assert.Single(observed));
			Assert.Equal(stableAncestor ? (2, (object)"C") : (1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(outgoingWrites + (stableAncestor ? 1 : 0), previous.ItemWrites);
			Assert.Equal(stableAncestor ? "C" : "B", previous.SelectedItem);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal(0, next.ItemWrites);
			Assert.Equal(0, next.ChangedItemWrites);
			GC.KeepAlive(outer);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		[InlineData(false, false, false, true)]
		[InlineData(false, false, false, false, true)]
		[InlineData(true, false, false, false, true)]
		[InlineData(false, false, false, false, false, BindingMode.OneTime)]
		[InlineData(false, false, false, false, false, BindingMode.OneWay, true)]
		[InlineData(false, false, false, false, true, BindingMode.OneWay, false, true)]
		[InlineData(false, false, false, false, false, BindingMode.OneWay, false, false, true)]
		[InlineData(false, false, false, false, false, BindingMode.OneWay, false, false, true, false, false, false, true)]
		[InlineData(true, false, false, false, false, BindingMode.OneWay, false, false, true, false, false, false, true)]
		[InlineData(false, false, false, false, false, BindingMode.OneWay, false, false, false, true)]
		[InlineData(false, false, false, false, false, BindingMode.OneWay, false, false, false, false, true)]
		[InlineData(true, false, false, false, false, BindingMode.OneWay, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, BindingMode.OneWay, false, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, BindingMode.OneWay, false, false, true, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, BindingMode.OneWay, false, false, true, false, false, false, true, false, BindingMode.TwoWay)]
		public void MixedTypedAncestorSelectionPreservesObserverOrderWithFixedItems(bool indexFirst, bool assignItemsSource,
			bool bindExplicitItems = false, bool bindSelfItems = false, bool bindImplicitItems = false,
			BindingMode indexMode = BindingMode.OneWay, bool bindTemplatedItems = false, bool bindItemsLast = false,
			bool compositeIndex = false, bool bindAncestorItems = false, bool bindCompositeItems = false, bool bindAncestorContextItems = false,
			bool indexAuxiliary = false, bool twoAncestorInputs = false, BindingMode auxiliaryMode = BindingMode.OneWay)
		{
			string[] sharedItems = ["A", "B"];
			var previous = new PickerSelectionContext(sharedItems, "A", selectedIndex: 0);
			var next = new PickerSelectionContext(sharedItems, "B", selectedIndex: 1);
			var offset = new PickerSelectionContext(null, selectedIndex: 0);
			var picker = bindSelfItems
				? new SelfSelectionPicker { Options = new ObservableCollection<string> { "A", "B" } }
				: new Picker();
			if (bindSelfItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options),
					BindingMode.OneWay, source: RelativeBindingSource.Self));
			else if (bindExplicitItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items),
					BindingMode.OneWay, source: new PickerSelectionContext(["A", "B"])));
			else if (bindCompositeItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new MultiBinding
				{
					Bindings = [new Binding(nameof(PickerSelectionContext.Items), source: previous)],
					Mode = BindingMode.OneWay,
					Converter = new PickerItemConverter()
				});
			else if (assignItemsSource)
				picker.ItemsSource = new[] { "A", "B" };
			else if (bindTemplatedItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(ItemsTemplateHost.Options),
					BindingMode.OneWay, source: RelativeBindingSource.TemplatedParent));
			else if (bindAncestorItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items),
					BindingMode.OneWay, source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			else if (bindAncestorContextItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsContext.Items),
					BindingMode.OneWay, source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
						typeof(PickerOptionsContext))));
			else if (!bindImplicitItems)
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			ContentView parent = bindTemplatedItems
				? new ItemsTemplateHost
				{
					Options = new ObservableCollection<string>(sharedItems),
					BindingContext = previous,
					ControlTemplate = new ControlTemplate(() => picker)
				}
				: new PickerOptionsHost { Content = picker, BindingContext = previous };
			var optionsOwner = bindAncestorContextItems
				? new ContentView { BindingContext = new PickerOptionsContext(new ObservableCollection<string>(sharedItems)), Content = parent }
				: null;
			var observed = new List<(int, object)>();
			void BindItems() => picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			if (bindImplicitItems && !bindItemsLast)
				BindItems();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext));
			void BindItem() => picker.SetBinding(Picker.SelectedItemProperty, new TypedBinding<PickerSelectionContext, string>(
				model => (model.SelectedItem, true), (model, item) => model.SelectedItem = item, null)
			{ Mode = BindingMode.TwoWay, Source = source });
			void BindIndex()
			{
				TypedBinding<PickerSelectionContext, int> CreateIndex() => new(
					model => (model.SelectedIndex, true), null, null)
				{ Mode = indexMode, Source = source };
				var index = CreateIndex();
				picker.SetBinding(Picker.SelectedIndexProperty, compositeIndex
					? new MultiBinding
					{
						Bindings = twoAncestorInputs ? [index, CreateIndex()] :
							indexAuxiliary ? [index, new Binding(nameof(PickerSelectionContext.SelectedIndex), auxiliaryMode,
								source: offset)] : [index],
						Mode = indexMode,
						Converter = indexAuxiliary ? new IndexOffsetConverter() : new PickerItemConverter()
					}
					: index);
			}
			if (indexFirst)
			{
				BindIndex();
				BindItem();
			}
			else
			{
				BindItem();
				BindIndex();
			}
			if (bindImplicitItems && bindItemsLast)
				BindItems();
			var outgoingWrites = previous.ItemWrites;
			var offsetWrites = offset.IndexWrites;

			parent.BindingContext = next;

			Assert.Equal((0, (object)"A"), Assert.Single(observed));
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(outgoingWrites, previous.ItemWrites);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal(0, offset.SelectedIndex);
			Assert.Equal(offsetWrites, offset.IndexWrites);
			GC.KeepAlive(optionsOwner);
		}

		sealed class IndexOffsetConverter : IMultiValueConverter
		{
			public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
				(int)values[0] + (int)values[1];

			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
				throw new NotSupportedException();
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		[InlineData(false, true, false, true)]
		[InlineData(false, false, false, false, true)]
		[InlineData(false, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, false, false, false, false, true)]
		[InlineData(true, false, false, false, false, false, false, false, false, true)]
		public void TypedOutputAncestorIndexWritesAfterContextObserversWithFixedItems(bool editInObserver, bool assignItemsSource,
			bool bindExplicitItems = false, bool bindSelfItems = false, bool bindAncestorItems = false, bool bindImplicitItems = false,
			bool bindCompositeItems = false, bool bindTemplatedItems = false, bool bindOuterContextItems = false, bool compositeIndex = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var previous = new PickerSelectionContext(items, selectedIndex: -1);
			var next = new PickerSelectionContext(items, selectedIndex: -1);
			var picker = bindSelfItems ? new SelfSelectionPicker { Options = items } : assignItemsSource || bindAncestorItems || bindImplicitItems || bindCompositeItems || bindTemplatedItems
				? new Picker()
				: new Picker { Items = { "A", "B" } };
			if (bindSelfItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options),
					BindingMode.OneWay, source: RelativeBindingSource.Self));
			else if (bindExplicitItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items),
					BindingMode.OneWay, source: new PickerSelectionContext(items)));
			else if (bindCompositeItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new MultiBinding
				{
					Mode = BindingMode.OneWay,
					Bindings = [new Binding(nameof(PickerSelectionContext.Items), source: previous)],
					Converter = new PickerItemConverter()
				});
			else if (assignItemsSource)
				picker.ItemsSource = items;
			ContentView parent = bindTemplatedItems
				? new ItemsTemplateHost
				{
					Options = items,
					BindingContext = previous,
					ControlTemplate = new ControlTemplate(() => picker)
				}
				: new PickerOptionsHost { Content = picker, BindingContext = previous };
			if (bindTemplatedItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(ItemsTemplateHost.Options),
					BindingMode.OneWay, source: RelativeBindingSource.TemplatedParent));
			if (bindImplicitItems)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			if (bindAncestorItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			ContentView outer = null;
			if (bindOuterContextItems)
			{
				outer = new ContentView { Content = parent, BindingContext = new PickerOptionsContext(items) };
				picker.SetBinding(Picker.ItemsSourceProperty, new TypedBinding<PickerOptionsContext, ObservableCollection<string>>(
					model => (model.Items, true), null, null)
				{
					Mode = BindingMode.OneWay,
					Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerOptionsContext))
				});
			}
			picker.SelectedIndex = 1;
			var observed = new List<int>();
			picker.BindingContextChanged += (_, _) =>
			{
				observed.Add(next.SelectedIndex);
				if (editInObserver)
					(assignItemsSource ? items : picker.Items).RemoveAt(0);
			};
			var outputIndex = new TypedBinding<PickerSelectionContext, int>(
				model => (model.SelectedIndex, true), (model, index) => model.SelectedIndex = index, null)
			{
				Mode = BindingMode.OneWayToSource,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			};
			picker.SetBinding(Picker.SelectedIndexProperty, compositeIndex
				? new MultiBinding { Bindings = [outputIndex], Mode = BindingMode.OneWayToSource, Converter = new PickerItemConverter() }
				: outputIndex);
			if (compositeIndex)
				picker.SelectedIndex = 0;
			picker.SelectedIndex = 1;
			var outgoingWrites = previous.IndexWrites;

			parent.BindingContext = next;

			Assert.Equal(-1, Assert.Single(observed));
			int index = editInObserver ? 0 : 1;
			Assert.Equal((index, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(index, next.SelectedIndex);
			picker.SelectedIndex = -1;
			Assert.Equal(-1, next.SelectedIndex);
			Assert.Equal(outgoingWrites, previous.IndexWrites);
			GC.KeepAlive(outer);
		}

		sealed class PickerOptionsContext(ObservableCollection<string> items)
		{
			public ObservableCollection<string> Items { get; } = items;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		[InlineData(true, false, true)]
		[InlineData(false, false, false, true)]
		public void CompositeOutputAncestorIndexWritesAfterObserverInitializesIncomingIndex(bool nested, bool removeItem = false,
			bool localContext = false, bool distinctAncestor = false)
		{
			var picker = new Picker { Items = { "A", "B" } };
			var previous = new PickerSelectionContext(null, selectedIndex: -1);
			var next = new PickerSelectionContext(null, selectedIndex: -1);
			var otherOwner = new PickerSelectionContext(null, selectedIndex: -1);
			if (localContext)
				picker.BindingContext = previous;
			var parent = new ContentView { Content = picker, BindingContext = localContext ? otherOwner : previous };
			var outer = distinctAncestor ? new ContentView { Content = parent, BindingContext = otherOwner } : null;
			var observed = new List<(int Incoming, int Other)>();
			picker.BindingContextChanged += (_, _) =>
			{
				observed.Add((next.SelectedIndex, otherOwner.SelectedIndex));
				next.SelectedIndex = -1;
				if (removeItem)
					picker.Items.RemoveAt(0);
			};
			TypedBinding<PickerSelectionContext, int> Output(int ancestorLevel = 1) => new(
				model => (model.SelectedIndex, true), (model, index) => model.SelectedIndex = index, null)
			{
				Mode = BindingMode.OneWayToSource,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext),
					ancestorLevel)
			};
			var composite = new MultiBinding
			{
				Bindings = nested ? [Output()] : [Output(), Output(distinctAncestor ? 2 : 1)],
				Mode = BindingMode.OneWayToSource,
				Converter = new PickerItemConverter(skipOtherSources: false)
			};
			picker.SetBinding(Picker.SelectedIndexProperty, nested
				? new MultiBinding { Bindings = [composite], Mode = BindingMode.OneWayToSource, Converter = new PickerItemConverter() }
				: composite);
			picker.SelectedIndex = 1;
			Assert.Equal(1, previous.SelectedIndex);
			Assert.Equal(distinctAncestor ? 1 : -1, otherOwner.SelectedIndex);
			var outgoingWrites = previous.IndexWrites;
			if (distinctAncestor)
				otherOwner.SelectedIndex = -1;

			if (localContext)
				picker.BindingContext = next;
			else
				parent.BindingContext = next;

			Assert.Equal((-1, -1), Assert.Single(observed));
			int expectedIndex = removeItem ? 0 : 1;
			Assert.Equal(expectedIndex, next.SelectedIndex);
			Assert.Equal((expectedIndex, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(outgoingWrites, previous.IndexWrites);
			Assert.Equal(distinctAncestor ? expectedIndex : -1, otherOwner.SelectedIndex);
			GC.KeepAlive(outer);
		}

		[Fact]
		public void DeferredOneWayCompositeIndexRetainsSpecificityAfterNotifyingSourceUpdate()
		{
			var previous = new NotifyingPickerSelectionContext(["A", "B"], "A", selectedIndex: 0);
			var next = new PickerSelectionContext(["C", "D"], "C", selectedIndex: 0);
			var picker = new Picker { BindingContext = previous };
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, new MultiBinding
			{
				Mode = BindingMode.OneWay,
				Bindings = [new Binding(nameof(PickerSelectionContext.SelectedIndex))],
				Converter = new PickerItemConverter()
			});
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			previous.NotifyIndexChange(1);
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var outgoingWrites = previous.ItemWrites;

			picker.BindingContext = next;

			Assert.Equal((0, (object)"C"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal("C", next.SelectedItem);
			Assert.Equal(0, next.ChangedItemWrites);
			Assert.Equal(outgoingWrites, previous.ItemWrites);
		}

		[Theory]
		[InlineData("C", 0)]
		[InlineData("D", 1)]
		public void ConvertedIndexDoesNotWriteAnItemFromTheOutgoingItemsSource(string incomingItem, int changedItemWrites)
		{
			var previous = new PickerSelectionContext(["A", "B"], "B", selectedIndex: 1);
			var next = new PickerSelectionContext(["C", "D"], incomingItem, selectedIndex: 0);
			var picker = new Picker { BindingContext = previous };
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, new MultiBinding
			{
				Mode = BindingMode.TwoWay,
				Bindings = [new Binding(nameof(PickerSelectionContext.SelectedIndex), BindingMode.TwoWay)],
				Converter = new PickerItemConverter()
			});
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			var outgoingWrites = previous.ItemWrites;

			picker.BindingContext = next;

			Assert.Equal((0, (object)"C"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal("C", next.SelectedItem);
			Assert.Equal(1 + changedItemWrites, next.ItemWrites);
			Assert.Equal(changedItemWrites, next.ChangedItemWrites);
			Assert.Equal(outgoingWrites, previous.ItemWrites);
		}

		[Fact]
		public void TypedOutputAncestorIndexRefreshesBeforeContextObserversWhenItemsChangeDuringRebinding()
		{
			var previous = new PickerSelectionContext(null, selectedIndex: -1) { Caption = "First" };
			var next = new PickerSelectionContext(null, selectedIndex: -1) { Caption = "Second" };
			var picker = new Picker { Items = { "A", "B" }, SelectedIndex = 1 };
			var parent = new ContentView { Content = picker, BindingContext = previous };
			var observed = new List<(int, object, int)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem, next.SelectedIndex));
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<PickerSelectionContext, int>(
				model => (model.SelectedIndex, true), (model, index) => model.SelectedIndex = index, null)
			{
				Mode = BindingMode.OneWayToSource,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.Items.RemoveAt(0);
			};
			Assert.Equal(1, previous.SelectedIndex);
			var outgoingWrites = previous.IndexWrites;

			parent.BindingContext = next;

			Assert.Equal((0, (object)"B", 0), Assert.Single(observed));
			Assert.Equal(0, next.SelectedIndex);
			Assert.Equal(1, previous.SelectedIndex);
			Assert.Equal(outgoingWrites, previous.IndexWrites);
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(true, false, true)]
		[InlineData(true, false, true, true)]
		[InlineData(false, true)]
		[InlineData(false, true, false, false, true)]
		[InlineData(false, false, false, false, false, true)]
		[InlineData(true, false, true, true, false, true)]
		[InlineData(false, false, false, false, false, true, true)]
		[InlineData(true, false, true, true, false, true, true)]
		[InlineData(false, false, false, false, false, true, false, true)]
		[InlineData(true, false, true, true, false, true, false, true)]
		[InlineData(false, true, false, false, false, false, false, false, true)]
		[InlineData(true, true)]
		[InlineData(false, true, false, false, false, false, false, false, false, true)]
		[InlineData(false, true, false, false, false, false, false, false, false, false, true)]
		[InlineData(false, true, false, false, false, false, false, false, false, false, true, true)]
		public void TypedAncestorTwoWayIndexPreservesNotificationOrderWithStableItems(
			bool implicitItems, bool attachIndependentHandler, bool bindItemsLast = false, bool replaceItems = false,
			bool assignItemsSource = false, bool composite = false, bool useAuxiliary = false, bool twoWritableChildren = false,
			bool bindExplicitItems = false, bool bindSelfItems = false, bool bindCompositeItems = false, bool useAncestorOptions = false)
		{
			var items = new ObservableCollection<string> { "A", "B" };
			var previous = new PickerSelectionContext(items, selectedIndex: 0);
			var next = new PickerSelectionContext(replaceItems ? ["C", "D"] : items, selectedIndex: 1);
			var picker = bindSelfItems ? new SelfSelectionPicker { Options = items } : new Picker();
			var parent = new ContentView { BindingContext = previous, Content = picker };
			var owner = twoWritableChildren && replaceItems
				? new ContentView { BindingContext = new PickerSelectionContext(null, selectedIndex: 0), Content = parent }
				: useAncestorOptions ? new ContentView { BindingContext = new PickerOptionsContext(items), Content = parent } : null;
			void BindItems() => picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			if (implicitItems && !bindItemsLast)
				BindItems();
			if (assignItemsSource)
				picker.ItemsSource = items;
			else if (bindExplicitItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items),
					BindingMode.OneWay, source: new PickerSelectionContext(items)));
			else if (bindSelfItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options),
					BindingMode.OneWay, source: RelativeBindingSource.Self));
			else if (bindCompositeItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new MultiBinding
				{
					Bindings = [useAncestorOptions
						? new Binding(nameof(PickerOptionsContext.Items), BindingMode.OneWay, source: new RelativeBindingSource(
							RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerOptionsContext)))
						: new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay, source: previous)],
					Converter = new PickerItemConverter(),
					Mode = BindingMode.OneWay
				});
			else if (!implicitItems)
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			if (attachIndependentHandler)
				new IndependentPickerHandler(new PropertyMapper<IPicker, IViewHandler>()).SetVirtualView(picker);

			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			TypedBinding<PickerSelectionContext, int> BindIndex(int ancestorLevel = 1) => new(
				model => (model.SelectedIndex, true), (model, index) => model.SelectedIndex = index, null)
			{
				Mode = BindingMode.TwoWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
					typeof(PickerSelectionContext), ancestorLevel)
			};
			BindingBase indexBinding = BindIndex(owner is null || useAncestorOptions ? 1 : 2);
			if (composite)
				indexBinding = new MultiBinding
				{
					Bindings = useAuxiliary
						? [indexBinding, new Binding(nameof(PickerSelectionContext.Caption), BindingMode.OneWay, source: previous)]
						: twoWritableChildren ? [indexBinding, BindIndex()] : [indexBinding],
					Converter = new PickerItemConverter(sourceIndex: owner is null ? 0 : 1, skipOtherSources: !twoWritableChildren),
					Mode = BindingMode.TwoWay
				};
			picker.SetBinding(Picker.SelectedIndexProperty, indexBinding);
			if (implicitItems && bindItemsLast)
				BindItems();
			var writes = previous.IndexWrites;

			parent.BindingContext = next;

			var incoming = (1, (object)(replaceItems ? "D" : "B"));
			Assert.Equal(replaceItems ? incoming : (0, (object)"A"), Assert.Single(observed));
			Assert.Equal(incoming, (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(writes, previous.IndexWrites);
			Assert.Equal(1, next.SelectedIndex);
			picker.SelectedIndex = 0;
			Assert.Equal(0, next.SelectedIndex);
			Assert.Equal(writes, previous.IndexWrites);
			GC.KeepAlive(owner);
		}

		public enum SelectionItemsSource { Inline, Direct, Explicit, Self, Ancestor }

		public enum SelectionItemSource { Explicit, Self, Ancestor, TemplatedParent, AncestorContext }

		[Theory]
		[InlineData(SelectionItemsSource.Inline, SelectionItemSource.Explicit)]
		[InlineData(SelectionItemsSource.Direct, SelectionItemSource.Explicit)]
		[InlineData(SelectionItemsSource.Inline, SelectionItemSource.Explicit, true)]
		[InlineData(SelectionItemsSource.Inline, SelectionItemSource.Self)]
		[InlineData(SelectionItemsSource.Explicit, SelectionItemSource.Explicit)]
		[InlineData(SelectionItemsSource.Inline, SelectionItemSource.Ancestor)]
		[InlineData(SelectionItemsSource.Self, SelectionItemSource.Explicit)]
		[InlineData(SelectionItemsSource.Ancestor, SelectionItemSource.Ancestor)]
		[InlineData(SelectionItemsSource.Inline, SelectionItemSource.Explicit, false, BindingMode.OneWay)]
		[InlineData(SelectionItemsSource.Inline, SelectionItemSource.Explicit, false, BindingMode.OneTime)]
		[InlineData(SelectionItemsSource.Inline, SelectionItemSource.Self, false, BindingMode.OneWay)]
		[InlineData(SelectionItemsSource.Inline, SelectionItemSource.Ancestor, false, BindingMode.OneWay)]
		[InlineData(SelectionItemsSource.Inline, SelectionItemSource.TemplatedParent, false, BindingMode.OneWay)]
		[InlineData(SelectionItemsSource.Inline, SelectionItemSource.TemplatedParent)]
		[InlineData(SelectionItemsSource.Inline, SelectionItemSource.AncestorContext)]
		public void TypedAncestorIndexWithIndependentSelectedItemPreservesNotificationOrder(
			SelectionItemsSource itemsSource, SelectionItemSource itemSource, bool attachHandler = false,
			BindingMode itemMode = BindingMode.TwoWay)
		{
			var previous = new PickerSelectionContext(null, selectedIndex: 0);
			var next = new PickerSelectionContext(null, selectedIndex: 1);
			var itemOwner = new PickerSelectionContext(null, "A");
			var selfOptions = itemsSource == SelectionItemsSource.Self ? new ObservableCollection<string> { "A", "B" } : null;
			var options = new[] { "A", "B" };
			var picker = itemSource == SelectionItemSource.Self || selfOptions is not null
				? new SelfSelectionPicker { Choice = "A", Options = selfOptions }
				: new Picker();
			var parent = new PickerOptionsHost { Choice = "A", BindingContext = previous };
			if (itemSource == SelectionItemSource.TemplatedParent)
				parent.ControlTemplate = new ControlTemplate(() => picker);
			else
				parent.Content = picker;
			var outer = itemSource == SelectionItemSource.AncestorContext
				? new ContentView { BindingContext = new PickerOptionsHost { Choice = "A" }, Content = parent }
				: null;
			switch (itemsSource)
			{
				case SelectionItemsSource.Explicit:
					picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerSelectionContext.Items),
						BindingMode.OneWay, source: new PickerSelectionContext(options)));
					break;
				case SelectionItemsSource.Self:
					picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options),
						BindingMode.OneWay, source: RelativeBindingSource.Self));
					break;
				case SelectionItemsSource.Ancestor:
					picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items),
						BindingMode.OneWay, source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
					break;
				case SelectionItemsSource.Direct:
					picker.ItemsSource = options;
					break;
				case SelectionItemsSource.Inline:
					picker.Items.Add("A");
					picker.Items.Add("B");
					break;
			}
			if (attachHandler)
				new IndependentPickerHandler(new PropertyMapper<IPicker, IViewHandler>()).SetVirtualView(picker);
			var observed = new List<(int, object, string)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem, ReadItem()));
			picker.SetBinding(Picker.SelectedItemProperty, itemSource switch
			{
				SelectionItemSource.Self => new Binding(nameof(SelfSelectionPicker.Choice), itemMode, source: RelativeBindingSource.Self),
				SelectionItemSource.Ancestor => new Binding(nameof(PickerOptionsHost.Choice), itemMode,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))),
				SelectionItemSource.TemplatedParent => new Binding(nameof(PickerOptionsHost.Choice), itemMode,
					source: RelativeBindingSource.TemplatedParent),
				SelectionItemSource.AncestorContext => new Binding(nameof(PickerOptionsHost.Choice), itemMode,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerOptionsHost))),
				_ => new Binding(nameof(PickerSelectionContext.SelectedItem), itemMode, source: itemOwner)
			});
			string ReadItem() => itemSource switch
			{
				SelectionItemSource.Self => ((SelfSelectionPicker)picker).Choice,
				SelectionItemSource.Ancestor or SelectionItemSource.TemplatedParent => parent.Choice,
				SelectionItemSource.AncestorContext => ((PickerOptionsHost)outer.BindingContext).Choice,
				_ => itemOwner.SelectedItem
			};
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<PickerSelectionContext, int>(
				model => (model.SelectedIndex, true), (model, index) => model.SelectedIndex = index, null)
			{
				Mode = BindingMode.TwoWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			var outgoingIndexWrites = previous.IndexWrites;
			var explicitItemWrites = itemOwner.ItemWrites;

			parent.BindingContext = next;

			Assert.Equal((0, (object)"A", "A"), Assert.Single(observed));
			Assert.Equal((1, (object)"B", itemMode == BindingMode.TwoWay ? "B" : "A"),
				(picker.SelectedIndex, picker.SelectedItem, ReadItem()));
			if (itemsSource == SelectionItemsSource.Self)
				Assert.Same(selfOptions, picker.ItemsSource);
			else if (itemsSource == SelectionItemsSource.Ancestor)
				Assert.Same(parent.Items, picker.ItemsSource);
			else if (itemsSource != SelectionItemsSource.Inline)
				Assert.Same(options, picker.ItemsSource);
			Assert.Equal(0, previous.SelectedIndex);
			Assert.Equal(outgoingIndexWrites, previous.IndexWrites);
			if (itemSource == SelectionItemSource.Explicit)
				Assert.Equal(explicitItemWrites + (itemMode == BindingMode.TwoWay ? 1 : 0), itemOwner.ItemWrites);
			Assert.Equal(1, next.SelectedIndex);
		}

		[Fact]
		public void TypedAncestorIndexPreservesNotificationOrderWithAncestorElementItemsAndIndependentHandler()
		{
			var previous = new PickerSelectionContext(null, selectedIndex: 0);
			var next = new PickerSelectionContext(null, selectedIndex: 1);
			var picker = new Picker();
			var parent = new PickerOptionsHost { BindingContext = previous, Content = picker };
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
				source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			new IndependentPickerHandler(new PropertyMapper<IPicker, IViewHandler>()).SetVirtualView(picker);
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<PickerSelectionContext, int>(
				model => (model.SelectedIndex, true), (model, index) => model.SelectedIndex = index, null)
			{
				Mode = BindingMode.TwoWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			var outgoingWrites = previous.IndexWrites;

			parent.BindingContext = next;

			Assert.Equal((0, (object)"A"), Assert.Single(observed));
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Same(parent.Items, picker.ItemsSource);
			Assert.Equal(outgoingWrites, previous.IndexWrites);
		}

		[Fact]
		public void TypedAncestorIndexPreservesNotificationOrderWithStableOuterContextItems()
		{
			var previous = new PickerSelectionContext(null, selectedIndex: 0);
			var next = new PickerSelectionContext(null, selectedIndex: 1);
			var options = new PickerOptionsContext(["A", "B"]);
			var picker = new Picker();
			var inner = new ContentView { BindingContext = previous, Content = picker };
			var outer = new ContentView { BindingContext = options, Content = inner };
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsContext.Items), BindingMode.OneWay,
				source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerOptionsContext))));
			new IndependentPickerHandler(new PropertyMapper<IPicker, IViewHandler>()).SetVirtualView(picker);
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<PickerSelectionContext, int>(
				model => (model.SelectedIndex, true), (model, index) => model.SelectedIndex = index, null)
			{
				Mode = BindingMode.TwoWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			var outgoingWrites = previous.IndexWrites;

			inner.BindingContext = next;

			Assert.Equal((0, (object)"A"), Assert.Single(observed));
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Same(options.Items, picker.ItemsSource);
			picker.SelectedIndex = 0;
			Assert.Equal(0, next.SelectedIndex);
			Assert.Equal(outgoingWrites, previous.IndexWrites);
			GC.KeepAlive(outer);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		[InlineData(false, false, true)]
		[InlineData(false, false, false, true)]
		[InlineData(false, false, false, false, true)]
		[InlineData(false, false, false, false, false, true)]
		[InlineData(true, false, false, false, false, true)]
		[InlineData(true, true, false, false, false, true)]
		[InlineData(false, false, false, true, false, false, true)]
		[InlineData(false, false, false, false, false, false, false, true)]
		[InlineData(true, false, false, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, false, false, true, true)]
		[InlineData(true, false, false, false, false, false, false, true, true)]
		[InlineData(false, false, false, false, false, false, false, true, true, true)]
		[InlineData(false, false, false, false, false, false, false, true, true, false, true)]
		[InlineData(false, false, false, false, false, false, false, true, true, false, false, true)]
		public void TypedAncestorTwoWayItemRetainsBindingContextChangedOrderWithUnboundItems(bool mutateItems,
			bool assignItemsSource = false, bool startWithItemsSource = false, bool bindExplicitItems = false, bool bindSelfItems = false,
			bool bindAncestorItems = false, bool useItemsMultiBinding = false, bool useItemMultiBinding = false, bool useAuxiliary = false,
			bool useAncestorAuxiliary = false, bool useAncestorElementAuxiliary = false, bool useTemplatedAuxiliary = false)
		{
			var picker = bindSelfItems
				? new SelfSelectionPicker { Options = new ObservableCollection<string> { "A", "B" } }
				: new Picker();
			if (bindSelfItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(SelfSelectionPicker.Options), BindingMode.OneWay,
					source: RelativeBindingSource.Self));
			else if (bindExplicitItems)
			{
				var itemsBinding = new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay,
					source: new PickerSelectionContext(new[] { "A", "B" }));
				picker.SetBinding(Picker.ItemsSourceProperty, useItemsMultiBinding
					? new MultiBinding
					{
						Bindings = [itemsBinding],
						Mode = BindingMode.OneWay,
						Converter = new PickerItemConverter()
					}
					: itemsBinding);
			}
			else if (startWithItemsSource)
				picker.ItemsSource = new[] { "A", "B" };
			else if (!bindAncestorItems)
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			var previous = new PickerSelectionContext(null, "A") { Caption = "First" };
			var parent = new PickerOptionsHost { BindingContext = previous };
			if (useTemplatedAuxiliary)
				parent.ControlTemplate = new ControlTemplate(() => picker);
			else
				parent.Content = picker;
			if (useAncestorElementAuxiliary || useTemplatedAuxiliary)
				parent.AutomationId = "Stable";
			if (bindAncestorItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay,
					source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost))));
			var observed = new List<(int Index, object Item)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext));
			BindingBase itemBinding = new TypedBinding<PickerSelectionContext, string>(
				model => (model.SelectedItem, true), (model, item) => model.SelectedItem = item, null)
			{
				Mode = BindingMode.TwoWay,
				Source = source
			};
			if (useItemMultiBinding)
			{
				BindingBase auxiliary = useTemplatedAuxiliary
					? new Binding(nameof(Element.AutomationId), BindingMode.OneWay, source: RelativeBindingSource.TemplatedParent)
					: useAncestorElementAuxiliary
					? new Binding(nameof(Element.AutomationId), BindingMode.OneWay,
						source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(PickerOptionsHost)))
					: useAncestorAuxiliary
					? new TypedBinding<PickerSelectionContext, string>(model => (model.Caption, true), null, null)
					{ Mode = BindingMode.OneWay, Source = source }
					: new Binding(nameof(PickerSelectionContext.Caption), BindingMode.OneWay,
						source: new PickerSelectionContext(null) { Caption = "Auxiliary" });
				itemBinding = new MultiBinding
				{
					Bindings = useAuxiliary ? [auxiliary, itemBinding] : [itemBinding],
					Converter = new PickerItemConverter(sourceIndex: useAuxiliary ? 1 : 0,
						skipOtherSources: useAncestorAuxiliary || useAncestorElementAuxiliary || useTemplatedAuxiliary),
					Mode = BindingMode.TwoWay
				};
			}
			picker.SetBinding(Picker.SelectedItemProperty, itemBinding);
			if (mutateItems)
			{
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
				picker.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName != nameof(Picker.Title))
						return;

					if (assignItemsSource && bindAncestorItems)
						parent.ReplaceItems(new ObservableCollection<string> { "B" });
					else if (assignItemsSource)
						picker.ItemsSource = new[] { "B" };
					else if (bindAncestorItems)
						parent.Items.RemoveAt(0);
					else
						picker.Items.RemoveAt(0);
				};
			}
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			var previousWrites = previous.ItemWrites;
			var next = new PickerSelectionContext(null, "B") { Caption = useAncestorAuxiliary ? previous.Caption : "Second" };

			parent.BindingContext = next;

			var incoming = (mutateItems ? 0 : 1, (object)"B");
			Assert.Equal(new[] { mutateItems ? incoming : (0, (object)"A"), incoming }, observed);
			Assert.Equal(incoming, (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal("B", next.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TypedAncestorItemWithIndependentNestedAuxiliaryPreservesNotificationOrder(bool mutateItems)
		{
			var picker = new Picker { Items = { "A", "B" } };
			var previous = new PickerSelectionContext(null, "A") { Caption = "First" };
			var next = new PickerSelectionContext(null, "B") { Caption = "Second" };
			var auxiliary = new PickerSelectionContext(null) { Caption = "Auxiliary" };
			var parent = new ContentView { BindingContext = previous, Content = picker };
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Mode = BindingMode.TwoWay,
				Bindings =
				[
					new TypedBinding<PickerSelectionContext, string>(model => (model.SelectedItem, true),
						(model, item) => model.SelectedItem = item, null)
					{
						Mode = BindingMode.TwoWay,
						Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
							typeof(PickerSelectionContext))
					},
					new MultiBinding
					{
						Mode = BindingMode.OneWay,
						Bindings = [new Binding(nameof(PickerSelectionContext.Caption), BindingMode.OneWay, source: auxiliary)],
						Converter = new PickerItemConverter()
					}
				],
				Converter = new PickerItemConverter(skipOtherSources: true)
			});
			if (mutateItems)
			{
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
				picker.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == nameof(Picker.Title))
						picker.Items.RemoveAt(0);
				};
			}
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			var outgoingWrites = previous.ItemWrites;

			parent.BindingContext = next;

			var incoming = (mutateItems ? 0 : 1, (object)"B");
			Assert.Equal(mutateItems ? incoming : (0, (object)"A"), Assert.Single(observed));
			Assert.Equal(incoming, (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal("A", previous.SelectedItem);
			Assert.Equal(outgoingWrites, previous.ItemWrites);
			picker.SelectedIndex = -1;
			Assert.Null(next.SelectedItem);
			Assert.Equal(outgoingWrites, previous.ItemWrites);
		}

		[Fact]
		public void ChangedInlineItemsRefreshAllAncestorInputsBeforeContextNotification()
		{
			var picker = new Picker { Items = { "A", "B", "C" } };
			var previous = new PickerSelectionContext(null, "A") { Caption = "A" };
			var parent = new ContentView { BindingContext = previous, Content = picker };
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext));
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Mode = BindingMode.TwoWay,
				Bindings =
				[
					new TypedBinding<PickerSelectionContext, string>(model => (model.SelectedItem, true),
						(model, item) => model.SelectedItem = item, null) { Source = source, Mode = BindingMode.TwoWay },
					new TypedBinding<PickerSelectionContext, string>(model => (model.Caption, true), null, null)
					{ Source = source, Mode = BindingMode.OneWay }
				],
				Converter = new MatchingPickerItemConverter()
			});
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.Items.Remove("C");
			};
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			var next = new PickerSelectionContext(null, "B") { Caption = "B" };

			parent.BindingContext = next;

			Assert.Equal((1, (object)"B"), Assert.Single(observed));
			Assert.Equal("A", previous.SelectedItem);
			Assert.Equal("B", next.SelectedItem);
		}

		sealed class MatchingPickerItemConverter : IMultiValueConverter
		{
			public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
				Equals(values[0], values[1]) ? values[0] : "C";

			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
				[value, Binding.DoNothing];
		}

		sealed class PickerCaptionContext(IList<string> items, string selectedItem, int selectedIndex, string caption)
			: PickerSelectionContext(items, selectedItem, selectedIndex), INotifyPropertyChanged
		{
			public event PropertyChangedEventHandler PropertyChanged;

			public string AuxiliaryCaption
			{
				get => caption;
				set
				{
					caption = value;
					PropertyChanged?.Invoke(this, new(nameof(AuxiliaryCaption)));
				}
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(true, false, true)]
		[InlineData(true, true, true)]
		[InlineData(true, false, false, false)]
		[InlineData(true, true, false, false)]
		[InlineData(true, false, false, true, true)]
		[InlineData(true, false, false, false, true)]
		[InlineData(true, false, false, true, true, true)]
		[InlineData(true, false, false, true, true, false, true)]
		[InlineData(true, false, false, true, true, false, false, true)]
		[InlineData(true, false, false, true, true, false, false, false, true)]
		[InlineData(true, false, false, true, true, false, false, false, false, true)]
		[InlineData(true, false, false, true, true, false, false, false, false, false, true)]
		[InlineData(true, false, false, true, true, false, false, false, false, false, false, true)]
		public void DualTypedAncestorSelectionsRetainContextNotificationOrderWithImplicitItems(bool replaceItems, bool bindItemsLast = false,
			bool equivalentReplacement = false, bool retainSelectedSlot = true, bool useCompositeItem = false,
			bool useImplicitAuxiliary = false, bool useAncestorAuxiliary = false, bool useExplicitAuxiliary = false,
			bool useSelfAuxiliary = false, bool useAncestorElementAuxiliary = false, bool useTemplatedAuxiliary = false,
			bool useOrdinaryAncestorAuxiliary = false)
		{
			IList<string> items = equivalentReplacement ? new[] { "A", "B" } : new ObservableCollection<string> { "A", "B" };
			var picker = new Picker { Title = "Stable" };
			var previous = new PickerCaptionContext(items, "A", 0, "Outgoing");
			var parent = new ContentView { BindingContext = previous };
			if (useAncestorElementAuxiliary || useTemplatedAuxiliary)
				parent.AutomationId = "Stable";
			if (useTemplatedAuxiliary)
				parent.ControlTemplate = new ControlTemplate(() => picker);
			else
				parent.Content = picker;
			if (!bindItemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			var observed = new List<(int Index, object Item)>();
			var observedCaptions = new List<object>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
				typeof(PickerSelectionContext));
			BindingBase itemBinding = new TypedBinding<PickerSelectionContext, string>(
				model => (model.SelectedItem, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = source
			};
			if (useCompositeItem)
			{
				BindingBase auxiliary = useImplicitAuxiliary
					? new Binding(nameof(PickerCaptionContext.AuxiliaryCaption), BindingMode.OneWay)
					: useAncestorAuxiliary
						? new TypedBinding<PickerCaptionContext, string>(model => (model.AuxiliaryCaption, true), null, null)
						{
							Mode = BindingMode.OneWay,
							Source = source
						}
						: useExplicitAuxiliary
							? new Binding(nameof(PickerCaptionContext.AuxiliaryCaption), BindingMode.OneWay, source: previous)
							: useSelfAuxiliary ? new Binding(nameof(Picker.Title), BindingMode.OneWay, source: RelativeBindingSource.Self)
							: useAncestorElementAuxiliary ? new Binding(nameof(Element.AutomationId), BindingMode.OneWay,
								source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(ContentView)))
							: useTemplatedAuxiliary ? new Binding(nameof(Element.AutomationId), BindingMode.OneWay,
								source: RelativeBindingSource.TemplatedParent)
							: useOrdinaryAncestorAuxiliary ? new Binding(nameof(PickerCaptionContext.AuxiliaryCaption), BindingMode.OneWay,
								source: source)
							: null;
				itemBinding = new MultiBinding
				{
					Bindings = auxiliary is null ? [itemBinding] : [itemBinding, auxiliary],
					Converter = new PickerItemConverter(observe: auxiliary is null ? null : values => observedCaptions.Add(values[1])),
					Mode = BindingMode.OneWay
				};
			}
			picker.SetBinding(Picker.SelectedItemProperty, itemBinding);
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<PickerSelectionContext, int>(
				model => (model.SelectedIndex, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = source
			});
			if (bindItemsLast)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			(int Index, object Item)? selectionAfterAncestorCallbacks = null;
			picker.BindingContextChanged += (_, _) => selectionAfterAncestorCallbacks = (picker.SelectedIndex, picker.SelectedItem);
			Assert.Equal("A", picker.SelectedItem);

			var incomingItem = replaceItems && !equivalentReplacement ? "C" : "B";
			var nextItems = replaceItems ? new[] { retainSelectedSlot ? "A" : "D", incomingItem } : items;
			var next = new PickerCaptionContext(nextItems, incomingItem, 1, useOrdinaryAncestorAuxiliary ? "Outgoing" : "Incoming");
			if (useOrdinaryAncestorAuxiliary)
				observedCaptions.Clear();
			parent.BindingContext = next;

			Assert.Equal(retainSelectedSlot ? (0, (object)"A") : (1, (object)"C"), Assert.Single(observed));
			Assert.Equal((1, (object)incomingItem), selectionAfterAncestorCallbacks);
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal(incomingItem, picker.SelectedItem);
			if (useImplicitAuxiliary || useAncestorAuxiliary)
				Assert.Contains("Incoming", observedCaptions);
			if (useOrdinaryAncestorAuxiliary)
				Assert.Contains("Outgoing", observedCaptions);
			if (useSelfAuxiliary || useAncestorElementAuxiliary || useTemplatedAuxiliary)
				Assert.Contains("Stable", observedCaptions);
			if (useImplicitAuxiliary)
			{
				observedCaptions.Clear();
				next.AuxiliaryCaption = "Updated";
				previous.AuxiliaryCaption = "Stale";
				Assert.Equal("Updated", Assert.Single(observedCaptions));
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void CompositeAncestorItemPreservesObserverOrderWithSelfInputOrCompositeOptions(bool twoWritableItems)
		{
			var picker = new Picker { Title = "Stable" };
			var previous = new PickerSelectionContext(["A", "B"], "A");
			var next = new PickerSelectionContext(null, "B");
			var parent = new ContentView { Content = picker, BindingContext = previous };
			if (twoWritableItems)
				picker.SetBinding(Picker.ItemsSourceProperty, new MultiBinding
				{
					Bindings = [new Binding(nameof(PickerSelectionContext.Items), BindingMode.OneWay, source: previous)],
					Mode = BindingMode.OneWay,
					Converter = new PickerItemConverter()
				});
			else
			{
				picker.Items.Add("A");
				picker.Items.Add("B");
			}
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			TypedBinding<PickerSelectionContext, string> Item() => new(
				model => (model.SelectedItem, true), (model, item) => model.SelectedItem = item, null)
			{
				Mode = BindingMode.TwoWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			};
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Bindings = [Item(), twoWritableItems ? Item() : new Binding(nameof(Picker.Title), BindingMode.OneWay,
					source: RelativeBindingSource.Self)],
				Mode = BindingMode.TwoWay,
				Converter = new PickerItemConverter(skipOtherSources: !twoWritableItems)
			});
			var outgoingWrites = previous.ItemWrites;

			parent.BindingContext = next;

			Assert.Equal((0, (object)"A"), Assert.Single(observed));
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(outgoingWrites, previous.ItemWrites);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false, true)]
		[InlineData(false, true, true)]
		[InlineData(false, false, true, true)]
		[InlineData(false, true, true, true)]
		[InlineData(true, false, false, true)]
		[InlineData(true, false, false, true, "A")]
		public void TypedAncestorInputItemWithImplicitItemsRefreshesBeforeNotificationOnlyWhenItemsChange(
			bool replaceItems, bool bindItemFirst, bool equivalentReplacement = false, bool useMultiBinding = false, string firstReplacementItem = "C")
		{
			var items = new[] { "A", "B" };
			var picker = new Picker();
			var parent = new ContentView
			{
				BindingContext = new PickerSelectionContext(items, "A"),
				Content = picker
			};
			if (!bindItemFirst)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			var observed = new List<(int Index, object Item)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			BindingBase itemBinding = new TypedBinding<PickerSelectionContext, string>(
				model => (model.SelectedItem, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			};
			if (useMultiBinding)
				itemBinding = new MultiBinding { Bindings = new[] { itemBinding }, Converter = new PickerItemConverter(), Mode = BindingMode.OneWay };
			picker.SetBinding(Picker.SelectedItemProperty, itemBinding);
			if (bindItemFirst)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			Assert.Equal("A", picker.SelectedItem);

			var nextItems = replaceItems ? new[] { firstReplacementItem, "D" } : equivalentReplacement ? new[] { "A", "B" } : items;
			var nextItem = replaceItems ? "D" : "B";
			parent.BindingContext = new PickerSelectionContext(nextItems, nextItem);

			Assert.Equal(replaceItems && firstReplacementItem != "A" ? (1, (object)nextItem) : (0, "A"), Assert.Single(observed));
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal(nextItem, picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		public void DualTypedAncestorSelectionsRetainContextNotificationOrderWithIndependentItems(bool useComposite,
			bool useAncestorContext = false)
		{
			var picker = new Picker();
			var parent = new PickerOptionsHost
			{
				BindingContext = new PickerSelectionContext(null, "A", 0),
				ControlTemplate = new ControlTemplate(() => picker)
			};
			var owner = useAncestorContext ? new ContentView { Content = parent, BindingContext = parent } : null;
			picker.SetBinding(Picker.ItemsSourceProperty, useComposite
				? new MultiBinding
				{
					Bindings = [new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay, source: parent)],
					Converter = new PickerItemConverter(),
					Mode = BindingMode.OneWay
				}
				: new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay, source: useAncestorContext
					? new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerOptionsHost))
					: RelativeBindingSource.TemplatedParent));
			var observed = new List<(int Index, object Item)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext,
				typeof(PickerSelectionContext));
			picker.SetBinding(Picker.SelectedItemProperty, new TypedBinding<PickerSelectionContext, string>(
				model => (model.SelectedItem, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = source
			});
			picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<PickerSelectionContext, int>(
				model => (model.SelectedIndex, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = source
			});
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));

			parent.BindingContext = new PickerSelectionContext(null, "B", 1);

			Assert.Equal(new[] { (0, (object)"A"), (1, (object)"B") }, observed);
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			GC.KeepAlive(owner);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(false, true, true)]
		[InlineData(true, false, false, "A")]
		[InlineData(true, true, false, "A")]
		[InlineData(true, false, false, "A", true)]
		[InlineData(true, true, false, "A", true)]
		[InlineData(true, false, false, "C", true)]
		public void TypedAncestorInputIndexRetainsNotificationOrderWhenReplacementKeepsSelection(
			bool replaceItems, bool bindIndexFirst = false, bool equivalentReplacement = false, string firstReplacementItem = "C",
			bool composite = false)
		{
			var picker = new Picker();
			var items = new[] { "A", "B" };
			var parent = new ContentView
			{
				BindingContext = new PickerSelectionContext(items, selectedIndex: 0),
				Content = picker
			};
			if (!bindIndexFirst)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			var observed = new List<(int Index, object Item)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			var indexBinding = new TypedBinding<PickerSelectionContext, int>(
				model => (model.SelectedIndex, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			};
			picker.SetBinding(Picker.SelectedIndexProperty, composite
				? new MultiBinding { Bindings = [indexBinding], Converter = new PickerItemConverter(), Mode = BindingMode.OneWay }
				: indexBinding);
			if (bindIndexFirst)
				picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			Assert.Equal("A", picker.SelectedItem);

			var nextItems = replaceItems ? new[] { firstReplacementItem, "D" } : equivalentReplacement ? new[] { "A", "B" } : items;
			parent.BindingContext = new PickerSelectionContext(nextItems, selectedIndex: 1);

			Assert.Equal(replaceItems && firstReplacementItem != "A" ? (1, (object)"D") : (0, (object)"A"), Assert.Single(observed));
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal(replaceItems ? "D" : "B", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		[InlineData(false, false, false, true)]
		[InlineData(true, false, false, true)]
		[InlineData(false, true, false, true)]
		public void TypedWritableAncestorSelectionRetainsNotificationOrderWithIndependentItems(bool ancestorContextItems,
			bool bindIndex = false, bool twoWritableItems = false, bool attachIndependentHandler = false)
		{
			var picker = new Picker();
			var previous = new PickerSelectionContext(null, "A", 0);
			var next = new PickerSelectionContext(null, "B", 1);
			var host = new ItemsTemplateHost
			{
				Options = new ObservableCollection<string> { "A", "B" },
				BindingContext = previous
			};
			var owner = new ContentView { BindingContext = host, Content = host };
			if (ancestorContextItems)
				host.Content = picker;
			else
				host.ControlTemplate = new ControlTemplate(() => picker);
			picker.SetBinding(Picker.ItemsSourceProperty, new Binding(nameof(ItemsTemplateHost.Options), BindingMode.OneWay,
				source: ancestorContextItems
					? new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(ItemsTemplateHost))
					: RelativeBindingSource.TemplatedParent));
			if (attachIndependentHandler)
				new IndependentPickerHandler(new PropertyMapper<IPicker, IViewHandler>()).SetVirtualView(picker);
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext));
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, new TypedBinding<PickerSelectionContext, int>(
					model => (model.SelectedIndex, true), (model, index) => model.SelectedIndex = index, null)
				{ Mode = BindingMode.TwoWay, Source = source });
			else
			{
				TypedBinding<PickerSelectionContext, string> BindItem() => new(
					model => (model.SelectedItem, true), (model, item) => model.SelectedItem = item, null)
				{ Mode = BindingMode.TwoWay, Source = source };
				picker.SetBinding(Picker.SelectedItemProperty, twoWritableItems ? new MultiBinding
				{
					Bindings = [BindItem(), BindItem()],
					Converter = new PickerItemConverter(skipOtherSources: false),
					Mode = BindingMode.TwoWay
				} : BindItem());
			}
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));

			var previousWrites = previous.ItemWrites;
			host.BindingContext = next;

			Assert.Equal((0, (object)"A"), Assert.Single(observed));
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal("A", previous.SelectedItem);
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal(0, previous.SelectedIndex);
			Assert.Equal(1, next.SelectedIndex);
			GC.KeepAlive(owner);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(false, false, false, true)]
		public void TypedAncestorItemRetainsNotificationOrderWithCompositeItemsAndIndependentHandler(bool replaceItems, bool editItems,
			bool mapItems = false, bool mapItemsSource = false)
		{
			var picker = new Picker();
			var previous = new PickerSelectionContext(null, "A") { Caption = "Previous" };
			var next = new PickerSelectionContext(null, "B") { Caption = "Next" };
			var parent = new ContentView { BindingContext = previous, Content = picker };
			var options = new PickerOptionsHost();
			picker.SetBinding(Picker.ItemsSourceProperty, new MultiBinding
			{
				Bindings = [new Binding(nameof(PickerOptionsHost.Items), BindingMode.OneWay, source: options)],
				Converter = new PickerItemConverter(),
				Mode = BindingMode.OneWay
			});
			int mappingCalls = 0;
			var mapper = new PropertyMapper<IPicker, IViewHandler>();
			if (mapItems)
				mapper[nameof(IPicker.Items)] = (_, _) => mappingCalls++;
			if (mapItemsSource)
				mapper[nameof(Picker.ItemsSource)] = (_, _) => mappingCalls++;
			new IndependentPickerHandler(mapper).SetVirtualView(picker);
			int callsAtAttach = mappingCalls;
			if (replaceItems || editItems)
			{
				picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
				picker.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName != nameof(Picker.Title) || picker.Title != "Next")
						return;
					if (replaceItems)
						options.ReplaceItems(new ObservableCollection<string> { "B", "C" });
					else
						options.Items.RemoveAt(0);
				};
			}
			var observed = new List<(int, object)>();
			picker.BindingContextChanged += (_, _) => observed.Add((picker.SelectedIndex, picker.SelectedItem));
			picker.SetBinding(Picker.SelectedItemProperty, new TypedBinding<PickerSelectionContext, string>(
				model => (model.SelectedItem, true), (model, item) => model.SelectedItem = item, null)
			{
				Mode = BindingMode.TwoWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			var previousWrites = previous.ItemWrites;

			parent.BindingContext = next;

			var itemsChanged = replaceItems || editItems;
			Assert.Equal((0, itemsChanged ? (object)"B" : "A"), Assert.Single(observed));
			Assert.Equal((itemsChanged ? 0 : 1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Same(options.Items, picker.ItemsSource);
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal("B", next.SelectedItem);
			if (mapItems || mapItemsSource)
				Assert.Equal(callsAtAttach, mappingCalls);
		}

		[Fact]
		public void TypedAncestorItemsSourceRefreshesBeforeImplicitTwoWaySelection()
		{
			var picker = new Picker();
			var parent = new ContentView { Content = picker };
			picker.SetBinding(Picker.ItemsSourceProperty, new TypedBinding<PickerSelectionContext, IList<string>>(
				model => (model.Items, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem));
			var previous = new PickerSelectionContext(new[] { "A", "X", "Y" }, "Y");
			parent.BindingContext = previous;
			Assert.Equal(2, picker.SelectedIndex);
			var previousWrites = previous.ItemWrites;
			var next = new PickerSelectionContext(new[] { "B", "C" }, "B");

			parent.BindingContext = next;

			Assert.Same(next.Items, picker.ItemsSource);
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			Assert.Equal("Y", previous.SelectedItem);
			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal(1, next.ItemWrites);
			Assert.Equal(0, next.ChangedItemWrites);
		}

		[Theory]
		[InlineData(false, 2)]
		[InlineData(true, 2)]
		[InlineData(true, 0)]
		[InlineData(true, 2, true)]
		public void TypedAncestorItemsSourceRefreshesWhenInputSelectionNeedsIncomingItems(bool bindItem, int index, bool bindItemFirst = false)
		{
			var picker = new Picker();
			var parent = new ContentView { Content = picker };
			picker.SetBinding(Picker.ItemsSourceProperty, new TypedBinding<PickerSelectionContext, IList<string>>(
				model => (model.Items, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			void BindItem() => picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			if (bindItemFirst)
				BindItem();
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			if (bindItem && !bindItemFirst)
				BindItem();
			parent.BindingContext = new PickerSelectionContext(new[] { "A" }, "A", 0);
			var nextItems = new[] { "B", "C", "D" };
			System.Collections.IList itemsAtItemChange = null;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.SelectedItem) && Equals(picker.SelectedItem, nextItems[index]))
					itemsAtItemChange = picker.ItemsSource;
			};

			parent.BindingContext = new PickerSelectionContext(nextItems, nextItems[index], index);

			Assert.Same(nextItems, itemsAtItemChange);
			Assert.Equal(index, picker.SelectedIndex);
			Assert.Equal(nextItems[index], picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReentrantTypedAncestorItemsRefreshKeepsLatestBoundIndex(bool replaceBinding)
		{
			var picker = new Picker();
			var parent = new ContentView { Content = picker };
			picker.SetBinding(Picker.ItemsSourceProperty, new TypedBinding<PickerSelectionContext, IList<string>>(
				model => (model.Items, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			BindableObject.SetInheritedBindingContext(parent, new PickerSelectionContext(new[] { "A" }, selectedIndex: 0));
			var intermediate = new PickerSelectionContext(new[] { "B", "C", "D" }, selectedIndex: 2);
			var latest = new PickerSelectionContext(new[] { "E", "F", "G" }, selectedIndex: 0);
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.ItemsSource) && ReferenceEquals(picker.ItemsSource, intermediate.Items))
				{
					if (replaceBinding)
						picker.SetBinding(Picker.SelectedIndexProperty, new Binding(nameof(PickerSelectionContext.SelectedIndex),
							BindingMode.OneWay, source: new PickerSelectionContext(null, selectedIndex: 1)));
					else
						BindableObject.SetInheritedBindingContext(parent, latest);
				}
			};

			BindableObject.SetInheritedBindingContext(parent, intermediate);

			var expectedContext = replaceBinding ? intermediate : latest;
			Assert.Same(expectedContext, picker.BindingContext);
			Assert.Same(expectedContext.Items, picker.ItemsSource);
			Assert.Equal(replaceBinding ? 1 : 0, picker.SelectedIndex);
			Assert.Equal(replaceBinding ? "C" : "E", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, false)]
		public void ReentrantTypedAncestorItemsRefreshKeepsLatestItemSelection(bool replaceBinding, bool latestItemExists = true)
		{
			var picker = new Picker();
			var parent = new ContentView { Content = picker };
			picker.SetBinding(Picker.ItemsSourceProperty, new TypedBinding<PickerSelectionContext, IList<string>>(
				model => (model.Items, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			// The callback runs before the display items are rebuilt, so index 1 must already be in range.
			BindableObject.SetInheritedBindingContext(parent, new PickerSelectionContext(new[] { "A", "X" }, "A", 0));
			Assert.Equal("A", picker.SelectedItem);
			var next = new PickerSelectionContext(new[] { "B", "C" }, "B", 0);
			var latest = new PickerSelectionContext(new[] { latestItemExists ? "E" : "D", "F" }, "E", 0) { Caption = "Latest" };
			var observedIndexes = new List<int>();
			var selectionAtLatestTitle = new List<(int Index, object Item)>();
			picker.SelectedIndexChanged += (_, _) => observedIndexes.Add(picker.SelectedIndex);
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.ItemsSource) && ReferenceEquals(picker.ItemsSource, next.Items))
				{
					if (replaceBinding)
						picker.SetBinding(Picker.SelectedItemProperty, new Binding(nameof(PickerSelectionContext.SelectedItem),
							BindingMode.OneWay, source: new PickerSelectionContext(null, "C")));
					else
						BindableObject.SetInheritedBindingContext(parent, latest);
				}
				else if (args.PropertyName == nameof(Picker.Title) && ReferenceEquals(picker.BindingContext, latest))
					selectionAtLatestTitle.Add((picker.SelectedIndex, picker.SelectedItem));
			};

			BindableObject.SetInheritedBindingContext(parent, next);

			var expectedContext = replaceBinding ? next : latest;
			Assert.Same(expectedContext, picker.BindingContext);
			Assert.Same(expectedContext.Items, picker.ItemsSource);
			Assert.Equal(replaceBinding ? 1 : latestItemExists ? 0 : -1, picker.SelectedIndex);
			Assert.Equal(replaceBinding ? "C" : latestItemExists ? "E" : null, picker.SelectedItem);
			if (!replaceBinding && latestItemExists)
				Assert.DoesNotContain(-1, observedIndexes);
			if (!latestItemExists)
				Assert.Equal((-1, (object)null), Assert.Single(selectionAtLatestTitle));
		}

		[Theory]
		[InlineData(BindingMode.OneWayToSource, false)]
		[InlineData(BindingMode.TwoWay, false)]
		[InlineData(BindingMode.OneWayToSource, true)]
		[InlineData(BindingMode.TwoWay, true)]
		[InlineData(BindingMode.OneWayToSource, false, true)]
		[InlineData(BindingMode.TwoWay, false, true)]
		public void ManualIndexDuringLocalRebindingWritesToUnchangedAncestor(BindingMode mode, bool typed, bool mixed = false)
		{
			var owner = new PickerSelectionContext(null, "A");
			var picker = new Picker();
			_ = new ContentView { BindingContext = owner, Content = picker };
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext));
			BindingBase itemBinding = typed
				? new TypedBinding<PickerSelectionContext, string>(model => (model.SelectedItem, true),
					(model, item) => model.SelectedItem = item, null) { Mode = mode, Source = source }
				: new Binding(nameof(PickerSelectionContext.SelectedItem), mode, source: source);
			if (mixed)
			{
				itemBinding = new MultiBinding
				{
					Bindings = new[] { itemBinding, new Binding(nameof(PickerSelectionContext.SelectedItem)) },
					Mode = mode,
					Converter = new PickerItemConverter()
				};
			}
			picker.SetBinding(Picker.SelectedItemProperty, itemBinding);
			picker.Items.Add("A");
			picker.Items.Add("B");
			var previous = new PickerSelectionContext(null, "A") { Caption = "First" };
			picker.BindingContext = previous;
			picker.SelectedIndex = 0;
			string choiceAtTitle = null;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					picker.SelectedIndex = 1;
					choiceAtTitle = owner.SelectedItem;
				}
			};

			picker.BindingContext = new PickerSelectionContext(null, "A") { Caption = "Second" };

			Assert.Equal("B", choiceAtTitle);
			Assert.Equal("B", owner.SelectedItem);
			Assert.Equal("A", previous.SelectedItem);
			Assert.Equal("B", picker.SelectedItem);
		}

		[Fact]
		public void ClearingExplicitIndexSetDuringRebindingRevealsBoundIndex()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.BindingContext = new PickerSelectionContext(new[] { "A" }, "A", 0) { Caption = "First" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.SelectedIndex = 0;
			};

			picker.BindingContext = new PickerSelectionContext(new[] { "B", "C", "D" }, "B", 2) { Caption = "Second" };

			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("B", picker.SelectedItem);
			picker.ClearValue(Picker.SelectedIndexProperty);
			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("D", picker.SelectedItem);
		}

		[Theory]
		[InlineData(false, BindingMode.OneWay)]
		[InlineData(true, BindingMode.OneWay)]
		[InlineData(true, BindingMode.OneTime)]
		[InlineData(false, BindingMode.OneWay, true)]
		[InlineData(false, BindingMode.OneWay, true, true)]
		public void PendingItemsRefreshBeforePrependedItemsSourceCallback(bool explicitIndex, BindingMode indexMode,
			bool outputOnlyItem = false, bool selfIndex = false)
		{
			Picker picker = selfIndex ? new SelfSelectionPicker { Index = 0 } : new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items), BindingMode.OneWay);
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem),
				outputOnlyItem ? BindingMode.OneWayToSource : BindingMode.TwoWay);
			picker.SetBinding(Picker.SelectedIndexProperty, selfIndex
				? new Binding(nameof(SelfSelectionPicker.Index), indexMode, source: RelativeBindingSource.Self)
				: new Binding(nameof(PickerSelectionContext.SelectedIndex),
					indexMode, source: explicitIndex ? new PickerSelectionContext(null, selectedIndex: 0) : null));
			picker.BindingContext = new PickerSelectionContext(["A"], "A", 0);

			int snapshot = 0;
			var summaries = new List<int>();
			var mapper = new PropertyMapper<IPicker, IViewHandler>();
			mapper.AppendToMapping(nameof(IPicker.Items), (_, view) => snapshot = view.Items.Count);
			mapper.PrependToMapping(nameof(Picker.ItemsSource), (_, _) => summaries.Add(snapshot));
			new IndependentPickerHandler(mapper).SetVirtualView(picker);
			summaries.Clear();

			var next = new PickerSelectionContext(["A", "B"], outputOnlyItem ? null : "A", 0);
			picker.BindingContext = next;

			Assert.Equal(2, snapshot);
			Assert.Equal(2, Assert.Single(summaries));
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal("A", next.SelectedItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(true, true, false)]
		[InlineData(true, false, true, BindingMode.TwoWay)]
		[InlineData(false, true, true, BindingMode.OneWay, BindingMode.TwoWay)]
		[InlineData(false, true, true, BindingMode.OneWay, BindingMode.TwoWay, true)]
		public void TypedAncestorItemsSourceRetainsContextNotificationOrderForStableSelection(
			bool bindItem, bool bindIndex = false, bool selected = true, BindingMode itemMode = BindingMode.OneWay,
			BindingMode indexMode = BindingMode.OneWay, bool changeIndex = false)
		{
			var previous = new PickerSelectionContext(new[] { "A", "B" }, selected ? "A" : null, selected ? 0 : -1);
			var next = new PickerSelectionContext(new[] { "A", "C" }, changeIndex ? "C" : selected ? "A" : null,
				changeIndex ? 1 : selected ? 0 : -1);
			var picker = new Picker();
			var parent = new ContentView { BindingContext = previous, Content = picker };
			System.Collections.IList itemsAtContextChange = null;
			picker.BindingContextChanged += (_, _) => itemsAtContextChange = picker.ItemsSource;
			picker.SetBinding(Picker.ItemsSourceProperty, new TypedBinding<PickerSelectionContext, IList<string>>(
				model => (model.Items, true), null, null)
			{
				Mode = BindingMode.OneWay,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
			});
			if (bindItem)
				picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), itemMode);
			if (bindIndex)
				picker.SetBinding(Picker.SelectedIndexProperty, nameof(PickerSelectionContext.SelectedIndex), indexMode);

			parent.BindingContext = next;

			Assert.Same(changeIndex ? next.Items : previous.Items, itemsAtContextChange);
			Assert.Same(next.Items, picker.ItemsSource);
			if (bindItem || bindIndex)
			{
				Assert.Equal(next.SelectedItem, picker.SelectedItem);
				Assert.Equal(next.SelectedIndex, picker.SelectedIndex);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		[InlineData(false, true, true, true)]
		[InlineData(false, true, true, true, true)]
		[InlineData(false, true, true, true, false, true)]
		public void OutputItemSetterCanSelectAnotherItemDuringReattachment(bool typed, bool composite = false, bool twoChildren = false,
			bool independentChild = false, bool nested = false, bool ancestorOutput = false)
		{
			var picker = new Picker { Items = { "A", "B" } };
			var previous = new OutputSelection();
			var next = new OutputSelection();
			next.Changed = item =>
			{
				if (item == "B")
					picker.SelectedIndex = 0;
			};
			picker.BindingContext = previous;
			BindingBase itemBinding = typed
				? new TypedBinding<OutputSelection, string>(model => (model.Item, true), (model, item) => model.Item = item, null)
					{ Mode = BindingMode.OneWayToSource }
				: new Binding(nameof(OutputSelection.Item), BindingMode.OneWayToSource);
			var independent = new OutputSelection();
			var parent = ancestorOutput ? new ContentView { Content = picker, BindingContext = independent } : null;
			var observedOutputs = new List<string>();
			independent.Changed = observedOutputs.Add;
			if (composite)
			{
				var bindings = new List<BindingBase> { itemBinding };
				if (twoChildren)
				{
					var otherItem = new Binding(nameof(OutputSelection.OtherItem), BindingMode.OneWayToSource);
					BindingBase existingSource = ancestorOutput
						? new TypedBinding<OutputSelection, string>(model => (model.Item, true), (model, item) => model.Item = item, null)
						{
							Mode = BindingMode.OneWayToSource,
							Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(OutputSelection))
						}
						: new Binding(nameof(OutputSelection.Item), BindingMode.OneWayToSource, source: independent);
					if (nested)
						bindings.Add(CreateOutputBinding([otherItem, existingSource], independentOutput: true));
					else
					{
						bindings.Add(otherItem);
						if (independentChild)
							bindings.Add(existingSource);
					}
				}
				itemBinding = CreateOutputBinding(bindings, independentOutput: independentChild && !nested);
			}
			picker.SetBinding(Picker.SelectedItemProperty, itemBinding);
			picker.SelectedIndex = 1;
			var outgoingWrites = previous.Writes;
			var independentWrites = independent.Writes;
			observedOutputs.Clear();

			picker.BindingContext = next;

			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal("B", previous.Item);
			Assert.Equal(outgoingWrites, previous.Writes);
			Assert.Equal("A", next.Item);
			Assert.Equal(2, next.Writes);
			if (twoChildren)
			{
				Assert.Equal("B", previous.OtherItem);
				Assert.Equal("A", next.OtherItem);
			}
			if (independentChild)
			{
				Assert.StartsWith("A:", independent.Item, StringComparison.Ordinal);
				if (ancestorOutput)
					Assert.Equal(independent.Item, Assert.Single(observedOutputs.Distinct()));
				else
					Assert.Equal(independentWrites + 1, independent.Writes);
			}
			GC.KeepAlive(parent);

			static MultiBinding CreateOutputBinding(IList<BindingBase> bindings, bool independentOutput) => new()
			{
				Bindings = bindings,
				Mode = BindingMode.OneWayToSource,
				Converter = independentOutput ? new IndependentOutputConverter() : new PickerItemConverter()
			};
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, true)]
		[InlineData(false, true, true)]
		public void OutputIndexMultiBindingReplaysSelectionAfterContextReattaches(bool includeIndependentOutput, bool useAncestor = false,
			bool nested = false)
		{
			var previous = new PickerSelectionContext(null) { Caption = "Previous" };
			var next = new PickerSelectionContext(null) { Caption = "Next" };
			var independent = new OutputSelection();
			var picker = new Picker();
			var parent = useAncestor ? new ContentView { Content = picker, BindingContext = previous } : null;
			if (!useAncestor)
				picker.BindingContext = previous;
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			int? indexAtContextChange = null;
			picker.BindingContextChanged += (_, _) => indexAtContextChange = next.SelectedIndex;
			BindingBase child = useAncestor
				? new TypedBinding<PickerSelectionContext, int>(model => (model.SelectedIndex, true),
					(model, index) => model.SelectedIndex = index, null)
				{
					Mode = BindingMode.OneWayToSource,
					Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
				}
				: new Binding(nameof(PickerSelectionContext.SelectedIndex), BindingMode.OneWayToSource);
			var output = new MultiBinding
			{
				Mode = BindingMode.OneWayToSource,
				Bindings = includeIndependentOutput
					? [child, new Binding(nameof(OutputSelection.Item), BindingMode.OneWayToSource, source: independent)]
					: [child],
				Converter = includeIndependentOutput ? new IndependentOutputConverter() : new PickerItemConverter()
			};
			picker.SetBinding(Picker.SelectedIndexProperty, nested
				? new MultiBinding { Mode = BindingMode.OneWayToSource, Bindings = [output], Converter = new PickerItemConverter() }
				: output);
			picker.Items.Add("A");
			picker.Items.Add("B");
			picker.SelectedIndex = 1;
			var outgoingWrites = previous.IndexWrites;
			var independentWrites = independent.Writes;
			picker.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Picker.Title))
					picker.SelectedIndex = 0;
			};

			if (useAncestor)
				parent.BindingContext = next;
			else
				picker.BindingContext = next;

			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal(0, next.SelectedIndex);
			Assert.Equal(1, previous.SelectedIndex);
			Assert.Equal(outgoingWrites, previous.IndexWrites);
			if (useAncestor)
				Assert.Equal(-1, indexAtContextChange);
			if (includeIndependentOutput)
			{
				Assert.StartsWith("0:", independent.Item, StringComparison.Ordinal);
				Assert.Equal(independentWrites + 1, independent.Writes);
			}
		}

		[Fact]
		public void OutputItemMultiBindingReplaysSelectionAfterAncestorSourcesReattach()
		{
			var picker = new Picker { Items = { "A", "B" } };
			var previous = new OutputSelection();
			var next = new OutputSelection
			{
				Changed = item =>
				{
					if (item == "B")
						picker.SelectedIndex = 0;
				}
			};
			var parent = new ContentView { BindingContext = previous, Content = picker };
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Mode = BindingMode.OneWayToSource,
				Bindings = [CreateChild(), CreateChild()],
				Converter = new PickerItemConverter()
			});
			picker.SelectedIndex = 1;
			var outgoingWrites = previous.Writes;

			parent.BindingContext = next;

			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			Assert.Equal("A", next.Item);
			Assert.Equal("B", previous.Item);
			Assert.Equal(outgoingWrites, previous.Writes);

			static BindingBase CreateChild() => new TypedBinding<OutputSelection, string>(
				model => (model.Item, true), (model, item) => model.Item = item, null)
			{
				Mode = BindingMode.OneWayToSource,
				Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(OutputSelection))
			};
		}

		sealed class IndependentOutputConverter : IMultiValueConverter
		{
			int _conversion;

			public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) => values[0];

			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
			{
				var values = Enumerable.Repeat(value, targetTypes.Length).ToArray();
				values[^1] = $"{value}:{++_conversion}";
				return values;
			}
		}

		sealed class OutputSelection
		{
			string _item;
			public Action<string> Changed { get; set; }
			public int Writes { get; private set; }
			public string OtherItem { get; set; }
			public string Item
			{
				get => _item;
				set
				{
					_item = value;
					Writes++;
					Changed?.Invoke(value);
				}
			}
		}

		[Theory]
		[InlineData(BindingMode.OneWayToSource, false, false, false)]
		[InlineData(BindingMode.TwoWay, true, false, false)]
		[InlineData(BindingMode.TwoWay, true, true, false)]
		[InlineData(BindingMode.TwoWay, true, false, true)]
		[InlineData(BindingMode.TwoWay, true, true, true)]
		[InlineData(BindingMode.TwoWay, false, false, false, true)]
		[InlineData(BindingMode.TwoWay, true, false, true, true)]
		[InlineData(BindingMode.TwoWay, true, true, true, true)]
		[InlineData(BindingMode.TwoWay, true, false, true, false, true)]
		[InlineData(BindingMode.TwoWay, true, true, true, false, true)]
		[InlineData(BindingMode.TwoWay, true, false, true, true, true)]
		public void ManualIndexDuringRebindingDoesNotWriteToOutgoingItemSource(BindingMode mode, bool multiBinding,
			bool nested, bool includeExplicitSource, bool ancestor = false, bool typed = false)
		{
			var picker = new Picker();
			var owner = ancestor ? new ContentView { Content = picker } : (BindableObject)picker;
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var childMode = multiBinding ? BindingMode.Default : mode;
			var source = ancestor
				? new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
				: null;
			BindingBase itemBinding = typed
				? new TypedBinding<PickerSelectionContext, string>(
					model => (model.SelectedItem, true), (model, item) => model.SelectedItem = item, null)
				{
					Mode = childMode,
					Source = source
				}
				: new Binding(nameof(PickerSelectionContext.SelectedItem), childMode, source: source);
			var explicitSource = new PickerSelectionContext(null, "Y");
			if (multiBinding)
			{
				itemBinding = includeExplicitSource
					? WrapItemBinding(itemBinding, new Binding(nameof(PickerSelectionContext.SelectedItem), source: explicitSource))
					: WrapItemBinding(itemBinding);
				if (nested)
					itemBinding = WrapItemBinding(itemBinding);
			}
			picker.SetBinding(Picker.SelectedItemProperty, itemBinding);
			var previous = new PickerSelectionContext(new[] { "A", "X", "Y" }, "Y") { Caption = "First" };
			owner.BindingContext = previous;
			if (mode == BindingMode.OneWayToSource)
				picker.SelectedIndex = 2;
			Assert.Equal("Y", picker.SelectedItem);
			var previousWrites = previous.ChangedItemWrites;
			string incomingItem = mode == BindingMode.TwoWay ? "B" : "C";
			var next = new PickerSelectionContext(new[] { "B", "C" }, incomingItem) { Caption = "Second" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					picker.SelectedIndex = 0;
					Assert.Equal("Y", previous.SelectedItem);
					Assert.Equal(incomingItem, next.SelectedItem);
					Assert.Equal(0, next.ChangedItemWrites);
					if (includeExplicitSource)
						Assert.Equal("B", explicitSource.SelectedItem);
				}
			};

			owner.BindingContext = next;

			Assert.Equal("Y", previous.SelectedItem);
			Assert.Equal(previousWrites, previous.ChangedItemWrites);
			Assert.Equal("B", next.SelectedItem);
			if (includeExplicitSource)
				Assert.Equal("B", explicitSource.SelectedItem);
			Assert.Equal("B", picker.SelectedItem);
			picker.SelectedIndex = 1;
			Assert.Equal("C", next.SelectedItem);
			Assert.Equal("Y", previous.SelectedItem);

			static MultiBinding WrapItemBinding(params BindingBase[] children) => new()
			{
				Bindings = children,
				Mode = BindingMode.TwoWay,
				Converter = new PickerItemConverter()
			};
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ManualItemDuringRebindingWritesOnlyToIndependentSources(bool explicitBinding)
		{
			var picker = new Picker();
			var previous = new PickerSelectionContext(new[] { "A", "X", "Y" }, "Y") { Caption = "First" };
			var independentSource = new PickerSelectionContext(null, "Y");
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			picker.SetBinding(Picker.SelectedItemProperty, new Binding(nameof(PickerSelectionContext.SelectedItem),
				BindingMode.TwoWay, source: explicitBinding ? independentSource : null));
			picker.BindingContext = previous;
			Assert.Equal("Y", picker.SelectedItem);
			var previousWrites = previous.ItemWrites;
			var next = new PickerSelectionContext(new[] { "B", "C" }, "B") { Caption = "Second" };
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName != nameof(Picker.Title))
					return;

				picker.SelectedItem = "C";
				Assert.Equal("C", picker.SelectedItem);
				Assert.Equal(explicitBinding ? "C" : "Y", independentSource.SelectedItem);
				Assert.Equal("Y", previous.SelectedItem);
				Assert.Equal(0, next.ItemWrites);
			};

			picker.BindingContext = next;

			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal("Y", previous.SelectedItem);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal(explicitBinding ? "C" : "B", picker.SelectedItem);
		}

		sealed class PickerItemConverter(int sourceIndex = 0, bool skipOtherSources = false, Action<object[]> observe = null) : IMultiValueConverter
		{
			public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
			{
				observe?.Invoke(values);
				return values[sourceIndex];
			}

			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
				skipOtherSources
					? Enumerable.Range(0, targetTypes.Length).Select(i => i == sourceIndex ? value : Binding.DoNothing).ToArray()
					: Enumerable.Repeat(value, targetTypes.Length).ToArray();
		}

		[Fact]
		public void ManualIndexDuringRebindingWritesToAlreadyAttachedTwoWayItemBinding()
		{
			var picker = new Picker();
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(PickerSelectionContext.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(PickerSelectionContext.SelectedItem), BindingMode.TwoWay);
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			var previous = new PickerSelectionContext(new[] { "A", "X", "Y" }, "Y") { Caption = "First" };
			picker.BindingContext = previous;
			Assert.Equal("Y", picker.SelectedItem);
			var next = new PickerSelectionContext(new[] { "B", "C" }, "C") { Caption = "Second" };
			int writesInCallback = 0;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
				{
					picker.SelectedIndex = 0;
					writesInCallback = next.ChangedItemWrites;
				}
			};

			picker.BindingContext = next;

			Assert.Equal("Y", previous.SelectedItem);
			Assert.Equal(0, previous.ChangedItemWrites);
			Assert.Equal("B", next.SelectedItem);
			Assert.Equal(1, writesInCallback);
			Assert.Equal(1, next.ChangedItemWrites);
			Assert.Equal("B", picker.SelectedItem);
		}

		[Fact]
		public void IndexSetFromLaterTitleBindingDoesNotWriteToOutgoingCompositeAncestor()
		{
			var picker = new Picker { Items = { "A", "B" } };
			var previous = new PickerSelectionContext(null, "A") { Caption = "First" };
			var incoming = new PickerSelectionContext(null, "B") { Caption = "Second" };
			var parent = new ContentView { BindingContext = previous, Content = picker };
			picker.SetBinding(Picker.SelectedItemProperty, new MultiBinding
			{
				Mode = BindingMode.TwoWay,
				Bindings =
				[
					new TypedBinding<PickerSelectionContext, string>(
						model => (model.SelectedItem, true), (model, item) => model.SelectedItem = item, null)
					{
						Mode = BindingMode.TwoWay,
						Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(PickerSelectionContext))
					}
				],
				Converter = new PickerItemConverter()
			});
			picker.SetBinding(Picker.TitleProperty, nameof(PickerSelectionContext.Caption));
			Assert.Equal((0, (object)"A"), (picker.SelectedIndex, picker.SelectedItem));
			var previousWrites = previous.ItemWrites;
			picker.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Picker.Title))
					picker.SelectedIndex = 1;
			};

			parent.BindingContext = incoming;

			Assert.Equal(previousWrites, previous.ItemWrites);
			Assert.Equal("A", previous.SelectedItem);
			Assert.Equal("B", incoming.SelectedItem);
			Assert.Equal((1, (object)"B"), (picker.SelectedIndex, picker.SelectedItem));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ChangingBindingContextDoesNotClampBoundIndexToPreviousItems(bool attachHandler)
		{
			var picker = CreatePickerWithSelectionBindings(Picker.SelectedIndexProperty, bindSelectionFirst: true);
			var previous = new PickerSelectionContext(new[] { "A", "B" }, selectedIndex: 0);
			picker.BindingContext = previous;
			Assert.Equal(0, picker.SelectedIndex);

			if (attachHandler)
				AttachPickerReloadHandler(picker);

			var notifications = new List<int>();
			picker.SelectedIndexChanged += (_, _) => notifications.Add(picker.SelectedIndex);
			var next = new PickerSelectionContext(new[] { "B", "C", "D" }, selectedIndex: 2);
			picker.BindingContext = next;

			Assert.Equal(2, picker.SelectedIndex);
			Assert.Equal("D", picker.SelectedItem);
			Assert.Equal(2, next.SelectedIndex);
			Assert.Equal(0, previous.SelectedIndex);
			Assert.Equal(new[] { 2 }, notifications);
		}
	}
}
