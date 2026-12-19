using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using Android.Content;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.CollectionView)]
	public class CollectionViewCollectionChangesTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task BindingContextMoveDuringNativeLayoutDefersSnapshotAndNotification()
		{
			// CreateHandler measures/arranges the native view and may bind templates
			// before returning. Start empty so no callback can access the captured
			// handler/source/observer until they have all been initialized below.
			var items = new ObservableCollection<string>();
			var view = CreateCollectionView(items);
			RecyclerView recyclerView = null;
			IItemsViewSource source = null;
			RecordingObserver observer = null;
			var reentered = false;

			view.ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label { HeightRequest = 40 };
				label.BindingContextChanged += (_, _) =>
				{
					if (reentered || label.BindingContext == null)
						return;

					reentered = true;
					Assert.True(recyclerView.IsComputingLayout,
						"The template must bind inside RecyclerView layout, not a manually invoked adapter bind.");
					items.Move(0, 2);
					AssertItems(source, "a", "b", "c");
					Assert.Empty(observer.Events);
				};
				return label;
			});

			await WithRecyclerView(view, async (handler, adapter) =>
			{
				recyclerView = handler.PlatformView;
				source = adapter.ItemsSource;
				using (observer = new RecordingObserver(recyclerView, source, 1))
				{
					items.Add("a");
					items.Add("b");
					items.Add("c");
					AssertItems(source, "a", "b", "c");
					Assert.False(reentered, "The regression callback must run in the explicit native layout below.");
					adapter.RegisterAdapterDataObserver(observer);
					try
					{
						Layout(recyclerView);
						Assert.True(reentered, "Native layout never propagated a template BindingContext.");
						AssertItems(source, "a", "b", "c");
						await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Equal(new[] { "move:0:2:1|b,c,a" }, observer.Events);
						Assert.False(observer.NotifiedDuringLayout);
						AssertItems(source, "b", "c", "a");

						// Consume the native update too: adapter correctness alone must not hide a
						// RecyclerView inconsistency on the following layout.
						Layout(recyclerView);
					}
					finally
					{
						adapter.UnregisterAdapterDataObserver(observer);
					}
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LayoutChangesRetainGranularOrderAndResetSnapshot(bool headerAndFooter)
		{
			var items = new ObservableCollection<string> { "a", "b", "c" };
			var view = CreateCollectionView(items);
			if (headerAndFooter)
			{
				view.Header = new Label { Text = "Header" };
				view.Footer = new Label { Text = "Footer" };
			}

			await WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				var offset = headerAndFooter ? 1 : 0;
				using var observer = new RecordingObserver(recyclerView, source, 7);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						items.Insert(1, "x");
						items[2] = "y";
						items.Move(3, 0);
						items.RemoveAt(2);
						items.Clear();
						items.Add("z");

						// Both count and item access must remain on the old snapshot throughout
						// layout; deferring just Adapter.Notify* is not sufficient.
						AssertItems(source, "a", "b", "c");
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					AssertItems(source, "a", "b", "c");

					// A main-thread edit after layout but before the posted drain must not
					// overtake the earlier edits. Reset must use its event-time snapshot.
					items.Add("tail");
					AssertItems(source, "a", "b", "c");
					Assert.Empty(observer.Events);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.Equal(new[]
					{
						$"insert:{offset + 1}:1|a,x,b,c",
						$"change:{offset + 2}:1|a,x,y,c",
						$"move:{offset + 3}:{offset}:1|c,a,x,y",
						$"remove:{offset + 2}:1|c,a,y",
						"reset|",
						$"insert:{offset}:1|z",
						$"insert:{offset + 1}:1|z,tail"
					}, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
					AssertItems(source, "z", "tail");
					Assert.Equal(2 + (headerAndFooter ? 2 : 0), adapter.ItemCount);
					Layout(recyclerView);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(true, false, true)]
		public async Task GroupedRootLookupCanOptIntoLiveReadsOutsideLayout(bool enabled, bool duringLayout, bool precedingGroup = false)
		{
			var first = new ObservableCollection<string> { "a" };
			var replacement = new ObservableCollection<string> { "b" };
			var groups = new ObservableCollection<ObservableCollection<string>> { first };
			if (precedingGroup)
				groups.Insert(0, new ObservableCollection<string> { "prior row", "another prior row" });
			var groupIndex = precedingGroup ? 1 : 0;
			var headerPosition = precedingGroup ? 3 : 0;
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });
			IGroupableItemsViewSource source = null;
			object seenGroup = null;
			object seenHeader = null;
			object seenRow = null;
			var seenReplacementPosition = -2;
			var seenOriginalPosition = -2;
			Func<object, int> getPosition = null;
			groups.CollectionChanged += (_, _) =>
			{
				seenGroup = source.GetGroup(groupIndex);
				seenHeader = source.GetItem(headerPosition);
				seenRow = source.GetItem(headerPosition + 1);
				seenReplacementPosition = getPosition(replacement);
				seenOriginalPosition = getPosition(first);
			};

			const string switchName = ObservableGroupedSource.LiveGroupedRootLookupSwitch;
			AppContext.TryGetSwitch(switchName, out var originalValue);
			AppContext.SetSwitch(switchName, enabled);
			try
			{
				await WithRecyclerView(view, async (handler, adapter) =>
				{
					AppContext.SetSwitch(switchName, originalValue);
					source = adapter.ItemsSource;
					getPosition = adapter.GetPositionForItem;
					var recycler = handler.PlatformView;
					if (duringLayout)
					{
						var manager = new ReentrantLayoutManager(recycler.Context, () => groups[groupIndex] = replacement);
						recycler.SetLayoutManager(manager);
						Layout(recycler);
						Assert.True(manager.Invoked);
					}
					else
						groups[groupIndex] = replacement;

					Assert.Same(enabled && !duringLayout ? replacement : first, seenGroup);
					Assert.Same(enabled && !duringLayout ? replacement : first, seenHeader);
					// Legacy GetPositionForItem uses the group ordinal for group objects.
					Assert.Equal(enabled && !duringLayout ? groupIndex : -1, seenReplacementPosition);
					Assert.Equal(enabled && !duringLayout ? -1 : groupIndex, seenOriginalPosition);
					Assert.Equal("a", seenRow);
					await DispatchBarrier(view);
					Assert.Same(replacement, source.GetGroup(groupIndex));
					Assert.Same(replacement, source.GetItem(headerPosition));
					Assert.Equal("b", source.GetItem(headerPosition + 1));
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, originalValue);
			}
		}

		[Fact]
		public async Task GroupedLayoutChangesShareOrderingAndPreserveHeaderFooterOffsets()
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c" };
			var third = new ObservableCollection<string> { "d" };
			var groups = new ObservableCollection<ObservableCollection<string>> { first, second };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.Header = new Label { Text = "Header" };
			view.Footer = new Label { Text = "Footer" };
			view.GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });
			view.GroupFooterTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });

			await WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				using var observer = new RecordingObserver(recyclerView, source, 3);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						first.Move(0, 1);
						second[0] = "C";
						groups.Add(third);
						Assert.Equal(9, source.Count);
						Assert.Same(first, source.GetGroup(0));
						Assert.Same(second, source.GetGroup(1));
						Assert.Equal("a", source.GetItem(2));
						Assert.Equal("c", source.GetItem(6));
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new[]
					{
						"move:2:3:1|b,a,c",
						"change:6:1|b,a,C",
						"insert:8:3|b,a,C,d"
					}, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
					Assert.Equal(12, source.Count);
					Assert.Same(third, source.GetGroup(2));
					Assert.True(source.IsHeader(0));
					Assert.True(source.IsFooter(11));
					Assert.True(source.IsGroupHeader(1));
					Assert.True(source.IsGroupFooter(4));
					Assert.True(source.IsGroupHeader(8));
					Assert.True(source.IsGroupFooter(10));
					AssertItems(source, "b", "a", "C", "d");
					Layout(recyclerView);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public async Task EmptyViewBindingDuringLayoutDefersTransitionToItemsAdapter()
		{
			var items = new ObservableCollection<string>();
			var view = CreateCollectionView(items);
			await WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				var reentered = false;
				view.EmptyViewTemplate = new DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 40 };
					label.BindingContextChanged += (_, _) =>
					{
						if (reentered || label.BindingContext == null)
							return;

						reentered = true;
						Assert.True(recyclerView.IsComputingLayout);
						Assert.IsType<EmptyViewAdapter>(recyclerView.GetAdapter());
						items.Add("first");
						AssertItems(source);
						Assert.IsType<EmptyViewAdapter>(recyclerView.GetAdapter());
					};
					return label;
				});
				view.EmptyView = "Empty";
				Assert.IsType<EmptyViewAdapter>(recyclerView.GetAdapter());
				using var observer = new RecordingObserver(recyclerView, source, 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recyclerView);
					Assert.True(reentered, "The empty template must bind during native layout.");
					Assert.Empty(observer.Events);
					AssertItems(source);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new[] { "insert:0:1|first" }, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
					Assert.Same(adapter, recyclerView.GetAdapter());
					AssertItems(source, "first");
					Layout(recyclerView);
					Assert.NotNull(recyclerView.FindViewHolderForAdapterPosition(0));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public async Task EmptyGroupLayoutChangesGateSnapshotsAndSwitchEmptyViewOnlyAtRootBoundaries()
		{
			var groups = new ObservableCollection<ObservableCollection<string>>();
			var group = new ObservableCollection<string>();
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			// No group templates: an existing empty group contributes zero adapter items,
			// but must still hide EmptyView until the last root group is removed.
			await WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
				view.EmptyView = new Label { Text = "Empty" };
				Assert.IsType<EmptyViewAdapter>(recyclerView.GetAdapter());
				using var observer = new RecordingObserver(recyclerView, source, 4);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					async Task ChangeDuringLayout(Action change, int oldGroupCount,
						string[] oldItems, int newGroupCount, string[] newItems,
						bool showEmptyView, int expectedEvents)
					{
						var previousManager = recyclerView.GetLayoutManager();
						var visibleAdapter = recyclerView.GetAdapter();
						using var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
						{
							Assert.True(recyclerView.IsComputingLayout);
							change();
							Assert.Equal(oldGroupCount, source.GroupCount);
							AssertItems(source, oldItems);
							Assert.Equal(expectedEvents - 1, observer.Events.Count);
							Assert.Same(visibleAdapter, recyclerView.GetAdapter());
						});
						try
						{
							recyclerView.SetLayoutManager(manager);
							Layout(recyclerView);
							Assert.True(manager.Invoked);
							Assert.Equal(oldGroupCount, source.GroupCount);
							AssertItems(source, oldItems);
							Assert.Same(visibleAdapter, recyclerView.GetAdapter());
							await DispatchBarrier(view);
							Assert.Equal(expectedEvents, observer.Events.Count);
							Assert.Equal(newGroupCount, source.GroupCount);
							AssertItems(source, newItems);
							Assert.Equal(newItems.Length, adapter.ItemCount);
							if (showEmptyView)
								Assert.IsType<EmptyViewAdapter>(recyclerView.GetAdapter());
							else
								Assert.Same(adapter, recyclerView.GetAdapter());
							Assert.False(observer.NotifiedDuringLayout);
							Layout(recyclerView);
							if (showEmptyView || newItems.Length > 0)
								Assert.NotNull(recyclerView.FindViewHolderForAdapterPosition(0));
						}
						finally
						{
							// EmptyView transitions can replace the manager themselves.
							// Only restore ours when it is still installed.
							if (recyclerView.GetLayoutManager() == manager)
								recyclerView.SetLayoutManager(previousManager);
						}
					}

					await ChangeDuringLayout(() => groups.Add(group),
						0, Array.Empty<string>(), 1, Array.Empty<string>(), false, 1);
					Assert.Equal(new[] { "reset|" }, observer.Events);

					await ChangeDuringLayout(() => group.Add("first"),
						1, Array.Empty<string>(), 1, new[] { "first" }, false, 2);

					await ChangeDuringLayout(() => group.RemoveAt(0),
						1, new[] { "first" }, 1, Array.Empty<string>(), false, 3);

					await ChangeDuringLayout(() => groups.RemoveAt(0),
						1, Array.Empty<string>(), 0, Array.Empty<string>(), true, 4);
					Assert.Equal(new[]
					{
						"reset|",
						"insert:0:1|first",
						"remove:0:1|",
						"reset|"
					}, observer.Events);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task IndexlessAddKeepsItemsInViewScrollBehavior(bool ambiguous)
		{
			var initialItems = Enumerable.Range(0, 100).Select(i => i.ToString()).ToArray();
			if (ambiguous)
				initialItems[1] = initialItems[0];
			var items = new IndexlessAddEnumerable(initialItems);
			var view = CreateCollectionView(items);
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;
			view.AnchorMode = ScrollAnchorMode.None;

			return WithRecyclerView(view, (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var manager = Assert.IsAssignableFrom<LinearLayoutManager>(recyclerView.GetLayoutManager());
				view.ScrollTo(40, position: ScrollToPosition.Start, animate: false);
				Layout(recyclerView);
				Assert.True(manager.FindFirstVisibleItemPosition() > 0);

				var source = adapter.ItemsSource;
				using var observer = new RecordingObserver(recyclerView, source, 1, recordItems: false);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Assert.False(recyclerView.IsComputingLayout);
					items.Insert(ambiguous ? 0 : 100, ambiguous ? initialItems[0] : "tail");
					Assert.Equal(new[] { ambiguous ? "insert:0:1|count=101" : "insert:100:1|count=101" }, observer.Events);
					Assert.Equal(ambiguous ? initialItems[0] : "tail", source.GetItem(ambiguous ? 0 : 100));
					Layout(recyclerView);
					Assert.Equal(0, manager.FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
				return Task.CompletedTask;
			});
		}

		[Fact]
		public Task GroupedChildAmbiguousIndexlessPrependNotifiesInsertionSynchronously()
		{
			var items = new IndexlessAddEnumerable(new[] { "a", "a", "b", "c" });
			var view = CreateCollectionView(new[] { items });
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				Layout(recycler);
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					items.Insert(0, "a");
					Assert.Equal(new[] { "insert:0:1|a,a,a,b,c" }, observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
				return Task.CompletedTask;
			});
		}

		[Fact]
		public Task ExplicitScrollFromAmbiguousInsertionObserverWins()
		{
			var initialItems = Enumerable.Range(0, 100).Select(i => i.ToString()).ToArray();
			initialItems[2] = initialItems[3] = initialItems[0];
			var items = new IndexlessAddEnumerable(initialItems);
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 1, recordItems: false,
					onFirstReset: _ => view.ScrollTo(60, position: ScrollToPosition.Start, animate: false));
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					items.Insert(2, initialItems[0]);
					await DispatchBarrier(view);
					Layout(recycler);

					Assert.Equal(new[] { "reset|count=101" }, observer.Events);
					Assert.Equal(60, Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task GroupedIndexlessAddKeepsItemsInViewScrollBehavior(bool ambiguous)
		{
			var first = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var groups = ambiguous
				? new RangeObservableCollection<ObservableCollection<string>>(first, first)
				: new RangeObservableCollection<ObservableCollection<string>>(first);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;
			view.AnchorMode = ScrollAnchorMode.None;

			return WithRecyclerView(view, (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var manager = Assert.IsAssignableFrom<LinearLayoutManager>(recyclerView.GetLayoutManager());
				view.ScrollTo(40, groupIndex: 0, position: ScrollToPosition.Start, animate: false);
				Layout(recyclerView);
				Assert.True(manager.FindFirstVisibleItemPosition() > 0);

				using var observer = new RecordingObserver(recyclerView, adapter.ItemsSource, 1, recordItems: false);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					if (ambiguous)
						groups.InsertWithoutIndex(0, first);
					else
						groups.AddWithoutIndex(new ObservableCollection<string> { "tail" });
					Assert.Equal(new[] { ambiguous ? "insert:0:100|count=300" : "insert:100:1|count=101" }, observer.Events);
					Layout(recyclerView);
					Assert.Equal(0, manager.FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task GroupedIndexlessEmptyGroupInsertionKeepsViewport(bool duringLayout)
		{
			var empty = new ObservableCollection<string>();
			var populated = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var groups = new RangeObservableCollection<ObservableCollection<string>>(empty, empty, populated);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;
			view.AnchorMode = ScrollAnchorMode.None;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var manager = new ReentrantLayoutManager(recyclerView.Context, null);
				recyclerView.SetLayoutManager(manager);
				view.ScrollTo(40, groupIndex: 2, position: ScrollToPosition.Start, animate: false);
				Layout(recyclerView);
				var firstVisible = manager.FindFirstVisibleItemPosition();
				Assert.True(firstVisible > 0);

				using var observer = new RecordingObserver(recyclerView, adapter.ItemsSource, 1, recordItems: false);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					if (duringLayout)
					{
						manager.OnNextLayout(() =>
						{
							Assert.True(recyclerView.IsComputingLayout);
							groups.InsertWithoutIndex(0, empty);
							Assert.Empty(observer.Events);
						});
						Layout(recyclerView);
						Assert.True(manager.Invoked);
						await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Equal("reset|count=100", Assert.Single(observer.Events));
						Assert.False(observer.NotifiedDuringLayout);
					}
					else
					{
						groups.InsertWithoutIndex(0, empty);
						Assert.Empty(observer.Events);
					}
					Assert.Equal(100, adapter.ItemCount);
					Layout(recyclerView);
					Assert.Equal(firstVisible, manager.FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task QueuedChildResetPreservesFollowingSiblingInsertion()
		{
			var first = new ObservableCollection<string> { "a" };
			var second = new ObservableCollection<string> { "b" };
			var view = CreateCollectionView(new[] { first, second });
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				using var observer = new RecordingObserver(recyclerView, source, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						first.Clear();
						second.Add("x");
						AssertItems(source, "a", "b");
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new[] { "reset|b", "insert:1:1|b,x" }, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
					Layout(recyclerView);
					Assert.NotNull(recyclerView.FindViewHolderForAdapterPosition(1));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ChildResetReconcilesNonObservableRootWithoutSkippingQueuedSiblingChange(bool materializedRoot)
		{
			var removed = new ObservableCollection<string> { "a" };
			var cleared = new ObservableCollection<string> { "b" };
			var remaining = new ObservableCollection<string> { "c" };
			var plain = new List<string> { "plain" };
			var groups = new List<IEnumerable<string>> { removed, cleared, remaining, plain };
			var view = CreateCollectionView(materializedRoot ? groups.Where(_ => true) : groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
				var remainingSource = source.GetGroupItemsViewSource(2);
				var plainSource = source.GetGroupItemsViewSource(3);
				using var observer = new RecordingObserver(recycler, source, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					groups.RemoveAt(0);
					Task.Run(() =>
					{
						cleared.Clear();
						remaining.Add("d");
					}).GetAwaiter().GetResult();

					Assert.Empty(observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(new[] { "reset|c,plain", "insert:1:1|c,d,plain" }, observer.Events);
					Assert.Same(remainingSource, source.GetGroupItemsViewSource(1));
					Assert.Same(plainSource, source.GetGroupItemsViewSource(2));
					AssertItems(source, "c", "d", "plain");
					Layout(recycler);
					Assert.NotNull(recycler.FindViewHolderForAdapterPosition(1));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ChildResetReconcilesSameCountNonObservableRootReplacement(bool materializedRoot)
		{
			var cleared = new ObservableCollection<string> { "b" };
			var groups = new List<IEnumerable<string>> { new List<string> { "a" }, cleared };
			var view = CreateCollectionView(materializedRoot ? groups.Where(_ => true) : groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					groups[0] = new List<string> { "x" };
					Task.Run(cleared.Clear).GetAwaiter().GetResult();
					Assert.Empty(observer.Events);
					await DispatchBarrier(view);
					Assert.Equal("reset|x", Assert.Single(observer.Events));
					AssertItems(adapter.ItemsSource, "x");
					Layout(recycler);
					Assert.NotNull(recycler.FindViewHolderForAdapterPosition(0));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task SynchronousGroupedRootResetRefreshesRetainedObservableList()
		{
			var group = new RangeObservableCollection<string>("a", "b");
			var groups = new RangeObservableCollection<ObservableCollection<string>>(group);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = adapter.ItemsSource;
				var child = source.GetGroupItemsViewSource(0);
				using var observer = new RecordingObserver(recycler, source, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					group.SetSilently(0, "x");
					Assert.Equal(-1, adapter.GetPositionForItem("x"));
					groups.RaiseReset();
					Assert.Same(child, source.GetGroupItemsViewSource(0));
					Assert.Equal(0, adapter.GetPositionForItem("x"));
					Assert.Equal(new[] { "reset|x,b" }, observer.Events);

					group.Add("y");
					Assert.Equal(new[] { "reset|x,b", "insert:2:1|x,b,y" }, observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
				return Task.CompletedTask;
			});
		}

		[Fact]
		public Task GroupedRootResetFromLastBackgroundReplacementObserverRefreshesRetainedList()
		{
			var group = new RangeObservableCollection<string>("a", "b");
			var groups = new RangeObservableCollection<ObservableCollection<string>>(group);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = adapter.ItemsSource;
				var child = source.GetGroupItemsViewSource(0);
				int positionAfterReset = -1;
				using var observer = new RecordingObserver(recycler, source, 2, onFirstChange: _ =>
				{
					group.SetSilently(0, "x");
					groups.RaiseReset();
					positionAfterReset = adapter.GetPositionForItem("x");
				});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => group[1] = "z").GetAwaiter().GetResult();

					await DispatchBarrier(view);
					Assert.Equal(0, positionAfterReset);
					Assert.Equal(new[] { "change:1:1|a,z", "reset|x,z" }, observer.Events);
					Assert.Same(child, source.GetGroupItemsViewSource(0));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task GroupedRootReplacementPublishesSilentChildEditBeforeYoungerInsertion(bool deferred)
		{
			var group = new RangeObservableCollection<string>("a", "b");
			var groups = new ObservableCollection<ObservableCollection<string>> { group };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = adapter.ItemsSource;
				var child = source.GetGroupItemsViewSource(0);
				using var observer = new RecordingObserver(recycler, source, deferred ? 3 : 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					if (deferred)
					{
						Task.Run(() =>
						{
							group[1] = "z";
							group.SetSilently(0, "x");
							groups[0] = group;
							group.Add("y");
						}).GetAwaiter().GetResult();

						Assert.Empty(observer.Events);
						AssertItems(source, "a", "b");
						await DispatchBarrier(view);
					}
					else
					{
						group.SetSilently(0, "x");
						AssertItems(source, "a", "b");
						groups[0] = group;
						AssertItems(source, "x", "b");
						group.Add("y");
					}

					Assert.Equal(deferred
						? new[] { "change:1:1|a,z", "change:0:2|x,z", "insert:2:1|x,z,y" }
						: new[] { "change:0:2|x,b", "insert:2:1|x,b,y" }, observer.Events);
					Assert.Same(child, source.GetGroupItemsViewSource(0));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task IndexlessGroupedRootReplacementPublishesSilentAppendBeforeYoungerInsertion(bool deferred)
		{
			var group = new RangeObservableCollection<string>("a");
			var groups = new RangeObservableCollection<ObservableCollection<string>>(group);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = adapter.ItemsSource;
				var child = source.GetGroupItemsViewSource(0);
				using var observer = new RecordingObserver(recycler, source, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					if (deferred)
					{
						Task.Run(() =>
						{
							group.AddSilently("b");
							groups.ReplaceWithoutIndex(0, group);
							group.Add("c");
						}).GetAwaiter().GetResult();
						Assert.Empty(observer.Events);
						await DispatchBarrier(view);
					}
					else
					{
						group.AddSilently("b");
						groups.ReplaceWithoutIndex(0, group);
						AssertItems(source, "a", "b");
						group.Add("c");
					}

					Assert.Equal(new[] { "reset|a,b", "insert:2:1|a,b,c" }, observer.Events);
					Assert.Same(child, source.GetGroupItemsViewSource(0));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DeferredGroupedRootResetPublishesSilentChildEditBeforeYoungerInsertion(bool earlierReplacement)
		{
			var group = new RangeObservableCollection<string>("a", "b");
			var groups = new RangeObservableCollection<ObservableCollection<string>>(group);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = adapter.ItemsSource;
				var child = source.GetGroupItemsViewSource(0);
				using var observer = new RecordingObserver(recycler, source, earlierReplacement ? 3 : 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						if (earlierReplacement)
							group[1] = "z";
						group.SetSilently(0, "x");
						groups.RaiseReset();
						group.Add("y");
					}).GetAwaiter().GetResult();

					Assert.Empty(observer.Events);
					Assert.Equal(-1, adapter.GetPositionForItem("x"));
					await DispatchBarrier(view);
					Assert.Equal(earlierReplacement
						? new[] { "change:1:1|a,z", "reset|x,z", "insert:2:1|x,z,y" }
						: new[] { "reset|x,b", "insert:2:1|x,b,y" }, observer.Events);
					Assert.Same(child, source.GetGroupItemsViewSource(0));
					Assert.Equal(0, adapter.GetPositionForItem("x"));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task GroupedRootResetPreservesQueuedChildInsertion(bool genuineReset)
		{
			var first = new ObservableCollection<string> { "a" };
			var second = new ObservableCollection<string> { "b" };
			var groups = new RangeObservableCollection<ObservableCollection<string>>(first, second);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
				var removedSource = source.GetGroupItemsViewSource(0);
				var survivingSource = source.GetGroupItemsViewSource(1);
				using var observer = new RecordingObserver(recyclerView, source, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						if (genuineReset)
							groups.RemoveWithReset(0);
						else
							groups.RemoveWithoutIndex(0);
						first.Add("discarded");
						second.Add("x");
						AssertItems(source, "a", "b");
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new[] { "reset|b", "insert:1:1|b,x" }, observer.Events);
					Assert.Same(survivingSource, source.GetGroupItemsViewSource(0));
					Assert.Equal(1, removedSource.Count);
					Assert.False(observer.NotifiedDuringLayout);
					Layout(recyclerView);
					Assert.NotNull(recyclerView.FindViewHolderForAdapterPosition(1));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task GroupedRootResetPreservesQueuedInsertionForEachRepeatedGroup()
		{
			var repeated = new ObservableCollection<string> { "a" };
			var removed = new ObservableCollection<string> { "b" };
			var groups = new RangeObservableCollection<ObservableCollection<string>>(repeated, repeated, removed);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
				var firstSource = source.GetGroupItemsViewSource(0);
				var secondSource = source.GetGroupItemsViewSource(1);
				Assert.NotSame(firstSource, secondSource);
				using var observer = new RecordingObserver(recyclerView, source, 3);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						groups.RemoveWithoutIndex(2);
						repeated.Add("x");
						AssertItems(source, "a", "a", "b");
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new[] { "reset|a,a", "insert:1:1|a,x,a", "insert:3:1|a,x,a,x" }, observer.Events);
					Assert.Same(firstSource, source.GetGroupItemsViewSource(0));
					Assert.Same(secondSource, source.GetGroupItemsViewSource(1));
					Assert.False(observer.NotifiedDuringLayout);
					Layout(recyclerView);
					Assert.NotNull(recyclerView.FindViewHolderForAdapterPosition(3));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData("d")]
		[InlineData("a")]
		public Task IndexlessReplaceNotifiesChangedPosition(string replacement)
		{
			var items = new IndexlessAddEnumerable(new[] { "a", "b", "c" });
			return WithRecyclerView(CreateCollectionView(items), (handler, adapter) =>
			{
				using var observer = new RecordingObserver(handler.PlatformView, adapter.ItemsSource, 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					items.Replace(2, replacement);
					Assert.Equal(new[] { $"change:2:1|a,b,{replacement}" }, observer.Events);
					Layout(handler.PlatformView);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData("add")]
		[InlineData("remove")]
		[InlineData("move")]
		[InlineData("replace")]
		public async Task QueuedRootChangePreservesFollowingExistingChildNotification(string change)
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c" };
			var third = new ObservableCollection<string> { "d" };
			var groups = new ObservableCollection<ObservableCollection<string>> { first, second };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.Header = new Label { Text = "Header" };
			view.Footer = new Label { Text = "Footer" };
			view.GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });
			view.GroupFooterTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });
			var expected = change switch
			{
				"add" => new[] { "insert:1:3|d,a,b,c", "insert:6:1|d,a,x,b,c" },
				"remove" => new[] { "remove:1:4|c", "insert:2:1|x,c" },
				"move" => new[] { "change:1:7|c,a,b", "insert:6:1|c,a,x,b" },
				"replace" => new[] { "change:5:3|a,b,d", "insert:3:1|a,x,b,d" },
				_ => throw new ArgumentOutOfRangeException(nameof(change))
			};

			await WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				var firstSource = source.GetGroupItemsViewSource(0);
				var secondSource = source.GetGroupItemsViewSource(1);
				using var observer = new RecordingObserver(recyclerView, source, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						switch (change)
						{
							case "add":
								groups.Insert(0, third);
								first.Insert(1, "x");
								break;
							case "remove":
								groups.RemoveAt(0);
								second.Insert(0, "x");
								break;
							case "move":
								groups.Move(0, 1);
								first.Insert(1, "x");
								break;
							case "replace":
								groups[1] = third;
								first.Insert(1, "x");
								break;
						}
						Assert.Equal(9, source.Count);
						AssertItems(source, "a", "b", "c");
						Assert.Same(first, source.GetGroup(0));
						Assert.Same(second, source.GetGroup(1));
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(expected, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
					// Surviving wrappers must not be rebuilt from the already-mutated
					// underlying collection, losing their queued child notification.
					var survivingGroup = change == "remove" ? second : first;
					var survivingSource = change == "remove" ? secondSource : firstSource;
					var survivingIndex = change == "add" || change == "move" ? 1 : 0;
					Assert.Same(survivingGroup, source.GetGroup(survivingIndex));
					Assert.Same(survivingSource, source.GetGroupItemsViewSource(survivingIndex));
					Assert.Equal(expected[1].Split('|')[1].Split(','), Items(source));
					Layout(recyclerView);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public async Task NonListObservableEnumerableDefersSnapshotAndGranularChangesDuringLayout()
		{
			var items = new ObservableEnumerable("a", "b", "c");
			Assert.False((object)items is IList);
			await WithRecyclerView(CreateCollectionView(items), async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				using var observer = new RecordingObserver(recyclerView, source, 4);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						items.Move(0, 2);
						items.Add("d");
						items.Clear();
						items.Add("z");
						AssertItems(source, "a", "b", "c");
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new[]
					{
						"move:0:2:1|b,c,a",
						"insert:3:1|b,c,a,d",
						"reset|",
						"insert:0:1|z"
					}, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
					AssertItems(source, "z");
					Layout(recyclerView);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, 0, true)]
		[InlineData(false, 1, false)]
		[InlineData(true, 0, true)]
		[InlineData(true, 1, false)]
		[InlineData(false, 3, true)]
		public Task NativeReorderOnlyOvertakesPendingChangesOutsideDraggedRange(bool grouped, int changedIndex, bool moved)
		{
			var items = new ObservableCollection<string> { "a", "b", "c" };
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.CanReorderItems = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, moved ? 2 : 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					var append = changedIndex == items.Count;
					Task.Run(() =>
					{
						if (append)
							items.Add("x");
						else
							items[changedIndex] = "x";
					}).GetAwaiter().GetResult();
					Assert.Empty(observer.Events);
					Assert.Equal(moved, adapter.OnItemMove(1, 2));
					Assert.Equal(append ? new[] { "a", "c", "b", "x" } :
						moved ? new[] { "x", "c", "b" } : new[] { "a", "x", "c" }, items);
					Assert.Equal(moved ? 1 : 0, completed);
					Assert.Equal(moved ? new[] { "move:1:2:1|a,c,b" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Assert.Equal(moved ? new[] { "move:1:2:1|a,c,b", append ? "insert:3:1|a,c,b,x" : "change:0:1|x,c,b" } :
						new[] { "change:1:1|a,x,c" }, observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, false, true)]
		public Task NativeReorderWithResetNotificationWaitsForSnapshotRefresh(bool resetOnRemove, bool pendingAppend, bool grouped)
		{
			var items = new ReorderResetCollection(resetOnRemove) { "a", "b", "c" };
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.CanReorderItems = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completedPosition = -1;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				view.ReorderCompleted += (_, _) => completedPosition = adapter.GetPositionForItem("b");
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						items[0] = "x";
						if (pendingAppend)
							items.Add("tail");
					}).GetAwaiter().GetResult();
					items.ResetOnStructuralChange = true;
					Assert.False(adapter.OnItemMove(1, 2));
					Assert.Equal(pendingAppend ? new[] { "x", "c", "b", "tail" } : new[] { "x", "c", "b" }, items);
					Assert.Equal(new[] { "a", "b", "c" }, Items(adapter.ItemsSource));
					Assert.Empty(observer.Events);
					Assert.Equal(-1, completedPosition);
					await DispatchBarrier(view);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Assert.Equal(2, completedPosition);
					Assert.Equal((resetOnRemove, pendingAppend) switch
					{
						(true, _) => new[] { "change:0:1|x,b,c", "reset|x,c", "insert:2:1|x,c,b" },
						(false, true) => new[] { "change:0:1|x,b,c", "insert:3:1|x,b,c,tail", "remove:1:1|x,c,tail", "reset|x,c,b,tail" },
						_ => new[] { "change:0:1|x,b,c", "remove:1:1|x,c", "reset|x,c,b" },
					}, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(3, 4, true, false)]
		[InlineData(2, 0, false, false)]
		[InlineData(3, 4, true, true)]
		[InlineData(2, 0, false, true)]
		public Task NativeReorderOvertakesOnlyDisjointBackgroundMove(int from, int to, bool inline, bool grouped)
		{
			var items = new ObservableCollection<string> { "a", "b", "c", "d", "e" };
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.CanReorderItems = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, inline ? 2 : 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => items.Move(from, to)).GetAwaiter().GetResult();
					Assert.Empty(observer.Events);
					Assert.Equal(inline, adapter.OnItemMove(0, 1));
					Assert.Equal(inline ? 1 : 0, completed);
					Assert.Equal(inline ? new[] { "move:0:1:1|b,a,c,d,e" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(inline ? new[] { "b", "a", "c", "e", "d" } : new[] { "c", "a", "b", "d", "e" }, items);
					Assert.Equal(items, Items(adapter.ItemsSource));
					var pendingMove = $"move:{from}:{to}:1|{string.Join(",", items)}";
					Assert.Equal(inline ? new[] { "move:0:1:1|b,a,c,d,e", pendingMove } : new[] { pendingMove }, observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, NotifyCollectionChangedAction.Replace, false)]
		[InlineData(false, NotifyCollectionChangedAction.Add, false)]
		[InlineData(false, NotifyCollectionChangedAction.Add, true)]
		[InlineData(false, NotifyCollectionChangedAction.Move, false)]
		[InlineData(true, NotifyCollectionChangedAction.Replace, false)]
		[InlineData(true, NotifyCollectionChangedAction.Add, false)]
		[InlineData(true, NotifyCollectionChangedAction.Move, false)]
		public Task GroupedReorderOvertakesOnlyDisjointEditsInOtherGroups(bool crossGroup, NotifyCollectionChangedAction action, bool insertInEarlierGroup)
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c", "d" };
			var third = new ObservableCollection<string> { "e", "f" };
			var view = CreateCollectionView(new[] { first, second, third });
			view.IsGrouped = view.CanReorderItems = view.CanMixGroups = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						if (action == NotifyCollectionChangedAction.Add)
						{
							if (insertInEarlierGroup)
								first.Add("x");
							else
								third.Add("x");
						}
						else if (action == NotifyCollectionChangedAction.Move)
							third.Move(0, 1);
						else
							third[0] = "x";
					}).GetAwaiter().GetResult();
					Assert.Empty(observer.Events);
					var movesInline = !insertInEarlierGroup;
					Assert.Equal(movesInline, insertInEarlierGroup ? adapter.OnItemMove(2, 3) : adapter.OnItemMove(0, crossGroup ? 2 : 1));
					Assert.Equal(movesInline ? 1 : 0, completed);
					if (!movesInline)
					{
						Assert.Empty(observer.Events);
						await DispatchBarrier(view);
						Assert.Equal(new[] { "insert:2:1|a,b,x,c,d,e,f" }, observer.Events);
						Assert.Equal(first.Concat(second).Concat(third), Items(adapter.ItemsSource));
						Layout(recycler);
						Assert.False(observer.NotifiedDuringLayout);
						return;
					}
					var moved = crossGroup ? "b,c,a,d" : "b,a,c,d";
					var moveEvent = $"move:0:{(crossGroup ? 2 : 1)}:1|{moved},e,f";
					Assert.Equal(new[] { moveEvent }, observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(new[] { moveEvent, action switch
					{
						NotifyCollectionChangedAction.Add => $"insert:6:1|{moved},e,f,x",
						NotifyCollectionChangedAction.Move => $"move:4:5:1|{moved},f,e",
						_ => $"change:4:1|{moved},x,f",
					} }, observer.Events);
					Assert.Equal(first.Concat(second).Concat(third), Items(adapter.ItemsSource));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task GroupedPlainListReorderOvertakesReplacementOnlyWhenGroupIsUnique(bool repeated, bool crossGroup)
		{
			var plain = new List<string> { "a", "b", "c" };
			var observable = new ObservableCollection<string> { "d", "e" };
			var destination = new List<string> { "f", "g", "h" };
			var groups = crossGroup
				? repeated ? new IList[] { plain, destination, observable, destination } : new IList[] { plain, destination, observable }
				: repeated ? new IList[] { plain, observable, plain } : new IList[] { plain, observable };
			var view = CreateCollectionView(groups);
			view.IsGrouped = view.CanReorderItems = true;
			view.CanMixGroups = crossGroup;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => observable[0] = "x").GetAwaiter().GetResult();
					Assert.Equal(!repeated, adapter.OnItemMove(0, crossGroup ? 4 : 1));
					Assert.Equal(repeated ? 0 : 1, completed);
					if (crossGroup)
					{
						Assert.Equal(repeated ? new[] { "a", "b", "c" } : new[] { "b", "c" }, plain);
						Assert.Equal(repeated ? new[] { "f", "g", "h" } : new[] { "f", "g", "a", "h" }, destination);
						Assert.Equal(repeated ? Array.Empty<string>() : new[] { "move:0:4:1|b,c,f,g,a,h,d,e" }, observer.Events);
						await DispatchBarrier(view);
						Assert.Equal(repeated ? new[] { "change:6:1|a,b,c,f,g,h,x,e,f,g,h" } :
							new[] { "move:0:4:1|b,c,f,g,a,h,d,e", "change:6:1|b,c,f,g,a,h,x,e" }, observer.Events);
						Assert.False(observer.NotifiedDuringLayout);
						return;
					}
					Assert.Equal(repeated ? new[] { "a", "b", "c" } : new[] { "b", "a", "c" }, plain);
					Assert.Equal(repeated ? Array.Empty<string>() : new[] { "move:0:1:1|b,a,c,d,e" }, observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(repeated ? new[] { "change:3:1|a,b,c,x,e,a,b,c" } :
						new[] { "move:0:1:1|b,a,c,d,e", "change:3:1|b,a,c,x,e" }, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task PlainListReorderOvertakesDisjointGroupEdits(bool earlierGroup, bool move)
		{
			var plain = new List<string> { "a", "b", "c" };
			var other = new ObservableCollection<string> { "d", "e" };
			var view = CreateCollectionView(earlierGroup ? new IList[] { other, plain } : new IList[] { plain, other });
			view.IsGrouped = view.CanReorderItems = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						if (move)
							other.Move(0, 1);
						else
							other.Add("f");
					}).GetAwaiter().GetResult();
					var inline = move || !earlierGroup;
					var drag = earlierGroup ? "move:2:3:1|d,e,b,a,c" : "move:0:1:1|b,a,c,d,e";
					Assert.Equal(inline, adapter.OnItemMove(earlierGroup ? 2 : 0, earlierGroup ? 3 : 1));
					Assert.Equal(inline ? 1 : 0, completed);
					Assert.Equal(inline ? new[] { drag } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal((move, earlierGroup) switch
					{
						(true, true) => new[] { drag, "move:0:1:1|e,d,b,a,c" },
						(true, false) => new[] { drag, "move:3:4:1|b,a,c,e,d" },
						(false, true) => new[] { "insert:2:1|d,e,f,a,b,c" },
						_ => new[] { drag, "insert:5:1|b,a,c,d,e,f" }
					}, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(true, -1, -1, false)]
		[InlineData(false, -1, -1, false)]
		[InlineData(true, 0, -1, false)]
		[InlineData(true, 1, -1, false)]
		[InlineData(false, 0, -1, false)]
		[InlineData(true, -1, 0, false)]
		[InlineData(false, -1, 0, false)]
		[InlineData(true, -1, 1, false)]
		[InlineData(false, -1, 1, false)]
		[InlineData(true, -1, -1, true)]
		[InlineData(false, -1, -1, true)]
		[InlineData(true, 0, -1, true)]
		[InlineData(true, 1, -1, true)]
		public Task GroupedMixedReorderOvertakesOnlyDisjointBackgroundEdits(bool fromPlain, int endpointReplacementIndex, int repeatedGroup, bool append)
		{
			IList<string> first = fromPlain ? new List<string> { "a", "b" } : new ObservableCollection<string> { "a", "b" };
			IList<string> second = fromPlain ? new ObservableCollection<string> { "c", "d" } : new List<string> { "c", "d" };
			var other = new ObservableCollection<string> { "e", "f" };
			var groups = repeatedGroup < 0 ? new[] { first, second, other } : new[] { first, second, other, repeatedGroup == 0 ? first : second };
			var view = CreateCollectionView(groups);
			view.IsGrouped = view.CanReorderItems = view.CanMixGroups = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					var replaceEndpoint = endpointReplacementIndex >= 0;
					var pending = replaceEndpoint ? (fromPlain ? second : first) : other;
					var movesInline = repeatedGroup < 0 && (!replaceEndpoint || (fromPlain && endpointReplacementIndex == 0));
					var pendingIndex = replaceEndpoint ? (fromPlain ? 2 : 0) + endpointReplacementIndex : 4;
					if (fromPlain && replaceEndpoint && movesInline)
						pendingIndex--;
					Task.Run(() =>
					{
						if (replaceEndpoint)
							pending[endpointReplacementIndex] = "x";
						if (append)
							other.Add("y");
						else if (!replaceEndpoint)
							other[0] = "x";
					}).GetAwaiter().GetResult();
					Assert.Equal(movesInline, adapter.OnItemMove(0, 2));
					Assert.Equal(movesInline ? 1 : 0, completed);
					Assert.Equal(movesInline ? new[] { "move:0:2:1|b,c,a,d,e,f" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					var finalItems = groups.SelectMany(group => group).ToArray();
					Assert.Equal(finalItems, Items(adapter.ItemsSource));
					var update = append ? "insert:6" : $"change:{pendingIndex}";
					Assert.Equal($"{update}:1|{string.Join(",", finalItems)}", observer.Events[^1]);
					Assert.Equal((movesInline ? 2 : 1) + (replaceEndpoint && append ? 1 : 0), observer.Events.Count);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task GroupedMixedReorderResetKeepsBothEndpointsStaged(bool fromPlain)
		{
			var observable = new ReorderResetCollection(resetOnRemove: !fromPlain);
			observable.Add(fromPlain ? "c" : "a");
			observable.Add(fromPlain ? "d" : "b");
			var plain = fromPlain ? new List<string> { "a", "b" } : new List<string> { "c", "d" };
			var other = new ObservableCollection<string> { "e", "f" };
			var groups = fromPlain ? new IList<string>[] { plain, observable, other } : [observable, plain, other];
			var view = CreateCollectionView(groups);
			view.IsGrouped = view.CanReorderItems = view.CanMixGroups = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				const int changes = 65;
				var recycler = handler.PlatformView;
				var betweenBatches = new TaskCompletionSource<(int Delivered, int Count, string[] Rows)>(
					TaskCreationOptions.RunContinuationsAsynchronously);
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, changes + 1, onFirstChange: recording =>
					Assert.True(view.Dispatcher.Dispatch(() => betweenBatches.TrySetResult(
						(recording.Events.Count, adapter.ItemCount, Items(adapter.ItemsSource))))));
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						for (int i = 0; i < changes; i++)
							other[0] = $"x{i}";
					}).GetAwaiter().GetResult();
					observable.ResetOnStructuralChange = true;
					Assert.False(adapter.OnItemMove(0, 2));
					Assert.Equal(new[] { "a", "b", "c", "d", "e", "f" }, Items(adapter.ItemsSource));
					Assert.Equal(new[] { "b", "c", "a", "d", "x64", "f" }, groups.SelectMany(group => group));
					Assert.Empty(observer.Events);

					var intermediate = await betweenBatches.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(64, intermediate.Delivered);
					Assert.Equal(6, intermediate.Count);
					Assert.Equal(new[] { "a", "b", "c", "d", "x63", "f" }, intermediate.Rows);
					await DispatchBarrier(view);
					Assert.Equal(Enumerable.Range(0, changes).Select(i => $"change:4:1|a,b,c,d,x{i},f")
						.Append("reset|b,c,a,d,x64,f"), observer.Events);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(-1, true)]
		[InlineData(1, true)]
		[InlineData(2, false)]
		[InlineData(3, false)]
		public Task GroupedMixedReorderOvertakesOnlyDisjointEndpointChanges(int moveTo, bool movesInline)
		{
			var first = new List<string> { "a", "b" };
			var second = new RangeObservableCollection<string>("c", "d", "e", "f");
			var view = CreateCollectionView(new IList[] { first, second });
			view.IsGrouped = view.CanReorderItems = view.CanMixGroups = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				using var observer = new RecordingObserver(handler.PlatformView, adapter.ItemsSource, 3);
				Layout(handler.PlatformView);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Task.Run(() =>
					{
						second.ReplaceRange(0, 2, "x", "y");
						if (moveTo >= 0)
							second.Move(0, moveTo);
					}).GetAwaiter().GetResult();

					Assert.Equal(movesInline, adapter.OnItemMove(0, 4));
					Assert.Equal(movesInline ? 1 : 0, completed);
					Assert.Equal(movesInline ? new[] { "move:0:4:1|b,c,d,e,a,f" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					if (movesInline)
					{
						Assert.Equal(moveTo < 0
							? new[] { "move:0:4:1|b,c,d,e,a,f", "change:1:2|b,x,y,e,a,f" }
							: new[] { "move:0:4:1|b,c,d,e,a,f", "change:1:2|b,x,y,e,a,f", "move:1:2:1|b,y,x,e,a,f" },
							observer.Events);
					}
					Assert.Equal(moveTo switch
					{
						-1 => new[] { "b", "x", "y", "e", "a", "f" },
						1 => new[] { "b", "y", "x", "e", "a", "f" },
						2 => new[] { "a", "b", "y", "e", "x", "f" },
						_ => new[] { "a", "b", "y", "e", "f", "x" }
					}, Items(adapter.ItemsSource));
					Assert.Equal(first.Concat(second), Items(adapter.ItemsSource));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(false, false, true)]
		[InlineData(false, false, false, true)]
		[InlineData(false, false, false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, false, false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, true, false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, false, false, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, false, false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, false, false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, true, false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, false, false, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		public Task MainThreadGroupRemovalOvertakesOnlyIndependentBackgroundMove(bool removalFirst, bool duringLayout,
			bool shiftAfterMove = false, bool repeatedSibling = false,
			ItemsUpdatingScrollMode mode = ItemsUpdatingScrollMode.KeepScrollOffset)
		{
			var moving = new ObservableCollection<object> { "a", "b", "c" };
			var removing = new ObservableCollection<object> { "d", "e" };
			var groups = repeatedSibling ? new[] { moving, moving, removing } :
				removalFirst ? new[] { removing, moving } : new[] { moving, removing };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = mode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, shiftAfterMove || repeatedSibling ? 3 : 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						moving.Move(0, 1);
						if (shiftAfterMove)
							moving.Add("f");
					}).GetAwaiter().GetResult();
					if (duringLayout)
					{
						var manager = new ReentrantLayoutManager(recycler.Context, () => removing.RemoveAt(1));
						recycler.SetLayoutManager(manager);
						Layout(recycler);
						Assert.True(manager.Invoked);
					}
					else
						removing.RemoveAt(1);

					var removal = removalFirst ? "remove:1:1|d,a,b,c" : "remove:4:1|a,b,c,d";
					var deferred = duringLayout || shiftAfterMove || repeatedSibling;
					Assert.Equal(repeatedSibling ? 8 : deferred ? 5 : 4, adapter.ItemCount);
					Assert.Equal(repeatedSibling ? 7 : deferred ? 4 : -1, adapter.GetPositionForItem("e"));
					Assert.Equal(deferred ? Array.Empty<string>() : new[] { removal }, observer.Events);

					await DispatchBarrier(view);
					Assert.Equal(repeatedSibling
						? new[] { "move:0:1:1|b,a,c,a,b,c,d,e", "move:3:4:1|b,a,c,b,a,c,d,e", "remove:7:1|b,a,c,b,a,c,d" }
						: shiftAfterMove ? new[] { "move:0:1:1|b,a,c,d,e", "insert:3:1|b,a,c,f,d,e", "remove:5:1|b,a,c,f,d" }
						: duringLayout ? new[] { "move:0:1:1|b,a,c,d,e", "remove:4:1|b,a,c,d" }
						: new[] { removal, removalFirst ? "move:1:2:1|d,b,a,c" : "move:0:1:1|b,a,c,d" },
						observer.Events);
					Assert.Equal(groups.Sum(group => group.Count), adapter.ItemCount);
					Assert.Equal(groups.SelectMany(group => group).Cast<string>(), Items(adapter.ItemsSource));
					Assert.Equal(-1, adapter.GetPositionForItem("e"));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(1, true)]
		[InlineData(2, false)]
		[InlineData(3, false)]
		public Task ObservableCrossGroupReorderOvertakesOnlyMovesBeforeForwardTarget(int moveTo, bool movesInline)
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c", "d", "e", "f" };
			var view = CreateCollectionView(new[] { first, second });
			view.IsGrouped = view.CanReorderItems = view.CanMixGroups = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, movesInline ? 2 : 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => second.Move(0, moveTo)).GetAwaiter().GetResult();

					Assert.Equal(movesInline, adapter.OnItemMove(0, 4));
					Assert.Equal(movesInline ? 1 : 0, completed);
					Assert.Equal(movesInline ? new[] { "move:0:4:1|b,c,d,e,a,f" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(moveTo switch
					{
						1 => new[] { "move:0:4:1|b,c,d,e,a,f", "move:1:2:1|b,d,c,e,a,f" },
						2 => new[] { "move:2:4:1|a,b,d,e,c,f" },
						_ => new[] { "move:2:5:1|a,b,d,e,f,c" },
					}, observer.Events);
					Assert.Equal(first.Concat(second), Items(adapter.ItemsSource));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(3, true)]
		[InlineData(0, false)]
		[InlineData(3, true, true)]
		[InlineData(0, false, true)]
		[InlineData(3, true, true, true)]
		public Task NativeGroupedReorderOvertakesOnlyDisjointRootMoves(int destination, bool movesInline,
			bool sameGroup = false, bool plain = false)
		{
			IList<string> first = plain ? new List<string> { "a", "b" } : new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c", "d" };
			var third = new ObservableCollection<string> { "e" };
			var fourth = new ObservableCollection<string> { "f" };
			var groups = new ObservableCollection<IList<string>> { first, second, third, fourth };
			var view = CreateCollectionView(groups);
			view.IsGrouped = view.CanReorderItems = view.CanMixGroups = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				Layout(handler.PlatformView);
				Task.Run(() => groups.Move(2, destination)).GetAwaiter().GetResult();

				Assert.Equal(movesInline, adapter.OnItemMove(1, sameGroup ? 0 : 2));
				Assert.Equal(movesInline ? 1 : 0, completed);
				if (movesInline)
				{
					Assert.Equal(sameGroup ? new[] { "b", "a" } : new[] { "a" }, first);
					Assert.Equal(sameGroup ? new[] { "c", "d" } : new[] { "c", "b", "d" }, second);
					AssertItems(adapter.ItemsSource, sameGroup ? ["b", "a", "c", "d", "e", "f"] : ["a", "c", "b", "d", "e", "f"]);
				}

				await DispatchBarrier(view);
				Assert.Equal(groups.SelectMany(group => group), Items(adapter.ItemsSource));
			});
		}

		[Theory]
		[InlineData(0, true, false)]
		[InlineData(1, false, false)]
		[InlineData(2, false, false)]
		[InlineData(1, false, true)]
		public Task NativeCrossGroupReorderOvertakesOnlyDisjointChildChanges(int replacedIndex, bool movesInline, bool replaceDestination)
		{
			var first = new ObservableCollection<string> { "a", "b", "c" };
			var second = new ObservableCollection<string> { "d", "e", "f" };
			var view = CreateCollectionView(new[] { first, second });
			view.IsGrouped = view.CanReorderItems = view.CanMixGroups = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => (replaceDestination ? second : first)[replacedIndex] = "x").GetAwaiter().GetResult();
					Assert.Equal(movesInline, adapter.OnItemMove(1, 3));
					Assert.Equal(movesInline ? 1 : 0, completed);
					Assert.Equal(movesInline ? new[] { "move:1:3:1|a,c,d,b,e,f" } : Array.Empty<string>(), observer.Events);
					if (replaceDestination)
						AssertItems(adapter.ItemsSource, "a", "b", "c", "d", "e", "f");

					await DispatchBarrier(view);
					if (replaceDestination)
					{
						Assert.Equal(new[] { "change:4:1|a,b,c,d,x,f" }, observer.Events);
						Assert.Equal(first.Concat(second), Items(adapter.ItemsSource));
						Assert.Equal(0, completed);
						Layout(recycler);
						Assert.False(observer.NotifiedDuringLayout);
						return;
					}

					if (!movesInline)
						Assert.True(adapter.OnItemMove(1, 3));
					Assert.Equal(new[] { replacedIndex == 0 ? "x" : "a", replacedIndex == 2 ? "x" : "c" }, first);
					Assert.Equal(new[] { "d", replacedIndex == 1 ? "x" : "b", "e", "f" }, second);
					Assert.Equal(replacedIndex switch
					{
						0 => new[] { "move:1:3:1|a,c,d,b,e,f", "change:0:1|x,c,d,b,e,f" },
						1 => new[] { "change:1:1|a,x,c,d,e,f", "move:1:3:1|a,c,d,x,e,f" },
						_ => new[] { "change:2:1|a,b,x,d,e,f", "move:1:3:1|a,x,d,b,e,f" }
					}, observer.Events);
					Assert.Equal(1, completed);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(3, true, false)]
		[InlineData(1, false, false)]
		[InlineData(3, true, true)]
		[InlineData(1, false, true)]
		public Task NativeReorderOvertakesOnlyTrailingRemovals(int removedIndex, bool movesInline, bool grouped)
		{
			var items = new ObservableCollection<string> { "a", "b", "c", "d" };
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.CanReorderItems = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, movesInline ? 2 : 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => items.RemoveAt(removedIndex)).GetAwaiter().GetResult();
					Assert.Equal(movesInline, adapter.OnItemMove(0, 1));
					Assert.Equal(movesInline ? 1 : 0, completed);
					Assert.Equal(movesInline ? new[] { "move:0:1:1|b,a,c,d" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(movesInline ? new[] { "move:0:1:1|b,a,c,d", "remove:3:1|b,a,c" } :
						new[] { "remove:1:1|a,c,d" }, observer.Events);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public void NativeGroupedReorderRejectsRepeatedChildWithDisjointPendingRemoval()
		{
			var items = new ObservableCollection<string> { "a", "b", "c", "d" };
			var view = CreateCollectionView(new[] { items, items });
			view.IsGrouped = true;
			var dispatcher = new QueuedDispatcher { IsDispatchRequired = true };
			using var collectionDispatcher = new ItemsViewCollectionChangedDispatcher(dispatcher);
			using var source = new ObservableGroupedSource(view, null, collectionDispatcher);
			var snapshot = ((ObservableItemsSource)source.GetGroupItemsViewSource(0)).Snapshot;
			var changeDispatcher = (MarshalingObservableCollection.ICollectionChangeDispatcher)collectionDispatcher;
			changeDispatcher.DispatchChange(() => { }, false, new(NotifyCollectionChangedAction.Remove, "d", 3), snapshot);

			// Even a backlog local to this occurrence cannot make a shared source safe to mutate.
			dispatcher.IsDispatchRequired = false;
			Assert.False(collectionDispatcher.TryBeginReorderAhead(snapshot, 0, 1));
			dispatcher.RunPending();
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void NativeCrossGroupReorderRejectsRepeatedEndpointSnapshot(bool repeatDestination)
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c", "d" };
			var view = CreateCollectionView(new[] { first, second, repeatDestination ? second : first });
			view.IsGrouped = true;
			var dispatcher = new QueuedDispatcher { IsDispatchRequired = true };
			using var collectionDispatcher = new ItemsViewCollectionChangedDispatcher(dispatcher);
			using var source = new ObservableGroupedSource(view, null, collectionDispatcher);
			var from = ((ObservableItemsSource)source.GetGroupItemsViewSource(0)).Snapshot;
			var to = ((ObservableItemsSource)source.GetGroupItemsViewSource(1)).Snapshot;
			var changeDispatcher = (MarshalingObservableCollection.ICollectionChangeDispatcher)collectionDispatcher;
			changeDispatcher.DispatchChange(() => { }, true,
				new(NotifyCollectionChangedAction.Replace, "x", "c", 0), to);

			dispatcher.IsDispatchRequired = false;
			Assert.False(collectionDispatcher.TryBeginCrossGroupReorderAhead(from, 0, to, 1));
			dispatcher.RunPending();
		}

		[Fact]
		public async Task NativeReorderRejectsLayoutAndPendingChangesThenMovesSynchronouslyOnce()
		{
			var items = new ObservableCollection<string> { "a", "b", "c" };
			var view = CreateCollectionView(items);
			view.CanReorderItems = true;
			await WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				using var observer = new RecordingObserver(recyclerView, source, 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						// Reject even before there is pending collection work.
						Assert.False(adapter.OnItemMove(0, 2));
						Assert.Equal(new[] { "a", "b", "c" }, items);
						AssertItems(source, "a", "b", "c");
						Assert.Empty(observer.Events);

						items.Insert(1, "d");
						Assert.False(adapter.OnItemMove(0, 2));
						Assert.Equal(new[] { "a", "d", "b", "c" }, items);
						AssertItems(source, "a", "b", "c");
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					Assert.False(recyclerView.IsComputingLayout);
					// Layout has ended, but a native move must not overtake the queued Add.
					Assert.False(adapter.OnItemMove(0, 2));
					Assert.Equal(new[] { "a", "d", "b", "c" }, items);
					AssertItems(source, "a", "b", "c");
					Assert.Empty(observer.Events);

					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					await DispatchBarrier(view);
					Assert.Equal(new[] { "insert:1:1|a,d,b,c" }, observer.Events);
					Assert.True(adapter.OnItemMove(0, 2));
					// Ordinary native reorder must update both lists and notify synchronously.
					Assert.Equal(new[] { "d", "b", "a", "c" }, items);
					AssertItems(source, "d", "b", "a", "c");
					Assert.Equal(new[]
					{
						"insert:1:1|a,d,b,c",
						"move:0:2:1|d,b,a,c"
					}, observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(2, observer.Events.Count);
					Assert.False(observer.NotifiedDuringLayout);
					Layout(recyclerView);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public async Task ScalarRootReplacementAndAdditionReloadOnlyRealGroups()
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c" };
			var third = new ObservableCollection<string> { "d" };
			var groups = new ObservableCollection<object> { first, second };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.Header = new Label { Text = "Header" };
			view.Footer = new Label { Text = "Footer" };
			view.GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });
			view.GroupFooterTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });
			await WithRecyclerView(view, (handler, adapter) =>
			{
				var source = adapter.ItemsSource;
				// Mixed roots have unrelated GetGroup/GetItem limitations. Observe only
				// counts: strings must never become IEnumerable<char> groups.
				using var observer = new RecordingObserver(handler.PlatformView, source, 5, recordItems: false);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Assert.Equal(9, source.Count);
					groups[0] = "not a character group";
					Assert.Equal(5, source.Count);
					Assert.Equal(new[] { "reset|count=5" }, observer.Events);

					groups.Insert(0, 42);
					Assert.Equal(5, source.Count);
					Assert.Equal(2, observer.Events.Count);

					// This Add has only a real group in NewItems, but its raw root
					// index is invalid for the filtered list. It must also reload.
					groups.Add(third);
					Assert.Equal(8, source.Count);
					Assert.Equal(3, observer.Events.Count);

					groups[1] = first;
					Assert.Equal(12, source.Count);
					Assert.Equal(4, observer.Events.Count);
					groups.Add("another scalar");
					Assert.Equal(12, source.Count);
					Assert.Equal(12, adapter.ItemCount);
					Assert.Equal(new[]
					{
						"reset|count=5",
						"reset|count=5",
						"reset|count=8",
						"reset|count=12",
						"reset|count=12"
					}, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData("add")]
		[InlineData("remove")]
		[InlineData("replace")]
		[InlineData("replace-shrink")]
		[InlineData("replace-grow")]
		public async Task BulkRootChangesPreserveQueuedUnaffectedChildInsertion(string change)
		{
			var prefix = new ObservableCollection<string> { "p" };
			var first = new ObservableCollection<string> { "a" };
			var second = new ObservableCollection<string> { "b" };
			var survivor = new ObservableCollection<string> { "z" };
			var addedFirst = new ObservableCollection<string> { "d" };
			var addedSecond = new ObservableCollection<string> { "e" };
			var groups = new RangeObservableCollection<ObservableCollection<string>>(
				prefix, first, second, survivor);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.Header = new Label { Text = "Header" };
			view.Footer = new Label { Text = "Footer" };
			view.GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });
			view.GroupFooterTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });
			var expected = change switch
			{
				"add" => new[] { "insert:4:6|p,d,e,a,b,z", "insert:17:1|p,d,e,a,b,x,z" },
				"remove" => new[] { "remove:4:6|p,z", "insert:5:1|p,x,z" },
				"replace" => new[] { "change:4:6|p,d,e,z", "insert:11:1|p,d,e,x,z" },
				"replace-shrink" => new[] { "reset|p,d,z", "insert:8:1|p,d,x,z" },
				"replace-grow" => new[] { "reset|p,d,e,b,z", "insert:14:1|p,d,e,b,x,z" },
				_ => throw new ArgumentOutOfRangeException(nameof(change))
			};

			await WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				var survivorSource = source.GetGroupItemsViewSource(3);
				using var observer = new RecordingObserver(recyclerView, source, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						switch (change)
						{
							case "add":
								groups.InsertRange(1, addedFirst, addedSecond);
								break;
							case "remove":
								groups.RemoveRange(1, 2);
								break;
							case "replace":
								groups.ReplaceRange(1, 2, addedFirst, addedSecond);
								break;
							case "replace-shrink":
								groups.ReplaceRange(1, 2, addedFirst);
								break;
							case "replace-grow":
								groups.ReplaceRange(1, 1, addedFirst, addedSecond);
								break;
						}
						survivor.Insert(0, "x");
						Assert.Equal(14, source.Count);
						AssertItems(source, "p", "a", "b", "z");
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(expected, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
					var survivorIndex = change switch
					{
						"add" => 5,
						"remove" => 1,
						"replace-shrink" => 2,
						"replace-grow" => 4,
						_ => 3
					};
					Assert.Same(survivorSource, source.GetGroupItemsViewSource(survivorIndex));
					Assert.Equal(expected[1].Split('|')[1].Split(','), Items(source));
					Assert.Equal(3 * (survivorIndex + 1) + 3, source.Count);
					Layout(recyclerView);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ZeroLengthRootRemovalAtEndDoesNotNotify(bool hasGroup)
		{
			var groups = hasGroup
				? new RangeObservableCollection<ObservableCollection<string>>(new ObservableCollection<string> { "a" })
				: new RangeObservableCollection<ObservableCollection<string>>();
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, (handler, adapter) =>
			{
				var source = adapter.ItemsSource;
				using var observer = new RecordingObserver(handler.PlatformView, source, 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					groups.RemoveRange(groups.Count, 0);
					Layout(handler.PlatformView);
					Assert.Empty(observer.Events);
					Assert.Equal(groups.Count, Assert.IsType<ObservableGroupedSource>(source).GroupCount);
					AssertItems(source, hasGroup ? new[] { "a" } : Array.Empty<string>());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task ForwardRangeMovePreservesItemOrderAndAffectedRangeDuringLayout()
		{
			var items = new RangeObservableCollection<string>("a", "b", "c", "d", "e", "f");
			await WithRecyclerView(CreateCollectionView(items), async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				using var observer = new RecordingObserver(recyclerView, source, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						items.MoveRange(1, 3, 2);
						Assert.Equal(new[] { "a", "d", "e", "b", "c", "f" }, items);
						items.Add("g");
						AssertItems(source, "a", "b", "c", "d", "e", "f");
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new[]
					{
						"change:1:4|a,d,e,b,c,f",
						"insert:6:1|a,d,e,b,c,f,g"
					}, observer.Events);
					AssertItems(source, "a", "d", "e", "b", "c", "f", "g");
					Assert.False(observer.NotifiedDuringLayout);
					Layout(recyclerView);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public async Task GroupedChildRangeMoveUsesAbsoluteStartAndUnchangedCount()
		{
			var items = new RangeObservableCollection<string>("a", "b", "c", "d", "e", "f");
			var view = CreateCollectionView(new[] { new ObservableCollection<string> { "prefix" }, items });
			view.IsGrouped = true;
			view.Header = new Label { Text = "Header" };

			await WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				using var observer = new RecordingObserver(recyclerView, source, 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						items.MoveRange(1, 3, 2);
						Assert.Empty(observer.Events);
						AssertItems(source, "prefix", "a", "b", "c", "d", "e", "f");
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal("change:3:4|prefix,a,d,e,b,c,f", Assert.Single(observer.Events));
					Assert.Equal(8, adapter.ItemCount);
					Assert.False(observer.NotifiedDuringLayout);
					Layout(recyclerView);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		static async Task DispatchBarrier(CollectionView view, ItemsViewCollectionChangedDispatcher dispatcher = null)
		{
			var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			dispatcher ??= ((view.Handler as CollectionViewHandler)?.PlatformView.GetAdapter() as
				ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>)?.CollectionChangedDispatcher;
			using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(5));
			void CheckDrain()
			{
				if (timeout.IsCancellationRequested)
					return;
				if (dispatcher?.HasScheduledDrain == true)
					Assert.True(view.Dispatcher.Dispatch(CheckDrain));
				else
					completion.TrySetResult(true);
			}
			Assert.True(view.Dispatcher.Dispatch(CheckDrain));
			await completion.Task.WaitAsync(timeout.Token);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ObserverMoveWaitsOnlyForOlderChangesAffectingItsIndices(bool prepend)
		{
			var items = new ObservableCollection<string> { "a", "b", "c" };
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, onFirstInsert: _ =>
				{
					Assert.False(recycler.IsComputingLayout);
					items.Move(1, 2);
					AssertItems(adapter.ItemsSource, prepend ? new[] { "a", "b", "c", "d" } : new[] { "a", "c", "b", "d" });
				});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() =>
					{
						items.Add("d");
						if (prepend)
							items.Insert(0, "x");
						else
							items.Add("e");
					}).GetAwaiter().GetResult();
					await DispatchBarrier(view);
					Assert.Equal(prepend
						? new[] { "insert:3:1|a,b,c,d", "insert:0:1|x,a,b,c,d", "move:1:2:1|x,b,a,c,d" }
						: new[] { "insert:3:1|a,b,c,d", "move:1:2:1|a,c,b,d", "insert:4:1|a,c,b,d,e" }, observer.Events);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ObserverReplacementInAnotherGroupStaysSynchronous(bool pendingGroupBeforeReplacement)
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c", "d" };
			var view = CreateCollectionView(pendingGroupBeforeReplacement ? new[] { second, first } : new[] { first, second });
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, onFirstInsert: _ =>
				{
					first[0] = "x";
					Assert.Equal(pendingGroupBeforeReplacement ? 3 : 0, adapter.GetPositionForItem("x"));
				});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() =>
					{
						second.Add("e");
						second.Add("f");
					}).GetAwaiter().GetResult();
					await DispatchBarrier(view);
					Assert.Equal(pendingGroupBeforeReplacement
						? new[] { "insert:2:1|c,d,e,a,b", "change:3:1|c,d,e,x,b", "insert:3:1|c,d,e,f,x,b" }
						: new[] { "insert:4:1|a,b,c,d,e", "change:0:1|x,b,c,d,e", "insert:5:1|x,b,c,d,e,f" }, observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task MainThreadGroupedReplacementOvertakesOnlyLaterGroupInsertions(bool pendingGroupBeforeReplacement, bool repeatedPendingGroup)
		{
			var items = new ObservableCollection<object> { "a", "b", "c" };
			var other = new ObservableCollection<object> { "d" };
			var groups = pendingGroupBeforeReplacement ? repeatedPendingGroup ? new[] { other, items, other } : new[] { other, items }
				: repeatedPendingGroup ? new[] { items, other, other } : new[] { items, other };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, groups.Length);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => other.Add("e")).GetAwaiter().GetResult();
					Assert.Empty(observer.Events);
					items[1] = "y";
					var inline = !pendingGroupBeforeReplacement;
					Assert.Equal(inline ? 1 : -1, adapter.GetPositionForItem("y"));
					Assert.Equal(inline ? new[] { repeatedPendingGroup ? "change:1:1|a,y,c,d,d" : "change:1:1|a,y,c,d" }
						: Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal((pendingGroupBeforeReplacement, repeatedPendingGroup) switch
					{
						(true, true) => new[] { "insert:1:1|d,e,a,b,c,d", "insert:6:1|d,e,a,b,c,d,e", "change:3:1|d,e,a,y,c,d,e" },
						(true, false) => new[] { "insert:1:1|d,e,a,b,c", "change:3:1|d,e,a,y,c" },
						(false, true) => new[] { "change:1:1|a,y,c,d,d", "insert:4:1|a,y,c,d,e,d", "insert:6:1|a,y,c,d,e,d,e" },
						_ => new[] { "change:1:1|a,y,c,d", "insert:4:1|a,y,c,d,e" },
					}, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task ObserverReplacementWaitsForOverlappingReplacementBacklog()
		{
			var items = new ObservableCollection<string> { "a", "b", "c", "d", "e" };
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 4, onFirstChange: _ =>
				{
					items[1] = "R";
					Assert.Equal("b", adapter.ItemsSource.GetItem(1));
				});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() =>
					{
						items[4] = "E";
						items[1] = "B";
						items[3] = "D";
					}).GetAwaiter().GetResult();
					await DispatchBarrier(view);
					Assert.Equal(new[] { "change:4:1|a,b,c,d,E", "change:1:1|a,B,c,d,E",
						"change:3:1|a,B,c,D,E", "change:1:1|a,R,c,D,E" }, observer.Events);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task ObserverReplacementWaitsForOverlappingGroupBacklog()
		{
			var first = new ObservableCollection<string> { "a", "b", "c" };
			var second = new ObservableCollection<string> { "d", "e", "f" };
			var view = CreateCollectionView(new[] { first, second });
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 4, onFirstChange: _ =>
				{
					first[1] = "R";
					Assert.Equal("b", adapter.ItemsSource.GetItem(1));
				});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() =>
					{
						first[2] = "C";
						first[1] = "B";
						second[1] = "E";
					}).GetAwaiter().GetResult();
					await DispatchBarrier(view);
					Assert.Equal(new[] { "change:2:1|a,b,C,d,e,f", "change:1:1|a,B,C,d,e,f",
						"change:4:1|a,B,C,d,E,f", "change:1:1|a,R,C,d,E,f" }, observer.Events);
					Assert.Equal(first.Concat(second), Items(adapter.ItemsSource));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task ObserverReplacementsAtDifferentIndicesStayInlineThroughAppendBacklog()
		{
			const int appendCount = 256;
			var items = new ObservableCollection<string> { "a", "b" };
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var inserts = 0;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, appendCount * 2,
					recordItems: false, onInsert: recording =>
					{
						var row = inserts % 2;
						var replacement = $"replacement {inserts++}";
						items[row] = replacement;
						Assert.Equal(replacement, adapter.ItemsSource.GetItem(row));
						Assert.Equal(inserts * 2, recording.Events.Count);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() =>
					{
						for (var i = 0; i < appendCount; i++)
							items.Add($"append {i}");
					}).GetAwaiter().GetResult();

					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(appendCount, inserts);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		[InlineData(true, true, true)]
		public Task ObserverTailAppendCanOvertakeOnlyBackgroundReplacements(bool synchronous, bool pendingInsertion, bool fromReplacement = false)
		{
			var items = new ObservableCollection<object> { "a", "b", "c" };
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var inline = synchronous && !pendingInsertion;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var countAfterFirstChange = fromReplacement ? 3 : 4;
				void AppendFromObserver(RecordingObserver _)
				{
					Assert.Equal(countAfterFirstChange, adapter.ItemCount);
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items.Add("e");
						Assert.Equal(countAfterFirstChange + (inline ? 1 : 0), adapter.ItemCount);
						Assert.Equal(inline ? countAfterFirstChange : -1, adapter.GetPositionForItem("e"));
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
				}
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3,
					onFirstInsert: fromReplacement ? null : AppendFromObserver,
					onFirstChange: fromReplacement ? AppendFromObserver : null);
				recycler.SetAdapter(null);
				// RecyclerView must observe the original change before the nested insertion.
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() =>
					{
						if (fromReplacement)
							items[2] = "d";
						else
							items.Add("d");
						if (pendingInsertion)
							items.Insert(0, "x");
						else
							items[0] = "x";
					}).GetAwaiter().GetResult();

					await DispatchBarrier(view);
					Assert.Equal(fromReplacement
						? inline ? new[] { "change:2:1|a,b,d", "insert:3:1|a,b,d,e", "change:0:1|x,b,d,e" } :
						pendingInsertion ? new[] { "change:2:1|a,b,d", "insert:0:1|x,a,b,d", "insert:4:1|x,a,b,d,e" } :
						new[] { "change:2:1|a,b,d", "change:0:1|x,b,d", "insert:3:1|x,b,d,e" }
						: inline ? new[] { "insert:3:1|a,b,c,d", "insert:4:1|a,b,c,d,e", "change:0:1|x,b,c,d,e" } :
						pendingInsertion ? new[] { "insert:3:1|a,b,c,d", "insert:0:1|x,a,b,c,d", "insert:5:1|x,a,b,c,d,e" } :
						new[] { "insert:3:1|a,b,c,d", "change:0:1|x,b,c,d", "insert:4:1|x,b,c,d,e" }, observer.Events);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Replace, false)]
		[InlineData(NotifyCollectionChangedAction.Add, false)]
		[InlineData(NotifyCollectionChangedAction.Remove, false)]
		[InlineData(NotifyCollectionChangedAction.Add, true)]
		[InlineData(null, false)]
		public void ObserverReplacementsDoNotRescanBacklog(NotifyCollectionChangedAction? backgroundAction, bool grouped)
		{
			const int backlogLength = 128;
			var dispatcher = new QueuedDispatcher { IsDispatchRequired = true };
			using var collectionDispatcher = new ItemsViewCollectionChangedDispatcher(dispatcher);
			var first = new ObservableCollection<int>(Enumerable.Range(0, 3 * backlogLength));
			var second = new ObservableCollection<int>(first);
			var view = CreateCollectionView(new[] { first, second });
			view.IsGrouped = grouped;
			using var groupedSource = grouped ? new ObservableGroupedSource(view, null, collectionDispatcher) : null;
			var ungroupedSnapshot = grouped ? null : new MarshalingObservableCollection.OwnedSnapshot(first, collectionDispatcher);
			var snapshot = grouped ? ((ObservableItemsSource)groupedSource.GetGroupItemsViewSource(0)).Snapshot : ungroupedSnapshot;
			var sibling = grouped ? ((ObservableItemsSource)groupedSource.GetGroupItemsViewSource(1)).Snapshot : snapshot;
			var changeDispatcher = (MarshalingObservableCollection.ICollectionChangeDispatcher)collectionDispatcher;
			var countedItems = new CountedReplacementItems { "item" };
			var inlineCount = 0;
			for (var i = 0; i < backlogLength; i++)
			{
				var pending = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace,
					countedItems, countedItems, 2 * i + 1);
				var pendingSnapshot = i % 2 == 0 ? snapshot : sibling;
				var observer = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace,
					"new", "old", backgroundAction is null || i % 2 == 0 ? 0 : 2);
				void ReplaceFromObserver()
				{
					var before = inlineCount;
					changeDispatcher.DispatchChange(() => inlineCount++, true, observer, snapshot);
					Assert.Equal(before + 1, inlineCount);
				}
				if (backgroundAction is null)
				{
					var tail = snapshot.Count + i;
					changeDispatcher.DispatchChange(ReplaceFromObserver, false,
						new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "tail", tail), snapshot);
					changeDispatcher.DispatchChange(ReplaceFromObserver, false,
						new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "tail", tail + 1), snapshot);
					changeDispatcher.DispatchChange(() => { }, false,
						new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, "tail", tail + 1), snapshot);
					changeDispatcher.DispatchChange(() => { }, true, pending, snapshot);
				}
				else if (backgroundAction != NotifyCollectionChangedAction.Replace)
				{
					changeDispatcher.DispatchChange(ReplaceFromObserver, false,
						new NotifyCollectionChangedEventArgs(backgroundAction.Value, "tail",
							backgroundAction == NotifyCollectionChangedAction.Add ? snapshot.Count + i : snapshot.Count - i - 1), pendingSnapshot);
					changeDispatcher.DispatchChange(() => { }, true, pending, pendingSnapshot);
				}
				else
					changeDispatcher.DispatchChange(ReplaceFromObserver, true, pending, snapshot);
			}

			dispatcher.IsDispatchRequired = false;
			var readsBeforeDrain = countedItems.CountReads;
			dispatcher.RunAllPending();
			Assert.Equal((backgroundAction is null ? 2 : 1) * backlogLength, inlineCount);
			Assert.InRange(countedItems.CountReads - readsBeforeDrain, 0, 12 * backlogLength);
			ungroupedSnapshot?.Dispose();
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void PostedCollectionDrainYieldsToOtherDispatcherWork(bool replenish)
		{
			const int changeCount = 256;
			var uiWork = new Queue<Action>();
			var scheduler = new CollectionChangeTestDispatcher(action =>
			{
				uiWork.Enqueue(action);
				return true;
			});
			using var dispatcher = new ItemsViewCollectionChangedDispatcher(scheduler);
			var delivered = new List<int>();
			void QueueChange(int index) => Assert.True(dispatcher.Dispatch(() =>
			{
				delivered.Add(index);
				if (replenish && index + 2 < changeCount)
					QueueChange(index + 2);
			}));

			for (var i = 0; i < (replenish ? 2 : changeCount); i++)
				QueueChange(i);
			Assert.True(scheduler.Dispatch(() =>
			{
				Assert.InRange(delivered.Count, 1, changeCount - 1);
				Assert.True(dispatcher.HasScheduledDrain);
			}));

			while (uiWork.TryDequeue(out var run))
				run();

			Assert.Equal(Enumerable.Range(0, changeCount), delivered);
			Assert.False(dispatcher.HasScheduledDrain);
		}

		[Theory]
		[InlineData(false, true, 3)]
		[InlineData(true, true, 2)]
		[InlineData(true, false, 3)]
		[InlineData(true, true, 1, true)]
		public async Task BackgroundAppendsCanPreserveApplicationDispatchOrder(
			bool preserveOrder, bool dispatchBetween, int expectedCount, bool duringLayout = false)
		{
			var items = new ObservableCollection<string> { "A" };
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var uiWork = new Queue<Action>();
			var scheduler = new CollectionChangeTestDispatcher(action =>
			{
				uiWork.Enqueue(action);
				return true;
			});
			const string switchName = ItemsViewCollectionChangedDispatcher.PreserveBackgroundDispatchOrderSwitch;
			AppContext.TryGetSwitch(switchName, out var previous);
			ItemsViewCollectionChangedDispatcher dispatcher;
			try
			{
				AppContext.SetSwitch(switchName, preserveOrder);
				dispatcher = new ItemsViewCollectionChangedDispatcher(scheduler, view);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
			using (dispatcher)
			{
				var snapshot = new MarshalingObservableCollection.OwnedSnapshot(items, dispatcher);
				var counts = new List<int>();
				snapshot.CollectionChanged += (_, _) => counts.Add(snapshot.Count);
				var callbackCount = -1;
				items.Add("B");
				if (dispatchBetween)
					scheduler.Dispatch(() => callbackCount = snapshot.Count);
				items.Add("C");
				if (!dispatchBetween)
					scheduler.Dispatch(() => callbackCount = snapshot.Count);

				scheduler.IsDispatchRequired = false;
				void DrainPostedWork()
				{
					while (uiWork.TryDequeue(out var run))
						run();
				}

				if (duringLayout)
				{
					await WithRecyclerView(CreateCollectionView(new[] { "layout anchor" }), (handler, _) =>
					{
						var recycler = handler.PlatformView;
						dispatcher.Attach(recycler);
						var previousManager = recycler.GetLayoutManager();
						using var manager = new ReentrantLayoutManager(recycler.Context, () =>
						{
							Assert.True(recycler.IsComputingLayout);
							// Run only the originally posted work, not the retry it schedules.
							for (int remaining = uiWork.Count; remaining > 0; remaining--)
								uiWork.Dequeue()();
							Assert.Empty(counts);
							Assert.Single(uiWork);
						});
						try
						{
							recycler.SetLayoutManager(manager);
							Layout(recycler);
							Assert.True(manager.Invoked);
							DrainPostedWork();
						}
						finally
						{
							recycler.SetLayoutManager(previousManager);
						}
						return Task.CompletedTask;
					});
				}
				else
					DrainPostedWork();

				snapshot.Dispose();
				Assert.Equal(expectedCount, callbackCount);
				Assert.Equal(new[] { 2, 3 }, counts);
				Assert.Equal(items, snapshot.Cast<string>());
				Assert.False(dispatcher.HasScheduledDrain);
			}
		}

		[Fact]
		public void BatchedBackgroundChangesDoNotAllocateDispatchCallbacks()
		{
			const int changeCount = 256;
			var uiWork = new Queue<Action>();
			var scheduler = new CollectionChangeTestDispatcher(action =>
			{
				uiWork.Enqueue(action);
				return true;
			});
			const string switchName = ItemsViewCollectionChangedDispatcher.PreserveBackgroundDispatchOrderSwitch;
			AppContext.TryGetSwitch(switchName, out var previous);
			ItemsViewCollectionChangedDispatcher dispatcher;
			try
			{
				AppContext.SetSwitch(switchName, false);
				dispatcher = new ItemsViewCollectionChangedDispatcher(scheduler);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}

			using (dispatcher)
			{
				var delivered = 0;
				Action change = () => delivered++;
				for (var i = 0; i < changeCount; i++)
					Assert.True(dispatcher.Dispatch(change));
				scheduler.IsDispatchRequired = false;
				while (uiWork.TryDequeue(out var run))
					run();
				Assert.False(dispatcher.HasScheduledDrain);

				scheduler.IsDispatchRequired = true;
				var before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < changeCount; i++)
					dispatcher.Dispatch(change);
				var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

				Assert.Single(uiWork);
				Assert.True(dispatcher.HasPendingChanges);
				Assert.InRange(allocated, 0, 512);
				scheduler.IsDispatchRequired = false;
				while (uiWork.TryDequeue(out var run))
					run();
				Assert.Equal(2 * changeCount, delivered);
			}
		}

		[Theory]
		[InlineData(false, 0)]
		[InlineData(true, 1)]
		public void DisjointReplacementBetweenDrainBatchesReusesMoveCoverage(bool insideBounds, int expectedBuilds)
		{
			const int moveCount = 512;
			const int gap = moveCount / 2;
			var items = new ObservableCollection<int>(Enumerable.Range(0, moveCount + 4));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var uiWork = new Queue<Action>();
			var scheduler = new CollectionChangeTestDispatcher(action =>
			{
				uiWork.Enqueue(action);
				return true;
			});
			using var dispatcher = new ItemsViewCollectionChangedDispatcher(scheduler, view);
			var snapshot = new MarshalingObservableCollection.OwnedSnapshot(items, dispatcher);
			var changes = (MarshalingObservableCollection.ICollectionChangeDispatcher)dispatcher;
			var indexToReplace = insideBounds ? gap : 0;
			var replacement = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, -1, (object)indexToReplace, indexToReplace);
			var deliveredRangeReplacement = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, -1, (object)1, 1);
			int moves = 0;
			int replacements = 0;
			long allocated = 0;
			void Replace() => changes.DispatchChange(() => replacements++, true, replacement, snapshot);

			changes.DispatchChange(() =>
			{
				moves++;
				scheduler.Dispatch(() =>
				{
					Assert.InRange(moves, 1, moveCount - 1);
					var before = GC.GetAllocatedBytesForCurrentThread();
					Replace();
					allocated = GC.GetAllocatedBytesForCurrentThread() - before;
					Assert.Equal(2, replacements);
					Assert.Equal(expectedBuilds, dispatcher.PendingMoveCoverageBuildCount);
					if (insideBounds)
					{
						changes.DispatchChange(() => replacements++, true, deliveredRangeReplacement, snapshot);
						Assert.Equal(3, replacements);
						Assert.Equal(expectedBuilds, dispatcher.PendingMoveCoverageBuildCount);
					}
				});
			}, false, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, 1, 2, 1), snapshot);
			for (int i = 2; i <= moveCount; i++)
			{
				var index = i >= gap - 1 ? i + 2 : i;
				changes.DispatchChange(() => moves++, false,
					new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, index, index + 1, index), snapshot);
			}
			scheduler.IsDispatchRequired = false;
			Replace();
			Assert.Equal(1, replacements);
			Assert.Equal(expectedBuilds, dispatcher.PendingMoveCoverageBuildCount);
			while (uiWork.TryDequeue(out var run))
				run();

			snapshot.Dispose();
			Assert.Equal(moveCount, moves);
			Assert.InRange(allocated, 0, 1024);
		}

		[Fact]
		public void TailRemovalsFollowThePendingReplacementBoundaryAcrossDrainBatches()
		{
			const int batchSize = 64;
			var items = new RangeObservableCollection<int>(Enumerable.Range(0, 4 * batchSize + 1).ToArray());
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var scheduler = new QueuedDispatcher { IsDispatchRequired = true };
			using var dispatcher = new ItemsViewCollectionChangedDispatcher(scheduler, view);
			var snapshot = new MarshalingObservableCollection.OwnedSnapshot(items, dispatcher);

			for (int i = items.Count - 1; i > 0; i--)
				items[i] = -i;
			items.Move(0, 1);
			scheduler.IsDispatchRequired = false;

			for (int batch = 0; batch < 3; batch++)
			{
				scheduler.RunPending();
				items.RemoveRange(items.Count - batchSize, batchSize);
				Assert.Equal(items.Count, snapshot.Count);
			}

			// Removing the highest still-pending replacement must remain ordered.
			Assert.Equal(1, dispatcher.PendingReplacementIndexBuildCount);
			items.RemoveAt(items.Count - 1);
			Assert.Equal(items.Count + 1, snapshot.Count);
			Assert.Equal(1, dispatcher.PendingReplacementIndexBuildCount);
			scheduler.RunAllPending();
			snapshot.Dispose();
			Assert.Equal(items, snapshot.Cast<int>());
		}

		[Fact]
		public void TailRemovalsReusePendingMoveCoverageAcrossDrainBatches()
		{
			const int batchSize = 64;
			var items = new RangeObservableCollection<int>(Enumerable.Range(0, 8 * batchSize).ToArray());
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var scheduler = new QueuedDispatcher { IsDispatchRequired = true };
			using var dispatcher = new ItemsViewCollectionChangedDispatcher(scheduler, view);
			var snapshot = new MarshalingObservableCollection.OwnedSnapshot(items, dispatcher);

			for (int i = items.Count - 2; i >= 0; i -= 2)
				items.Move(i, i + 1);
			scheduler.IsDispatchRequired = false;

			for (int batch = 0; batch < 3; batch++)
			{
				scheduler.RunPending();
				items.RemoveRange(items.Count - 2 * batchSize, 2 * batchSize);
				Assert.Equal(items.Count, snapshot.Count);
				Assert.Equal(batch == 0 ? 0 : 1, dispatcher.PendingMoveCoverageBuildCount);
			}

			items.RemoveAt(items.Count - 1);
			Assert.Equal(items.Count + 1, snapshot.Count);
			scheduler.RunAllPending();
			snapshot.Dispose();
			Assert.Equal(items, snapshot.Cast<int>());
		}

		[Fact]
		public void ReplacementInEachDeliveredMoveBatchDoesNotRebuildMoveCoverage()
		{
			const int moveCount = 512;
			var items = new ObservableCollection<int>(Enumerable.Range(0, moveCount * 3));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var uiWork = new Queue<Action>();
			var scheduler = new CollectionChangeTestDispatcher(action =>
			{
				uiWork.Enqueue(action);
				return true;
			});
			using var dispatcher = new ItemsViewCollectionChangedDispatcher(scheduler, view);
			var snapshot = new MarshalingObservableCollection.OwnedSnapshot(items, dispatcher);
			var changes = (MarshalingObservableCollection.ICollectionChangeDispatcher)dispatcher;
			bool callbackQueued = false;
			int queries = 0;
			for (int i = 0; i < moveCount; i++)
			{
				var start = i * 3;
				changes.DispatchChange(() =>
				{
					if (callbackQueued)
						return;
					callbackQueued = true;
					scheduler.Dispatch(() =>
					{
						callbackQueued = false;
						if (!dispatcher.HasPendingChanges)
							return;
						var replaced = false;
						changes.DispatchChange(() => replaced = true, true,
							new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, -1, (object)start, start), snapshot);
						Assert.True(replaced);
						Assert.Equal(1, dispatcher.PendingMoveCoverageBuildCount);
						queries++;
					});
				}, false, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, start, start + 1, start), snapshot);
			}

			scheduler.IsDispatchRequired = false;
			var gapReplacement = false;
			changes.DispatchChange(() => gapReplacement = true, true,
				new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, -1, (object)2, 2), snapshot);
			Assert.True(gapReplacement);
			Assert.Equal(1, dispatcher.PendingMoveCoverageBuildCount);
			while (uiWork.TryDequeue(out var run))
				run();
			snapshot.Dispose();
			Assert.True(queries > 1);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MoveCoverageTracksArrivalsAndUndeliveredRangesBetweenDrainBatches(bool replaceInFreshRange)
		{
			const int moveCount = 512;
			const int freshMove = moveCount * 3;
			var pendingMove = replaceInFreshRange ? freshMove : 192;
			var items = new ObservableCollection<int>(Enumerable.Range(0, freshMove + 2));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var dispatcher = new QueuedDispatcher { IsDispatchRequired = true };
			using var changes = new ItemsViewCollectionChangedDispatcher(dispatcher, view);
			var snapshot = new MarshalingObservableCollection.OwnedSnapshot(items, changes);
			var affectedChanges = new List<NotifyCollectionChangedAction>();
			snapshot.CollectionChanged += (_, args) =>
			{
				if (args.OldStartingIndex == pendingMove)
					affectedChanges.Add(args.Action);
			};
			for (int i = 0; i < freshMove; i += 3)
				items.Move(i, i + 1);
			dispatcher.IsDispatchRequired = false;
			items[2] = -1;
			Assert.Equal(-1, snapshot[2]);
			Assert.Equal(1, changes.PendingMoveCoverageBuildCount);

			dispatcher.RunPending();
			Assert.Empty(affectedChanges);
			dispatcher.IsDispatchRequired = true;
			items.Move(freshMove, freshMove + 1);
			dispatcher.IsDispatchRequired = false;
			items[5] = -2;
			Assert.Equal(-2, snapshot[5]);
			Assert.Equal(1, changes.PendingMoveCoverageBuildCount);
			items[pendingMove] = -3;
			Assert.Empty(affectedChanges);
			Assert.Equal(pendingMove, snapshot[pendingMove]);

			dispatcher.RunAllPending();
			snapshot.Dispose();
			Assert.Equal(new[] { NotifyCollectionChangedAction.Move, NotifyCollectionChangedAction.Replace }, affectedChanges);
			Assert.Equal(items, snapshot.Cast<int>());
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ForegroundReplacementsReusePendingSiblingShiftBounds(bool ascending)
		{
			const int groupCount = 256;
			var groups = Enumerable.Range(0, groupCount).Select(i => new ObservableCollection<int> { i }).ToArray();
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var dispatcher = new QueuedDispatcher { IsDispatchRequired = true };
			using var collectionDispatcher = new ItemsViewCollectionChangedDispatcher(dispatcher, view);
			using var groupedSource = new ObservableGroupedSource(view, null, collectionDispatcher);
			var changeDispatcher = (MarshalingObservableCollection.ICollectionChangeDispatcher)collectionDispatcher;
			var shift = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, -1, 1);
			var replacement = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, -2, (object)1, 0);
			var delivered = 0;

			MarshalingObservableCollection Snapshot(int index) =>
				((ObservableItemsSource)groupedSource.GetGroupItemsViewSource(index)).Snapshot;

			for (int i = 2; i < groupCount; i++)
				changeDispatcher.DispatchChange(static () => { }, false, shift, Snapshot(ascending ? i : groupCount + 1 - i));
			dispatcher.IsDispatchRequired = false;
			var target = Snapshot(1);
			for (int i = 0; i < groupCount; i++)
				changeDispatcher.DispatchChange(() => delivered++, true, replacement, target);
			Assert.Equal(groupCount, delivered);
			Assert.Equal(1, collectionDispatcher.PendingGroupShiftBoundsBuildCount);

			for (int batch = 1; batch <= 3; batch++)
			{
				dispatcher.RunPending();
				changeDispatcher.DispatchChange(() => delivered++, true, replacement, target);
				Assert.Equal(groupCount + batch, delivered);
				Assert.Equal(1, collectionDispatcher.PendingGroupShiftBoundsBuildCount);
			}

			dispatcher.IsDispatchRequired = true;
			changeDispatcher.DispatchChange(static () => { }, false, shift, Snapshot(0));
			dispatcher.IsDispatchRequired = false;
			changeDispatcher.DispatchChange(() => delivered++, true, replacement, target);
			Assert.Equal(groupCount + 3, delivered);
			Assert.Equal(1, collectionDispatcher.PendingGroupShiftBoundsBuildCount);
			dispatcher.RunAllPending();
			Assert.Equal(groupCount + 4, delivered);
		}

		[Fact]
		public void CompletedChildBacklogsAreReleasedWhileGroupChangesKeepArriving()
		{
			const int deliveryCount = 128;
			var first = new ObservableCollection<int> { 0, 1 };
			var second = new ObservableCollection<int> { 2, 3 };
			var view = CreateCollectionView(new[] { first, second });
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var dispatcher = new QueuedDispatcher { IsDispatchRequired = true };
			using var collectionDispatcher = new ItemsViewCollectionChangedDispatcher(dispatcher, view);
			using var groupedSource = new ObservableGroupedSource(view, null, collectionDispatcher);
			var firstSnapshot = ((ObservableItemsSource)groupedSource.GetGroupItemsViewSource(0)).Snapshot;
			var secondSnapshot = ((ObservableItemsSource)groupedSource.GetGroupItemsViewSource(1)).Snapshot;
			var changeDispatcher = (MarshalingObservableCollection.ICollectionChangeDispatcher)collectionDispatcher;
			var replacement = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, 4, (object)0, 0);
			var delivered = 0;

			void QueueReplacement(MarshalingObservableCollection snapshot) => changeDispatcher.DispatchChange(() =>
			{
				if (++delivered <= deliveryCount - 2)
				{
					QueueReplacement(snapshot);
					Assert.InRange(collectionDispatcher.PendingUnverifiedChildCount, 1, 2);
				}
			}, true, replacement, snapshot);

			QueueReplacement(firstSnapshot);
			QueueReplacement(secondSnapshot);
			dispatcher.IsDispatchRequired = false;
			var replaced = false;
			changeDispatcher.DispatchChange(() => replaced = true, true,
				new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, 5, (object)1, 1), firstSnapshot);
			Assert.True(replaced);

			dispatcher.IsDispatchRequired = true;
			dispatcher.RunAllPending();
			Assert.Equal(deliveryCount, delivered);
			Assert.Equal(0, collectionDispatcher.PendingUnverifiedChildCount);
		}

		[Fact]
		public void DeliveredBacklogShiftsStayBoundedWithoutOvertakeQueries()
		{
			const int deliveryCount = 256;
			var items = new ObservableCollection<int> { 0, 1, 2 };
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var dispatcher = new QueuedDispatcher { IsDispatchRequired = true };
			using var collectionDispatcher = new ItemsViewCollectionChangedDispatcher(dispatcher, view);
			var snapshot = new MarshalingObservableCollection.OwnedSnapshot(items, collectionDispatcher);
			var changeDispatcher = (MarshalingObservableCollection.ICollectionChangeDispatcher)collectionDispatcher;
			var delivered = 0;

			void QueueShift(int index) => changeDispatcher.DispatchChange(() =>
			{
				if (++delivered <= deliveryCount - 3)
				{
					QueueShift(index);
					Assert.InRange(collectionDispatcher.PendingIndexedShiftRecordCount, 3, 40);
				}
			}, false, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "x", index), snapshot);

			try
			{
				QueueShift(2);
				QueueShift(2);
				QueueShift(1);
				dispatcher.IsDispatchRequired = false;
				var replaced = false;
				changeDispatcher.DispatchChange(() => replaced = true, true,
					new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, "y", "old", 0), snapshot);
				Assert.True(replaced);
				Assert.Equal(3, collectionDispatcher.PendingIndexedShiftRecordCount);

				dispatcher.IsDispatchRequired = true;
				dispatcher.RunAllPending();
				Assert.Equal(deliveryCount, delivered);
				Assert.Equal(0, collectionDispatcher.PendingIndexedShiftRecordCount);
			}
			finally
			{
				snapshot.Dispose();
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RootChangesDoNotRescanQueuedChildChanges(bool moveGroups)
		{
			const int backlogLength = 128;
			var dispatcher = new QueuedDispatcher { IsDispatchRequired = true };
			using var collectionDispatcher = new ItemsViewCollectionChangedDispatcher(dispatcher);
			var first = new ObservableCollection<int> { 0 };
			var second = new ObservableCollection<int> { 1 };
			var groups = new ObservableCollection<ObservableCollection<int>> { first, second };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			var notifier = new RootChangeNotifier();
			using var groupedSource = new ObservableGroupedSource(view, notifier, collectionDispatcher);
			var firstSnapshot = ((ObservableItemsSource)groupedSource.GetGroupItemsViewSource(0)).Snapshot;
			var secondSnapshot = ((ObservableItemsSource)groupedSource.GetGroupItemsViewSource(1)).Snapshot;
			var changeDispatcher = (MarshalingObservableCollection.ICollectionChangeDispatcher)collectionDispatcher;
			var countedItems = new CountedReplacementItems { "item" };
			var childChange = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, countedItems, countedItems, 0);
			var observerChange = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, 2, (object)0, 0);
			var observerCalls = 0;
			notifier.OnChange = () =>
			{
				var callsBefore = observerCalls;
				changeDispatcher.DispatchChange(() => observerCalls++, true, observerChange, firstSnapshot);
				Assert.Equal(callsBefore, observerCalls);
			};
			for (int i = 0; i < backlogLength; i++)
			{
				if (moveGroups)
					groups.Move(0, 1);
				else
					groups[1] = second;
				changeDispatcher.DispatchChange(() => { }, true, childChange, secondSnapshot);
			}

			dispatcher.IsDispatchRequired = false;
			var readsBeforeDrain = countedItems.CountReads;
			dispatcher.RunAllPending();
			Assert.Equal(backlogLength, observerCalls);
			Assert.InRange(countedItems.CountReads - readsBeforeDrain, 0, 12 * backlogLength);
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 1, 3, 2, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 3, 4, 0, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 1, 3, 2, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, 3, 4, 0, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, 1, 3, 2, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 1, 3, 2, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 3, 4, 0, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 1, 3, 2, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, 3, 4, 0, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, 1, 3, 2, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, true, false, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, false, false, ScrollAnchorMode.Start, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 1, 3, 2, false, false, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 3, 4, 0, true, false, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 3, 4, 0, false, false, ScrollAnchorMode.Start, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 1, 3, 2, false, false, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, true, true, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, false, true, ScrollAnchorMode.Start, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 1, 3, 2, false, true, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, true, false, ScrollAnchorMode.End, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, false, false, ScrollAnchorMode.End, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 1, 3, 2, false, false, ScrollAnchorMode.End, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, true, false, ScrollAnchorMode.Start | ScrollAnchorMode.End, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, false, false, ScrollAnchorMode.Start | ScrollAnchorMode.End, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, true, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, false, false, ScrollAnchorMode.Start, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 1, 3, 2, false, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, true, false, ScrollAnchorMode.End, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, false, false, ScrollAnchorMode.End, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 1, 3, 2, false, false, ScrollAnchorMode.End, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 3, 4, 0, true, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 3, 4, 0, false, false, ScrollAnchorMode.Start, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 1, 3, 2, false, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 3, 4, 0, true, true, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 3, 4, 0, false, true, ScrollAnchorMode.Start, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 1, 3, 2, false, true, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 3, 4, 0, true, false, ScrollAnchorMode.End, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 3, 4, 0, false, false, ScrollAnchorMode.End, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 1, 3, 2, false, false, ScrollAnchorMode.End, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, true, false, ScrollAnchorMode.Start, true, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, false, false, ScrollAnchorMode.Start, false, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 1, 3, 2, false, false, ScrollAnchorMode.Start, true, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 4, 0, false, false, ScrollAnchorMode.Start, true, false, true, true)]
		public Task MainThreadReplacementOvertakesOnlyDisjointBackgroundMove(ItemsUpdatingScrollMode scrollMode,
			int moveFrom, int moveTo, int replacedIndex, bool inline, bool grouped = false,
			ScrollAnchorMode anchorMode = ScrollAnchorMode.None, bool synchronous = false, bool hasHeader = false,
			bool hasFooter = false, bool hasFooterTemplate = false)
		{
			var items = new ObservableCollection<object> { "a", "b", "c", "d", "e" };
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = scrollMode;
			if (hasHeader)
				view.Header = new Label { Text = "Header" };
			if (hasFooter)
				view.Footer = new Label { Text = "Footer" };
			if (hasFooterTemplate)
				view.FooterTemplate = new DataTemplate(() => new Label());
			var headerOffset = hasHeader ? 1 : 0;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => items.Move(moveFrom, moveTo)).GetAwaiter().GetResult();
					Assert.Empty(observer.Events);
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items[replacedIndex] = "x";
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
					var replace = $"change:{replacedIndex + headerOffset}:1";
					var move = $"move:{moveFrom + headerOffset}:{moveTo + headerOffset}:1";
					Assert.Equal(inline ? replacedIndex + headerOffset : -1, adapter.GetPositionForItem("x"));
					Assert.Equal(inline ? new[] { $"{replace}|x,b,c,d,e" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(inline
						? new[] { $"{replace}|x,b,c,d,e", $"{move}|x,b,c,e,d" }
						: replacedIndex == 0
						? new[] { $"{move}|a,b,c,e,d", $"{replace}|x,b,c,e,d" }
						: new[] { $"{move}|a,c,d,b,e", $"{replace}|a,c,x,b,e" }, observer.Events);
					Assert.Equal(replacedIndex + headerOffset, adapter.GetPositionForItem("x"));
					Assert.Equal(items, Items(adapter.ItemsSource));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.End, false)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.End, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.End, true)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.End, true)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start, false)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start, true)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start, false)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start, true)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start, true)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start | ScrollAnchorMode.End, false)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start | ScrollAnchorMode.End, true)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start | ScrollAnchorMode.End, true)]
		public Task MainThreadReplacementOvertakesOnlyDisjointBackgroundEdits(bool overlap, bool insert, ItemsUpdatingScrollMode scrollMode,
			ScrollAnchorMode anchorMode = ScrollAnchorMode.None, bool synchronous = false)
		{
			var items = new ObservableCollection<object> { "a", "b", "c" };
			var view = CreateCollectionView(items);
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = scrollMode;
			var index = overlap ? 0 : 1;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						if (insert)
							items.Insert(overlap ? 0 : 3, "x");
						else
							items[0] = "x";
					}).GetAwaiter().GetResult();
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items[index] = "y";
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
					var inline = !overlap && (anchorMode == ScrollAnchorMode.None || synchronous);
					Assert.Equal(inline ? index : -1, adapter.GetPositionForItem("y"));
					Assert.Equal(inline ? new[] { "change:1:1|a,y,c" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal((overlap, insert, inline) switch
					{
						(true, false, _) => new[] { "change:0:1|x,b,c", "change:0:1|y,b,c" },
						(false, false, false) => new[] { "change:0:1|x,b,c", "change:1:1|x,y,c" },
						(false, false, _) => new[] { "change:1:1|a,y,c", "change:0:1|x,y,c" },
						(true, true, _) => new[] { "insert:0:1|x,a,b,c", "change:0:1|y,a,b,c" },
						(false, true, false) => new[] { "insert:3:1|a,b,c,x", "change:1:1|a,y,c,x" },
						_ => new[] { "change:1:1|a,y,c", "insert:3:1|a,y,c,x" }
					}, observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		public Task MainThreadAppendCompatibilitySwitchOvertakesPendingBackgroundReplacement(bool synchronous, bool grouped, ItemsUpdatingScrollMode scrollMode)
			=> VerifySynchronousInsertion(synchronous, grouped, scrollMode, 3, inline: synchronous);

		[Theory]
		[InlineData(false, 3, false)]
		[InlineData(true, 3, true)]
		[InlineData(true, 1, false)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.End)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.End)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.End)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start, true)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.End, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start | ScrollAnchorMode.End, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start, true, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start, false, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start, false, true)]
		[InlineData(true, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start, false, true, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.End, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.End, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.End, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.End, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start | ScrollAnchorMode.End, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start, false, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start, false, true)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start, false, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start, false, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.End, true, true)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.End, false, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.End, false, true)]
		[InlineData(false, 3, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.End, true, true)]
		[InlineData(true, 3, true, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.End, true, true)]
		[InlineData(true, 1, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.End, true, true)]
		public Task SynchronousAppendSwitchOvertakesBackgroundMoveOnlyAtTail(bool synchronous, int index, bool inline,
			ItemsUpdatingScrollMode mode = ItemsUpdatingScrollMode.KeepScrollOffset, bool grouped = false,
			ScrollAnchorMode anchorMode = ScrollAnchorMode.None, bool hasHeader = false, bool hasFooter = false,
			bool hasFooterTemplate = false)
			=> VerifySynchronousInsertion(synchronous, grouped, mode, index, inline, anchorMode, pendingMove: true,
				hasHeader: hasHeader, hasFooter: hasFooter, hasFooterTemplate: hasFooterTemplate);

		[Theory]
		[InlineData(false, ScrollAnchorMode.Start)]
		[InlineData(true, ScrollAnchorMode.Start)]
		[InlineData(false, ScrollAnchorMode.End)]
		[InlineData(true, ScrollAnchorMode.End)]
		[InlineData(false, ScrollAnchorMode.Start, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, ScrollAnchorMode.Start, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, ScrollAnchorMode.End, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, ScrollAnchorMode.End, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, ScrollAnchorMode.Start, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, ScrollAnchorMode.Start, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, ScrollAnchorMode.End, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, ScrollAnchorMode.End, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, ScrollAnchorMode.Start, ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(true, ScrollAnchorMode.Start, ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(true, ScrollAnchorMode.End, ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(false, ScrollAnchorMode.Start, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(true, ScrollAnchorMode.Start, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(false, ScrollAnchorMode.End, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(true, ScrollAnchorMode.End, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(false, ScrollAnchorMode.Start, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(true, ScrollAnchorMode.Start, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(false, ScrollAnchorMode.End, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(true, ScrollAnchorMode.End, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		public Task AnchoredAppendCompatibilitySwitchOvertakesPendingBackgroundReplacement(bool synchronous, ScrollAnchorMode anchorMode,
			ItemsUpdatingScrollMode mode = ItemsUpdatingScrollMode.KeepScrollOffset, bool grouped = false)
			=> VerifySynchronousInsertion(synchronous, grouped, mode, 3, inline: synchronous, anchorMode: anchorMode);

		[Theory]
		[InlineData(true, false, false)]
		[InlineData(false, false, false)]
		[InlineData(true, true, false)]
		[InlineData(true, false, true)]
		[InlineData(true, false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, false, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start)]
		[InlineData(false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start)]
		[InlineData(true, false, false, ItemsUpdatingScrollMode.KeepLastItemInView, ScrollAnchorMode.Start)]
		[InlineData(false, false, false, ItemsUpdatingScrollMode.KeepLastItemInView, ScrollAnchorMode.Start)]
		[InlineData(true, false, false, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.End)]
		[InlineData(false, false, false, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.End)]
		public Task GroupedAppendCompatibilitySwitchOvertakesOnlySiblingReplacements(bool synchronous, bool siblingInsert, bool repeatedSibling,
			ItemsUpdatingScrollMode scrollMode = ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode anchorMode = ScrollAnchorMode.None)
		{
			var items = new ObservableCollection<string> { "a", "b", "c" };
			var sibling = new ObservableCollection<string> { "d" };
			var view = CreateCollectionView(repeatedSibling ? new[] { items, sibling, sibling } : new[] { items, sibling });
			view.IsGrouped = true;
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = scrollMode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, repeatedSibling ? 3 : 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						if (siblingInsert)
							sibling.Insert(0, "x");
						else
							sibling[0] = "x";
					}).GetAwaiter().GetResult();
					Assert.Empty(observer.Events);

					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items.Add("e");
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					var inline = synchronous && !siblingInsert && !repeatedSibling;
					Assert.Equal(inline || repeatedSibling ? 5 : 4, adapter.ItemCount);
					Assert.Equal(inline ? 3 : -1, adapter.GetPositionForItem("e"));
					Assert.Equal(inline ? new[] { "insert:3:1|a,b,c,e,d" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(inline ? new[] { "insert:3:1|a,b,c,e,d", "change:4:1|a,b,c,e,x" } :
						siblingInsert ? new[] { "insert:3:1|a,b,c,x,d", "insert:3:1|a,b,c,e,x,d" } :
						repeatedSibling ? new[] { "change:3:1|a,b,c,x,d", "change:4:1|a,b,c,x,x", "insert:3:1|a,b,c,e,x,x" } :
						new[] { "change:3:1|a,b,c,x", "insert:3:1|a,b,c,e,x" }, observer.Events);
					Assert.Equal(3, adapter.GetPositionForItem("e"));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start)]
		[InlineData(false, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start)]
		public Task GroupedAppendCompatibilitySwitchOvertakesIndependentChildMove(bool synchronous,
			ItemsUpdatingScrollMode mode, ScrollAnchorMode anchor = ScrollAnchorMode.None)
		{
			var sibling = new ObservableCollection<string> { "a", "b", "c" };
			var items = new ObservableCollection<string> { "d", "e" };
			var view = CreateCollectionView(new[] { sibling, items });
			view.IsGrouped = true;
			view.AnchorMode = anchor;
			view.ItemsUpdatingScrollMode = mode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => sibling.Move(0, 1)).GetAwaiter().GetResult();
					Assert.Empty(observer.Events);

					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items.Add("f");
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					Assert.Equal(synchronous ? 6 : 5, adapter.ItemCount);
					Assert.Equal(synchronous ? 5 : -1, adapter.GetPositionForItem("f"));
					Assert.Equal(synchronous ? new[] { "insert:5:1|a,b,c,d,e,f" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(synchronous ? new[] { "insert:5:1|a,b,c,d,e,f", "move:0:1:1|b,a,c,d,e,f" } :
						new[] { "move:0:1:1|b,a,c,d,e", "insert:5:1|b,a,c,d,e,f" }, observer.Events);
					Assert.Equal(5, adapter.GetPositionForItem("f"));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task GroupedAppendWithReplacementsInMultipleSiblings(bool synchronous)
		{
			var items = new ObservableCollection<string> { "a", "b" };
			var firstSibling = new ObservableCollection<string> { "c" };
			var secondSibling = new ObservableCollection<string> { "d" };
			var view = CreateCollectionView(new[] { items, firstSibling, secondSibling });
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						firstSibling[0] = "x";
						secondSibling[0] = "y";
					}).GetAwaiter().GetResult();
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items.Add("e");
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
					Assert.Equal(synchronous ? 5 : 4, adapter.ItemCount);
					Assert.Equal(synchronous ? 2 : -1, adapter.GetPositionForItem("e"));
					await DispatchBarrier(view);
					Assert.Equal(synchronous
						? new[] { "insert:2:1|a,b,e,c,d", "change:3:1|a,b,e,x,d", "change:4:1|a,b,e,x,y" }
						: new[] { "change:2:1|a,b,x,d", "change:3:1|a,b,x,y", "insert:2:1|a,b,e,x,y" }, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task RemovingTrailingGroupedRootPlaceholderDoesNotNotifyAdapter()
		{
			var group = new ObservableCollection<string> { "row" };
			var groups = new ObservableCollection<object> { group, "placeholder" };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var source = Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
				var child = source.GetGroupItemsViewSource(0);
				using var observer = new RecordingObserver(handler.PlatformView, source, 1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					groups.RemoveAt(1);
					await DispatchBarrier(view);
					Assert.Empty(observer.Events);
					Assert.True(source.HasOnlyGroupedItems);
					Assert.Same(child, source.GetGroupItemsViewSource(0));
					Assert.Equal(1, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, 1)]
		[InlineData(true, 1)]
		[InlineData(true, 0)]
		public Task MainThreadInsertionCompatibilitySwitchOnlyOvertakesEarlierReplacement(bool synchronous, int index)
			=> VerifySynchronousInsertion(synchronous, false, ItemsUpdatingScrollMode.KeepScrollOffset, index, inline: synchronous && index > 0);

		[Theory]
		[InlineData(false, 1)]
		[InlineData(true, 1)]
		[InlineData(true, 0)]
		public Task KeepLastItemInViewInsertionCompatibilitySwitchOnlyOvertakesEarlierReplacement(bool synchronous, int index)
			=> VerifySynchronousInsertion(synchronous, false, ItemsUpdatingScrollMode.KeepLastItemInView, index, inline: synchronous && index > 0);

		[Theory]
		[InlineData(false, 1)]
		[InlineData(true, 1)]
		[InlineData(true, 0)]
		public Task GroupedKeepLastItemInViewInsertionCompatibilitySwitchOnlyOvertakesEarlierReplacement(bool synchronous, int index)
			=> VerifySynchronousInsertion(synchronous, true, ItemsUpdatingScrollMode.KeepLastItemInView, index, inline: synchronous && index > 0);

		Task VerifySynchronousInsertion(bool synchronous, bool grouped, ItemsUpdatingScrollMode scrollMode, int index, bool inline,
			ScrollAnchorMode anchorMode = ScrollAnchorMode.None, bool pendingMove = false, bool hasHeader = false, bool hasFooter = false,
			bool hasFooterTemplate = false)
		{
			var items = new ObservableCollection<object> { "a", "b", "c" };
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = scrollMode;
			if (hasHeader)
				view.Header = new Label { Text = "Header" };
			if (hasFooter)
				view.Footer = new Label { Text = "Footer" };
			if (hasFooterTemplate)
				view.FooterTemplate = new DataTemplate(() => new Label());
			var headerOffset = hasHeader ? 1 : 0;
			var supplementaryCount = headerOffset + (hasFooter ? 1 : 0);
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						if (pendingMove)
							items.Move(0, 1);
						else
							items[0] = "x";
					}).GetAwaiter().GetResult();
					Assert.Empty(observer.Events);
					var switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items.Insert(index, "d");
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
					var beforeBackgroundChange = new List<string> { "a", "b", "c" };
					beforeBackgroundChange.Insert(index, "d");
					var adapterIndex = index + headerOffset;
					var inlineInsert = $"insert:{adapterIndex}:1|{string.Join(",", beforeBackgroundChange)}";
					Assert.Equal((inline ? 4 : 3) + supplementaryCount, adapter.ItemCount);
					Assert.Equal(inline ? adapterIndex : -1, adapter.GetPositionForItem("d"));
					if (hasFooter)
						Assert.True(adapter.ItemsSource.IsFooter(adapter.ItemCount - 1));
					Assert.Equal(inline ? new[] { inlineInsert } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					var final = string.Join(",", items);
					var (backgroundNotification, afterBackgroundChange) = pendingMove
						? ($"move:{headerOffset}:{headerOffset + 1}:1", "b,a,c") : ($"change:{headerOffset}:1", "x,b,c");
					Assert.Equal(inline ? new[] { inlineInsert, $"{backgroundNotification}|{final}" } :
						new[] { $"{backgroundNotification}|{afterBackgroundChange}", $"insert:{adapterIndex}:1|{final}" }, observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task SynchronousAppendSwitchDoesNotOvertakeBackgroundReset()
		{
			var items = new ObservableCollection<object> { "a", "b", "c" };
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 5);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						items.Clear();
						items.Add("r");
						items.Add("s");
						items.Add("t");
					}).GetAwaiter().GetResult();

					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, true);
						items.Add("d");
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					Assert.Empty(observer.Events);
					Assert.Equal(3, adapter.ItemCount);
					Assert.Equal(-1, adapter.GetPositionForItem("d"));
					await DispatchBarrier(view);
					Assert.Equal(new[]
					{
						"reset|", "insert:0:1|r", "insert:1:1|r,s", "insert:2:1|r,s,t", "insert:3:1|r,s,t,d"
					}, observer.Events);
					Assert.Equal(3, adapter.GetPositionForItem("d"));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task MainThreadGroupedReplacementOvertakesPendingReplacementsInMultipleSiblings()
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c", "d" };
			var third = new ObservableCollection<string> { "e", "f" };
			var view = CreateCollectionView(new[] { first, second, third });
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						first[0] = "x";
						second[0] = "y";
					}).GetAwaiter().GetResult();
					third[0] = "z";
					Assert.Equal(4, adapter.GetPositionForItem("z"));
					Assert.Equal(new[] { "change:4:1|a,b,c,d,z,f" }, observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(new[] { "change:4:1|a,b,c,d,z,f", "change:0:1|x,b,c,d,z,f", "change:2:1|x,b,y,d,z,f" }, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, true, false, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, true, false, ScrollAnchorMode.Start, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, false, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, false, ScrollAnchorMode.Start, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, true, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, false, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, false, ScrollAnchorMode.Start, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, false, ScrollAnchorMode.Start, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, false, ScrollAnchorMode.End, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, false, ScrollAnchorMode.Start, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, false, ScrollAnchorMode.Start, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, false, ScrollAnchorMode.End, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, false, ScrollAnchorMode.Start, true)]
		public Task MainThreadGroupedReplacementOvertakesOnlyDisjointBackgroundReplacement(
			ItemsUpdatingScrollMode scrollMode, bool sameGroup, bool overlap, ScrollAnchorMode anchor = ScrollAnchorMode.None,
			bool synchronous = false, bool repeated = false)
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c", "d" };
			var groups = repeated ? new[] { first, second, first } : new[] { first, second };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = anchor;
			view.ItemsUpdatingScrollMode = scrollMode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => (sameGroup ? first : second)[sameGroup && !overlap ? 1 : 0] = "x").GetAwaiter().GetResult();
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						first[0] = "y";
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
					var inline = !repeated && !overlap && (anchor == ScrollAnchorMode.None || synchronous);
					Assert.Equal(inline ? 0 : -1, adapter.GetPositionForItem("y"));
					Assert.Equal(inline ? new[] { "change:0:1|y,b,c,d" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					if (repeated)
						Assert.Equal(groups.SelectMany(group => group), Items(adapter.ItemsSource));
					else
						Assert.Equal((inline, overlap, sameGroup) switch
						{
							(true, _, true) => new[] { "change:0:1|y,b,c,d", "change:1:1|y,x,c,d" },
							(true, _, false) => new[] { "change:0:1|y,b,c,d", "change:2:1|y,b,x,d" },
							(false, true, _) => new[] { "change:0:1|x,b,c,d", "change:0:1|y,b,c,d" },
							(false, _, false) => new[] { "change:2:1|a,b,x,d", "change:0:1|y,b,x,d" },
							_ => new[] { "change:1:1|a,x,c,d", "change:0:1|y,x,c,d" }
						}, observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(0, false)]
		[InlineData(2, true)]
		[InlineData(3, true)]
		[InlineData(0, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(1, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(3, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		public Task GroupedReplacementOvertakesOnlyTrailingBackgroundInsertion(int insertionIndex, bool inline,
			ItemsUpdatingScrollMode mode = ItemsUpdatingScrollMode.KeepLastItemInView)
		{
			var items = new ObservableCollection<object> { "a", "b", "c" };
			var view = CreateCollectionView(new[] { new ObservableCollection<object> { "prefix" }, items });
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = mode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => items.Insert(insertionIndex, "d")).GetAwaiter().GetResult();
					items[insertionIndex == 0 ? 2 : 1] = "y";
					Assert.Equal(inline ? 2 : -1, adapter.GetPositionForItem("y"));
					Assert.Equal(inline ? new[] { "change:2:1|prefix,a,y,c" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(insertionIndex switch
					{
						1 => new[] { "insert:2:1|prefix,a,d,b,c", "change:2:1|prefix,a,y,b,c" },
						2 => new[] { "change:2:1|prefix,a,y,c", "insert:3:1|prefix,a,y,d,c" },
						3 => new[] { "change:2:1|prefix,a,y,c", "insert:4:1|prefix,a,y,c,d" },
						_ => new[] { "insert:1:1|prefix,d,a,b,c", "change:3:1|prefix,d,a,y,c" }
					}, observer.Events);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		public Task RepeatedGroupReplacementOvertakesOnlyDisjointBackgroundReplacement(bool overlap, ItemsUpdatingScrollMode scrollMode)
		{
			var items = new ObservableCollection<object> { "a", "b", "c" };
			var view = CreateCollectionView(new[] { items, items });
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = scrollMode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => items[0] = "x").GetAwaiter().GetResult();
					items[overlap ? 0 : 1] = "y";
					Assert.Equal(overlap ? -1 : 1, adapter.GetPositionForItem("y"));
					Assert.Equal(overlap ? Array.Empty<string>() : new[]
					{
						"change:1:1|a,y,c,a,b,c", "change:4:1|a,y,c,a,y,c"
					}, observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(overlap ? new[]
					{
						"change:0:1|x,b,c,a,b,c", "change:3:1|x,b,c,x,b,c",
						"change:0:1|y,b,c,x,b,c", "change:3:1|y,b,c,y,b,c"
					} : new[]
					{
						"change:1:1|a,y,c,a,b,c", "change:4:1|a,y,c,a,y,c",
						"change:0:1|x,y,c,a,y,c", "change:3:1|x,y,c,x,y,c"
					}, observer.Events);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public void RepeatedGroupReplacementWaitsForPartiallyQueuedStructuralChange()
		{
			var items = new ObservableCollection<object> { "a", "b", "c" };
			var view = CreateCollectionView(new[] { items, items });
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;
			var dispatcher = new QueuedDispatcher { IsDispatchRequired = true };
			using var collectionDispatcher = new ItemsViewCollectionChangedDispatcher(dispatcher, view);
			using var groupedSource = new ObservableGroupedSource(view, null, collectionDispatcher);
			var snapshot = ((ObservableItemsSource)groupedSource.GetGroupItemsViewSource(0)).Snapshot;
			var changeDispatcher = (MarshalingObservableCollection.ICollectionChangeDispatcher)collectionDispatcher;
			var delivered = new List<string>();

			// Only the first occurrence's insertion has been queued when the replacement arrives.
			changeDispatcher.DispatchChange(() => delivered.Add("insert"), false,
				new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, "d", 3), snapshot);
			dispatcher.IsDispatchRequired = false;
			changeDispatcher.DispatchChange(() => delivered.Add("replace"), true,
				new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, "y", "b", 1), snapshot);

			Assert.Empty(delivered);
			dispatcher.RunPending();
			Assert.Equal(new[] { "insert", "replace" }, delivered);
		}

		[Fact]
		public void RepeatedGroupReplacementScansOnceAndRechecksCoverageWhenQueueChanges()
		{
			const int occurrenceCount = 64;
			var items = new ObservableCollection<object> { "a", "b", "c" };
			var view = CreateCollectionView(Enumerable.Repeat(items, occurrenceCount).ToArray());
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;
			var dispatcher = new QueuedDispatcher { IsDispatchRequired = true };
			using var collectionDispatcher = new ItemsViewCollectionChangedDispatcher(dispatcher, view);
			using var groupedSource = new ObservableGroupedSource(view, null, collectionDispatcher);
			var changeDispatcher = (MarshalingObservableCollection.ICollectionChangeDispatcher)collectionDispatcher;
			var earlier = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, "x", "a", 0);
			var overlapping = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, "z", "b", 1);
			var synchronous = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, "y", "b", 1);
			var snapshots = Enumerable.Range(0, occurrenceCount)
				.Select(i => ((ObservableItemsSource)groupedSource.GetGroupItemsViewSource(i)).Snapshot).ToArray();
			var inlineCount = 0;
			var delivered = new List<string>(occurrenceCount + 2);

			foreach (var snapshot in snapshots)
				changeDispatcher.DispatchChange(() => delivered.Add("earlier"), true, earlier, snapshot);
			dispatcher.IsDispatchRequired = false;
			foreach (var snapshot in snapshots)
				changeDispatcher.DispatchChange(() => inlineCount++, true, synchronous, snapshot);
			Assert.Equal(occurrenceCount, inlineCount);
			Assert.Equal(1, collectionDispatcher.PendingRepeatedReplacementScanCount);

			dispatcher.IsDispatchRequired = true;
			changeDispatcher.DispatchChange(() => delivered.Add("overlapping"), true, overlapping, snapshots[^1]);
			dispatcher.IsDispatchRequired = false;
			changeDispatcher.DispatchChange(() => delivered.Add("deferred"), true, synchronous, snapshots[^1]);
			Assert.Empty(delivered);
			Assert.Equal(2, collectionDispatcher.PendingRepeatedReplacementScanCount);

			dispatcher.RunAllPending();
			Assert.Equal(Enumerable.Repeat("earlier", occurrenceCount).Concat(new[] { "overlapping", "deferred" }), delivered);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.End)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepLastItemInView, ScrollAnchorMode.Start)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepLastItemInView, ScrollAnchorMode.Start)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepLastItemInView, ScrollAnchorMode.End)]
		public Task RootAppendCompatibilityPreservesPendingChildReplacement(bool synchronous, bool repeated,
			ItemsUpdatingScrollMode scrollMode = ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode anchorMode = ScrollAnchorMode.None)
		{
			var checkOffscreen = anchorMode != ScrollAnchorMode.None && scrollMode == ItemsUpdatingScrollMode.KeepLastItemInView;
			var first = new ObservableCollection<object>(checkOffscreen
				? Enumerable.Range(0, 100).Select(i => (object)i.ToString())
				: new object[] { "a", "b", "c" });
			ICollection<object> added = repeated ? first : checkOffscreen
				? new List<object> { "d" }
				: new ObservableCollection<object> { "d" };
			var groups = new ObservableCollection<IEnumerable<object>> { first };
			var count = first.Count;
			var before = string.Join(",", first);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = scrollMode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					var replacementIndex = checkOffscreen && recycler.FindViewHolderForAdapterPosition(count - 1) is null
						? count - 1 : 0;
					if (checkOffscreen)
						Assert.Null(recycler.FindViewHolderForAdapterPosition(replacementIndex));
					Task.Run(() => first[replacementIndex] = "x").GetAwaiter().GetResult();
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						groups.Add(added);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
					var inline = synchronous && !repeated;
					var inlineInsert = $"insert:{count}:1|{before},d";
					Assert.Equal(inline ? count + 1 : count, adapter.ItemCount);
					Assert.Equal(inline ? count : -1, adapter.GetPositionForItem("d"));
					Assert.Equal(inline ? new[] { inlineInsert } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(groups.SelectMany(group => group), Items(adapter.ItemsSource));
					var after = string.Join(",", first);
					Assert.Equal(inline ? new[] { inlineInsert, $"change:{replacementIndex}:1|{after},d" } :
						new[] { $"change:{replacementIndex}:1|{after}", $"insert:{count}:{added.Count}|{after},{string.Join(",", added)}" },
						observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false, ScrollAnchorMode.Start)]
		[InlineData(true, false, ScrollAnchorMode.Start)]
		[InlineData(true, false, ScrollAnchorMode.End)]
		[InlineData(true, true, ScrollAnchorMode.Start)]
		public Task RootAppendCompatibilityAcrossIndependentChildReplacements(bool synchronous, bool repeatsPendingGroup,
			ScrollAnchorMode anchorMode = ScrollAnchorMode.None)
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c", "d" };
			var groups = new ObservableCollection<ObservableCollection<string>> { first, second };
			var appended = repeatsPendingGroup ? second : new ObservableCollection<string> { "e" };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						first[0] = "x";
						second[0] = "y";
					}).GetAwaiter().GetResult();

					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						groups.Add(appended);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					var inline = synchronous && !repeatsPendingGroup;
					Assert.Equal(inline ? 5 : 4, adapter.ItemCount);
					Assert.Equal(inline ? 4 : -1, adapter.GetPositionForItem("e"));
					Assert.Equal(inline ? new[] { "insert:4:1|a,b,c,d,e" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(groups.SelectMany(group => group), Items(adapter.ItemsSource));
					Assert.Equal(inline
						? new[] { "insert:4:1|a,b,c,d,e", "change:0:1|x,b,c,d,e", "change:2:1|x,b,y,d,e" }
						: new[] { "change:0:1|x,b,c,d", "change:2:1|x,b,y,d",
							repeatsPendingGroup ? "insert:4:2|x,b,y,d,y,d" : "insert:4:1|x,b,y,d,e" },
						observer.Events);
					Layout(recycler);
					if (anchorMode != ScrollAnchorMode.None)
						Assert.True(view.IsAnchored);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepScrollOffset, false)]
		[InlineData(2, false, ItemsUpdatingScrollMode.KeepScrollOffset, false)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepItemsInView, false)]
		[InlineData(2, false, ItemsUpdatingScrollMode.KeepItemsInView, false)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepLastItemInView, false)]
		[InlineData(2, false, ItemsUpdatingScrollMode.KeepLastItemInView, false)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(2, false, ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(2, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start)]
		[InlineData(2, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.End)]
		[InlineData(2, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.End)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		[InlineData(2, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start)]
		[InlineData(2, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start)]
		[InlineData(0, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start, true)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start)]
		[InlineData(2, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start)]
		[InlineData(0, false, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start, true)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepLastItemInView, false, ScrollAnchorMode.Start)]
		[InlineData(2, false, ItemsUpdatingScrollMode.KeepLastItemInView, false, ScrollAnchorMode.Start)]
		[InlineData(0, true, ItemsUpdatingScrollMode.KeepLastItemInView, false, ScrollAnchorMode.End)]
		public Task MainThreadRemovalOvertakesOnlyUnaffectedBackgroundReplacement(int replacedIndex, bool inline,
			ItemsUpdatingScrollMode scrollMode, bool grouped, ScrollAnchorMode anchorMode = ScrollAnchorMode.None,
			bool repeated = false)
		{
			var items = new ObservableCollection<string> { "a", "b", "c" };
			var groups = repeated ? new[] { items, items } : new[] { items };
			var view = CreateCollectionView(grouped ? groups : items);
			view.IsGrouped = grouped;
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = scrollMode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => items[replacedIndex] = "x").GetAwaiter().GetResult();
					items.RemoveAt(2);
					Assert.Equal(repeated ? 6 : inline ? 2 : 3, adapter.ItemCount);
					Assert.Equal(inline ? -1 : 2, adapter.GetPositionForItem("c"));
					Assert.Equal(inline ? new[] { "remove:2:1|a,b" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					if (!repeated)
						Assert.Equal(inline ? new[] { "remove:2:1|a,b", "change:0:1|x,b" } :
							new[] { "change:2:1|a,b,x", "remove:2:1|a,b" }, observer.Events);
					Assert.Equal(repeated ? groups.SelectMany(group => group) : items, Items(adapter.ItemsSource));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start, false)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start, true)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepLastItemInView, ScrollAnchorMode.Start, false)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepLastItemInView, ScrollAnchorMode.Start, true)]
		public Task MainThreadGroupRemovalOvertakesOnlyIndependentReplacement(bool sameGroup, bool otherGroup,
			ItemsUpdatingScrollMode scrollMode, ScrollAnchorMode anchorMode = ScrollAnchorMode.None, bool synchronous = false)
		{
			var first = new ObservableCollection<string> { "a", "b", "c" };
			var second = new ObservableCollection<string> { "d", "e" };
			var view = CreateCollectionView(new[] { first, second });
			view.IsGrouped = true;
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = scrollMode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						if (sameGroup)
							first[otherGroup ? 1 : 2] = "y";
						if (otherGroup)
							second[0] = "x";
					}).GetAwaiter().GetResult();
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var previous);
					AppContext.SetSwitch(switchName, synchronous);
					try
					{
						first.RemoveAt(1);
					}
					finally
					{
						AppContext.SetSwitch(switchName, previous);
					}

					var inline = !sameGroup &&
						(anchorMode == ScrollAnchorMode.None || scrollMode == ItemsUpdatingScrollMode.KeepScrollOffset || synchronous);
					Assert.Equal(inline ? 4 : 5, adapter.ItemCount);
					Assert.Equal(inline ? -1 : 1, adapter.GetPositionForItem("b"));
					Assert.Equal(inline ? new[] { "remove:1:1|a,c,d,e" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(inline ? new[] { "remove:1:1|a,c,d,e", "change:2:1|a,c,x,e" } :
						!sameGroup ? new[] { "change:3:1|a,b,c,x,e", "remove:1:1|a,c,x,e" } :
						otherGroup ? new[] { "change:1:1|a,y,c,d,e", "change:3:1|a,y,c,x,e", "remove:1:1|a,c,x,e" } :
						new[] { "change:2:1|a,b,y,d,e", "remove:1:1|a,y,d,e" }, observer.Events);
					Assert.Equal(first.Concat(second), Items(adapter.ItemsSource));
					Layout(recycler);
					Assert.NotNull(recycler.FindViewHolderForAdapterPosition(1));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(3, 0, 1, true)]
		[InlineData(1, 2, 3, false)]
		[InlineData(3, 1, 3, false)]
		[InlineData(1, 0, 1, false)]
		public Task NativeCrossGroupReorderOvertakesOnlyMovesBeforeSourceItem(int from, int moveFrom, int moveTo,
			bool movesInline)
		{
			var first = new ObservableCollection<string> { "a", "b", "c", "d" };
			var second = new ObservableCollection<string> { "e", "f" };
			var view = CreateCollectionView(new[] { first, second });
			view.IsGrouped = view.CanReorderItems = view.CanMixGroups = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			var completed = 0;
			view.ReorderCompleted += (_, _) => completed++;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => first.Move(moveFrom, moveTo)).GetAwaiter().GetResult();

					Assert.Equal(movesInline, adapter.OnItemMove(from, 4));
					Assert.Equal(movesInline ? 1 : 0, completed);
					await DispatchBarrier(view);
					Assert.Equal(first.Concat(second), Items(adapter.ItemsSource));
					if (movesInline)
						Assert.Equal(new[]
						{
							"move:3:4:1|a,b,c,e,d,f",
							"move:0:1:1|b,a,c,e,d,f"
						}, observer.Events);
					else
						Assert.Equal($"move:{moveFrom}:{moveTo}:1|{string.Join(',', first.Concat(second))}",
							Assert.Single(observer.Events));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, true, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, true, false, false, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, ScrollAnchorMode.End)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, true, false, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, true, true, false, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, false, false, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, false, false, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, false, false, ScrollAnchorMode.End)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, false, false, ScrollAnchorMode.End)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, true, false, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, true, false, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, true, false, ScrollAnchorMode.End)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, false, false, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, false, false, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, true, false, ScrollAnchorMode.End)]
		public Task MainThreadMoveOvertakesOnlyDisjointBackgroundReplacement(ItemsUpdatingScrollMode scrollMode, bool overlap, bool grouped,
			bool replacementAfter = false, ScrollAnchorMode anchorMode = ScrollAnchorMode.None)
		{
			var items = new ObservableCollection<string> { "a", "b", "c" };
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = scrollMode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => items[overlap || replacementAfter ? 2 : 0] = "x").GetAwaiter().GetResult();
					var move = replacementAfter ? "move:0:1:1|b,a,c" : "move:1:2:1|a,c,b";
					if (replacementAfter)
						items.Move(0, 1);
					else
						items.Move(1, 2);
					Assert.Equal(replacementAfter ? 0 : overlap ? 1 : 2, adapter.GetPositionForItem("b"));
					Assert.Equal(overlap ? Array.Empty<string>() : new[] { move }, observer.Events);
					await DispatchBarrier(view);
					Assert.Equal((overlap, replacementAfter) switch
					{
						(true, _) => new[] { "change:2:1|a,b,x", "move:1:2:1|a,x,b" },
						(false, true) => new[] { move, "change:2:1|b,a,x" },
						_ => new[] { move, "change:0:1|x,c,b" }
					}, observer.Events);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(3, true, false)]
		[InlineData(1, false, false)]
		[InlineData(3, true, true)]
		[InlineData(1, false, true)]
		[InlineData(3, false, true, true)]
		[InlineData(3, false, true, false, true)]
		[InlineData(3, false, false, false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(3, false, false, false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(3, true, false, false, false, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(3, true, false, false, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(1, false, false, false, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(3, false, false, false, true, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(3, false, true, false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(3, true, true, false, false, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(1, false, true, false, false, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(3, false, true, true, false, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(3, false, true, false, true, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(3, false, true, false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(3, true, true, false, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(1, false, true, false, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(3, false, true, true, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(3, true, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start)]
		[InlineData(3, false, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start)]
		[InlineData(3, true, false, false, false, ItemsUpdatingScrollMode.KeepItemsInView, true, ScrollAnchorMode.Start)]
		[InlineData(3, false, false, false, false, ItemsUpdatingScrollMode.KeepItemsInView, false, ScrollAnchorMode.Start)]
		[InlineData(3, true, false, false, false, ItemsUpdatingScrollMode.KeepLastItemInView, true, ScrollAnchorMode.Start)]
		[InlineData(3, false, false, false, false, ItemsUpdatingScrollMode.KeepLastItemInView, false, ScrollAnchorMode.Start)]
		[InlineData(1, false, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.End)]
		[InlineData(3, true, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start, true)]
		[InlineData(3, false, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start, true)]
		public Task MainThreadMoveOvertakesOnlyDisjointBackgroundMove(int backgroundFrom, bool inline, bool grouped,
			bool repeated = false, bool duringLayout = false,
			ItemsUpdatingScrollMode scrollMode = ItemsUpdatingScrollMode.KeepScrollOffset, bool synchronousMove = false,
			ScrollAnchorMode anchor = ScrollAnchorMode.None, bool backgroundReplacement = false)
		{
			var items = new ObservableCollection<object> { "a", "b", "c", "d", "e" };
			var view = CreateCollectionView(grouped ? (repeated ? new[] { items, items } : new[] { items }) : items);
			view.IsGrouped = grouped;
			view.AnchorMode = anchor;
			view.ItemsUpdatingScrollMode = scrollMode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, repeated ? 4 : backgroundReplacement ? 3 : 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						items.Move(backgroundFrom, 4);
						if (backgroundReplacement)
							items[2] = "x";
					}).GetAwaiter().GetResult();
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousMoveSwitch;
					AppContext.TryGetSwitch(switchName, out var previous);
					AppContext.SetSwitch(switchName, synchronousMove);
					try
					{
						if (duringLayout)
						{
							var manager = new ReentrantLayoutManager(recycler.Context, () => items.Move(0, 1));
							recycler.SetLayoutManager(manager);
							Layout(recycler);
							Assert.True(manager.Invoked);
						}
						else
							items.Move(0, 1);
					}
					finally
					{
						AppContext.SetSwitch(switchName, previous);
					}
					Assert.Equal(inline ? 1 : 0, adapter.GetPositionForItem("a"));
					Assert.Equal(inline ? new[] { "move:0:1:1|b,a,c,d,e" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					if (repeated)
					{
						Assert.Equal(4, observer.Events.Count);
						Assert.All(observer.Events.Take(2), change => Assert.Matches("^move:(3:4|8:9):1\\|", change));
						Assert.All(observer.Events.Skip(2), change => Assert.Matches("^move:(0:1|5:6):1\\|", change));
					}
					else
						Assert.Equal((inline, duringLayout) switch
						{
							(true, _) when backgroundReplacement => new[] { "move:0:1:1|b,a,c,d,e", "move:3:4:1|b,a,c,e,d", "change:2:1|b,a,x,e,d" },
							(true, _) => new[] { "move:0:1:1|b,a,c,d,e", "move:3:4:1|b,a,c,e,d" },
							_ when backgroundReplacement => new[] { "move:3:4:1|a,b,c,e,d", "change:2:1|a,b,x,e,d", "move:0:1:1|b,a,x,e,d" },
							_ when backgroundFrom == 3 => new[] { "move:3:4:1|a,b,c,e,d", "move:0:1:1|b,a,c,e,d" },
							_ => new[] { "move:1:4:1|a,c,d,e,b", "move:0:1:1|c,a,d,e,b" }
						}, observer.Events);
					Assert.Equal(repeated ? items.Concat(items) : items, Items(adapter.ItemsSource));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(2, "b,a,d")]
		[InlineData(3, "b,a,c")]
		[InlineData(1, null)]
		[InlineData(3, "b,a,c", true)]
		[InlineData(1, null, true)]
		[InlineData(3, "b,a,c", false, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(3, null, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(1, null, false, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(3, "b,a,c", true, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(3, null, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(1, null, true, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(3, "b,a,c", false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(3, null, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(1, null, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(3, "b,a,c", true, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(3, null, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(1, null, true, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(3, "b,a,c", false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start)]
		[InlineData(2, "b,a,d", false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start)]
		[InlineData(3, null, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start)]
		[InlineData(1, null, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start)]
		[InlineData(3, "b,a,c", false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.End)]
		[InlineData(3, null, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.End)]
		[InlineData(1, null, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.End)]
		[InlineData(3, null, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start, true)]
		[InlineData(3, "b,a,c", false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		[InlineData(3, null, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		[InlineData(1, null, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		public Task MainThreadMoveOvertakesOnlyTrailingBackgroundRemoval(int removedIndex, string itemsAfterInlineRemoval, bool grouped = false,
			ItemsUpdatingScrollMode scrollMode = ItemsUpdatingScrollMode.KeepScrollOffset, bool synchronousMove = false,
			ScrollAnchorMode anchorMode = ScrollAnchorMode.None, bool hasFooter = false)
		{
			var items = new ObservableCollection<object> { "a", "b", "c", "d" };
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = scrollMode;
			if (hasFooter)
				view.Footer = "footer";
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => items.RemoveAt(removedIndex)).GetAwaiter().GetResult();
					var itemsAfterRemoval = string.Join(",", items);
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousMoveSwitch;
					AppContext.TryGetSwitch(switchName, out var previous);
					AppContext.SetSwitch(switchName, synchronousMove);
					try
					{
						items.Move(0, 1);
					}
					finally
					{
						AppContext.SetSwitch(switchName, previous);
					}
					const string inlineMove = "move:0:1:1|b,a,c,d";
					var inline = itemsAfterInlineRemoval is not null;
					Assert.Equal(inline ? 1 : 0, adapter.GetPositionForItem("a"));
					Assert.Equal(inline ? new[] { inlineMove } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(inline
						? new[] { inlineMove, $"remove:{removedIndex}:1|{itemsAfterInlineRemoval}" }
						: new[] { $"remove:{removedIndex}:1|{itemsAfterRemoval}", $"move:0:1:1|{string.Join(",", items)}" }, observer.Events);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(3, true, true)]
		[InlineData(3, false, false)]
		[InlineData(0, true, false)]
		[InlineData(1, true, false)]
		[InlineData(3, true, true, ScrollAnchorMode.End)]
		[InlineData(3, true, true, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		public Task AnchoredReplacementOvertakesOnlyTrailingBackgroundRemoval(int removedIndex, bool synchronous, bool inline,
			ScrollAnchorMode anchorMode = ScrollAnchorMode.Start)
		{
			var items = new ObservableCollection<object> { "a", "b", "c", "d" };
			var view = CreateCollectionView(items);
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => items.RemoveAt(removedIndex)).GetAwaiter().GetResult();
					var removal = $"remove:{removedIndex}:1|{string.Join(",", items)}";
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var previous);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items[1] = "x";
					}
					finally
					{
						AppContext.SetSwitch(switchName, previous);
					}
					const string inlineReplacement = "change:1:1|a,x,c,d";
					Assert.Equal(inline ? 1 : -1, adapter.GetPositionForItem("x"));
					Assert.Equal(inline ? new[] { inlineReplacement } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(inline
						? new[] { inlineReplacement, $"remove:{removedIndex}:1|{string.Join(",", items)}" }
						: new[] { removal, $"change:1:1|{string.Join(",", items)}" }, observer.Events);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(0, 1, 4, false, true, false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(0, 1, 1, false, false, false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(0, 1, 4, false, true, false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(0, 1, 4, false, true, false, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(0, 1, 4, true, false, false, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(0, 1, 2, false, false, false, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(0, 1, 4, false, true, false, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(0, 1, 1, false, false, false, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(0, 1, 2, false, true, false, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(0, 1, 2, true, false, false, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(0, 1, 4, false, true)]
		[InlineData(0, 1, 2, false, true)]
		[InlineData(0, 1, 1, false, false)]
		[InlineData(2, 3, 0, false, false)]
		[InlineData(0, 1, 4, true, false)]
		[InlineData(0, 1, 4, false, false, true)]
		[InlineData(0, 1, 4, false, true, false, true)]
		[InlineData(0, 1, 1, false, false, false, true)]
		[InlineData(0, 1, 4, false, true, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start)]
		[InlineData(0, 1, 4, true, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start)]
		[InlineData(0, 4, 4, false, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start)]
		[InlineData(0, 1, 4, false, false, false, true, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start)]
		[InlineData(0, 1, 4, false, true, false, true, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start, true)]
		[InlineData(0, 4, 4, false, false, false, true, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start, true)]
		[InlineData(0, 1, 4, true, false, false, true, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start, true)]
		[InlineData(0, 1, 4, false, true, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.End)]
		[InlineData(0, 1, 4, true, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.End)]
		[InlineData(0, 4, 4, false, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.End)]
		[InlineData(0, 1, 4, false, true, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		[InlineData(0, 4, 4, false, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		[InlineData(0, 1, 4, false, false, false, false, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start)]
		[InlineData(0, 1, 4, false, true, false, false, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start, true)]
		[InlineData(0, 4, 4, false, false, false, false, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start, true)]
		[InlineData(0, 1, 4, true, false, false, false, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start, true)]
		[InlineData(0, 1, 4, false, false, false, true, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start)]
		[InlineData(0, 1, 4, false, true, false, true, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start, true)]
		[InlineData(0, 4, 4, false, false, false, true, ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start, true)]
		public Task MainThreadRemovalOvertakesOnlyEarlierBackgroundMove(int from, int to, int removeAt, bool duringLayout, bool inline,
			bool appendAfterMove = false, bool grouped = false, ItemsUpdatingScrollMode mode = ItemsUpdatingScrollMode.KeepScrollOffset,
			ScrollAnchorMode anchor = ScrollAnchorMode.None, bool synchronous = false)
		{
			var items = new ObservableCollection<object> { "a", "b", "c", "d", "e" };
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.AnchorMode = anchor;
			view.ItemsUpdatingScrollMode = mode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, appendAfterMove ? 3 : 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					var initialItems = items.ToArray();
					Task.Run(() =>
					{
						items.Move(from, to);
						if (appendAfterMove)
							items.Add("f");
					}).GetAwaiter().GetResult();
					var afterMove = string.Join(",", items.Take(initialItems.Length));
					var removed = items[removeAt];
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousMoveSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						if (duringLayout)
						{
							var manager = new ReentrantLayoutManager(recycler.Context, () => items.RemoveAt(removeAt));
							recycler.SetLayoutManager(manager);
							Layout(recycler);
							Assert.True(manager.Invoked);
						}
						else
							items.RemoveAt(removeAt);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					var inlineRemoval = $"remove:{removeAt}:1|{string.Join(",", initialItems.Where((_, index) => index != removeAt))}";
					Assert.Equal(inline ? 4 : 5, adapter.ItemCount);
					Assert.Equal(inline ? -1 : Array.IndexOf(initialItems, removed), adapter.GetPositionForItem(removed));
					Assert.Equal(inline ? new[] { inlineRemoval } : Array.Empty<string>(), observer.Events);

					await DispatchBarrier(view);
					var finalItems = string.Join(",", items);
					var move = $"move:{from}:{to}:1|{afterMove}";
					var removal = $"remove:{removeAt}:1|{finalItems}";
					Assert.Equal(inline
						? new[] { inlineRemoval, $"move:{from}:{to}:1|{finalItems}" }
						: appendAfterMove ? new[] { move, $"insert:5:1|{afterMove},f", removal }
						: new[] { move, removal }, observer.Events);
					Assert.Equal(items.Count, adapter.ItemCount);
					Assert.Equal(-1, adapter.GetPositionForItem(removed));
					Assert.Equal(items, Items(adapter.ItemsSource));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(ScrollAnchorMode.Start, false)]
		[InlineData(ScrollAnchorMode.Start, true)]
		[InlineData(ScrollAnchorMode.End, false)]
		[InlineData(ScrollAnchorMode.End, true)]
		[InlineData(ScrollAnchorMode.Start | ScrollAnchorMode.End, false)]
		[InlineData(ScrollAnchorMode.Start | ScrollAnchorMode.End, true)]
		[InlineData(ScrollAnchorMode.Start, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(ScrollAnchorMode.Start, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		public Task AnchoredGroupedTailRemovalOvertakesSiblingMoveOnlyWithSwitch(ScrollAnchorMode anchorMode, bool synchronous,
			ItemsUpdatingScrollMode scrollMode = ItemsUpdatingScrollMode.KeepScrollOffset)
		{
			var sibling = new ObservableCollection<object> { "a", "b", "c" };
			var items = new ObservableCollection<object> { "d", "e" };
			var view = CreateCollectionView(new[] { sibling, items });
			view.IsGrouped = true;
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = scrollMode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => sibling.Move(0, 1)).GetAwaiter().GetResult();
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousMoveSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items.RemoveAt(1);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					Assert.Equal(synchronous ? 4 : 5, adapter.ItemCount);
					Assert.Equal(synchronous ? -1 : 4, adapter.GetPositionForItem("e"));
					Assert.Equal(synchronous ? new[] { "remove:4:1|a,b,c,d" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(synchronous
						? new[] { "remove:4:1|a,b,c,d", "move:0:1:1|b,a,c,d" }
						: new[] { "move:0:1:1|b,a,c,d,e", "remove:4:1|b,a,c,d" }, observer.Events);
					Assert.Equal(4, adapter.ItemCount);
					Assert.Equal(-1, adapter.GetPositionForItem("e"));
					Assert.Equal(new[] { "b", "a", "c", "d" }, Items(adapter.ItemsSource));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(0, 1, true)]
		[InlineData(0, 2, false)]
		[InlineData(2, 1, false)]
		public Task ObserverRemovalOvertakesOnlyEarlierBackgroundReplacements(int first, int second, bool inline)
		{
			var items = new ObservableCollection<object> { "a", "b", "c" };
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				int countInObserver = -1;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, recordItems: false,
					onFirstChange: _ =>
					{
						items.RemoveAt(2);
						countInObserver = adapter.ItemCount;
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() =>
					{
						items[first] = "x";
						items[second] = "y";
					}).GetAwaiter().GetResult();

					await DispatchBarrier(view);
					Assert.Equal(inline ? 2 : 3, countInObserver);
					Assert.Equal(inline
						? new[] { $"change:{first}:1|count=3", "remove:2:1|count=2", $"change:{second}:1|count=2" }
						: new[] { $"change:{first}:1|count=3", $"change:{second}:1|count=3", "remove:2:1|count=2" },
						observer.Events);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(1, true)]
		[InlineData(2, false)]
		public Task MainThreadRemovalBehindMoveAlsoRespectsPendingReplacementRange(int replaceAt, bool inline)
		{
			var items = new RangeObservableCollection<object>("a", "b", "c", "d", "e");
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						items.Move(0, 1);
						items.ReplaceRange(replaceAt, 2, "x", "y");
					}).GetAwaiter().GetResult();
					items.RemoveAt(3);

					Assert.Equal(inline ? 4 : 5, adapter.ItemCount);
					Assert.Equal(inline ? new[] { "remove:3:1|a,b,c,e" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(inline
						? new[] { "remove:3:1|a,b,c,e", "move:0:1:1|b,a,c,e", "change:1:2|b,x,y,e" }
						: new[] { "move:0:1:1|b,a,c,d,e", "change:2:2|b,a,x,y,e", "remove:3:1|b,a,x,e" }, observer.Events);
					Assert.Equal(items, Items(adapter.ItemsSource));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		public Task SynchronousGroupedRootRemovalOnlyOvertakesSurvivingChildReplacement(bool replaceRemovedGroup,
			ItemsUpdatingScrollMode scrollMode)
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c", "d" };
			var groups = new ObservableCollection<ObservableCollection<string>> { first, second };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = scrollMode;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => (replaceRemovedGroup ? second : first)[0] = "x").GetAwaiter().GetResult();
					groups.RemoveAt(1);

					Assert.Equal(replaceRemovedGroup ? 4 : 2, adapter.ItemCount);
					await DispatchBarrier(view);
					Assert.Equal(replaceRemovedGroup
						? new[] { "change:2:1|a,b,x,d", "remove:2:2|a,b" }
						: new[] { "remove:2:2|a,b", "change:0:1|x,b" }, observer.Events);
					Assert.Equal(first, Items(adapter.ItemsSource));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task KeepLastItemInViewRootRemovalOvertakesReplacementsInMultipleSurvivingGroups()
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var removed = new ObservableCollection<string> { "c" };
			var last = new ObservableCollection<string> { "d", "e" };
			var groups = new ObservableCollection<ObservableCollection<string>> { first, removed, last };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						first[1] = "x";
						last[1] = "y";
					}).GetAwaiter().GetResult();
					groups.RemoveAt(1);

					Assert.Equal(4, adapter.ItemCount);
					Assert.Equal(-1, adapter.GetPositionForItem("c"));
					Assert.Equal(new[] { "remove:2:1|a,b,d,e" }, observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(new[] { "remove:2:1|a,b,d,e", "change:1:1|a,x,d,e", "change:3:1|a,x,d,y" }, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, 0)]
		[InlineData(true, 8)]
		public Task SynchronousGroupedRootRemovalsDoNotRescanQueuedReplacements(bool mixedChildren, int readsPerChange)
		{
			const int changeCount = 128;
			const int removalCount = 64;
			var survivingCount = mixedChildren ? changeCount : 1;
			var groups = new ObservableCollection<ObservableCollection<string>>(Enumerable.Range(0, removalCount + survivingCount)
				.Select(i => new ObservableCollection<string> { i.ToString() }));
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				Layout(handler.PlatformView);
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var children = Enumerable.Range(0, survivingCount)
					.Select(i => ((ObservableItemsSource)source.GetGroupItemsViewSource(i)).Snapshot).ToArray();
				var dispatcher = (MarshalingObservableCollection.ICollectionChangeDispatcher)adapter.CollectionChangedDispatcher;
				var payload = new CountedReplacementItems { "item" };
				var replacement = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, payload, payload, 0);
				var delivered = 0;
				Action deliver = () => delivered++;
				Task.Run(() =>
				{
					for (int i = 0; i < changeCount; i++)
						dispatcher.DispatchChange(deliver, true, replacement, children[i % survivingCount]);
				}).GetAwaiter().GetResult();

				var readsBeforeRemoval = payload.CountReads;
				for (int i = 0; i < removalCount; i++)
				{
					groups.RemoveAt(groups.Count - 1);
					Assert.Equal(groups.Count, adapter.ItemCount);
				}
				Assert.Equal(0, delivered);
				Assert.InRange(payload.CountReads - readsBeforeRemoval, 0, readsPerChange * changeCount);
				if (mixedChildren)
					Assert.Equal(survivingCount, adapter.CollectionChangedDispatcher.PendingGroupMembershipCheckCount);

				await DispatchBarrier(view);
				Assert.Equal(changeCount, delivered);
				Assert.Equal(Enumerable.Range(0, survivingCount).Select(i => i.ToString()), Items(adapter.ItemsSource));
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepItemsInView, true, true)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepItemsInView, true, true)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepItemsInView, true, true)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, true)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, true)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, true)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepItemsInView, false, false, false, true)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, false, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, false, true)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, false, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, true, true)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, false, false, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, false, false, true)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepScrollOffset, false, false, false, false, false, true)]
		public Task SynchronousMoveSwitchOnlyOvertakesCountPreservingChildChange(bool synchronous, bool insert,
			ItemsUpdatingScrollMode scrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
			bool groupHeader = false, bool groupFooter = false, bool header = false, bool footer = false,
			bool templatedFooter = false, bool templatedHeader = false)
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c", "d" };
			var groups = new ObservableCollection<ObservableCollection<string>> { first, second };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = scrollMode;
			if (header)
				view.Header = new Label { Text = "Header" };
			if (templatedHeader)
			{
				view.Header = "Header";
				view.HeaderTemplate = new DataTemplate(() => new Label { Text = "Header" });
			}
			if (footer)
				view.Footer = new Label { Text = "Footer" };
			if (templatedFooter)
				view.FooterTemplate = new DataTemplate(() => new Label { Text = "Footer" });
			if (groupHeader)
				view.GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });
			if (groupFooter)
				view.GroupFooterTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });
			var firstGroupStart = header || templatedHeader ? 1 : 0;
			var firstGroupFirstItem = firstGroupStart + (groupHeader ? 1 : 0);
			var groupSize = 2 + (groupHeader ? 1 : 0) + (groupFooter ? 1 : 0);
			var groupedItemCount = 2 * groupSize;
			var secondGroupFirstItem = firstGroupFirstItem + groupSize;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					if (templatedHeader)
						Assert.True(adapter.ItemsSource.IsHeader(0));
					Task.Run(() =>
					{
						if (insert)
							second.Insert(0, "x");
						else
							second[0] = "x";
					}).GetAwaiter().GetResult();

					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousMoveSwitch;
					AppContext.TryGetSwitch(switchName, out var previous);
					AppContext.SetSwitch(switchName, synchronous);
					try
					{
						groups.Move(1, 0);
					}
					finally
					{
						AppContext.SetSwitch(switchName, previous);
					}

					var inline = synchronous && !insert;
					Assert.Equal(inline ? secondGroupFirstItem : firstGroupFirstItem, adapter.GetPositionForItem("a"));
					Assert.Equal(inline ? new[] { $"change:{firstGroupStart}:{groupedItemCount}|c,d,a,b" } : Array.Empty<string>(), observer.Events);
					if (footer || templatedFooter)
						Assert.True(adapter.ItemsSource.IsFooter(firstGroupStart + groupedItemCount));
					await DispatchBarrier(view);
					Assert.Equal(insert
						? new[] { $"insert:{secondGroupFirstItem}:1|a,b,x,c,d", $"change:{firstGroupStart}:{groupedItemCount + 1}|x,c,d,a,b" }
						: inline
							? new[] { $"change:{firstGroupStart}:{groupedItemCount}|c,d,a,b", $"change:{firstGroupFirstItem}:1|x,d,a,b" }
							: new[] { $"change:{secondGroupFirstItem}:1|a,b,x,d", $"change:{firstGroupStart}:{groupedItemCount}|x,d,a,b" }, observer.Events);
					Assert.Equal(secondGroupFirstItem + (insert ? 1 : 0), adapter.GetPositionForItem("a"));
					if (footer || templatedFooter)
						Assert.True(adapter.ItemsSource.IsFooter(firstGroupStart + groupedItemCount + (insert ? 1 : 0)));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task SynchronousGroupedRootMoveOvertakesReplacementsInMultipleChildren()
		{
			var first = new ObservableCollection<string> { "a", "b" };
			var second = new ObservableCollection<string> { "c", "d" };
			var groups = new ObservableCollection<ObservableCollection<string>> { first, second };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() =>
					{
						first[1] = "x";
						second[1] = "y";
					}).GetAwaiter().GetResult();

					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousMoveSwitch;
					AppContext.TryGetSwitch(switchName, out var previous);
					AppContext.SetSwitch(switchName, true);
					try
					{
						groups.Move(1, 0);
					}
					finally
					{
						AppContext.SetSwitch(switchName, previous);
					}

					Assert.Equal(2, adapter.GetPositionForItem("a"));
					Assert.Equal(new[] { "change:0:4|c,d,a,b" }, observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(new[] { "change:0:4|c,d,a,b", "change:3:1|c,d,a,x", "change:1:1|c,y,a,x" }, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, false, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, true, true, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, true, ScrollAnchorMode.End)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, true, ScrollAnchorMode.Start)]
		public Task MainThreadGroupedMoveOvertakesReplacementInAnotherGroup(ItemsUpdatingScrollMode mode, bool synchronous, bool inline,
			ScrollAnchorMode anchor = ScrollAnchorMode.None)
		{
			var items = new ObservableCollection<object> { "a", "b", "c" };
			var other = new ObservableCollection<object> { "d" };
			var view = CreateCollectionView(new[] { other, items });
			view.IsGrouped = true;
			view.AnchorMode = anchor;
			view.ItemsUpdatingScrollMode = mode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => other[0] = "x").GetAwaiter().GetResult();
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousMoveSwitch;
					AppContext.TryGetSwitch(switchName, out var previous);
					AppContext.SetSwitch(switchName, synchronous);
					try
					{
						items.Move(0, 1);
					}
					finally
					{
						AppContext.SetSwitch(switchName, previous);
					}
					Assert.Equal(inline ? 2 : 1, adapter.GetPositionForItem("a"));
					Assert.Equal(inline ? new[] { "move:1:2:1|d,b,a,c" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal(inline
						? new[] { "move:1:2:1|d,b,a,c", "change:0:1|x,b,a,c" }
						: new[] { "change:0:1|x,a,b,c", "move:1:2:1|x,b,a,c" }, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset, false)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepScrollOffset, false)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepItemsInView, false)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepLastItemInView, false)]
		[InlineData(false, true, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepLastItemInView, false)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset, true, ScrollAnchorMode.Start, true)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset, false, ScrollAnchorMode.Start, true)]
		public Task MainThreadMoveOvertakesOnlyDisjointBackgroundInsertion(bool overlap, bool grouped,
			ItemsUpdatingScrollMode mode, bool inline, ScrollAnchorMode anchor = ScrollAnchorMode.None, bool synchronous = false)
		{
			var items = new ObservableCollection<string> { "a", "b", "c" };
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.AnchorMode = anchor;
			view.ItemsUpdatingScrollMode = mode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Layout(recycler);
					Task.Run(() => items.Insert(overlap ? 1 : 3, "d")).GetAwaiter().GetResult();
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousMoveSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items.Move(0, 1);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
					Assert.Equal(inline ? 1 : 0, adapter.GetPositionForItem("a"));
					Assert.Equal(inline ? new[] { "move:0:1:1|b,a,c" } : Array.Empty<string>(), observer.Events);
					await DispatchBarrier(view);
					Assert.Equal((overlap, inline) switch
					{
						(true, _) => new[] { "insert:1:1|a,d,b,c", "move:0:1:1|d,a,b,c" },
						(false, true) => new[] { "move:0:1:1|b,a,c", "insert:3:1|b,a,c,d" },
						_ => new[] { "insert:3:1|a,b,c,d", "move:0:1:1|b,a,c,d" }
					}, observer.Events);
					Assert.Equal(items, Items(adapter.ItemsSource));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.End)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, ScrollAnchorMode.Start | ScrollAnchorMode.End)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, ScrollAnchorMode.Start, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, ScrollAnchorMode.None, true)]
		public Task SynchronousAppendSwitchDoesNotAllowNotificationsDuringNativeLayout(ItemsUpdatingScrollMode scrollMode,
			ScrollAnchorMode anchorMode = ScrollAnchorMode.None, bool grouped = false, bool append = false)
		{
			append |= anchorMode == ScrollAnchorMode.None;
			var items = new ObservableCollection<string> { "a", "b", "c" };
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.AnchorMode = anchorMode;
			view.ItemsUpdatingScrollMode = scrollMode;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 2);
				using var manager = new ReentrantLayoutManager(recycler.Context, () =>
				{
					Assert.True(recycler.IsComputingLayout);
					if (append)
						items.Add("d");
					else
						items[1] = "y";
					AssertItems(adapter.ItemsSource, "a", "b", "c");
					Assert.Empty(observer.Events);
				});
				var previousManager = recycler.GetLayoutManager();
				const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetLayoutManager(manager);
					Task.Run(() => items[0] = "x").GetAwaiter().GetResult();
					AppContext.SetSwitch(switchName, true);
					try
					{
						Layout(recycler);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
					Assert.True(manager.Invoked);
					await DispatchBarrier(view);
					Assert.Equal(new[]
					{
						"change:0:1|x,b,c",
						append ? "insert:3:1|x,b,c,d" : "change:1:1|x,y,c"
					}, observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recycler.SetLayoutManager(previousManager);
				}
			});
		}

		[Fact]
		public async Task MainThreadChangesOutsideLayoutAreSynchronous()
		{
			var items = new ObservableCollection<string> { "a", "b", "c" };
			await WithRecyclerView(CreateCollectionView(items), (handler, adapter) =>
			{
				var source = adapter.ItemsSource;
				using var observer = new RecordingObserver(handler.PlatformView, source, 256);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					for (var i = 0; i < 128; i++)
					{
						items.Move(0, 2);
						Assert.Equal(2 * i + 1, observer.Events.Count);
						AssertItems(source, "b", "c", "a");
						items.Move(2, 0);
						Assert.Equal(2 * i + 2, observer.Events.Count);
						AssertItems(source, "a", "b", "c");
					}
					Assert.False(observer.NotifiedDuringLayout);
					Assert.All(observer.Events.Where((_, i) => i % 2 == 0),
						value => Assert.Equal("move:0:2:1|b,c,a", value));
					Assert.All(observer.Events.Where((_, i) => i % 2 == 1),
						value => Assert.Equal("move:2:0:1|a,b,c", value));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task MainThreadObserverChangeIsSynchronousOnlyWithoutQueuedChanges(bool hasBacklog)
		{
			var items = new ObservableCollection<string> { "a", "b" };
			await WithRecyclerView(CreateCollectionView(items), async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var countAfterAdd = 0;
				var notificationsAfterAdd = 0;
				using var observer = new RecordingObserver(recyclerView, adapter.ItemsSource, hasBacklog ? 3 : 2, onFirstInsert: recording =>
				{
					items.Add("e");
					countAfterAdd = adapter.ItemCount;
					notificationsAfterAdd = recording.Events.Count;
				});
				// RecyclerView notifies in reverse registration order; its observer must process C before D.
				recyclerView.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recyclerView.SetAdapter(adapter);
					if (hasBacklog)
					{
						var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
						{
							Assert.True(recyclerView.IsComputingLayout);
							items.Add("c");
							items.Add("d");
						});
						recyclerView.SetLayoutManager(manager);
						Layout(recyclerView);
						Assert.True(manager.Invoked);
					}
					else
					{
						Layout(recyclerView);
						await Task.Run(() => items.Add("c"));
					}

					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(hasBacklog ? 3 : 4, countAfterAdd);
					Assert.Equal(hasBacklog ? 1 : 2, notificationsAfterAdd);
					Assert.Equal(hasBacklog
						? new[] { "insert:2:1|a,b,c", "insert:3:1|a,b,c,d", "insert:4:1|a,b,c,d,e" }
						: new[] { "insert:2:1|a,b,c", "insert:3:1|a,b,c,e" }, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
					Layout(recyclerView);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task ObserverReplacementWaitsOnlyForChangesThatAffectItsIndex(bool remove, bool removeAfterTarget)
		{
			var items = new ObservableCollection<string> { "a", "b", "c" };
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, onFirstInsert: _ =>
				{
					items[1] = "R";
					Assert.Equal(removeAfterTarget ? 1 : -1, adapter.GetPositionForItem("R"));
				});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() =>
					{
						items.Add("d");
						if (remove)
							items.RemoveAt(removeAfterTarget ? 2 : 0);
						else
							items.Insert(0, "x");
					}).GetAwaiter().GetResult();

					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal((remove, removeAfterTarget) switch
					{
						(true, true) => new[] { "insert:3:1|a,b,c,d", "change:1:1|a,R,c,d", "remove:2:1|a,R,d" },
						(true, false) => new[] { "insert:3:1|a,b,c,d", "remove:0:1|b,c,d", "change:1:1|b,R,d" },
						_ => new[] { "insert:3:1|a,b,c,d", "insert:0:1|x,a,b,c,d", "change:1:1|x,R,b,c,d" },
					}, observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ObserverScrollToReplacementWaitsForQueuedChanges(bool superseded)
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			const string replacement = "replacement";

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				using var observer = new RecordingObserver(recyclerView, adapter.ItemsSource, 3, recordItems: false,
					onFirstInsert: _ =>
					{
						Assert.False(recyclerView.IsComputingLayout);
						items[0] = replacement;
						Assert.Equal(-1, adapter.GetPositionForItem(replacement));
						view.ScrollTo(replacement, position: ScrollToPosition.Start, animate: false);
						if (superseded)
							view.ScrollTo(60, position: ScrollToPosition.Start, animate: false);
					});
				recyclerView.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recyclerView.SetAdapter(adapter);
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						items.Add("first append");
						items.Add("second append");
					});
					recyclerView.SetLayoutManager(manager);
					manager.ScrollToPositionWithOffset(40, 0);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					Assert.True(manager.FindFirstVisibleItemPosition() > 0);

					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new[] { "insert:100:1|count=101", "insert:101:1|count=102", "change:0:1|count=102" }, observer.Events);
					Layout(recyclerView);
					Assert.Equal(superseded ? 60 : 0, manager.FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ObserverScrollDoesNotOvertakeLaterBackgroundInsertionPolicy(bool animated)
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, recordItems: false,
					onFirstInsert: _ =>
					{
						Assert.False(recycler.IsComputingLayout);
						items[0] = "replacement";
						Assert.Equal(0, adapter.GetPositionForItem("replacement"));
						if (animated)
							view.ScrollTo(60, position: ScrollToPosition.Start, animate: true);
						else
							view.ScrollToEnd(animate: false);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					var manager = new ReentrantLayoutManager(recycler.Context, () => { });
					recycler.SetLayoutManager(manager);
					manager.ScrollToPositionWithOffset(40, 0);
					Layout(recycler);
					Task.Run(() =>
					{
						items.Add("first append");
						items.Add("second append");
					}).GetAwaiter().GetResult();

					await DispatchBarrier(view);
					Assert.Equal(new[] { "insert:100:1|count=101", "change:0:1|count=101", "insert:101:1|count=102" }, observer.Events);
					Layout(recycler);
					Assert.Equal(0, manager.FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(100, true)]
		[InlineData(101, false)]
		public Task IndexScrollToQueuedAppendWaitsForSnapshot(int index, bool reachesAppend) =>
			AssertScrollToQueuedAppend(ItemsUpdatingScrollMode.KeepScrollOffset,
				(view, _) => view.ScrollTo(index, position: ScrollToPosition.Start, animate: false), reachesAppend);

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task DirectPlatformScrollToQueuedAppendWaitsForSnapshot(bool byIndex, bool concrete)
		{
			OffsetCollectionRecyclerView platform = null;
			await AssertScrollToQueuedAppend(ItemsUpdatingScrollMode.KeepScrollOffset, (view, item) =>
			{
				platform = Assert.IsType<OffsetCollectionRecyclerView>(view.Handler.PlatformView);
				var args = byIndex ? new ScrollToRequestEventArgs(100, -1, ScrollToPosition.Start, false) :
					new ScrollToRequestEventArgs(item, null, ScrollToPosition.Start, false);
				platform.TrackedScrollRequest = args;
				if (concrete)
					platform.ScrollTo(args);
				else
					((IMauiRecyclerView<ReorderableItemsView>)platform).ScrollTo(args);
			}, reachesAppend: true, useOffsetHandler: true);
			Assert.Equal(1, platform.TrackedPlatformScrolls);
		}

		[Theory]
		[InlineData(-2, false, false)]
		[InlineData(-2, true, false)]
		[InlineData(-2, false, true)]
		[InlineData(-2, true, true)]
		[InlineData(-1, false, false)]
		[InlineData(0, true, true)]
		public Task QueuedIndexScrollRetainsAppendWhenItsObserverChangesEarlierItems(int groupIndex, bool prepend, bool animate)
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var grouped = groupIndex >= -1;
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, recordItems: false,
					onFirstInsert: _ =>
					{
						if (prepend)
							items.Insert(0, "younger");
						else
							items.RemoveAt(0);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					var manager = new ReentrantLayoutManager(recycler.Context, () => { });
					recycler.SetLayoutManager(manager);
					manager.ScrollToPositionWithOffset(40, 0);
					Layout(recycler);
					Assert.True(manager.FindFirstVisibleItemPosition() > 0);

					Task.Run(() => items[99] = "replacement").GetAwaiter().GetResult();
					items.Add("appended");
					Assert.Equal(100, adapter.ItemCount);
					if (grouped)
						view.ScrollTo(100, groupIndex, ScrollToPosition.Start, animate);
					else
						view.ScrollTo(100, position: ScrollToPosition.Start, animate: animate);

					await DispatchBarrier(view);
					var expected = prepend ? 101 : 99;
					Assert.Equal("appended", adapter.ItemsSource.GetItem(expected));
					Assert.Equal(new[] { "change:99:1|count=100", "insert:100:1|count=101",
						prepend ? "insert:0:1|count=102" : "remove:0:1|count=100" }, observer.Events);
					Layout(recycler);
					Assert.Equal(expected, animate ? manager.LastSmoothScrollTarget : manager.FindLastVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task QueuedElementScrollTracksItsRowThroughAnInsertionObserver(bool grouped, bool insertEqual)
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(grouped ? new[] { items } : items);
			view.IsGrouped = grouped;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 4, recordItems: false,
					onFirstInsert: _ =>
					{
						if (insertEqual)
							items.Insert(0, "60");
						else
							items.RemoveAt(0);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					var manager = new ReentrantLayoutManager(recycler.Context, () => { });
					recycler.SetLayoutManager(manager);
					Layout(recycler);

					Task.Run(() => items[99] = "replacement").GetAwaiter().GetResult();
					items.Add("D");
					items.Add("E");
					view.ScrollTo("60", position: ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					Assert.Equal(new[] { "change:99:1|count=100", "insert:100:1|count=101",
						"insert:101:1|count=102", insertEqual ? "insert:0:1|count=103" : "remove:0:1|count=101" }, observer.Events);
					Layout(recycler);
					var expected = insertEqual ? 61 : 59;
					Assert.Equal(expected, manager.FindFirstVisibleItemPosition());
					Assert.Equal("60", adapter.ItemsSource.GetItem(expected));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public Task IndexedRootMoveRefreshesMaterializedGroups(bool countChanges, bool refreshOutsideRange)
		{
			var rows = new List<string> { "a", "b" };
			var trailingRows = new List<string> { "last" };
			var groups = new ObservableCollection<IEnumerable<string>> { rows.Where(_ => true), new[] { "c" } };
			if (refreshOutsideRange)
				groups.Add(trailingRows.Where(_ => true));
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 1);
				Layout(recycler);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					rows[0] = "x";
					if (countChanges)
						rows.Add("d");
					if (refreshOutsideRange)
						trailingRows[0] = "z";
					groups.Move(0, 1);

					Assert.Equal(1, adapter.GetPositionForItem("x"));
					Assert.Equal(new[]
					{
						countChanges ? "reset|c,x,b,d" :
						refreshOutsideRange ? "change:0:4|c,x,b,z" : "change:0:3|c,x,b"
					}, observer.Events);
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}

				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Add, false, "insert:0:1|sibling,x,b,tail", 1)]
		[InlineData(NotifyCollectionChangedAction.Add, true, "reset|sibling,x,b,c,tail", 1)]
		[InlineData(NotifyCollectionChangedAction.Remove, false, "remove:0:1|x,b,tail", 0)]
		[InlineData(NotifyCollectionChangedAction.Remove, true, "reset|x,b,c,tail", 0)]
		[InlineData(NotifyCollectionChangedAction.Reset, true, "reset|x,b,c,tail", 0)]
		[InlineData(NotifyCollectionChangedAction.Replace, false, "change:0:3|replacement,x,b,tail", 1)]
		[InlineData(NotifyCollectionChangedAction.Replace, true, "reset|replacement,x,b,c,tail", 1)]
		[InlineData(NotifyCollectionChangedAction.Replace, false, "reset|replacement,extra,x,b,tail", 2, true)]
		public Task GroupChangesRefreshSurvivingMaterializedGroups(
			NotifyCollectionChangedAction action, bool countChanges, string expectedNotification, int expectedPosition, bool unequalReplacement = false)
		{
			var rows = new List<string> { "a", "b" };
			var sibling = new ObservableCollection<string> { "sibling" };
			var tail = new ObservableCollection<string> { "tail" };
			var groups = new RangeObservableCollection<IEnumerable<string>>(rows.Where(_ => true), tail);
			if (action != NotifyCollectionChangedAction.Add)
				groups.Insert(0, sibling);

			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var originalGroup = source.GetGroupItemsViewSource(groups.Count - 2);
				var originalTail = source.GetGroupItemsViewSource(groups.Count - 1);
				using var observer = new RecordingObserver(recycler, source, 1);
				Layout(recycler);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var replacementEnumerations = 0;
					IEnumerable<string> Replacement()
					{
						replacementEnumerations++;
						yield return "replacement";
					}

					rows[0] = "x";
					if (countChanges)
						rows.Add("c");

					switch (action)
					{
						case NotifyCollectionChangedAction.Add:
							groups.Insert(0, sibling);
							break;
						case NotifyCollectionChangedAction.Remove:
							groups.RemoveAt(0);
							break;
						case NotifyCollectionChangedAction.Replace:
							if (unequalReplacement)
								groups.ReplaceRange(0, 1, Replacement(), new[] { "extra" });
							else
								groups[0] = Replacement();
							Assert.Equal(1, replacementEnumerations);
							break;
						default:
							sibling.Clear();
							break;
					}

					Assert.Same(originalGroup, source.GetGroupItemsViewSource(groups.Count - 2));
					Assert.Same(originalTail, source.GetGroupItemsViewSource(groups.Count - 1));
					Assert.Equal(expectedPosition, adapter.GetPositionForItem("x"));
					Assert.Equal(expectedNotification, Assert.Single(observer.Events));
					Layout(recycler);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}

				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(true, false, false, false, false)]
		[InlineData(false, false, false, false, false)]
		[InlineData(true, true, false, false, false)]
		[InlineData(false, true, false, false, false)]
		[InlineData(true, false, true, false, false)]
		[InlineData(false, false, true, false, false)]
		[InlineData(false, false, true, true, false)]
		[InlineData(true, false, false, false, true)]
		[InlineData(true, true, false, false, true)]
		[InlineData(true, false, true, false, true)]
		[InlineData(true, false, false, false, false, true)]
		[InlineData(true, true, false, false, false, true)]
		[InlineData(true, false, true, false, false, true)]
		[InlineData(true, false, false, false, false, false, true)]
		[InlineData(false, false, false, false, false, false, true)]
		[InlineData(true, false, false, false, true, false, true)]
		[InlineData(true, false, false, false, false, true, true)]
		[InlineData(false, false, false, false, false, true, true)]
		public Task QueuedGroupedIndexScrollRequiresTheOriginalGroupOccurrence(
			bool retainsGroup, bool bulk, bool indexlessRemove, bool repeated, bool materialized, bool live = false, bool rootReset = false)
		{
			var rows = Enumerable.Range(0, 100).Select(i => i.ToString()).ToList();
			IEnumerable<string> first = live ? new ObservableEnumerable(rows.ToArray()) : materialized ? rows.Where(_ => true) : rows;
			var second = new List<string> { "second" };
			var groups = new RangeObservableCollection<IEnumerable<string>> { first };
			if (bulk || repeated)
				groups.Add(repeated ? first : second);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var originalGroup = source.GetGroupItemsViewSource(0);
				if (live)
					Assert.True(Assert.IsType<ObservableItemsSource>(originalGroup).HasLiveCount);
				var insertions = 0;
				var initialCount = adapter.ItemCount;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, recordItems: false,
					onInsert: _ =>
					{
						if (++insertions == 2)
						{
							if (rootReset)
							{
								if (!live)
									rows[0] = "refreshed";
								groups.RemoveWithReset(retainsGroup ? groups.Count - 1 : 0);
							}
							else if (indexlessRemove)
								groups.RemoveWithoutIndex(retainsGroup ? groups.Count - 1 : 0);
							else
							{
								if (materialized)
									rows[0] = "refreshed";
								var replacement = retainsGroup ? first : first.ToList();
								if (bulk)
									groups.ReplaceRange(0, 2, replacement, second);
								else
									groups[0] = replacement;
							}
						}
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => groups.Add(new List<string> { "background" })).GetAwaiter().GetResult();
					groups.Add(new List<string> { "appended" });
					Assert.Empty(observer.Events);
					view.ScrollTo(60, 0, ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					var finalNotification = indexlessRemove || rootReset
						? $"reset|count={initialCount + 2 - (retainsGroup ? 1 : rows.Count)}"
						: $"change:0:{initialCount}|count={initialCount + 2}";
					Assert.Equal(new[] { $"insert:{initialCount}:1|count={initialCount + 1}",
						$"insert:{initialCount + 1}:1|count={initialCount + 2}", finalNotification }, observer.Events);
					if ((materialized && !indexlessRemove) || (rootReset && retainsGroup && !live))
						Assert.Equal("refreshed", adapter.ItemsSource.GetItem(0));
					if ((live || ((indexlessRemove || rootReset) && materialized)) && retainsGroup)
						Assert.Same(originalGroup, source.GetGroupItemsViewSource(0));
					Layout(recycler);
					Assert.Equal(retainsGroup ? 60 : 0,
						Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			}, liveEnumerable: live);
		}

		[Theory]
		[InlineData("survives", 60)]
		[InlineData("shifts", 59)]
		[InlineData("removed", 0)]
		[InlineData("ambiguous before", 0)]
		[InlineData("ambiguous after", 0)]
		public Task QueuedIndexScrollAcrossResetRequiresAUniqueSurvivingRow(string outcome, int expectedPosition)
		{
			var items = new RangeObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()).ToArray());
			var target = items[60];
			if (outcome == "ambiguous before")
				items[61] = target;
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var insertions = 0;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, recordItems: false,
					onInsert: _ =>
					{
						if (++insertions != 2)
							return;
						if (outcome == "ambiguous after")
							items.InsertWithReset(61, target);
						else
							items.RemoveWithReset(outcome switch
							{
								"removed" or "ambiguous before" => 60,
								"shifts" => 0,
								_ => items.Count - 1,
							});
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => items.Add("background")).GetAwaiter().GetResult();
					items.Add("appended");
					Assert.Empty(observer.Events);
					view.ScrollTo(60, position: ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					Assert.Equal(new[] { "insert:100:1|count=101", "insert:101:1|count=102", $"reset|count={items.Count}" }, observer.Events);
					Layout(recycler);
					Assert.Equal(expectedPosition,
						Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, 1)]
		[InlineData(false, 2)]
		[InlineData(true, 1)]
		[InlineData(true, 1, 0)]
		[InlineData(false, 1, 1)]
		public Task QueuedGroupedIndexScrollRetainsOnlyIdentifiableObservableOccurrence(bool ambiguous, int removedCount, int resetRemoveIndex = -1)
		{
			var repeated = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var groups = new RangeObservableCollection<IEnumerable<string>> { repeated };
			if (!ambiguous || resetRemoveIndex >= 0)
				groups.Add(new[] { "middle" });
			var uniqueOnReset = resetRemoveIndex == 1;
			if (!uniqueOnReset)
				groups.Add(repeated);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var targetIndex = ambiguous || uniqueOnReset ? 0 : 2;
				var survivingIndex = uniqueOnReset || (ambiguous && resetRemoveIndex < 0) ? 0 : 2 - removedCount;
				var target = source.GetGroupItemsViewSource(targetIndex);
				var initialCount = source.Count;
				var insertions = 0;
				using var observer = new RecordingObserver(recycler, source, 4, recordItems: false,
					onInsert: _ =>
					{
						if (++insertions == 2)
						{
							if (resetRemoveIndex >= 0)
								groups.RemoveWithReset(resetRemoveIndex);
							else if (removedCount == 1)
								groups.RemoveWithoutIndex(0);
							else
								groups.RemoveRangeWithoutIndex(0, removedCount);
							repeated.Add("child append");
						}
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => groups.Add(new[] { "background" })).GetAwaiter().GetResult();
					groups.Add(new[] { "appended" });
					view.ScrollTo(60, targetIndex, ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					var resetCount = initialCount + 2 - (uniqueOnReset ? 1 : 100 + removedCount - 1);
					Assert.Equal(new[] { $"insert:{initialCount}:1|count={initialCount + 1}",
						$"insert:{initialCount + 1}:1|count={initialCount + 2}", $"reset|count={resetCount}",
						$"insert:{100 + survivingIndex}:1|count={resetCount + 1}" }, observer.Events);
					if (!ambiguous)
						Assert.Same(target, source.GetGroupItemsViewSource(survivingIndex));
					Layout(recycler);
					Assert.Equal(ambiguous ? 0 : 60 + survivingIndex, Assert.IsAssignableFrom<LinearLayoutManager>(
						recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		[InlineData(true, false, true)]
		[InlineData(true, true, true)]
		[InlineData(false, false, false, true)]
		[InlineData(false, true, false, true)]
		public Task QueuedGroupedIndexScrollRejectsAmbiguousOccurrenceAfterReset(bool plain, bool removeDuplicate = false,
			bool materialized = false, bool live = false)
		{
			var rows = Enumerable.Range(0, 100).Select(i => i.ToString()).ToList();
			IEnumerable<string> group = live ? new ObservableEnumerable(rows.ToArray()) :
				plain ? (materialized ? rows.Where(_ => true) : rows) : new ObservableCollection<string>(rows);
			var groups = new RangeObservableCollection<IEnumerable<string>> { group, new[] { "middle" } };
			if (removeDuplicate)
				groups.Insert(0, group);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = adapter.ItemsSource;
				var target = source.GetGroupItemsViewSource(0);
				var initialCount = source.Count;
				var insertions = 0;
				var manager = new ReentrantLayoutManager(recycler.Context, null);
				using var recordingObserver = new RecordingObserver(recycler, source, 3, recordItems: false);
				using var observer = new RecordingObserver(recycler, source, 3, recordItems: false,
					onInsert: _ =>
					{
						if (++insertions == 2)
						{
							Assert.Equal(2, recordingObserver.Events.Count);
							if (removeDuplicate)
								groups.RemoveWithReset(0);
							else
								groups.InsertWithReset(0, group);
						}
					});
				recycler.SetAdapter(null);
				recycler.SetLayoutManager(manager);
				adapter.RegisterAdapterDataObserver(observer);
				adapter.RegisterAdapterDataObserver(recordingObserver);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					var jumps = manager.JumpCount;
					Task.Run(() => groups.Add(new[] { "background" })).GetAwaiter().GetResult();
					groups.Add(new[] { "appended" });
					view.ScrollTo(60, 0, ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					Assert.Equal(new[] { $"insert:{initialCount}:1|count={initialCount + 1}",
						$"insert:{initialCount + 1}:1|count={initialCount + 2}",
						$"reset|count={initialCount + 2 + (removeDuplicate ? -100 : 100)}" }, observer.Events);
					if (!plain)
						Assert.Same(target, source.GetGroupItemsViewSource(0));
					Layout(recycler);
					Assert.Equal(jumps, manager.JumpCount);
					Assert.Equal(0, manager.FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(recordingObserver);
					adapter.UnregisterAdapterDataObserver(observer);
				}
			}, liveEnumerable: live);
		}

		[Theory]
		[InlineData(false, 60)]
		[InlineData(true, 0)]
		[InlineData(false, 60, true)]
		[InlineData(true, 0, true)]
		public Task QueuedGroupedIndexScrollRetainsOnlyIdentifiableMovedOccurrence(bool ambiguous, int expectedPosition, bool plain = false)
		{
			var rows = Enumerable.Range(0, 100).Select(i => i.ToString());
			IEnumerable<string> repeated = plain ? rows.ToList() : new ObservableCollection<string>(rows);
			var groups = new RangeObservableCollection<IEnumerable<string>> { repeated };
			if (!ambiguous)
				groups.Add(new[] { "middle" });
			groups.Add(repeated);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var targetIndex = groups.Count - 1;
				var target = source.GetGroupItemsViewSource(targetIndex);
				var count = source.Count;
				var insertions = 0;
				using var observer = new RecordingObserver(recycler, source, 3, recordItems: false,
					onInsert: _ =>
					{
						if (++insertions == 2)
							groups.MoveWithoutOldIndex(targetIndex, 0);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => groups.Add(new[] { "background" })).GetAwaiter().GetResult();
					groups.Add(new[] { "appended" });
					view.ScrollTo(60, targetIndex, ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					Assert.Equal(new[] { $"insert:{count}:1|count={count + 1}",
						$"insert:{count + 1}:1|count={count + 2}", $"reset|count={count + 2}" }, observer.Events);
					if (!ambiguous)
						Assert.Same(target, source.GetGroupItemsViewSource(0));
					Layout(recycler);
					Assert.Equal(expectedPosition, Assert.IsAssignableFrom<LinearLayoutManager>(
						recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task QueuedGroupHeaderScrollRejectsAmbiguousRemovedOccurrence()
		{
			var repeated = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var groups = new RangeObservableCollection<IEnumerable<string>>(repeated, repeated);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			view.GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var insertions = 0;
				using var observer = new RecordingObserver(recycler, source, 3, recordItems: false,
					onInsert: _ =>
					{
						if (++insertions == 2)
							groups.RemoveWithoutIndex(0);
					});
				using var host = new global::Android.Widget.LinearLayout(recycler.Context);
				var manager = new ReentrantLayoutManager(recycler.Context, null);
				recycler.SetAdapter(null);
				recycler.SetLayoutManager(manager);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					host.AddView(recycler, 400, 600);
					await host.AttachAndRun(async () =>
					{
						Layout(recycler);
						Assert.True(recycler.IsAttachedToWindow && recycler.IsLaidOut);
						var jumps = manager.JumpCount;
						Task.Run(() => groups.Add(new[] { "background" })).GetAwaiter().GetResult();
						groups.Add(new[] { "appended" });
						view.ScrollToGroup(0, animate: false);

						await DispatchBarrier(view);
						Assert.Equal(2, insertions);
						Assert.Equal(repeated.Count + 5, adapter.ItemCount);
						Assert.Equal(0, source.GetGroupHeaderPosition(0, repeated));
						Layout(recycler);
						Assert.Equal(jumps, manager.JumpCount);
					});
				}
				finally
				{
					host.RemoveAllViews();
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false, false, 61)]
		[InlineData(true, false, false, false, 61)]
		[InlineData(false, true, false, false, 60)]
		[InlineData(false, false, true, false, 61)]
		[InlineData(true, false, true, false, 61)]
		[InlineData(false, true, true, true, 0)]
		[InlineData(false, true, false, false, 160, true)]
		[InlineData(false, false, false, false, 160, true)]
		[InlineData(false, false, false, false, 160, true, true)]
		public Task QueuedGroupedIndexScrollRetainsIdentifiableNonObservableGroupAcrossAmbiguousRootChange(
			bool repeated, bool insert, bool materialized, bool duplicateTarget, int expectedPosition,
			bool repeatUnrelatedTarget = false, bool repeatMovedGroup = false)
		{
			var rows = Enumerable.Range(0, 100).Select(i => i.ToString()).ToList();
			IEnumerable<string> first = materialized ? rows.Where(_ => true) : rows;
			var second = new List<string> { "second" };
			var groups = new RangeObservableCollection<IEnumerable<string>> { first, second };
			var targetGroup = repeatUnrelatedTarget ? 1 : 0;
			if (repeatUnrelatedTarget)
				groups.Insert(targetGroup, first);
			if (repeated)
				groups.Add(first);
			if (repeatUnrelatedTarget && !insert)
			{
				if (repeatMovedGroup)
					groups.Add(second);
				groups.Add(new List<string> { "third" });
			}
			else if (insert && !duplicateTarget)
				groups.Add(second);

			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var originalGroup = source.GetGroupItemsViewSource(targetGroup);
				var moveUnrelatedGroup = repeatUnrelatedTarget && !insert;
				var firstOccurrence = moveUnrelatedGroup ? source.GetGroupItemsViewSource(0) : null;
				var movedGroup = moveUnrelatedGroup ? source.GetGroupItemsViewSource(2) : null;
				var stationaryGroup = moveUnrelatedGroup ? source.GetGroupItemsViewSource(repeatMovedGroup ? 4 : 3) : null;
				var initialCount = adapter.ItemCount;
				var insertions = 0;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, recordItems: false,
					onInsert: _ =>
					{
						if (++insertions != 2)
							return;
						if (duplicateTarget)
							groups.InsertWithoutIndex(0, first);
						else if (insert)
							groups.InsertWithoutIndex(targetGroup + 1, second);
						else if (moveUnrelatedGroup)
							groups.MoveWithoutOldIndex(2, repeatMovedGroup ? 4 : 3);
						else
						{
							if (materialized)
								rows[0] = "refreshed";
							groups.MoveWithoutOldIndex(0, 1);
						}
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => groups.Add(new List<string> { "background" })).GetAwaiter().GetResult();
					groups.Add(new List<string> { "appended" });
					view.ScrollTo(60, targetGroup, ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					Assert.Equal(new[] { $"insert:{initialCount}:1|count={initialCount + 1}",
						$"insert:{initialCount + 1}:1|count={initialCount + 2}",
						$"reset|count={initialCount + 2 + (duplicateTarget ? rows.Count : insert ? 1 : 0)}" }, observer.Events);
					var currentGroup = source.GetGroupItemsViewSource(insert ? targetGroup : 1);
					if (duplicateTarget)
						Assert.Equal(-1, source.IndexOfGroupSource(originalGroup));
					else
						Assert.Same(originalGroup, currentGroup);
					if (moveUnrelatedGroup)
					{
						Assert.Same(firstOccurrence, source.GetGroupItemsViewSource(0));
						Assert.Same(stationaryGroup, source.GetGroupItemsViewSource(repeatMovedGroup ? 3 : 2));
						if (repeatMovedGroup)
							Assert.Equal(-1, source.IndexOfGroupSource(movedGroup));
						else
							Assert.Same(movedGroup, source.GetGroupItemsViewSource(3));
					}
					if (materialized && !insert)
						Assert.Equal("refreshed", currentGroup.GetItem(0));
					Layout(recycler);
					Assert.Equal(expectedPosition, Assert.IsAssignableFrom<LinearLayoutManager>(
						recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task IndexlessRootReplacePreservesUnchangedPlainGroupReplay(bool unequalReplace) =>
			AssertGroupedScrollAfterIndexlessRootChange(false, false, unequalReplace);

		[Fact]
		public Task IndexlessRootReplacePreservesSamePlainGroupReplay() =>
			AssertGroupedScrollAfterIndexlessRootChange(false, false, replaceTargetWithSameReference: true);

		[Theory]
		[InlineData(0, 0)]
		[InlineData(2, 62)]
		[InlineData(0, 0, true)]
		[InlineData(2, 66, true)]
		public Task IndexlessRootReplacementPreservesOnlyTheUntouchedObservableOccurrence(int targetGroup, int expectedPosition,
			bool mixedRoot = false)
		{
			var rows = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var other = new ObservableCollection<string> { "other" };
			var groups = new RangeObservableCollection<object> { rows, other, rows };
			if (mixedRoot)
				groups.Add("scalar");
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var removed = source.GetGroupItemsViewSource(0);
				var unchangedOther = source.GetGroupItemsViewSource(1);
				var retained = source.GetGroupItemsViewSource(2);
				var insertions = 0;
				using var observer = new RecordingObserver(recycler, source, 3, recordItems: false,
					onInsert: _ =>
					{
						if (++insertions == 2)
							groups.ReplaceWithoutIndex(0, other);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					if (mixedRoot)
					{
						Task.Run(() => other.Add("background")).GetAwaiter().GetResult();
						other.Add("appended");
					}
					else
					{
						Task.Run(() => groups.Add(new[] { "background" })).GetAwaiter().GetResult();
						groups.Add(new[] { "appended" });
					}
					view.ScrollTo(60, targetGroup, ScrollToPosition.Start, animate: false);
					await DispatchBarrier(view);
					Assert.Equal(2, insertions);
					Assert.Equal(-1, source.IndexOfGroupSource(removed));
					Assert.Same(unchangedOther, source.GetGroupItemsViewSource(1));
					Assert.Same(retained, source.GetGroupItemsViewSource(2));
					Layout(recycler);
					Assert.Equal(expectedPosition, Assert.IsAssignableFrom<LinearLayoutManager>(
						recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MixedRootIndexlessReplacementUsesScalarEvidenceToPreserveRepeatedGroupScroll(bool duplicatePrefix)
		{
			var rows = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var other = new ObservableCollection<string> { "other" };
			var groups = new RangeObservableCollection<object> { rows, other, rows, "tail" };
			if (duplicatePrefix)
				groups.Insert(2, "prefix");
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var retained = source.GetGroupItemsViewSource(2);
				var insertions = 0;
				using var observer = new RecordingObserver(recycler, source, 3, recordItems: false,
					onInsert: _ =>
					{
						if (++insertions == 1)
							groups.ReplaceWithoutIndex(0, "prefix", rows);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => other[0] = "replacement").GetAwaiter().GetResult();
					other.Add("appended");
					view.ScrollTo(60, 2, ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					Assert.Equal(1, insertions);
					Assert.Same(retained, source.GetGroupItemsViewSource(2));
					Layout(recycler);
					Assert.Equal(162, Assert.IsAssignableFrom<LinearLayoutManager>(
						recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task AmbiguousIndexlessRootReplacementRejectsQueuedScrollToRepeatedOccurrence()
		{
			var rows = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var groups = new RangeObservableCollection<IEnumerable<string>> { rows, rows };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var retainedSnapshot = source.GetGroupItemsViewSource(1);
				var insertions = 0;
				using var observer = new RecordingObserver(recycler, source, 2, recordItems: false,
					onInsert: _ =>
					{
						if (++insertions == 2)
							groups.ReplaceWithoutIndex(0, rows, rows);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => groups.Add(new[] { "background" })).GetAwaiter().GetResult();
					groups.Add(new[] { "appended" });
					view.ScrollTo(60, 1, ScrollToPosition.Start, animate: false);
					await DispatchBarrier(view);
					Assert.Equal(2, insertions);
					Assert.Equal(302, adapter.ItemCount);
					Assert.Same(retainedSnapshot, source.GetGroupItemsViewSource(1));
					Layout(recycler);
					Assert.Equal(0, Assert.IsAssignableFrom<LinearLayoutManager>(
						recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task IndexlessRootAddRejectsOnlyAmbiguousObservableGroupReplay(bool insertTarget) =>
			AssertGroupedScrollAfterIndexlessRootChange(true, insertTarget);

		Task AssertGroupedScrollAfterIndexlessRootChange(
			bool observable, bool insertTarget, bool unequalReplace = false, bool replaceTargetWithSameReference = false)
		{
			var rows = Enumerable.Range(0, 100).Select(i => i.ToString()).ToList();
			IEnumerable<string> target = observable ? new ObservableCollection<string>(rows) : rows;
			var other = new[] { "other" };
			var groups = new RangeObservableCollection<IEnumerable<string>> { target, other };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var originalTarget = source.GetGroupItemsViewSource(0);
				var originalOther = source.GetGroupItemsViewSource(1);
				var insertions = 0;
				var extraRows = insertTarget ? rows.Count : observable || unequalReplace ? 1 : 0;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, recordItems: false,
					onInsert: _ =>
					{
						if (++insertions != 2)
							return;
						if (observable)
							groups.InsertWithoutIndex(insertTarget ? 0 : 1, insertTarget ? target : other);
						else if (unequalReplace)
							groups.ReplaceWithoutIndex(1, new[] { "replacement" }, new[] { "extra" });
						else
							groups.ReplaceWithoutIndex(replaceTargetWithSameReference ? 0 : 1,
								replaceTargetWithSameReference ? target : other);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => groups.Add(new[] { "background" })).GetAwaiter().GetResult();
					groups.Add(new[] { "appended" });
					view.ScrollTo(60, 0, ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					Assert.Equal(2, insertions);
					Assert.Equal($"reset|count={103 + extraRows}", observer.Events.Last());
					if (!insertTarget)
						Assert.Same(originalTarget, source.GetGroupItemsViewSource(0));
					if (unequalReplace)
						Assert.Equal(-1, source.IndexOfGroupSource(originalOther));
					else if (!observable)
						Assert.Same(originalOther, source.GetGroupItemsViewSource(1));
					Layout(recycler);
					Assert.Equal(insertTarget ? 0 : 60, Assert.IsAssignableFrom<LinearLayoutManager>(
						recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, true)]
		[InlineData(true, true, true)]
		[InlineData(false, false, false, true)]
		public Task MixedRootIndexlessEditPreservesUntouchedRepeatedGroup(bool removeGroup, bool useLeadingScalar = false,
			bool ambiguousRemoval = false, bool moveGroup = false)
		{
			var rows = Enumerable.Range(0, 100).Select(i => i.ToString()).ToList();
			IEnumerable<string> repeated = removeGroup || moveGroup ? new ObservableCollection<string>(rows) : rows;
			var other = new ObservableCollection<string> { "other" };
			var groups = useLeadingScalar ? new RangeObservableCollection<object> { "leading", repeated, ambiguousRemoval ? repeated : "scalar",
				ambiguousRemoval ? "scalar" : repeated, other } :
				removeGroup || moveGroup ? new RangeObservableCollection<object> { repeated, other, repeated, "scalar" } :
				new RangeObservableCollection<object> { repeated, repeated, other, "scalar" };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var targetGroup = (removeGroup || moveGroup) && !useLeadingScalar ? 2 : 1;
				var firstGroup = source.GetGroupItemsViewSource(0);
				var retained = source.GetGroupItemsViewSource(targetGroup);
				using var observer = new RecordingObserver(recycler, source, 3, recordItems: false,
					onFirstInsert: _ =>
					{
						if (moveGroup)
							groups.MoveWithoutOldIndex(0, 3);
						else if (removeGroup)
							groups.RemoveWithoutIndex(useLeadingScalar ? 1 : 0);
						else
							groups.ReplaceWithoutIndex(3, "new scalar");
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => other[0] = "replacement").GetAwaiter().GetResult();
					other.Add("appended");
					view.ScrollTo(60, targetGroup, ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					Assert.Equal((removeGroup || moveGroup) && !useLeadingScalar
						? new[] { "change:100:1|count=201", "insert:101:1|count=202", $"reset|count={(moveGroup ? 202 : 102)}" }
						: new[] { "change:200:1|count=201", "insert:201:1|count=202", $"reset|count={(removeGroup ? 102 : 202)}" }, observer.Events);
					if (!removeGroup)
						Assert.Same(firstGroup, source.GetGroupItemsViewSource(moveGroup ? 2 : 0));
					if (!ambiguousRemoval)
						Assert.Same(retained, source.GetGroupItemsViewSource(useLeadingScalar ? 0 : 1));
					Layout(recycler);
					Assert.Equal(ambiguousRemoval ? 0 : useLeadingScalar ? 60 : removeGroup || moveGroup ? 62 : 160, Assert.IsAssignableFrom<LinearLayoutManager>(
						recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MixedRootIndexlessMoveUsesFullRootToPreserveUntouchedRepeatedGroup(bool moveReboxedScalar)
		{
			var repeated = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var other = new ObservableCollection<string> { "other" };
			var groups = new RangeObservableCollection<object> { repeated, 7, repeated, other };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var moved = source.GetGroupItemsViewSource(0);
				var retained = source.GetGroupItemsViewSource(1);
				var originalScalar = groups[1];
				using var observer = new RecordingObserver(recycler, source, 3, recordItems: false,
					onFirstInsert: _ =>
					{
						if (moveReboxedScalar)
						{
							object reportedScalar = 7;
							Assert.NotSame(originalScalar, reportedScalar);
							groups.MoveRangeWithoutOldIndex(0, 2, repeated, reportedScalar);
						}
						else
							groups.MoveWithoutOldIndex(0, 2);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => other[0] = "replacement").GetAwaiter().GetResult();
					other.Add("appended");
					view.ScrollTo(60, 1, ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					Assert.Equal(new[] { "change:200:1|count=201", "insert:201:1|count=202", "reset|count=202" }, observer.Events);
					Assert.Same(retained, source.GetGroupItemsViewSource(0));
					Assert.Same(moved, source.GetGroupItemsViewSource(moveReboxedScalar ? 2 : 1));
					Layout(recycler);
					Assert.Equal(60, Assert.IsAssignableFrom<LinearLayoutManager>(
						recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MixedRootIndexlessAddWithReboxedScalarPreservesRepeatedGroupScroll(bool addRepeatedGroup)
		{
			var rows = Enumerable.Range(0, 100).Select(i => i.ToString());
			object repeated = addRepeatedGroup ? new ObservableCollection<string>(rows) : rows.ToList();
			var other = new ObservableCollection<string> { "other" };
			var groups = new RangeObservableCollection<object> { repeated, repeated, other };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var firstOccurrence = source.GetGroupItemsViewSource(0);
				var retained = source.GetGroupItemsViewSource(1);
				using var observer = new RecordingObserver(recycler, source, 3, recordItems: false,
					onFirstInsert: _ =>
					{
						object scalar = 7;
						object reportedScalar = 7;
						Assert.NotSame(scalar, reportedScalar);
						var added = addRepeatedGroup ? new[] { repeated, scalar } : new[] { scalar };
						var reported = addRepeatedGroup ? new[] { repeated, reportedScalar } : new[] { reportedScalar };
						groups.AppendRangeWithoutIndex(added, reported);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => other[0] = "replacement").GetAwaiter().GetResult();
					other.Add("appended");
					view.ScrollTo(60, 1, ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view);
					var count = addRepeatedGroup ? 302 : 202;
					Assert.Equal(new[] { "change:200:1|count=201", "insert:201:1|count=202", $"reset|count={count}" }, observer.Events);
					Assert.Same(firstOccurrence, source.GetGroupItemsViewSource(0));
					Assert.Same(retained, source.GetGroupItemsViewSource(1));
					Layout(recycler);
					Assert.Equal(160, Assert.IsAssignableFrom<LinearLayoutManager>(
						recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Add)]
		[InlineData(NotifyCollectionChangedAction.Remove)]
		[InlineData(NotifyCollectionChangedAction.Replace)]
		[InlineData(NotifyCollectionChangedAction.Reset)]
		public Task MixedRootReloadPreservesUnchangedPlainGroupReplay(NotifyCollectionChangedAction action)
		{
			var rows = Enumerable.Range(0, 100).Select(i => i.ToString()).ToList();
			var other = new ObservableCollection<string> { "other" };
			var groups = new RangeObservableCollection<object> { rows, other };
			if (action != NotifyCollectionChangedAction.Add)
				groups.Add("not a group");
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var retained = source.GetGroupItemsViewSource(0);
				using var observer = new RecordingObserver(recycler, source, 3, recordItems: false,
					onFirstInsert: _ =>
					{
						switch (action)
						{
							case NotifyCollectionChangedAction.Add:
								groups.Add("not a group");
								break;
							case NotifyCollectionChangedAction.Remove:
								groups.RemoveAt(1);
								break;
							case NotifyCollectionChangedAction.Replace:
								groups[2] = "still not a group";
								break;
							case NotifyCollectionChangedAction.Reset:
								groups.RemoveWithoutIndex(2);
								break;
						}
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() => other[0] = "replacement").GetAwaiter().GetResult();
					other.Add("appended");
					view.ScrollTo(60, 0, ScrollToPosition.Start, animate: false);
					await DispatchBarrier(view);
					Assert.Equal(new[] { "change:100:1|count=101", "insert:101:1|count=102",
						action == NotifyCollectionChangedAction.Remove ? "reset|count=100" : "reset|count=102" },
						observer.Events);
					Assert.Same(retained, source.GetGroupItemsViewSource(0));
					Layout(recycler);
					Assert.Equal(60, Assert.IsAssignableFrom<LinearLayoutManager>(
						recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, 1)]
		[InlineData(true, 2)]
		public Task QueuedGroupHeaderScrollFollowsIndexedMixedRootEdit(bool move, int expectedGroup)
		{
			var rows = Enumerable.Range(0, 100).Select(i => i.ToString());
			IList<string> repeated = move ? new ObservableCollection<string>(rows) : rows.ToList();
			var other = new ObservableCollection<string> { "other" };
			var groups = new ObservableCollection<object> { repeated };
			if (move)
				groups.Add(repeated);
			groups.Add(other);
			groups.Add("not a group");
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			view.GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var target = source.GetGroupItemsViewSource(0);
				using var host = new global::Android.Widget.LinearLayout(recycler.Context);
				using var observer = new RecordingObserver(recycler, source, 3, recordItems: false,
					onFirstInsert: _ =>
					{
						if (move)
							groups.Move(0, 2);
						else
							groups.Insert(0, repeated);
					});
				var manager = new ReentrantLayoutManager(recycler.Context, null);
				recycler.SetAdapter(null);
				recycler.SetLayoutManager(manager);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					host.AddView(recycler, 400, 600);
					await host.AttachAndRun(async () =>
					{
						Layout(recycler);
						Task.Run(() => other[0] = "replacement").GetAwaiter().GetResult();
						other.Add("appended");
						view.ScrollToGroup(0, animate: false);
						await DispatchBarrier(view);
						Assert.Same(target, source.GetGroupItemsViewSource(expectedGroup));
						Layout(recycler);
						Assert.Equal(move ? 104 : 101, manager.FindFirstVisibleItemPosition());
					});
				}
				finally
				{
					host.RemoveAllViews();
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task QueuedIndexScrollDoesNotJumpWhenItsTargetIsRemoved()
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, recordItems: false,
					onFirstInsert: _ => items.RemoveAt(100));
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					var manager = new ReentrantLayoutManager(recycler.Context, () => { });
					recycler.SetLayoutManager(manager);
					manager.ScrollToPositionWithOffset(40, 0);
					Layout(recycler);
					Assert.Equal(40, manager.FindFirstVisibleItemPosition());
					var jumpsBefore = manager.JumpCount;

					Task.Run(() => items[99] = "replacement").GetAwaiter().GetResult();
					items.Add("appended");
					view.ScrollTo(100, position: ScrollToPosition.Start, animate: false);
					await DispatchBarrier(view);
					Assert.Equal(new[] { "change:99:1|count=100", "insert:100:1|count=101", "remove:100:1|count=100" }, observer.Events);
					Layout(recycler);
					Assert.Equal(jumpsBefore, manager.JumpCount);
					Assert.Equal(40, manager.FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		public Task QueuedGroupHeaderScrollRetainsSurvivingMixedRootOccurrence(int removedGroupIndex)
		{
			var repeated = Enumerable.Range(0, 100).Select(i => i.ToString()).ToList();
			var other = new ObservableCollection<string> { "other" };
			var groups = new ObservableCollection<object> { "not a group", repeated, repeated, other };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			view.GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 20 });

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = (ObservableGroupedSource)adapter.ItemsSource;
				var retainedGroupIndex = 1 - removedGroupIndex;
				var removed = source.GetGroupItemsViewSource(removedGroupIndex);
				var retained = source.GetGroupItemsViewSource(retainedGroupIndex);
				using var observer = new RecordingObserver(recycler, source, 3, recordItems: false,
					onFirstInsert: _ => groups.RemoveAt(removedGroupIndex + 1));
				using var host = new global::Android.Widget.LinearLayout(recycler.Context);
				var manager = new ReentrantLayoutManager(recycler.Context, null);
				recycler.SetAdapter(null);
				recycler.SetLayoutManager(manager);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					host.AddView(recycler, 400, 600);
					await host.AttachAndRun(async () =>
					{
						Layout(recycler);
						manager.ScrollToPositionWithOffset(40, 0);
						Layout(recycler);
						Assert.Equal(40, manager.FindFirstVisibleItemPosition());
						var jumps = manager.JumpCount;
						Task.Run(() => other[0] = "replacement").GetAwaiter().GetResult();
						other.Add("appended");
						view.ScrollToGroup(retainedGroupIndex + 1, animate: false);

						await DispatchBarrier(view);
						Assert.Equal(-1, source.IndexOfGroupSource(removed));
						Assert.Same(retained, source.GetGroupItemsViewSource(0));
						Layout(recycler);
						Assert.Equal(jumps + 1, manager.JumpCount);
						Assert.Equal(0, manager.FindFirstVisibleItemPosition());
					});
				}
				finally
				{
					host.RemoveAllViews();
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task QueuedIndexScrollsOnlyJumpToTheLatestTarget()
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 34, recordItems: false,
					onFirstInsert: _ => items[0] = "younger replacement");
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					var manager = new ReentrantLayoutManager(recycler.Context, () => { });
					recycler.SetLayoutManager(manager);
					Layout(recycler);
					var jumpsBefore = manager.JumpCount;

					Task.Run(() => items[99] = "replacement").GetAwaiter().GetResult();
					for (int i = 0; i < 32; i++)
					{
						items.Add($"append {i}");
						view.ScrollTo(items.Count - 1, position: ScrollToPosition.Start, animate: false);
					}
					await DispatchBarrier(view);
					Layout(recycler);

					Assert.Equal("younger replacement", adapter.ItemsSource.GetItem(0));
					Assert.Equal(items.Count, adapter.ItemCount);
					Assert.Equal(jumpsBefore + 1, manager.JumpCount);
					Assert.Equal(items.Count - 1, manager.FindLastVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task ExplicitScrollToQueuedAppendWinsOverKeepItemsInView() =>
			AssertScrollToQueuedAppend(ItemsUpdatingScrollMode.KeepItemsInView,
				(view, appended) => view.ScrollTo(appended, position: ScrollToPosition.Start, animate: false), reachesAppend: true);

		[Fact]
		public Task ExplicitScrollToExistingIndexWinsOverQueuedAppendAdjustment() =>
			AssertScrollToQueuedAppend(ItemsUpdatingScrollMode.KeepItemsInView,
				(view, _) => view.ScrollTo(60, position: ScrollToPosition.Start, animate: false), reachesAppend: false, expectedFirst: 60);

		[Theory]
		[InlineData(100, true)]
		[InlineData(101, false)]
		public Task AnimatedIndexScrollWaitsOnlyForValidQueuedAppend(int index, bool expectedToWait)
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var manager = new ReentrantLayoutManager(recycler.Context, () => items[99] = "replacement");
				recycler.SetLayoutManager(manager);
				Layout(recycler);
				Assert.True(manager.Invoked);
				items.Add("appended");
				Assert.Equal(100, adapter.ItemCount);

				view.ScrollTo(index, position: ScrollToPosition.Start, animate: true);
				Assert.Equal(expectedToWait ? RecyclerView.NoPosition : index, manager.LastSmoothScrollTarget);

				await DispatchBarrier(view);
				Assert.Equal(101, adapter.ItemCount);
				Layout(recycler);
				Assert.Equal(index, manager.LastSmoothScrollTarget);
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, true)]
		public Task BackgroundAppendAndApplicationIndexScrollKeepTheirOrder(bool replaceFirst, bool prependFirst, bool scrollByItem)
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, replaceFirst || prependFirst ? 3 : 2, recordItems: false,
					onFirstInsert: _ =>
					{
						if (replaceFirst)
							items[0] = "replacement";
						if (prependFirst)
							items.Insert(0, "prepended");
						if (scrollByItem)
							view.ScrollTo(items[60], position: ScrollToPosition.Start, animate: false);
						else
							view.ScrollTo(60, position: ScrollToPosition.Start, animate: false);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() =>
					{
						items.Add("first");
						items.Add("second");
					}).GetAwaiter().GetResult();
					Assert.Equal(100, adapter.ItemCount);
					await observer.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Layout(recycler);
					Assert.Equal(prependFirst ? 60 : 0, Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task GroupedScrollResolvesAfterReentrantRootReplacement()
		{
			var tail = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var groups = new ObservableCollection<ObservableCollection<string>> { new() { "a" }, tail };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 3, recordItems: false,
					onFirstInsert: _ =>
					{
						groups[0] = new() { "x", "y" };
						view.ScrollTo(0, groupIndex: 1, position: ScrollToPosition.Start, animate: false);
					});
				recycler.SetAdapter(null);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					recycler.SetAdapter(adapter);
					Layout(recycler);
					Task.Run(() =>
					{
						groups.Add(new() { "first" });
						groups.Add(new() { "second" });
					}).GetAwaiter().GetResult();
					await DispatchBarrier(view);
					Layout(recycler);
					Assert.Equal(2, Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager()).FindFirstVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task ScrollToEndWinsOverQueuedAppendAdjustment() =>
			AssertScrollToQueuedAppend(ItemsUpdatingScrollMode.KeepItemsInView,
				(view, _) => view.ScrollToEnd(animate: false), reachesAppend: true);

		[Fact]
		public Task ScrollToEndWinsOverAppendFromInsertionObserver()
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				Layout(recycler);
				var manager = Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager());
				using var observer = new RecordingObserver(recycler, adapter.ItemsSource, 4,
					onFirstInsert: _ => items.Add("observer append"));
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Task.Run(() => items[0] = "replacement").GetAwaiter().GetResult();
					items.Add("first append");
					items.Add("second append");
					Assert.Equal(100, adapter.ItemCount);
					view.ScrollToEnd(animate: false);

					await DispatchBarrier(view);
					Assert.Equal(4, observer.Events.Count);
					Assert.Equal("observer append", adapter.ItemsSource.GetItem(102));
					Layout(recycler);
					Assert.Equal(102, manager.FindLastVisibleItemPosition());
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task ScrollToStartSupersedesQueuedScrollToEnd() =>
			AssertScrollToQueuedAppend(ItemsUpdatingScrollMode.KeepItemsInView, (view, _) =>
			{
				view.ScrollToEnd(animate: false);
				view.ScrollToStart(animate: false);
			}, reachesAppend: false, expectedFirst: 0);

		[Fact]
		public Task ScrollToStartSupersedesDeferredScrollToQueuedAppend() =>
			AssertScrollToQueuedAppend(ItemsUpdatingScrollMode.KeepScrollOffset, (view, appended) =>
			{
				view.ScrollTo(appended, position: ScrollToPosition.Start, animate: false);
				view.ScrollToStart(animate: false);
			}, reachesAppend: false, expectedFirst: 0);

		[Fact]
		public Task AnchorModeEndSupersedesDeferredScrollToQueuedAppend() =>
			AssertScrollToQueuedAppend(ItemsUpdatingScrollMode.KeepScrollOffset, (view, _) =>
			{
				view.ScrollTo(60, position: ScrollToPosition.Start, animate: false);
				view.AnchorMode = ScrollAnchorMode.End;
			}, reachesAppend: true, expectAnchored: true);

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task QueuedScrollSurvivesTemporaryEmptyView(bool toEdge)
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.EmptyView = new Label { Text = "Empty" };
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var manager = new ReentrantLayoutManager(recycler.Context, () =>
				{
					Assert.True(recycler.IsComputingLayout);
					items.Clear();
					for (int i = 0; i < 100; i++)
						items.Add($"Refilled {i}");
				});
				try
				{
					recycler.SetLayoutManager(manager);
					Layout(recycler);
					Assert.True(manager.Invoked);
					Assert.Equal("0", adapter.ItemsSource.GetItem(0));

					if (toEdge)
						view.ScrollToEnd(animate: false);
					else
						view.ScrollTo(60, position: ScrollToPosition.Start, animate: false);

					await DispatchBarrier(view, adapter.CollectionChangedDispatcher);
					Layout(recycler);
					var restoredManager = Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager());
					Assert.NotSame(manager, restoredManager);
					Assert.Same(adapter, recycler.GetAdapter());
					Assert.Equal("Refilled 0", adapter.ItemsSource.GetItem(0));
					if (toEdge)
						Assert.Equal(99, restoredManager.FindLastVisibleItemPosition());
					else
						Assert.Equal(60, restoredManager.FindFirstVisibleItemPosition());
				}
				finally
				{
					if (recycler.GetLayoutManager() == manager)
						recycler.SetLayoutManager(null);
				}
			});
		}

		[Fact]
		public Task EdgeScrollWithoutPendingChangesDoesNotAllocateReplayCallbacks()
		{
			var view = CreateCollectionView(new ObservableCollection<string>());
			view.AnchorMode = ScrollAnchorMode.None;

			return WithRecyclerView(view, (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var scroll = Assert.IsAssignableFrom<IScrollAnchorRecyclerView>(recycler);
				Layout(recycler);
				Assert.NotNull(recycler.GetLayoutManager());
				Assert.Equal(0, adapter.ItemCount);
				Assert.False(adapter.CollectionChangedDispatcher.HasPendingChanges);
				Assert.True(scroll.ScrollToEnd(animate: false));

				for (int i = 0; i < 64; i++)
					scroll.ScrollToEnd(animate: false);
				var start = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 256; i++)
					scroll.ScrollToEnd(animate: false);
				var allocated = GC.GetAllocatedBytesForCurrentThread() - start;

				Assert.InRange(allocated, 0, 512);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task LayoutReplacementDiscardsOnlyEarlierQueuedScroll(bool scrollFirst, bool toEdge)
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.ItemsLayout = LinearItemsLayout.Horizontal;
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				using var horizontal = new ReentrantLayoutManager(recycler.Context, () =>
				{
					Assert.True(recycler.IsComputingLayout);
					items.Add("appended");
				}) { Orientation = LinearLayoutManager.Horizontal };

				void Scroll()
				{
					if (toEdge)
						view.ScrollToEnd(animate: false);
					else
						view.ScrollTo(60, position: ScrollToPosition.Start, animate: false);
				}

				try
				{
					recycler.SetLayoutManager(horizontal);
					Layout(recycler);
					Assert.True(horizontal.Invoked);
					Assert.Equal(100, adapter.ItemCount);

					if (scrollFirst)
						Scroll();
					view.ItemsLayout = LinearItemsLayout.Vertical;
					if (!scrollFirst)
						Scroll();
				}
				finally
				{
					if (recycler.GetLayoutManager() == horizontal)
						recycler.SetLayoutManager(null);
				}

				await DispatchBarrier(view);
				Layout(recycler);
				var vertical = Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager());
				var activeAdapter = Assert.IsAssignableFrom<RecyclerView.Adapter>(recycler.GetAdapter());
				Assert.NotSame(adapter, activeAdapter);
				Assert.Equal(101, activeAdapter.ItemCount);
				if (!scrollFirst && toEdge)
					Assert.Equal(100, vertical.FindLastVisibleItemPosition());
				else
					Assert.Equal(scrollFirst ? 0 : 60, vertical.FindFirstVisibleItemPosition());
			});
		}

		Task AssertScrollToQueuedAppend(ItemsUpdatingScrollMode updatingMode, Action<CollectionView, string> scroll,
			bool reachesAppend, int? expectedFirst = null, bool expectAnchored = false, bool useOffsetHandler = false)
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = updatingMode;
			const string appended = "appended";

			return WithRecyclerView(view, (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				return expectAnchored ? recyclerView.AttachAndRun(AssertAfterAppend) : AssertAfterAppend();

				async Task AssertAfterAppend()
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						items[99] = "replacement";
					});
					recyclerView.SetLayoutManager(manager);
					manager.ScrollToPositionWithOffset(40, 0);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					var firstVisible = manager.FindFirstVisibleItemPosition();
					Assert.True(firstVisible > 0);
					Assert.False(recyclerView.IsComputingLayout);

					items.Add(appended);
					Assert.Equal(100, adapter.ItemCount);
					scroll(view, appended);

					await DispatchBarrier(view);
					Assert.Equal(101, adapter.ItemCount);
					Layout(recyclerView);
					if (expectAnchored)
						await AssertHelpers.AssertEventually(() => view.IsAnchored && manager.FindLastVisibleItemPosition() == 100);
					else if (reachesAppend)
						Assert.Equal(100, manager.FindLastVisibleItemPosition());
					else
						Assert.Equal(expectedFirst ?? firstVisible, manager.FindFirstVisibleItemPosition());
				}
			}, useOffsetHandler);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RootReplacementRetainsQueuedChangesToReusedChild(bool grow)
		{
			var group = new ObservableCollection<string> { "a" };
			var tail = new ObservableCollection<string> { "b" };
			var groups = new RangeObservableCollection<ObservableCollection<string>>(group, tail);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				var retained = source.GetGroupItemsViewSource(0);
				using var observer = new RecordingObserver(recyclerView, source, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						if (grow)
							groups.ReplaceRange(0, 1, new ObservableCollection<string> { "p" }, group);
						else
							groups[0] = group;
						group.Add("x");
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);
					await DispatchBarrier(view);

					Assert.Equal(grow ? new[] { "reset|p,a,b", "insert:2:1|p,a,x,b" } :
						new[] { "change:0:1|a,b", "insert:1:1|a,x,b" }, observer.Events);
					Assert.Same(retained, source.GetGroupItemsViewSource(grow ? 1 : 0));
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RootReplacementUsesDistinctWrappersForRepeatedGroups(bool newlyPrepared)
		{
			var repeated = new ObservableCollection<string> { "a" };
			var tail = new ObservableCollection<string> { "b" };
			var groups = newlyPrepared
				? new RangeObservableCollection<ObservableCollection<string>>(new() { "h" }, new() { "j" })
				: new RangeObservableCollection<ObservableCollection<string>>(repeated, repeated, tail);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = adapter.ItemsSource;
				var first = source.GetGroupItemsViewSource(0);
				var second = source.GetGroupItemsViewSource(1);
				using var observer = new RecordingObserver(recycler, source, 3);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recycler.Context, () =>
					{
						groups.ReplaceRange(0, 2, repeated, repeated);
						repeated.Add("x");
						Assert.Empty(observer.Events);
						Assert.Same(first, source.GetGroupItemsViewSource(0));
						Assert.Same(second, source.GetGroupItemsViewSource(1));
						Assert.Equal(newlyPrepared ? new[] { "h", "j" } : new[] { "a", "a", "b" }, Items(source));
					});
					recycler.SetLayoutManager(manager);
					Layout(recycler);
					Assert.True(manager.Invoked);
					await DispatchBarrier(view);

					Assert.Equal(newlyPrepared ? new[]
					{
						"change:0:2|a,a",
						"insert:1:1|a,x,a",
						"insert:3:1|a,x,a,x",
					} : new[]
					{
						"change:0:2|a,a,b",
						"insert:1:1|a,x,a,b",
						"insert:3:1|a,x,a,x,b",
					}, observer.Events);
					var newFirst = source.GetGroupItemsViewSource(0);
					var newSecond = source.GetGroupItemsViewSource(1);
					Assert.NotSame(newFirst, newSecond);
					if (newlyPrepared)
					{
						Assert.NotSame(first, newFirst);
						Assert.NotSame(second, newSecond);
						AssertItems(newFirst, "a", "x");
						AssertItems(newSecond, "a", "x");
						AssertItems(source, "a", "x", "a", "x");
					}
					else
					{
						Assert.Same(first, newFirst);
						Assert.Same(second, newSecond);
					}
					Assert.False(observer.NotifiedDuringLayout);
					Layout(recycler);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task GrowingSingleGroupReplacementPreparesTheSecondOccurrence()
		{
			var repeated = new ObservableCollection<string> { "a" };
			var groups = new RangeObservableCollection<ObservableCollection<string>>(repeated, new() { "b" });
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = adapter.ItemsSource;
				var first = source.GetGroupItemsViewSource(0);
				using var observer = new RecordingObserver(recycler, source, 3);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recycler.Context, () =>
					{
						groups.ReplaceRange(0, 1, repeated, repeated);
						repeated.Add("x");
						Assert.Empty(observer.Events);
					});
					recycler.SetLayoutManager(manager);
					Layout(recycler);
					Assert.True(manager.Invoked);
					await DispatchBarrier(view);

					Assert.Equal(new[]
					{
						"reset|a,a,b",
						"insert:1:1|a,x,a,b",
						"insert:3:1|a,x,a,x,b",
					}, observer.Events);
					Assert.Same(first, source.GetGroupItemsViewSource(0));
					Assert.NotSame(first, source.GetGroupItemsViewSource(1));
					Assert.False(observer.NotifiedDuringLayout);
					Layout(recycler);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NewGroupKeepsChildChangesMadeBeforeRootReplacementDelivery(bool background)
		{
			var group = new ObservableCollection<string> { "a" };
			var tail = new ObservableCollection<string> { "b" };
			var replacement = new ObservableCollection<string> { "p" };
			var groups = new RangeObservableCollection<ObservableCollection<string>>(group, tail);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = adapter.ItemsSource;
				using var observer = new RecordingObserver(recycler, source, 2);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					void ReplaceAndAppend()
					{
						groups[0] = replacement;
						replacement.Add("x");
					}

					if (background)
					{
						Task.Run(ReplaceAndAppend).GetAwaiter().GetResult();
					}
					else
					{
						var manager = new ReentrantLayoutManager(recycler.Context, ReplaceAndAppend);
						recycler.SetLayoutManager(manager);
						Layout(recycler);
						Assert.True(manager.Invoked);
					}
					Assert.Empty(observer.Events);
					await DispatchBarrier(view);

					Assert.Equal(new[] { "change:0:1|p,b", "insert:1:1|p,x,b" }, observer.Events);
					Assert.False(observer.NotifiedDuringLayout);
					Layout(recycler);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public async Task DisposingAdapterDropsPendingLayoutChanges()
		{
			var items = new ObservableCollection<string> { "a", "b", "c" };
			var view = CreateCollectionView(items);
			await WithRecyclerView(view, async (handler, adapter) =>
			{
				var recyclerView = handler.PlatformView;
				var source = adapter.ItemsSource;
				using var observer = new RecordingObserver(recyclerView, source, 1);
				adapter.RegisterAdapterDataObserver(observer);
				var disconnected = false;
				try
				{
					var manager = new ReentrantLayoutManager(recyclerView.Context, () =>
					{
						Assert.True(recyclerView.IsComputingLayout);
						items.Move(0, 2);
						AssertItems(source, "a", "b", "c");
						Assert.Empty(observer.Events);
					});
					recyclerView.SetLayoutManager(manager);
					Layout(recyclerView);
					Assert.True(manager.Invoked);

					// Dispose before allowing the posted collection work to run.
					((IElementHandler)handler).DisconnectHandler();
					disconnected = true;
					items.Add("after disposal");
					var drained = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(view.Dispatcher.Dispatch(() => drained.TrySetResult(true)));
					await drained.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Empty(observer.Events);
					AssertItems(source, "a", "b", "c");
				}
				finally
				{
					if (!disconnected)
						adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public Task DisposingAdapterReleasesUncommittedGroupSubscriptions()
		{
			var initial = new ObservableCollection<string> { "a" };
			var added = new SubscriptionTrackingGroup { "b" };
			var groups = new ObservableCollection<ObservableCollection<string>> { initial };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, (handler, adapter) =>
			{
				Task.Run(() => groups.Add(added)).GetAwaiter().GetResult();
				Assert.Equal(1, adapter.ItemCount);
				Assert.Equal(1, added.SubscriberCount);

				((IElementHandler)handler).DisconnectHandler();
				Assert.Equal(0, added.SubscriberCount);
				return Task.CompletedTask;
			});
		}

		[Fact]
		public Task QueuedRootResetsDoNotSubscribeAgainToSurvivingGroups()
		{
			var existing = new SubscriptionTrackingGroup { "a" };
			var added = new SubscriptionTrackingGroup { "b" };
			var groups = new RangeObservableCollection<ObservableCollection<string>>(existing, existing, new());
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				Task.Run(() =>
				{
					groups.Add(added);
					groups.RemoveWithoutIndex(1);
					Assert.Equal(2, existing.SubscriberCount);
					Assert.Equal(1, added.SubscriberCount);
					groups.InsertWithoutIndex(1, existing);
					groups.RemoveWithoutIndex(2);
					Assert.Equal(3, existing.SubscriberCount);
					Assert.Equal(1, added.SubscriberCount);
					existing.Add("y");
					added.Add("x");
				}).GetAwaiter().GetResult();

				await DispatchBarrier(view);
				Assert.Equal(2, existing.SubscriberCount);
				Assert.Equal(1, added.SubscriberCount);
				Assert.NotSame(adapter.ItemsSource.GetGroupItemsViewSource(0), adapter.ItemsSource.GetGroupItemsViewSource(1));
				AssertItems(adapter.ItemsSource, "a", "y", "a", "y", "b", "x");
			});
		}

		[Fact]
		public Task QueuedRootReplacementPreparesOnlyNewGroupOccurrences()
		{
			var repeated = new SubscriptionTrackingGroup { "a" };
			var other = new SubscriptionTrackingGroup { "b" };
			var groups = new RangeObservableCollection<ObservableCollection<string>>(repeated, other, repeated);
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;

			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = handler.PlatformView;
				var source = adapter.ItemsSource;
				var first = source.GetGroupItemsViewSource(0);
				var outside = source.GetGroupItemsViewSource(2);
				using var observer = new RecordingObserver(recycler, source, 5);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					var manager = new ReentrantLayoutManager(recycler.Context, () =>
					{
						Assert.True(recycler.IsComputingLayout);
						groups.ReplaceRange(0, 2, other, repeated);
						Assert.Equal(2, repeated.SubscriberCount);
						Assert.Equal(1, other.SubscriberCount);

						groups.ReplaceRange(0, 2, repeated, repeated);
						Assert.Equal(3, repeated.SubscriberCount);
						repeated.Add("x");
						Assert.Empty(observer.Events);
					});
					recycler.SetLayoutManager(manager);
					Layout(recycler);
					Assert.True(manager.Invoked);
					await DispatchBarrier(view);

					Assert.Equal(new[]
					{
						"change:0:2|b,a,a",
						"change:0:2|a,a,a",
						"insert:1:1|a,x,a,a",
						"insert:4:1|a,x,a,a,x",
						"insert:3:1|a,x,a,x,a,x",
					}, observer.Events);
					Assert.Same(first, source.GetGroupItemsViewSource(0));
					Assert.Same(outside, source.GetGroupItemsViewSource(2));
					Assert.Equal(0, other.SubscriberCount);
					Assert.False(observer.NotifiedDuringLayout);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RejectedDispatchReleasesPreparedGroupSubscriptions(bool throws)
		{
			var groups = new ObservableCollection<ObservableCollection<string>>();
			var added = new SubscriptionTrackingGroup { "b" };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			var scheduler = new CollectionChangeTestDispatcher(
				_ => throws ? throw new InvalidOperationException("Scheduling failed.") : false);
			using var dispatcher = new ItemsViewCollectionChangedDispatcher(scheduler);
			using var source = new ObservableGroupedSource(view, null, dispatcher);

			Assert.Throws<InvalidOperationException>(() => groups.Add(added));
			Assert.Equal(0, added.SubscriberCount);
			groups.Remove(added);
			groups.Add(added);
			Assert.Equal(0, added.SubscriberCount);
			scheduler.IsDispatchRequired = false;
			groups.Remove(added);
			Assert.Equal(0, source.Count);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void AbandonedDispatchReleasesQueuedGroupSubscriptions(bool failWhileDraining)
		{
			var groups = new ObservableCollection<ObservableCollection<string>>();
			var added = new SubscriptionTrackingGroup { "b" };
			var view = CreateCollectionView(groups);
			view.IsGrouped = true;
			Action drain = null;
			using var dispatcher = new ItemsViewCollectionChangedDispatcher(new CollectionChangeTestDispatcher(action =>
			{
				drain = action;
				return true;
			}));
			using var source = new ObservableGroupedSource(view, null, dispatcher);

			if (failWhileDraining)
				Assert.True(dispatcher.Dispatch(() => throw new InvalidOperationException("Delivery failed.")));
			groups.Add(added);
			Assert.Equal(1, added.SubscriberCount);

			if (failWhileDraining)
				Assert.Throws<InvalidOperationException>(drain);
			else
				dispatcher.Dispose();

			Assert.Equal(0, added.SubscriberCount);
			Assert.Equal(0, source.Count);
		}

		sealed class CollectionChangeTestDispatcher(Func<Action, bool> schedule) : Dispatching.IDispatcher
		{
			public bool IsDispatchRequired { get; set; } = true;
			public bool Dispatch(Action action) => schedule(action);
			public bool DispatchDelayed(TimeSpan delay, Action action) => throw new NotSupportedException();
			public Dispatching.IDispatcherTimer CreateTimer() => throw new NotSupportedException();
		}

		sealed class SubscriptionTrackingGroup : ObservableCollection<string>, INotifyCollectionChanged
		{
			public int SubscriberCount { get; private set; }

			event NotifyCollectionChangedEventHandler INotifyCollectionChanged.CollectionChanged
			{
				add
				{
					CollectionChanged += value;
					SubscriberCount++;
				}
				remove
				{
					CollectionChanged -= value;
					SubscriberCount--;
				}
			}
		}

		static CollectionView CreateCollectionView(System.Collections.IEnumerable items) => new CollectionView
		{
			ItemsSource = items,
			ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 })
		};

		[Theory]
		[InlineData(false, false, false, false, false)]
		[InlineData(true, false, false, false, false)]
		[InlineData(false, true, false, false, false)]
		[InlineData(false, false, true, false, false)]
		[InlineData(false, false, true, true, false)]
		[InlineData(false, false, true, false, true)]
		public Task QueuedScrollPreservesCollectionViewOverrideOffset(bool useRequestHook, bool directPlatform,
			bool concrete, bool synchronousAppend, bool replayOverride)
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var otherGroup = new ObservableCollection<string> { "separate group" };
			var grouped = concrete && !replayOverride;
			var view = CreateCollectionView(grouped ? new[] { items, otherGroup } : items);
			view.IsGrouped = grouped;
			view.ItemsUpdatingScrollMode = replayOverride ? ItemsUpdatingScrollMode.KeepScrollOffset : ItemsUpdatingScrollMode.KeepItemsInView;
			view.AnchorMode = ScrollAnchorMode.None;
			return WithRecyclerView(view, async (handler, adapter) =>
			{
				var recycler = Assert.IsType<OffsetCollectionRecyclerView>(handler.PlatformView);
				recycler.OffsetInRequestHook = useRequestHook;
				recycler.OffsetAfterNativeScroll = concrete && !synchronousAppend && !replayOverride;
				var manager = Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager());
				Layout(recycler);

				if (replayOverride)
				{
					Task.Run(() => items[99] = "replacement").GetAwaiter().GetResult();
					items.Insert(0, "prefix");
					Assert.Equal(100, adapter.ItemCount);
					var args = new ScrollToRequestEventArgs(60, -1, ScrollToPosition.Start, false);
					recycler.TrackedScrollRequest = args;
					var switchName = OffsetCollectionRecyclerView.ReplayConcretePlatformScrollSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, true);
						recycler.ScrollTo(args);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
				}
				else if (concrete)
				{
					Task.Run(() => otherGroup[0] = "replacement").GetAwaiter().GetResult();
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronousAppend);
						items.Add("tail");
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
					Assert.Equal(synchronousAppend ? 102 : 101, adapter.ItemCount);
					var args = new ScrollToRequestEventArgs(60, -1, ScrollToPosition.Start, false);
					recycler.TrackedScrollRequest = args;
					recycler.ScrollTo(args);
				}
				else if (directPlatform)
				{
					Task.Run(() => items[99] = "replacement").GetAwaiter().GetResult();
					items.Insert(0, "prefix");
					((IMauiRecyclerView<ReorderableItemsView>)recycler).ScrollTo(
						new ScrollToRequestEventArgs(60, -1, ScrollToPosition.Start, false));
				}
				else
				{
					Task.Run(() => items[99] = "replacement").GetAwaiter().GetResult();
					items.Add("tail");
					view.ScrollTo(60, position: ScrollToPosition.Start, animate: false);
				}
				Assert.Equal(synchronousAppend || replayOverride ? 1 : 0, recycler.CustomScrolls);

				await DispatchBarrier(view);
				Layout(recycler);
				Assert.Equal(replayOverride ? 2 : 1, recycler.CustomScrolls);
				Assert.Equal(24, manager.FindViewByPosition(60)?.Top);
				if (concrete)
					Assert.Equal(replayOverride ? 2 : 1, recycler.TrackedPlatformScrolls);
			}, useOffsetHandler: true);
		}

		[Fact]
		public Task OnScrollToAppliedOnlyReportsExplicitCollectionViewScrolls()
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;

			return WithRecyclerView(view, async (handler, _) =>
			{
				var recycler = Assert.IsType<OffsetCollectionRecyclerView>(handler.PlatformView);
				recycler.OffsetAfterNativeScroll = true;
				var manager = new ReentrantLayoutManager(recycler.Context, () => { });
				recycler.SetLayoutManager(manager);
				Layout(recycler);
				var jumpsBeforeInsert = manager.JumpCount;

				items.Insert(0, "prefix");
				await DispatchBarrier(view);
				Layout(recycler);
				Assert.True(manager.JumpCount > jumpsBeforeInsert);
				Assert.Empty(recycler.AppliedScrolls);

				view.ScrollTo(60, position: ScrollToPosition.Start, animate: false);
				await DispatchBarrier(view);
				Layout(recycler);
				Assert.Equal((60, 60), Assert.Single(recycler.AppliedScrolls));
				Assert.Equal(24, manager.FindViewByPosition(60)?.Top);
			}, useOffsetHandler: true);
		}

		[Fact]
		public Task OnScrollToAppliedSkipsDeferredAutomaticAnimatedScroll()
		{
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var view = CreateCollectionView(items);
			view.AnchorMode = ScrollAnchorMode.None;
			view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView;
			return WithRecyclerView(view, (handler, _) =>
			{
				var recycler = Assert.IsType<OffsetCollectionRecyclerView>(handler.PlatformView);
				var manager = new ReentrantLayoutManager(recycler.Context, () => { });
				recycler.SetLayoutManager(manager);
				Layout(recycler);

				view.ScrollTo(20, position: ScrollToPosition.Start, animate: false);
				recycler.AppliedScrolls.Clear();
				items.Add("tail");
				Assert.Equal(RecyclerView.NoPosition, manager.LastSmoothScrollTarget);
				Assert.Empty(recycler.AppliedScrolls);
				Layout(recycler);
				Assert.Equal(100, manager.LastSmoothScrollTarget);
				Assert.Empty(recycler.AppliedScrolls);

				view.ScrollTo(20, position: ScrollToPosition.Start, animate: false);
				recycler.AppliedScrolls.Clear();
				view.ScrollTo(80, position: ScrollToPosition.Start, animate: true);
				Assert.Empty(recycler.AppliedScrolls);
				Layout(recycler);
				Assert.Equal(80, manager.LastSmoothScrollTarget);
				Assert.Equal((80, 80), Assert.Single(recycler.AppliedScrolls));
				return Task.CompletedTask;
			}, useOffsetHandler: true);
		}

		sealed class OffsetCollectionHandler : CollectionViewHandler
		{
			protected override RecyclerView CreatePlatformView() => new OffsetCollectionRecyclerView(Context, GetItemsLayout, CreateAdapter);
		}

		sealed class OffsetCollectionRecyclerView(Context context, Func<IItemsLayout> getLayout,
			Func<ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>> getAdapter)
			: MauiRecyclerView<ReorderableItemsView, ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>,
				IGroupableItemsViewSource>(context, getLayout, getAdapter)
		{
			public int CustomScrolls { get; private set; }
			public bool OffsetInRequestHook { get; set; }
			public bool OffsetAfterNativeScroll { get; set; }
			public ScrollToRequestEventArgs TrackedScrollRequest { get; set; }
			public int TrackedPlatformScrolls { get; private set; }
			public List<(int Index, int Position)> AppliedScrolls { get; } = new();

			public override void ScrollTo(ScrollToRequestEventArgs args)
			{
				if (ReferenceEquals(args, TrackedScrollRequest))
					TrackedPlatformScrolls++;
				base.ScrollTo(args);
				if (!OffsetInRequestHook && !OffsetAfterNativeScroll)
					ApplyOffset(args);
			}

			protected override void OnScrollToApplied(ScrollToRequestEventArgs args, int position)
			{
				AppliedScrolls.Add((args.Index, position));
				if (OffsetAfterNativeScroll)
					ApplyOffset(args, position);
			}

			protected override void ScrollToRequested(object sender, ScrollToRequestEventArgs args)
			{
				base.ScrollToRequested(sender, args);
				if (OffsetInRequestHook)
					ApplyOffset(args);
			}

			void ApplyOffset(ScrollToRequestEventArgs args, int? position = null)
			{
				if (args.Index == 60 && GetLayoutManager() is LinearLayoutManager manager)
				{
					CustomScrolls++;
					manager.ScrollToPositionWithOffset(position ?? DetermineTargetPosition(args), 24);
				}
			}
		}

		async Task WithRecyclerView(CollectionView view,
			Func<CollectionViewHandler, ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>, Task> run,
			bool useOffsetHandler = false, bool liveEnumerable = false)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useOffsetHandler)
					handlers.AddHandler<CollectionView, OffsetCollectionHandler>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));

			await InvokeOnMainThreadAsync(async () =>
			{
				CollectionViewHandler handler;
				const string switchName = ItemsSourceFactory.LiveEnumerableSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				try
				{
					if (liveEnumerable)
						AppContext.SetSwitch(switchName, true);
					handler = useOffsetHandler ? CreateHandler<OffsetCollectionHandler>(view) : CreateHandler<CollectionViewHandler>(view);
				}
				finally
				{
					if (liveEnumerable)
						AppContext.SetSwitch(switchName, originalValue);
				}
				var recyclerView = handler.PlatformView;
				try
				{
					var adapter = Assert.IsType<ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>>(
						handler.PlatformView.GetAdapter());
					await run(handler, adapter);
				}
				finally
				{
					// Detach our test-owned manager before disposing its Java peer.
					if (recyclerView.GetLayoutManager() is ReentrantLayoutManager manager)
					{
						recyclerView.SetLayoutManager(null);
						manager.Dispose();
					}
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		static void Layout(RecyclerView recyclerView)
		{
			recyclerView.RequestLayout();
			recyclerView.Measure(
				AView.MeasureSpec.MakeMeasureSpec(400, global::Android.Views.MeasureSpecMode.Exactly),
				AView.MeasureSpec.MakeMeasureSpec(600, global::Android.Views.MeasureSpecMode.Exactly));
			recyclerView.Layout(0, 0, 400, 600);
		}

		static string[] Items(IItemsViewSource source)
		{
			var items = new List<string>();
			for (var i = 0; i < source.Count; i++)
			{
				if (source.IsHeader(i) || source.IsFooter(i))
					continue;
				if (source is IGroupableItemsViewSource grouped &&
					(grouped.IsGroupHeader(i) || grouped.IsGroupFooter(i)))
					continue;
				items.Add((string)source.GetItem(i));
			}
			return items.ToArray();
		}

		static void AssertItems(IItemsViewSource source, params string[] expected) =>
			Assert.Equal(expected, Items(source));

		// Intentionally exposes only IEnumerable/INCC, not IList or ICollection.
		sealed class ObservableEnumerable : IEnumerable<string>, INotifyCollectionChanged
		{
			readonly ObservableCollection<string> _items;

			public ObservableEnumerable(params string[] items)
			{
				_items = new ObservableCollection<string>(items);
				_items.CollectionChanged += (_, args) => CollectionChanged?.Invoke(this, args);
			}

			public event NotifyCollectionChangedEventHandler CollectionChanged;
			public void Move(int from, int to) => _items.Move(from, to);
			public void Add(string item) => _items.Add(item);
			public void Clear() => _items.Clear();
			public IEnumerator<string> GetEnumerator() => _items.GetEnumerator();
			IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
		}

		sealed class IndexlessAddEnumerable(IEnumerable<string> items) : IEnumerable<string>, INotifyCollectionChanged
		{
			readonly List<string> _items = new(items);

			public event NotifyCollectionChangedEventHandler CollectionChanged;

			public void Insert(int index, string item)
			{
				_items.Insert(index, item);
				CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item));
			}

			public void Replace(int index, string item)
			{
				var previous = _items[index];
				_items[index] = item;
				CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, item, previous));
			}

			public IEnumerator<string> GetEnumerator() => _items.GetEnumerator();
			IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
		}

		// Publish one INCC event per range operation; mutations through Items bypass
		// ObservableCollection's per-item events so the production bulk paths are exercised.
		sealed class ReorderResetCollection(bool resetOnRemove) : ObservableCollection<string>
		{
			internal bool ResetOnStructuralChange { get; set; }

			protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
			{
				base.OnCollectionChanged(ResetOnStructuralChange &&
					e.Action == (resetOnRemove ? NotifyCollectionChangedAction.Remove : NotifyCollectionChangedAction.Add)
					? new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)
					: e);
			}
		}

		sealed class RangeObservableCollection<T> : ObservableCollection<T>
		{
			public RangeObservableCollection(params T[] items) : base(items)
			{
			}

			public void AddWithoutIndex(T item)
				=> InsertWithoutIndex(Count, item);

			public void SetSilently(int index, T item) => Items[index] = item;

			public void AddSilently(T item) => Items.Add(item);

			public void RaiseReset() => OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));

			public void AppendRangeWithoutIndex(T[] items, T[] reportedItems)
			{
				CheckReentrancy();
				foreach (var item in items)
					Items.Add(item);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, reportedItems));
			}

			public void InsertWithoutIndex(int index, T item)
			{
				CheckReentrancy();
				Items.Insert(index, item);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item));
			}

			public void RemoveWithoutIndex(int index)
			{
				CheckReentrancy();
				var item = Items[index];
				Items.RemoveAt(index);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, item));
			}

			public void RemoveWithReset(int index)
			{
				CheckReentrancy();
				Items.RemoveAt(index);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
			}

			public void InsertWithReset(int index, T item)
			{
				CheckReentrancy();
				Items.Insert(index, item);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
			}

			public void ReplaceWithoutIndex(int index, params T[] replacements)
			{
				CheckReentrancy();
				var old = new[] { Items[index] };
				Items.RemoveAt(index);
				for (int n = 0; n < replacements.Length; n++)
					Items.Insert(index + n, replacements[n]);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, replacements, old));
			}

			public void RemoveRangeWithoutIndex(int index, int count)
			{
				CheckReentrancy();
				var removed = new T[count];
				for (int n = 0; n < count; n++)
				{
					removed[n] = Items[index];
					Items.RemoveAt(index);
				}
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed));
			}

			public void InsertRange(int index, params T[] items)
			{
				CheckReentrancy();
				for (var i = 0; i < items.Length; i++)
					Items.Insert(index + i, items[i]);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(
					NotifyCollectionChangedAction.Add, items, index));
			}

			public void RemoveRange(int index, int count)
			{
				CheckReentrancy();
				var removed = this.Skip(index).Take(count).ToArray();
				for (var i = 0; i < count; i++)
					Items.RemoveAt(index);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(
					NotifyCollectionChangedAction.Remove, removed, index));
			}

			public void ReplaceRange(int index, int oldCount, params T[] items)
			{
				CheckReentrancy();
				var removed = this.Skip(index).Take(oldCount).ToArray();
				for (var i = 0; i < oldCount; i++)
					Items.RemoveAt(index);
				for (var i = 0; i < items.Length; i++)
					Items.Insert(index + i, items[i]);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(
					NotifyCollectionChangedAction.Replace, items, removed, index));
			}

			public void MoveRange(int from, int to, int count)
			{
				CheckReentrancy();
				var moved = this.Skip(from).Take(count).ToArray();
				for (var i = 0; i < count; i++)
					Items.RemoveAt(from);
				for (var i = 0; i < count; i++)
					Items.Insert(to + i, moved[i]);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(
					NotifyCollectionChangedAction.Move, moved, to, from));
			}

			public void MoveWithoutOldIndex(int from, int to)
			{
				CheckReentrancy();
				var moved = Items[from];
				Items.RemoveAt(from);
				Items.Insert(to, moved);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, moved, to, -1));
			}

			public void MoveRangeWithoutOldIndex(int from, int to, params T[] reportedItems)
			{
				CheckReentrancy();
				var moved = this.Skip(from).Take(reportedItems.Length).ToArray();
				for (var i = 0; i < moved.Length; i++)
					Items.RemoveAt(from);
				for (var i = 0; i < moved.Length; i++)
					Items.Insert(to + i, moved[i]);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, reportedItems, to, -1));
			}
		}

		sealed class ReentrantLayoutManager : LinearLayoutManager
		{
			Action _duringLayout;
			public bool Invoked { get; private set; }
			public int LastSmoothScrollTarget { get; private set; } = RecyclerView.NoPosition;
			public int JumpCount { get; private set; }

			public ReentrantLayoutManager(Context context, Action duringLayout) : base(context)
			{
				_duringLayout = duringLayout;
			}

			public void OnNextLayout(Action action) => _duringLayout = action;

			public override void StartSmoothScroll(RecyclerView.SmoothScroller smoothScroller)
			{
				LastSmoothScrollTarget = smoothScroller.TargetPosition;
				base.StartSmoothScroll(smoothScroller);
			}

			public override void ScrollToPositionWithOffset(int position, int offset)
			{
				JumpCount++;
				base.ScrollToPositionWithOffset(position, offset);
			}

			public override void OnLayoutChildren(RecyclerView.Recycler recycler, RecyclerView.State state)
			{
				var action = _duringLayout;
				_duringLayout = null;
				if (action != null)
				{
					Invoked = true;
					action();
				}
				base.OnLayoutChildren(recycler, state);
			}
		}

		sealed class QueuedDispatcher : IDispatcher
		{
			Action _pending;
			public bool IsDispatchRequired { get; set; }

			public bool Dispatch(Action action)
			{
				Assert.Null(_pending);
				_pending = action;
				return true;
			}

			public void RunPending()
			{
				var action = _pending;
				_pending = null;
				action();
			}

			public void RunAllPending()
			{
				while (_pending is not null)
					RunPending();
			}

			public bool DispatchDelayed(TimeSpan delay, Action action) => throw new NotSupportedException();
			public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
		}

		sealed class RootChangeNotifier : ICollectionChangedNotifier
		{
			public Action OnChange { get; set; }
			public void NotifyItemChanged(IItemsViewSource source, int startIndex) => OnChange();
			public void NotifyItemRangeChanged(IItemsViewSource source, int start, int count) => OnChange();
			public void NotifyDataSetChanged(bool itemsInserted) => throw new NotSupportedException();
			public void NotifyItemInserted(IItemsViewSource source, int startIndex) => throw new NotSupportedException();
			public void NotifyItemMoved(IItemsViewSource source, int fromPosition, int toPosition) => throw new NotSupportedException();
			public void NotifyItemRangeInserted(IItemsViewSource source, int startIndex, int count) => throw new NotSupportedException();
			public void NotifyItemRangeRemoved(IItemsViewSource source, int start, int count) => throw new NotSupportedException();
			public void NotifyItemRemoved(IItemsViewSource source, int startIndex) => throw new NotSupportedException();
		}

		sealed class CountedReplacementItems : List<object>, IList
		{
			public int CountReads { get; private set; }

			int ICollection.Count
			{
				get
				{
					CountReads++;
					return Count;
				}
			}
		}

		sealed class RecordingObserver : RecyclerView.AdapterDataObserver
		{
			readonly RecyclerView _recyclerView;
			readonly IItemsViewSource _source;
			readonly int _expectedCount;
			readonly bool _recordItems;
			Action<RecordingObserver> _onFirstInsert;
			Action<RecordingObserver> _onFirstReset;
			Action<RecordingObserver> _onFirstChange;
			readonly Action<RecordingObserver> _onInsert;
			public List<string> Events { get; } = new();
			public TaskCompletionSource<bool> Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
			public bool NotifiedDuringLayout { get; private set; }

			public RecordingObserver(RecyclerView recyclerView, IItemsViewSource source, int expectedCount, bool recordItems = true,
				Action<RecordingObserver> onFirstInsert = null, Action<RecordingObserver> onFirstReset = null,
				Action<RecordingObserver> onInsert = null, Action<RecordingObserver> onFirstChange = null)
			{
				_recyclerView = recyclerView;
				_source = source;
				_expectedCount = expectedCount;
				_recordItems = recordItems;
				_onFirstInsert = onFirstInsert;
				_onFirstReset = onFirstReset;
				_onInsert = onInsert;
				_onFirstChange = onFirstChange;
			}

			void Record(string change)
			{
				NotifiedDuringLayout |= _recyclerView.IsComputingLayout;
				Events.Add(change + "|" + (_recordItems ? string.Join(",", Items(_source)) : $"count={_source.Count}"));
				if (Events.Count == _expectedCount)
					Completed.TrySetResult(true);
			}

			public override void OnChanged()
			{
				Record("reset");
				var callback = _onFirstReset;
				_onFirstReset = null;
				callback?.Invoke(this);
			}
			public override void OnItemRangeInserted(int positionStart, int itemCount)
			{
				Record($"insert:{positionStart}:{itemCount}");
				var callback = _onFirstInsert;
				_onFirstInsert = null;
				callback?.Invoke(this);
				_onInsert?.Invoke(this);
			}
			public override void OnItemRangeRemoved(int positionStart, int itemCount) => Record($"remove:{positionStart}:{itemCount}");
			public override void OnItemRangeChanged(int positionStart, int itemCount)
			{
				Record($"change:{positionStart}:{itemCount}");
				var callback = _onFirstChange;
				_onFirstChange = null;
				callback?.Invoke(this);
			}
			public override void OnItemRangeChanged(int positionStart, int itemCount, Java.Lang.Object payload) => OnItemRangeChanged(positionStart, itemCount);
			public override void OnItemRangeMoved(int fromPosition, int toPosition, int itemCount) => Record($"move:{fromPosition}:{toPosition}:{itemCount}");
		}
	}
}
