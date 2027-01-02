using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class IndicatorViewTests : BaseTestFixture
	{
		[Fact]
		public void ShapeClassificationHonorsSubclassThatReimplementsInterface()
		{
			IIndicatorView indicator = new CustomShapeIndicatorView();
			Assert.False(indicator.IsCircleShape());
		}

		[Theory]
		[InlineData(4)]
		[InlineData(3)]
		[InlineData(0)]
		public void NestedResetBeforeAddNotificationUsesCurrentSourceCount(int countAfterReset)
		{
			var source = new NotifyingEnumerable();
			bool resetPending = true;
			source.CollectionChanged += (_, args) =>
			{
				if (args.Action != NotifyCollectionChangedAction.Add || !resetPending)
					return;

				resetPending = false;
				source.Items.RemoveRange(countAfterReset, source.Items.Count - countAfterReset);
				source.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
			};
			var indicator = new IndicatorView { ItemsSource = source };
			var notifiedCounts = new List<int>();
			indicator.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(IndicatorView.Count))
					notifiedCounts.Add(indicator.Count);
			};

			source.Items.Add("four");
			source.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "four", 3));

			Assert.Equal(countAfterReset, indicator.Count);
			if (countAfterReset == 3)
				Assert.Empty(notifiedCounts);
			else
				Assert.Equal(new[] { countAfterReset }, notifiedCounts);

			source.Items.Add("new");
			source.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "new", countAfterReset));

			Assert.Equal(countAfterReset + 1, indicator.Count);
		}

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Add, 1, 0)]
		[InlineData(NotifyCollectionChangedAction.Add, 3, 0)]
		[InlineData(NotifyCollectionChangedAction.Remove, 0, 1)]
		[InlineData(NotifyCollectionChangedAction.Remove, 0, 3)]
		[InlineData(NotifyCollectionChangedAction.Replace, 1, 1)]
		[InlineData(NotifyCollectionChangedAction.Replace, 2, 1)]
		[InlineData(NotifyCollectionChangedAction.Move, 0, 0)]
		public void CountableSourceNotificationsDoNotEnumerateSource(NotifyCollectionChangedAction action, int added, int removed)
		{
			var source = new CountableNotifyingEnumerable();
			var indicator = new IndicatorView { ItemsSource = source };
			Assert.Equal(source.Items.Count, indicator.Count);
			Assert.Equal(0, source.Enumerations);
			indicator.Count = 100;

			var newItems = new string[added];
			var oldItems = source.Items.GetRange(0, removed).ToArray();
			NotifyCollectionChangedEventArgs args;
			if (action == NotifyCollectionChangedAction.Move)
			{
				var item = source.Items[0];
				source.Items.RemoveAt(0);
				source.Items.Insert(1, item);
				args = new NotifyCollectionChangedEventArgs(action, item, 1, 0);
			}
			else
			{
				source.Items.RemoveRange(0, removed);
				source.Items.InsertRange(0, newItems);
				args = action switch
				{
					NotifyCollectionChangedAction.Add => new NotifyCollectionChangedEventArgs(action, newItems, 0),
					NotifyCollectionChangedAction.Remove => new NotifyCollectionChangedEventArgs(action, oldItems, 0),
					_ => new NotifyCollectionChangedEventArgs(action, newItems, oldItems, 0),
				};
			}

			source.Notify(args);

			Assert.Equal(source.Items.Count, indicator.Count);
			Assert.Equal(0, source.Enumerations);
		}

		[Fact]
		public void ResetAndAddRecountEnumerableSource()
		{
			var source = new NotifyingEnumerable();
			var indicator = new IndicatorView { ItemsSource = source };
			source.Items.Clear();
			source.Enumerations = 0;

			source.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));

			Assert.Equal(0, indicator.Count);
			Assert.Equal(1, source.Enumerations);
			source.Enumerations = 0;
			source.Items.Add("new");
			source.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "new", 0));
			Assert.Equal(1, indicator.Count);
			Assert.Equal(1, source.Enumerations);
		}

		[Fact]
		public void CountNeutralChangesDoNotReenumerateSource()
		{
			var source = new NotifyingEnumerable();
			var indicator = new IndicatorView { ItemsSource = source };
			source.Enumerations = 0;

			source.Items.Reverse();
			source.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, "one", 2, 0));
			source.Items[0] = "replaced";
			source.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, "replaced", "three", 0));

			Assert.Equal(3, indicator.Count);
			Assert.Equal(0, source.Enumerations);

			// A Replace whose item counts differ changes the count, so it must recount.
			source.Items.Add("four");
			source.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, new List<string> { "replaced", "four" }, new List<string> { "replaced" }, 0));
			Assert.Equal(4, indicator.Count);
			Assert.Equal(1, source.Enumerations);
		}

		[Fact]
		public void CountNeutralChangeRecountsAfterCountWasOverwritten()
		{
			var source = new NotifyingEnumerable();
			var indicator = new IndicatorView { ItemsSource = source };
			indicator.Count = 10;

			source.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, "one", 2, 0));

			Assert.Equal(3, indicator.Count);
		}

		[Fact]
		public void StaleMoveAfterNestedAddKeepsCurrentCount()
		{
			var source = new NotifyingEnumerable();
			var indicator = new IndicatorView();
			var nested = false;
			source.CollectionChanged += (_, args) =>
			{
				if (nested || args.Action != NotifyCollectionChangedAction.Move)
					return;
				nested = true;
				source.Items.Add("four");
				source.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "four", 3));
			};
			indicator.ItemsSource = source;

			source.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, "one", 2, 0));

			Assert.Equal(4, indicator.Count);
		}

		[Fact]
		public void ForwardingSourceUsesPublisherNotificationCount()
		{
			var source = new MenuItemCollection
			{
				new MenuItem(),
				new MenuItem(),
				new MenuItem(),
			};
			var indicator = new IndicatorView { ItemsSource = source };
			var notifiedCounts = new List<int>();
			indicator.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(IndicatorView.Count))
					notifiedCounts.Add(indicator.Count);
			};

			source.Add(new MenuItem());
			source.Clear();

			Assert.Equal(0, indicator.Count);
			Assert.Equal(new[] { 4, 0 }, notifiedCounts);
		}

		[Fact]
		public void ForwardingSourceCountsItselfWhenPublisherIsNotEnumerable()
		{
			var source = new ForwardingNotifyingEnumerable();
			var indicator = new IndicatorView { ItemsSource = source };

			source.Add("four");

			Assert.Equal(4, indicator.Count);
		}

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Move)]
		[InlineData(NotifyCollectionChangedAction.Replace)]
		public void CountNeutralForwardedChangeRecountsEnumerablePublisher(NotifyCollectionChangedAction action)
		{
			var publisher = new NotifyingEnumerable();
			var indicator = new IndicatorView { ItemsSource = new EnumerablePublisherWrapper(publisher) };
			Assert.Equal(2, indicator.Count);

			for (int i = 0; i < 2; i++)
			{
				if (action == NotifyCollectionChangedAction.Move)
				{
					int oldIndex = i == 0 ? 0 : 2;
					int newIndex = 2 - oldIndex;
					string item = publisher.Items[oldIndex];
					publisher.Items.RemoveAt(oldIndex);
					publisher.Items.Insert(newIndex, item);
					publisher.Notify(new NotifyCollectionChangedEventArgs(action, item, newIndex, oldIndex));
				}
				else
				{
					string oldItem = publisher.Items[0];
					string newItem = i == 0 ? "replacement" : "one";
					publisher.Items[0] = newItem;
					publisher.Notify(new NotifyCollectionChangedEventArgs(action, newItem, oldItem, 0));
				}

				Assert.Equal(3, indicator.Count);
				Assert.Equal(1, publisher.Enumerations);
			}
		}

		[Fact]
		public void ReplacingSourceUpdatesCountAndUnsubscribesOldSource()
		{
			var first = new NotifyingEnumerable();
			var second = new NotifyingEnumerable();
			second.Items.Add("four");
			var indicator = new IndicatorView { ItemsSource = first };
			indicator.ItemsSource = second;
			Assert.Equal(4, indicator.Count);

			first.Items.Clear();
			first.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
			Assert.Equal(4, indicator.Count);

			second.Items.Add("five");
			second.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "five", 4));
			Assert.Equal(5, indicator.Count);

			indicator.ItemsSource = null;
			Assert.Equal(0, indicator.Count);
			second.Items.Clear();
			second.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
			Assert.Equal(0, indicator.Count);
		}

		[Fact]
		public void SourceCanChangeDuringCountNotification()
		{
			var first = new NotifyingEnumerable();
			var second = new NotifyingEnumerable();
			var indicator = new IndicatorView { ItemsSource = first };
			indicator.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(IndicatorView.Count) && ReferenceEquals(indicator.ItemsSource, first))
					indicator.ItemsSource = second;
			};

			first.Items.Add("four");
			first.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "four", 3));
			Assert.Same(second, indicator.ItemsSource);
			Assert.Equal(3, indicator.Count);

			second.Items.Add("new");
			second.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "new", 3));
			Assert.Equal(4, indicator.Count);
		}

		[Fact]
		public void SourceCanChangeBeforeViewHandlesCollectionNotification()
		{
			var first = new NotifyingEnumerable();
			var second = new NotifyingEnumerable();
			var indicator = new IndicatorView();
			first.CollectionChanged += (_, _) => indicator.ItemsSource = second;
			indicator.ItemsSource = first;

			first.Items.Add("four");
			first.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "four", 3));

			Assert.Same(second, indicator.ItemsSource);
			Assert.Equal(3, indicator.Count);
		}

		sealed class CustomShapeIndicatorView : IndicatorView, IIndicatorView
		{
			Graphics.IShape IIndicatorView.IndicatorsShape => new Controls.Shapes.Rectangle();
		}

		class NotifyingEnumerable : IEnumerable, INotifyCollectionChanged
		{
			public List<string> Items { get; } = new List<string> { "one", "two", "three" };
			public int Enumerations { get; set; }
			public event NotifyCollectionChangedEventHandler CollectionChanged;

			public void Notify(NotifyCollectionChangedEventArgs args) => CollectionChanged?.Invoke(this, args);

			public IEnumerator GetEnumerator()
			{
				Enumerations++;
				return Items.GetEnumerator();
			}
		}

		sealed class ForwardingNotifyingEnumerable : IEnumerable, INotifyCollectionChanged
		{
			readonly CollectionChangePublisher _publisher = new();
			readonly List<string> _items = new() { "one", "two", "three" };

			public event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => _publisher.CollectionChanged += value;
				remove => _publisher.CollectionChanged -= value;
			}

			public void Add(string item)
			{
				_items.Add(item);
				_publisher.Notify(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item, _items.Count - 1));
			}

			public IEnumerator GetEnumerator() => _items.GetEnumerator();
		}

		sealed class CollectionChangePublisher : INotifyCollectionChanged
		{
			public event NotifyCollectionChangedEventHandler CollectionChanged;
			public void Notify(NotifyCollectionChangedEventArgs args) => CollectionChanged?.Invoke(this, args);
		}

		sealed class EnumerablePublisherWrapper(NotifyingEnumerable publisher) : IEnumerable, INotifyCollectionChanged
		{
			public event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => publisher.CollectionChanged += value;
				remove => publisher.CollectionChanged -= value;
			}

			public IEnumerator GetEnumerator() => new[] { "one", "two" }.GetEnumerator();
		}

		sealed class CountableNotifyingEnumerable : NotifyingEnumerable, IReadOnlyCollection<string>
		{
			public int Count => Items.Count;

			IEnumerator<string> IEnumerable<string>.GetEnumerator() => (IEnumerator<string>)GetEnumerator();
		}

		[Fact]
		public void IndicatorStackLayoutNoItems_ResetIndicators_ShouldHaveNoChildren()
		{
			// Arrange
			var indicatorView = new IndicatorView();
			var indicatorStackLayout = new IndicatorStackLayout(indicatorView);

			// Act
			indicatorStackLayout.ResetIndicators();

			// Assert
			Assert.Empty(indicatorStackLayout.Children);
		}

		[Fact]
		public void IndicatorStackLayoutWithItems_ResetIndicators_ShouldBindChildren()
		{
			// Arrange
			var indicatorView = new IndicatorView() { ItemsSource = new List<string> { "item1", "item2" } };
			var indicatorStackLayout = new IndicatorStackLayout(indicatorView);

			// Act
			indicatorStackLayout.ResetIndicators();

			// Assert
			Assert.Equal(2, indicatorStackLayout.Children.Count);
		}

		[Theory]
		[InlineData(1, 2)]
		[InlineData(0, 2)]
		[InlineData(-2, 2)]
		public void IndicatorStackLayout_ResetIndicatorCount_ShouldBindChildren(int oldCount, int expected)
		{
			// Arrange
			var indicatorView = new IndicatorView() { ItemsSource = new List<string> { "item1", "item2" } };
			var indicatorStackLayout = new IndicatorStackLayout(indicatorView);
			Assert.Empty(indicatorStackLayout.Children);

			// Act
			indicatorStackLayout.ResetIndicatorCount(oldCount);

			// Assert
			Assert.Equal(expected, indicatorStackLayout.Children.Count);
		}

		[Fact]
		public void IndicatorLayout_ShouldBeRemovedWhenIndicatorTemplateIsNulled()
		{
			// Arrange
			var indicatorView = new IndicatorView() { ItemsSource = new List<string> { "item1", "item2" } };
			indicatorView.IndicatorTemplate = new DataTemplate();
			Assert.NotNull(indicatorView.IndicatorLayout);

			// Act
			indicatorView.IndicatorTemplate = null;

			//Assert
			Assert.Null(indicatorView.IndicatorLayout);
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task IndicatorViewItemsSourceDoesNotLeak()
		{
			// A long-lived collection - e.g. a ViewModel's items that is also bound to a
			// CarouselView - must not keep every IndicatorView it was assigned to alive.
			var sharedItemsSource = new ObservableCollection<string> { "a", "b", "c" };

			var weakIndicatorView = CreateIndicatorView(sharedItemsSource);

			Assert.False(await weakIndicatorView.WaitForCollect(), "IndicatorView should not be alive!");
			GC.KeepAlive(sharedItemsSource);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateIndicatorView(ObservableCollection<string> itemsSource)
		{
			var indicatorView = new IndicatorView();
			indicatorView.ItemsSource = itemsSource;
			return new WeakReference(indicatorView);
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task ReplacingIndicatorTemplateDoesNotLeakPreviousLayout()
		{
			var indicatorView = new IndicatorView();
			var weakLayout = ReplaceIndicatorTemplate(indicatorView);

			Assert.False(await weakLayout.WaitForCollect(), "The previous IndicatorStackLayout should not be alive!");
			GC.KeepAlive(indicatorView);
		}

		static WeakReference ReplaceIndicatorTemplate(IndicatorView indicatorView)
		{
			indicatorView.IndicatorTemplate = new DataTemplate();
			var oldLayout = Assert.IsType<IndicatorStackLayout>(indicatorView.IndicatorLayout);
			var weakLayout = new WeakReference(oldLayout);

			indicatorView.IndicatorTemplate = new DataTemplate();

			return weakLayout;
		}
	}
}
