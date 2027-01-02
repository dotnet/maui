using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class PickerTests : BaseTestFixture
	{
		[Fact]
		public void ChangingPresentationModeNotifiesHandlerWithoutChangingSelection()
		{
			var picker = new Picker { ItemsSource = new[] { "One", "Two" }, SelectedIndex = 1 };
			var handler = Substitute.For<IViewHandler>();
			picker.Handler = handler;
			var selectionChanges = 0;
			picker.SelectedIndexChanged += (_, _) => selectionChanges++;

			picker.PresentationMode = PickerPresentationMode.Menu;

			Assert.Equal(PickerPresentationMode.Menu, ((IPicker)picker).PresentationMode);
			handler.Received().UpdateValue(nameof(IPicker.PresentationMode));
			Assert.Equal(1, picker.SelectedIndex);
			Assert.Equal("Two", picker.SelectedItem);
			Assert.Equal(0, selectionChanges);

			picker.ClearValue(Picker.PresentationModeProperty);
			Assert.Equal(PickerPresentationMode.Default, ((IPicker)picker).PresentationMode);
			Assert.Equal("Two", picker.SelectedItem);
		}

		[Fact]
		public void InvalidPresentationModeIsRejected()
		{
			var picker = new Picker();
			picker.PresentationMode = (PickerPresentationMode)42;
			Assert.Equal(PickerPresentationMode.Default, picker.PresentationMode);
		}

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

		class ClearSelectionBindingContext : BindableObject
		{
			int _selectedIndex = -1;
			object _selectedItem;

			public int SelectedIndex
			{
				get => _selectedIndex;
				set
				{
					if (_selectedIndex == value)
						return;
					_selectedIndex = value;
					OnPropertyChanged();
				}
			}

			public object SelectedItem
			{
				get => _selectedItem;
				set
				{
					if (Equals(_selectedItem, value))
						return;
					_selectedItem = value;
					OnPropertyChanged();
				}
			}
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
		public void ClearButtonIsOptIn()
		{
			var picker = new Picker { Items = { "One" }, SelectedIndex = 0 };

			Assert.False(picker.IsClearButtonVisible);
			Assert.False(((IPicker)picker).ShouldShowClearButton());
			Assert.False(((IPicker)picker).ClearSelection());
			Assert.Equal(0, picker.SelectedIndex);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearSelectionPreservesOpenStateAndBindings(bool isOpen)
		{
			var context = new ClearSelectionBindingContext { SelectedIndex = 1, SelectedItem = "Two" };
			var picker = new Picker
			{
				ItemsSource = new[] { "One", "Two" },
				IsClearButtonVisible = true,
				IsOpen = isOpen
			};
			picker.SetBinding(Picker.SelectedIndexProperty,
				new Binding(nameof(Picker.SelectedIndex), source: context, mode: BindingMode.TwoWay));
			picker.SetBinding(Picker.SelectedItemProperty,
				new Binding(nameof(Picker.SelectedItem), source: context, mode: BindingMode.TwoWay));
			var changes = 0;
			picker.SelectedIndexChanged += (_, _) => changes++;

			Assert.True(((IPicker)picker).ClearSelection());

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.Equal(isOpen, picker.IsOpen);
			Assert.Equal(-1, context.SelectedIndex);
			Assert.Null(context.SelectedItem);
			Assert.Equal(1, changes);
			Assert.False(((IPicker)picker).ShouldShowClearButton());
			Assert.False(((IPicker)picker).ClearSelection());
			Assert.Equal(1, changes);

			context.SelectedIndex = 0;
			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal("One", picker.SelectedItem);
			Assert.True(((IPicker)picker).ShouldShowClearButton());
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearSelectionDoesNotSelectNullItem(bool selectNull)
		{
			var picker = new Picker
			{
				ItemsSource = new object[] { null, "Two" },
				IsClearButtonVisible = true,
				SelectedIndex = selectNull ? 0 : 1
			};
			var changes = 0;
			picker.SelectedIndexChanged += (_, _) => changes++;

			Assert.True(((IPicker)picker).ClearSelection());

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.Equal(1, changes);
		}

		[Fact]
		public void SettingSelectedItemToNullSelectsNullRowWhenClearButtonIsDisabled()
		{
			var picker = new Picker { ItemsSource = new object[] { null, "Two" } };
			var missingItem = new object();
			picker.SelectedItem = missingItem;
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Same(missingItem, picker.SelectedItem);
			var changes = 0;
			picker.SelectedIndexChanged += (_, _) => changes++;

			picker.SelectedItem = null;

			Assert.Equal(0, picker.SelectedIndex);
			Assert.Equal(1, changes);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SettingSelectedItemToNullClearsSelectedIndexAndBindings(bool isClearButtonVisible)
		{
			var context = new ClearSelectionBindingContext { SelectedIndex = 1, SelectedItem = "Two" };
			var picker = new Picker
			{
				ItemsSource = new[] { "One", "Two" },
				IsClearButtonVisible = isClearButtonVisible
			};
			picker.SetBinding(Picker.SelectedIndexProperty,
				new Binding(nameof(Picker.SelectedIndex), source: context, mode: BindingMode.TwoWay));
			picker.SetBinding(Picker.SelectedItemProperty,
				new Binding(nameof(Picker.SelectedItem), source: context, mode: BindingMode.TwoWay));
			var changes = 0;
			picker.SelectedIndexChanged += (_, _) => changes++;

			picker.SelectedItem = null;

			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.Equal(-1, context.SelectedIndex);
			Assert.Null(context.SelectedItem);
			Assert.Equal(1, changes);
		}

		[Fact]
		public void DisabledPickerCannotBeCleared()
		{
			var picker = new Picker
			{
				Items = { "One" },
				SelectedIndex = 0,
				IsClearButtonVisible = true,
				IsEnabled = false
			};

			Assert.False(((IPicker)picker).ClearSelection());
			Assert.Equal(0, picker.SelectedIndex);
		}

		[Fact]
		public void ClearSelectionDoesNotMapControlsPickerTwice()
		{
			var picker = new Picker { Items = { "One" }, SelectedIndex = 0, IsClearButtonVisible = true };
			var handler = Substitute.For<IViewHandler>();
			picker.Handler = handler;

			Assert.True(((IPicker)picker).ClearSelection());

			handler.Received(1).UpdateValue(nameof(IPicker.SelectedIndex));
		}

		[Fact]
		public void ClearButtonVisibilityTracksSelectionAndConfiguration()
		{
			var picker = new Picker { Items = { string.Empty }, IsClearButtonVisible = true };
			Assert.False(((IPicker)picker).ShouldShowClearButton());

			picker.SelectedIndex = 0;
			Assert.True(((IPicker)picker).ShouldShowClearButton());
			picker.IsClearButtonVisible = false;
			Assert.False(((IPicker)picker).ShouldShowClearButton());
			Assert.Equal(0, picker.SelectedIndex);

			picker.IsClearButtonVisible = true;
			picker.Items.Clear();
			Assert.False(((IPicker)picker).ShouldShowClearButton());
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

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void AttachingHandlerKeepsBoundSelectedItemUntilEmptySourceLoads(bool replaceSource)
		{
			var selected = new object();
			var context = new PickerTestsBindingContext
			{
				Items = new ObservableCollection<object>(),
				SelectedItem = selected
			};
			var picker = new Picker { BindingContext = context };
			picker.SetBinding(Picker.ItemsSourceProperty, nameof(context.Items));
			picker.SetBinding(Picker.SelectedItemProperty, nameof(context.SelectedItem));

			picker.Handler = Substitute.For<IViewHandler>();

			Assert.Same(selected, context.SelectedItem);
			Assert.Same(selected, picker.SelectedItem);
			Assert.Equal(-1, picker.SelectedIndex);

			if (replaceSource)
				picker.ItemsSource = new[] { new object(), selected };
			else
			{
				context.Items.Add(new object());
				context.Items.Add(selected);
			}

			Assert.Equal(1, picker.SelectedIndex);
			Assert.Same(selected, picker.SelectedItem);
			Assert.Same(selected, context.SelectedItem);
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
	}
}
