using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class CollectionViewTests
{
	[Theory]
	[InlineData(false, 2)]
	[InlineData(true, 3)]
	public async Task RemovingOrReplacingLastLiveGroupReenablesGroupOffsets(bool replace, int expectedCount)
	{
		SetupBuilder();
		await InvokeOnMainThreadAsync(() =>
		{
			var snapshotGroup = new ObservableCollection<string> { "a", "b" };
			var groups = new ObservableCollection<IEnumerable> { snapshotGroup, new List<string> { "c" } };
			var view = new CollectionView { IsGrouped = true, ItemsSource = groups };
			using var source = new ObservableGroupedSource(view, new MockCollectionChangedNotifier(), view.Dispatcher);
			Assert.False(source.TryGetGroupOffsets(out _));

			if (replace)
				groups[1] = new ObservableCollection<string> { "d" };
			else
				groups.RemoveAt(1);

			Assert.True(source.TryGetGroupOffsets(out var offsets));
			Assert.Equal(expectedCount, offsets.TotalCount);
		});
	}

	[Theory]
	[InlineData(false, 3)]
	[InlineData(true, 4)]
	public async Task RemovingOrReplacingLiveGroupKeepsOffsetsDisabledWhenAnotherSurvives(bool replace, int expectedCount)
	{
		SetupBuilder();
		await InvokeOnMainThreadAsync(() =>
		{
			var snapshotGroup = new ObservableCollection<string> { "a", "b" };
			var survivingGroup = new List<string> { "e" };
			var groups = new ObservableCollection<IEnumerable> { snapshotGroup, new List<string> { "c" }, survivingGroup };
			var view = new CollectionView { IsGrouped = true, ItemsSource = groups };
			using var source = new ObservableGroupedSource(view, new MockCollectionChangedNotifier(), view.Dispatcher);

			if (replace)
				groups[1] = new ObservableCollection<string> { "d" };
			else
				groups.RemoveAt(1);

			Assert.False(source.TryGetGroupOffsets(out _));
			Assert.Equal(expectedCount, source.Count);
			survivingGroup.Add("f");
			Assert.Equal(expectedCount + 1, source.Count);
			Assert.Equal((groups.Count - 1, 1), source.GetGroupAndIndex(expectedCount));
			Assert.Equal("f", source.GetItem(expectedCount));
		});
	}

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
				Assert.Equal(position, source.GetPosition(item));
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
	public async Task CountDoesNotReadEachItem()
	{
		SetupBuilder();
		await InvokeOnMainThreadAsync(() =>
		{
			var items = new CountingCurrentSource();
			using var source = new ObservableItemsSource(items, Application.Current, new MockCollectionChangedNotifier());
			Assert.Equal(3, source.Count);
			Assert.Equal(0, items.CurrentReads);
			Assert.Equal(1, items.Disposals);
		});
	}

	[Fact]
	public async Task CountReadsNewSnapshotAfterSourceChangesDuringEnumeration()
	{
		SetupBuilder();
		await InvokeOnMainThreadAsync(() =>
		{
			var items = new SnapshotMutationSource();
			items.Items.Add("a");
			items.Items.Add("b");
			using var source = new ObservableItemsSource(items, Application.Current, new MockCollectionChangedNotifier())
			{
				ObserveChanges = false
			};
			items.MutateOnNextEnumeration = true;

			Assert.Equal(2, source.Count);
			Assert.Equal(3, source.Count);
			Assert.Equal(3, source.Count);
			Assert.Equal(3, items.Enumerations);
		});
	}

	[Theory]
	[InlineData(false, 3, -1)]
	[InlineData(true, 4, 3)]
	public async Task EarlierSubscriberCanOptIntoLiveAdapterReads(bool live, int expectedCount, int expectedPosition)
	{
		SetupBuilder();
		await InvokeOnMainThreadAsync(() =>
		{
			var items = new NonListObservableSource();
			items.Items.Add("a");
			items.Items.Add("b");
			var view = new CollectionView { ItemsSource = items, Header = "Header" };
			ReorderableItemsViewAdapter<CollectionView, IGroupableItemsViewSource> adapter = null;
			int position = -1;
			int count = -1;
			items.CollectionChanged += (_, e) =>
			{
				if (e.Action == NotifyCollectionChangedAction.Add)
				{
					count = adapter.ItemCount;
					position = adapter.GetPositionForItem("c");
				}
			};
			WithLiveEnumerableCompatibility(live, () =>
			{
				using var testAdapter = new ReorderableItemsViewAdapter<CollectionView, IGroupableItemsViewSource>(view);
				adapter = testAdapter;
				Assert.Equal(3, adapter.ItemCount);
				items.Items.Add("c");
				Assert.Equal(4, adapter.ItemCount);
			});

			Assert.Equal(expectedPosition, position);
			Assert.Equal(expectedCount, count);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task GroupedScrollToPassesAdapterCountGateBeforeSourceProxy(bool growFirstGroup)
	{
		SetupBuilder();
		await InvokeOnMainThreadAsync(() =>
		{
			var first = new NonListObservableSource();
			var second = new NonListObservableSource();
			first.Items.Add("a");
			second.Items.Add("b");
			var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { first, second } };
			MauiRecyclerView<ReorderableItemsView, GroupableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>, IGroupableItemsViewSource> native = null;
			var changedGroup = growFirstGroup ? first : second;
			bool accepted = false;
			changedGroup.CollectionChanged += (_, _) =>
			{
				view.ScrollTo(growFirstGroup ? "b" : "c", animate: false);
				accepted = native.ScrollHelper.IsJumpPending;
			};
			WithLiveEnumerableCompatibility(true, () =>
			{
				native = Assert.IsType<MauiRecyclerView<ReorderableItemsView, GroupableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>, IGroupableItemsViewSource>>(view.ToPlatform(MauiContext));
				try
				{
					Assert.Equal(2, native.GetAdapter().ItemCount);
					Assert.False(native.ScrollHelper.IsJumpPending);

					changedGroup.Items.Add("c");

					Assert.True(accepted);
				}
				finally
				{
					view.Handler.DisconnectHandler();
				}
			});
		});
	}

	static void WithLiveEnumerableCompatibility(bool enabled, Action action)
	{
		const string switchName = ItemsSourceFactory.LiveEnumerableSwitch;
		AppContext.TryGetSwitch(switchName, out var originalValue);
		AppContext.SetSwitch(switchName, enabled);
		try
		{
			action();
		}
		finally
		{
			AppContext.SetSwitch(switchName, originalValue);
		}
	}

	[Fact]
	public async Task GroupedCountReadsNewSnapshotAfterGroupChangesDuringEnumeration()
	{
		SetupBuilder();
		await InvokeOnMainThreadAsync(() =>
		{
			var first = new ObservableCollection<string> { "d" };
			var second = new SnapshotMutationSource();
			second.Items.Add("a");
			second.Items.Add("b");
			var view = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new IEnumerable[] { first, second },
			};
			var notifier = new MockCollectionChangedNotifier();
			using var source = new ObservableGroupedSource(view, notifier);
			second.MutateOnNextEnumeration = true;

			Assert.Equal(3, source.Count);
			Assert.Equal(4, source.Count);
			Assert.Equal(2, second.Enumerations);
			Assert.Equal((0, 0), source.GetGroupAndIndex(0));
			Assert.Equal((1, 0), source.GetGroupAndIndex(1));
			Assert.Equal((1, 2), source.GetGroupAndIndex(3));
			Assert.Equal("c", source.GetItem(3));
			Assert.Equal(3, source.GetPosition("c"));
			Assert.Equal(1, notifier.InsertCount);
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

		public event NotifyCollectionChangedEventHandler CollectionChanged
		{
			add => Items.CollectionChanged += value;
			remove => Items.CollectionChanged -= value;
		}

		public IEnumerator GetEnumerator() => ((IEnumerable)Items).GetEnumerator();
	}

	sealed class CountingCurrentSource : IEnumerable, INotifyCollectionChanged
	{
		public int CurrentReads { get; private set; }
		public int Disposals { get; private set; }

		public event NotifyCollectionChangedEventHandler CollectionChanged
		{
			add { }
			remove { }
		}

		public IEnumerator GetEnumerator() => new Enumerator(this);

		sealed class Enumerator(CountingCurrentSource source) : IEnumerator, System.IDisposable
		{
			int _index = -1;

			public object Current
			{
				get
				{
					source.CurrentReads++;
					return _index;
				}
			}

			public bool MoveNext() => ++_index < 3;
			public void Reset() => _index = -1;
			public void Dispose() => source.Disposals++;
		}
	}

	sealed class SnapshotMutationSource : IEnumerable, INotifyCollectionChanged
	{
		public ObservableCollection<object> Items { get; } = new();
		public bool MutateOnNextEnumeration { get; set; }
		public int Enumerations { get; private set; }

		public event NotifyCollectionChangedEventHandler CollectionChanged
		{
			add => Items.CollectionChanged += value;
			remove => Items.CollectionChanged -= value;
		}

		public IEnumerator GetEnumerator()
		{
			Enumerations++;
			var snapshot = Items.ToArray();
			if (MutateOnNextEnumeration)
			{
				MutateOnNextEnumeration = false;
				Items.Add("c");
			}
			return snapshot.GetEnumerator();
		}
	}
}
