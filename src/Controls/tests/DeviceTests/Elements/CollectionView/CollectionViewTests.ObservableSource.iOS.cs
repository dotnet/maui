using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Handlers.Items2;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class CollectionViewTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task NonListSourceIndexTracksMutationsAndSection(bool items2)
	{
		SetupBuilder();
		await InvokeOnMainThreadAsync(() =>
		{
			var items = new NonListObservableSource();
			items.Items.Add("a");
			items.Items.Add("b");
			using var controller = new UICollectionViewController(new UICollectionViewFlowLayout());
			controller.CollectionView.Hidden = true;
			using ObservableItemsSource source = items2
				? new LoopObservableItemsSource2(items, controller, false, 4)
				: new ObservableItemsSource(items, controller, 4);

			void Verify(int count, object item, int index)
			{
				Assert.Equal(count, source.Count);
				int enumerations = items.Enumerations;
				using var path = source.GetIndexForItem(item);
				Assert.Equal(index, (int)path.Item);
				Assert.Equal(index < 0 ? -1 : 4, (int)path.Section);
				Assert.Equal(enumerations + (count > 0 ? 1 : 0), items.Enumerations);
			}

			Verify(2, "b", 1);
			items.Items.Insert(0, "c");
			Verify(3, "b", 2);
			items.Items.Move(2, 0);
			Verify(3, "b", 0);
			items.Items[0] = "d";
			Verify(3, "b", -1);
			Verify(3, "d", 0);
			items.Items.RemoveAt(0);
			Verify(2, "c", 0);
			items.Items.Clear();
			Verify(0, "c", -1);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task NonListSourceIndexRespectsCountWhenChangesAreSuppressed(bool items2)
	{
		SetupBuilder();
		await InvokeOnMainThreadAsync(() =>
		{
			var items = new NonListObservableSource();
			items.Items.Add("a");
			items.Items.Add("b");
			using var controller = new UICollectionViewController(new UICollectionViewFlowLayout());
			controller.CollectionView.Hidden = true;
			using ObservableItemsSource source = items2
				? new LoopObservableItemsSource2(items, controller, false, 4)
				: new ObservableItemsSource(items, controller, 4);
			source.ObserveChanges = false;
			items.Items.Add("c");
			using var beyondCount = source.GetIndexForItem("c");
			Assert.Equal(-1, (int)beyondCount.Item);

			items.Items.RemoveAt(2);
			items.Items.RemoveAt(1);
			using var missingNull = source.GetIndexForItem(null);
			Assert.Equal(1, (int)missingNull.Item);
			Assert.Equal(4, (int)missingNull.Section);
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
