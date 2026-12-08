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
		[Theory]
		[InlineData(NotifyCollectionChangedAction.Add, 1, 0)]
		[InlineData(NotifyCollectionChangedAction.Add, 3, 0)]
		[InlineData(NotifyCollectionChangedAction.Remove, 0, 1)]
		[InlineData(NotifyCollectionChangedAction.Remove, 0, 3)]
		[InlineData(NotifyCollectionChangedAction.Replace, 1, 1)]
		[InlineData(NotifyCollectionChangedAction.Replace, 2, 1)]
		[InlineData(NotifyCollectionChangedAction.Move, 0, 0)]
		public void IncrementalNotificationsDoNotEnumerateSource(NotifyCollectionChangedAction action, int added, int removed)
		{
			var source = new NotifyingEnumerable();
			var indicator = new IndicatorView { ItemsSource = source };
			Assert.Equal(source.Items.Count, indicator.Count);
			indicator.Count = 100;
			source.Enumerations = 0;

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
		public void ResetRecountsSourceBeforeFurtherIncrementalNotifications()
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
			Assert.Equal(0, source.Enumerations);
		}

		[Fact]
		public void ReplacingSourceResetsIncrementalCountAndUnsubscribesOldSource()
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
