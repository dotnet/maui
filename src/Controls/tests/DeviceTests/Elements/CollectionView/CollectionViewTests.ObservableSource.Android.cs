using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class CollectionViewTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task NonListSourceCountAndPositionsFollowChanges(bool observeChanges)
	{
		SetupBuilder();
		await InvokeOnMainThreadAsync(() =>
		{
			var items = new NonListObservableSource();
			items.Items.Add("a");
			items.Items.Add("b");
			var notifier = new MockCollectionChangedNotifier();
			using var source = new ObservableItemsSource(items, Application.Current, notifier)
			{
				HasHeader = true,
				HasFooter = true,
				ObserveChanges = observeChanges
			};

			void Verify(int count, object item, int position)
			{
				Assert.Equal(count + 2, source.Count);
				int enumerations = items.Enumerations;
				Assert.Equal(count + 2, source.Count);
				Assert.Equal(enumerations, items.Enumerations);
				Assert.Equal(position, source.GetPosition(item));
				Assert.Equal(enumerations + 1, items.Enumerations);
				if (position >= 0)
					Assert.Equal(item, source.GetItem(position));
			}

			Verify(2, "b", 2);
			items.Items.Insert(0, "c");
			Verify(3, "b", 3);
			items.Items.Move(2, 0);
			Verify(3, "b", 1);
			items.Items[0] = "d";
			Verify(3, "b", -1);
			Verify(3, "d", 1);
			items.Items.RemoveAt(0);
			Verify(2, "c", 1);
			items.Items.Clear();
			Verify(0, "c", -1);
			items.Items.Add("e");
			Verify(1, "e", 1);
			Assert.Equal(observeChanges ? 2 : 0, notifier.InsertCount);
			Assert.Equal(observeChanges ? 1 : 0, notifier.RemoveCount);
		});
	}

	[Fact]
	public async Task NonListGroupPositionsFollowGroupChanges()
	{
		SetupBuilder();
		await InvokeOnMainThreadAsync(() =>
		{
			var first = new NonListObservableSource();
			var second = new NonListObservableSource();
			first.Items.Add("a");
			second.Items.Add("b");
			var view = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new ObservableCollection<NonListObservableSource> { first, second },
				GroupHeaderTemplate = new DataTemplate(() => new Label())
			};
			using var source = new ObservableGroupedSource(view, new MockCollectionChangedNotifier()) { HasHeader = true };
			Assert.Equal(5, source.Count);
			Assert.Equal(4, source.GetPosition("b"));
			first.Items.Add("c");
			Assert.Equal(6, source.Count);
			Assert.Equal(5, source.GetPosition("b"));
			first.Items.Clear();
			Assert.Equal(4, source.Count);
			Assert.Equal(3, source.GetPosition("b"));
		});
	}

	sealed class NonListObservableSource : IEnumerable, INotifyCollectionChanged
	{
		public ObservableCollection<object> Items { get; } = new();
		public int Enumerations { get; private set; }

		public event NotifyCollectionChangedEventHandler CollectionChanged
		{
			add => Items.CollectionChanged += value;
			remove => Items.CollectionChanged -= value;
		}

		public IEnumerator GetEnumerator()
		{
			Enumerations++;
			return ((IEnumerable)Items).GetEnumerator();
		}
	}
}
