using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class MarshalingObservableCollectionTests : IDisposable
	{
		MarshalingTestDispatcherProvider _dispatcherProvider;

		public MarshalingObservableCollectionTests()
		{
			_dispatcherProvider = new MarshalingTestDispatcherProvider();
			DispatcherProvider.SetCurrent(_dispatcherProvider);
		}

		public void Dispose()
		{
			DispatcherProvider.SetCurrent(null);
			_dispatcherProvider.StopAllDispatchers();
			_dispatcherProvider = null;
		}

		[Fact]
		public void AbandonedWrapperUnsubscribesFromLiveEnumerable()
		{
			var source = new SubscriptionCountingEnumerable();
			var (wrapper, snapshotItem) = CreateAbandonedWrapper(source);

			GC.Collect();
			GC.WaitForPendingFinalizers();

			Assert.False(wrapper.IsAlive);
			Assert.False(snapshotItem.IsAlive);
			Assert.Equal(0, source.SubscriberCount);
			GC.KeepAlive(source);
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task UndisposedCollectionDoesNotLeaveProxyOnSource()
		{
			// Long-lived source, e.g. a view model collection shown by a CollectionView that was removed from the tree
			// without disconnecting its handler, so the MarshalingObservableCollection is never disposed.
			var source = new ObservableCollection<int> { 1 };
			var references = CreateUndisposedCollections(source, 10);

			await TestHelpers.Collect();
			foreach (var reference in references)
			{
				Assert.False(await reference.WaitForCollect(), "MarshalingObservableCollection should not be alive!");
			}
			await TestHelpers.Collect();

			var handlers = (Delegate)typeof(ObservableCollection<int>)
				.GetField(nameof(ObservableCollection<int>.CollectionChanged), BindingFlags.Instance | BindingFlags.NonPublic)
				.GetValue(source);
			Assert.Null(handlers);
			GC.KeepAlive(source);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (WeakReference Wrapper, WeakReference SnapshotItem) CreateAbandonedWrapper(SubscriptionCountingEnumerable source)
		{
			var wrapper = new MarshalingObservableCollection.OwnedSnapshot(source, dispatcher: null);
			Assert.Equal(1, source.SubscriberCount);
			var item = new object();
			wrapper.Add(item);
			return (new WeakReference(wrapper), new WeakReference(item, trackResurrection: true));
		}

		sealed class SubscriptionCountingEnumerable : IEnumerable, INotifyCollectionChanged
		{
			NotifyCollectionChangedEventHandler _collectionChanged;
			public int SubscriberCount => _collectionChanged?.GetInvocationList().Length ?? 0;

			public event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => _collectionChanged += value;
				remove => _collectionChanged -= value;
			}

			public IEnumerator GetEnumerator() => Array.Empty<object>().GetEnumerator();
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static List<WeakReference> CreateUndisposedCollections(ObservableCollection<int> source, int count)
		{
			var references = new List<WeakReference>();
			for (int i = 0; i < count; i++)
			{
				references.Add(new(new MarshalingObservableCollection(source)));
			}
			return references;
		}

		[Fact("Added items don't show up until they've been processed on the UI thread")]
		public Task AddOffUIThread() => DispatcherTest.Run(async () =>
		{
			var _dispatcher = Dispatcher.GetForCurrentThread();

			int insertCount = 0;
			var countFromThreadPool = -1;

			var source = new ObservableCollection<int>();
			var moc = new MarshalingObservableCollection(source);

			moc.CollectionChanged += (sender, args) =>
			{
				if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add)
				{
					insertCount += 1;
				}
			};

			// Add an item from a threadpool thread
			await Task.Run(() =>
			{
				source.Add(1);
				countFromThreadPool = moc.Count;
			});

			// Check the result on the main thread
			var onMainThreadCount = await _dispatcher.DispatchAsync<int>(() =>
			{
				return moc.Count;
			});

			Assert.True(countFromThreadPool == 0, "Count should be zero because the update on the UI thread hasn't run yet");
			Assert.True(onMainThreadCount == 1, "Count should be 1 because the UI thread has updated");
			Assert.True(insertCount == 1, "The CollectionChanged event should have fired with an Add exactly 1 time");
		});

		[Fact("Initial item count should match wrapped collection.")]
		public Task InitialItemCountsMatch() => DispatcherTest.Run(async () =>
		{
			var _dispatcher = Dispatcher.GetForCurrentThread();

			var source = new ObservableCollection<int> { 1, 2 };

			var moc = new MarshalingObservableCollection(source);

			Assert.Equal(source.Count, moc.Count);
		});

		[Fact("Clears don't show up until they've been processed on the UI thread")]
		public Task ClearOnUIThread() => DispatcherTest.Run(async () =>
		{
			var _dispatcher = Dispatcher.GetForCurrentThread();

			var countFromThreadPool = -1;

			var source = new ObservableCollection<int>
			{
				1,
				2
			};

			var moc = new MarshalingObservableCollection(source);

			// Call Clear from a threadpool thread
			await Task.Run(() =>
			{
				source.Clear();
				countFromThreadPool = moc.Count;
			});

			// Check the result on the main thread
			var onMainThreadCount = await _dispatcher.DispatchAsync<int>(() => moc.Count);

			Assert.True(countFromThreadPool == 2, "Count should be pre-clear");
			Assert.True(onMainThreadCount == 0, "Count should be zero because the Clear has been processed");
		});

		[Fact("A Reset should reflect the state at the time of the Reset")]
		public Task ClearAndAddOffUIThread() => DispatcherTest.Run(async () =>
		{
			var _dispatcher = Dispatcher.GetForCurrentThread();

			var countFromThreadPool = -1;

			var source = new ObservableCollection<int>
			{
				1,
				2
			};

			var moc = new MarshalingObservableCollection(source);

			// Call Clear from a threadpool thread
			await Task.Run(() =>
			{
				source.Clear();
				source.Add(4);
				countFromThreadPool = moc.Count;
			});

			// Check the result on the main thread
			var onMainThreadCount = await _dispatcher.DispatchAsync<int>(() => moc.Count);

			Assert.True(countFromThreadPool == 2, "Count should be pre-clear");
			Assert.True(onMainThreadCount == 1, "Should have processed a Clear and an Add");
		});

		[Fact("Removed items are still there until they're removed on the UI thread")]
		public Task RemoveOffUIThread() => DispatcherTest.Run(async () =>
		{
			var _dispatcher = Dispatcher.GetForCurrentThread();

			var countFromThreadPool = -1;

			var source = new ObservableCollection<int> { 1, 2 };

			var moc = new MarshalingObservableCollection(source);

			// Call Clear from a threadpool thread
			await Task.Run(() =>
			{
				source.Remove(1);
				countFromThreadPool = moc.Count;
			});

			// Check the result on the main thread
			var onMainThreadCount = await _dispatcher.DispatchAsync<int>(() => moc.Count);

			Assert.True(countFromThreadPool == 2, "Count should be pre-remove");
			Assert.True(onMainThreadCount == 1, "Remove has now processed");
		});

		[Fact("Until the UI thread processes a change, the indexer should remain consistent")]
		public Task IndexerConsistent() => DispatcherTest.Run(async () =>
		{
			var _dispatcher = Dispatcher.GetForCurrentThread();

			int itemFromThreadPool = -1;

			var source = new ObservableCollection<int> { 1, 2 };

			var moc = new MarshalingObservableCollection(source);

			// Call Remove from a threadpool thread
			await Task.Run(() =>
			{
				source.Remove(1);
				itemFromThreadPool = (int)moc[1];
			});

			Assert.True(itemFromThreadPool == 2, "Should have indexer value from before remove");
		});

		[Fact("Don't show replacements until the UI thread has processed them")]
		public Task ReplaceOffUIThread() => DispatcherTest.Run(async () =>
		{
			var _dispatcher = Dispatcher.GetForCurrentThread();

			int itemFromThreadPool = -1;

			var source = new ObservableCollection<int> { 1, 2 };

			var moc = new MarshalingObservableCollection(source);

			// Replace a value from a threadpool thread
			await Task.Run(() =>
			{
				source[0] = 42;
				itemFromThreadPool = (int)moc[0];
			});

			// Check the result on the main thread
			var onMainThreadValue = await _dispatcher.DispatchAsync(() => moc[0]);

			Assert.True(itemFromThreadPool == 1, "Should have value from before replace");
			Assert.True((int)onMainThreadValue == 42, "Should have value from after replace");
		});

		[Fact("Don't show moves until the UI thread has processed them")]
		public Task MoveOffUIThread() => DispatcherTest.Run(async () =>
		{
			var _dispatcher = Dispatcher.GetForCurrentThread();

			int itemFromThreadPool = -1;

			var source = new ObservableCollection<int> { 1, 2 };

			var moc = new MarshalingObservableCollection(source);

			// Replace a value from a threadpool thread
			await Task.Run(() =>
			{
				source.Move(1, 0);
				itemFromThreadPool = (int)moc[0];
			});

			// Check the result on the main thread
			var onMainThreadValue = await _dispatcher.DispatchAsync(() => moc[0]);

			Assert.True(itemFromThreadPool == 1, "Should have value from before move");
			Assert.True((int)onMainThreadValue == 2, "Should have value from after move");
		});



		[Theory]
		[InlineData(0, 3, 2)]
		[InlineData(3, 0, 2)]
		[InlineData(1, 1, 2)]
		public Task RangeMovePreservesOrder(int oldIndex, int newIndex, int count) => DispatcherTest.Run(async () =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new RangeCollection { 0, 1, 2, 3, 4, 5 };
			var collection = new MarshalingObservableCollection(source);
			int notifications = 0;
			collection.CollectionChanged += (_, args) =>
			{
				Assert.Equal(NotifyCollectionChangedAction.Move, args.Action);
				Assert.Equal(oldIndex, args.OldStartingIndex);
				Assert.Equal(newIndex, args.NewStartingIndex);
				Assert.Equal(count, args.OldItems.Count);
				notifications++;
			};

			await Task.Run(() => source.MoveRange(oldIndex, newIndex, count));
			await dispatcher.DispatchAsync(() =>
			{
				Assert.Equal(source.Count, collection.Count);
				for (int i = 0; i < source.Count; i++)
					Assert.Equal(source[i], collection[i]);
				Assert.Equal(1, notifications);
			});
		});

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Add)]
		[InlineData(NotifyCollectionChangedAction.Remove)]
		[InlineData(NotifyCollectionChangedAction.Replace)]
		[InlineData(NotifyCollectionChangedAction.Move)]
		public Task IndexlessChangesCaptureResetBeforeFollowingAdd(NotifyCollectionChangedAction action) => DispatcherTest.Run(async () =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new RangeCollection { 0, 1, 2 };
			var collection = new MarshalingObservableCollection(source);
			var notifications = new List<NotifyCollectionChangedAction>();
			collection.CollectionChanged += (_, args) => notifications.Add(args.Action);

			await Task.Run(() =>
			{
				source.ChangeWithoutIndex(action);
				source.Add(99);
			});

			await dispatcher.DispatchAsync(() =>
			{
				Assert.Equal(source.Count, collection.Count);
				for (int i = 0; i < source.Count; i++)
					Assert.Equal(source[i], collection[i]);
				Assert.Equal(new[] { NotifyCollectionChangedAction.Reset, NotifyCollectionChangedAction.Add }, notifications);
			});
		});

		[Fact]
		public Task IndexlessRemoveResetRetainsRemovalProvenance() => DispatcherTest.Run(async () =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new RangeCollection { 0, 1, 2 };
			var collection = new MarshalingObservableCollection.OwnedSnapshot(source, dispatcher);
			NotifyCollectionChangedEventArgs change = null;
			collection.CollectionChanged += (_, args) => change = args;

			await Task.Run(() => source.ChangeWithoutIndex(NotifyCollectionChangedAction.Remove));

			await dispatcher.DispatchAsync(() =>
			{
				var reset = Assert.IsType<MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs>(change);
				Assert.NotNull(reset.OriginalChange);
				Assert.Equal(NotifyCollectionChangedAction.Remove, reset.OriginalChange.Action);
				Assert.Equal(new[] { 0 }, reset.OriginalChange.OldItems.Cast<int>());
				Assert.Equal(new object[] { 1, 2 }, collection);
			});
		});

		[Theory]
		[InlineData(1, false)]
		[InlineData(2, false)]
		[InlineData(2, true)]
		public Task IndexlessReplacePreservesActionBeforeFollowingAdd(int count, bool unchangedLeadingItem) => DispatcherTest.Run(async () =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new RangeCollection { 0, 1, 2 };
			var collection = new MarshalingObservableCollection(source, dispatcher, recoverIndexlessReplace: true);
			var changed = Enumerable.Range(7, count).ToArray();
			if (unchangedLeadingItem)
				changed[0] = 1;
			var events = new List<NotifyCollectionChangedEventArgs>();
			var snapshots = new List<object[]>();
			collection.CollectionChanged += (_, args) =>
			{
				events.Add(args);
				snapshots.Add(collection.ToArray());
			};

			await Task.Run(() =>
			{
				source.ReplaceRange(1, count, count, indexless: true, replacement: changed);
				source.Add(99);
			});

			await dispatcher.DispatchAsync(() =>
			{
				Assert.Equal(2, events.Count);
				Assert.Equal(NotifyCollectionChangedAction.Replace, events[0].Action);
				Assert.Equal(1, events[0].NewStartingIndex);
				Assert.Equal(changed, events[0].NewItems.Cast<int>());
				var expected = new[] { 0 }.Concat(changed).Concat(new[] { 1, 2 }.Skip(count));
				Assert.Equal(expected, snapshots[0].Cast<int>());
				Assert.Equal(NotifyCollectionChangedAction.Add, events[1].Action);
				Assert.Equal(expected.Append(99), snapshots[1].Cast<int>());
			});
		});

		[Theory]
		[InlineData("aa", "aba", "a", "ab", 0)]
		[InlineData("aba", "aa", "ba", "a", 1)]
		[InlineData("aa", "aaa", "a", "aa", -1)]
		[InlineData("rdcd", "rdd", "c", "", 2)]
		[InlineData("rdd", "rd", "d", "", -1)]
		[InlineData("rdcd", "rdxcd", "", "x", 2)]
		[InlineData("rdd", "rddd", "", "d", -1)]
		public void IndexlessUnequalReplacementRequiresOneOffsetMatchingBothPayloads(
			string before, string after, string removed, string inserted, int expected)
		{
			var change = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace,
				inserted.ToCharArray(), removed.ToCharArray());

			Assert.Equal(expected, MarshalingObservableCollection.FindReplacementIndex(before.ToCharArray(), after.ToCharArray(), change));
		}

		[Theory]
		[InlineData(true, false, NotifyCollectionChangedAction.Add, 0)]
		[InlineData(false, false, NotifyCollectionChangedAction.Reset, -1)]
		[InlineData(true, true, NotifyCollectionChangedAction.Reset, -1)]
		public Task IndexlessAddUsesSnapshotAfterPendingIndexedAdd(bool preserve, bool ambiguous, NotifyCollectionChangedAction action, int index) => DispatcherTest.Run(async () =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new RangeCollection { 0, 1, 2 };
			var collection = new MarshalingObservableCollection(source, dispatcher, recoverIndexlessAdd: preserve);
			var events = new List<(NotifyCollectionChangedAction Action, int Index)>();
			collection.CollectionChanged += (_, args) => events.Add((args.Action, args.NewStartingIndex));
			var added = ambiguous ? new[] { 3 } : new[] { 3, 7 };

			await Task.Run(() =>
			{
				source.Insert(0, 3);
				source.InsertRange(0, added, indexless: true);
			});

			await dispatcher.DispatchAsync(() =>
			{
				Assert.Equal(new[] { (NotifyCollectionChangedAction.Add, 0), (action, index) }, events);
				Assert.Equal(added.Concat(new[] { 3, 0, 1, 2 }), collection.Cast<int>());
			});
		});

		[Fact]
		public Task AmbiguousIndexlessReplaceKeepsResetBeforeFollowingAdd() => DispatcherTest.Run(async () =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new RangeCollection { 0, 1, 1, 2 };
			var collection = new MarshalingObservableCollection(source, dispatcher, recoverIndexlessReplace: true);
			var events = new List<(NotifyCollectionChangedEventArgs Args, int[] Snapshot)>();
			collection.CollectionChanged += (_, args) => events.Add((args, collection.Cast<int>().ToArray()));

			await Task.Run(() =>
			{
				source.ReplaceRange(1, 1, 1, indexless: true, replacement: new[] { 1 });
				source.Add(99);
			});

			await dispatcher.DispatchAsync(() =>
			{
				Assert.Equal(new[] { NotifyCollectionChangedAction.Reset, NotifyCollectionChangedAction.Add }, events.Select(change => change.Args.Action));
				Assert.Equal(new[] { 0, 1, 1, 2 }, events[0].Snapshot);
				Assert.Equal(4, events[1].Args.NewStartingIndex);
				Assert.Equal(new[] { 0, 1, 1, 2, 99 }, events[1].Snapshot);
			});
		});

		[Fact]
		public Task BulkIndexlessAddChecksOverlappingCandidatesInLinearTime() => DispatcherTest.Run(async () =>
		{
			const int size = 1_000;
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new RangeCollection();
			source.InsertRange(0, Enumerable.Repeat(1, size * 2).Append(2).ToArray());
			var added = Enumerable.Repeat(1, size).Append(2).ToArray();
			var payload = new CountingPayload(added);
			var collection = new MarshalingObservableCollection(source, dispatcher, recoverIndexlessAdd: true, recoverIndexlessReplace: true);
			var events = new List<NotifyCollectionChangedEventArgs>();
			collection.CollectionChanged += (_, args) => events.Add(args);

			await Task.Run(() => source.InsertRange(0, added, indexless: true, payload: payload));

			await dispatcher.DispatchAsync(() =>
			{
				var change = Assert.Single(events);
				Assert.Equal(NotifyCollectionChangedAction.Add, change.Action);
				Assert.Equal(0, change.NewStartingIndex);
				Assert.InRange(payload.Reads, 1, 10 * added.Length);
				Assert.Equal(added.Concat(Enumerable.Repeat(1, size * 2)).Append(2), collection.Cast<int>());
			});
		});

		[Fact]
		public Task BulkIndexlessReplaceChecksOverlappingCandidatesInLinearTime() => DispatcherTest.Run(async () =>
		{
			const int size = 1_000;
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new RangeCollection();
			source.InsertRange(0, Enumerable.Repeat(1, size * 2).Append(2).Concat(Enumerable.Repeat(1, size * 2)).ToArray());
			var previous = Enumerable.Repeat(1, size).Append(2).Concat(Enumerable.Repeat(1, size)).ToArray();
			var replacement = (int[])previous.Clone();
			replacement[size] = 3;
			var oldPayload = new CountingPayload(previous);
			var newPayload = new CountingPayload(replacement);
			var collection = new MarshalingObservableCollection(source, dispatcher, recoverIndexlessAdd: true, recoverIndexlessReplace: true);
			var events = new List<NotifyCollectionChangedEventArgs>();
			collection.CollectionChanged += (_, args) => events.Add(args);

			await Task.Run(() => source.ReplaceRange(size, previous.Length, replacement.Length, indexless: true,
				replacement: replacement, oldPayload: oldPayload, newPayload: newPayload));

			await dispatcher.DispatchAsync(() =>
			{
				var change = Assert.Single(events);
				Assert.Equal(NotifyCollectionChangedAction.Replace, change.Action);
				Assert.Equal(size, change.NewStartingIndex);
				Assert.InRange(oldPayload.Reads + newPayload.Reads, 1, 16 * replacement.Length);
				Assert.Equal(source, collection.Cast<int>());
			});
		});

		sealed class CountingPayload(int[] items) : ArrayList(items)
		{
			public int Reads { get; private set; }

			public override object this[int index]
			{
				get
				{
					Reads++;
					return base[index];
				}
				set => base[index] = value;
			}
		}

		[Theory]
		[InlineData(2, 1)]
		[InlineData(1, 3)]
		public Task UnequalRangeReplaceUpdatesSnapshotBeforeNotifying(int oldCount, int newCount) => DispatcherTest.Run(async () =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new RangeCollection { 0, 1, 2 };
			var collection = new MarshalingObservableCollection(source);
			var snapshots = new List<object[]>();
			var actions = new List<NotifyCollectionChangedAction>();
			collection.CollectionChanged += (_, args) =>
			{
				actions.Add(args.Action);
				snapshots.Add(collection.ToArray());
			};

			await Task.Run(() =>
			{
				source.ReplaceRange(1, oldCount, newCount);
				source.Add(99);
			});

			await dispatcher.DispatchAsync(() =>
			{
				Assert.Equal(new[] { NotifyCollectionChangedAction.Replace, NotifyCollectionChangedAction.Add }, actions);
				Assert.Equal(oldCount > newCount ? new object[] { 0, 7 } : new object[] { 0, 7, 8, 9, 2 }, snapshots[0]);
				Assert.Equal(oldCount > newCount ? new object[] { 0, 7, 99 } : new object[] { 0, 7, 8, 9, 2, 99 }, snapshots[1]);
			});
		});

		[Fact]
		public Task IndexedBulkAddAndRemovePreserveSnapshotOrder() => DispatcherTest.Run(async () =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new RangeCollection { 0, 1, 2 };
			var collection = new MarshalingObservableCollection(source);
			var changes = new List<(NotifyCollectionChangedEventArgs Args, int[] Snapshot)>();
			var added = Enumerable.Range(3, 10_000).ToArray();
			collection.CollectionChanged += (_, args) => changes.Add((args, collection.Cast<int>().ToArray()));

			await Task.Run(() =>
			{
				source.InsertRange(1, added);
				source.DeleteRange(1, added.Length);
			});

			await dispatcher.DispatchAsync(() =>
			{
				Assert.Equal(new[] { NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Remove }, changes.Select(change => change.Args.Action));
				Assert.Equal(1, changes[0].Args.NewStartingIndex);
				Assert.Equal(added.Length, changes[0].Args.NewItems.Count);
				Assert.Equal(new[] { 0 }.Concat(added).Concat(new[] { 1, 2 }), changes[0].Snapshot);
				Assert.Equal(1, changes[1].Args.OldStartingIndex);
				Assert.Equal(added.Length, changes[1].Args.OldItems.Count);
				Assert.Equal(new[] { 0, 1, 2 }, changes[1].Snapshot);
			});
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DeferredChangesCaptureReusedPayloadBeforeReturningToProducer(bool indexless)
		{
			var dispatcher = new DeferredCollectionDispatcher();
			var source = new RangeCollection { 1 };
			var collection = new MarshalingObservableCollection.OwnedSnapshot(source, dispatcher, recoverIndexlessAdd: true);
			IList payload = new[] { 2 };
			var changes = new List<NotifyCollectionChangedEventArgs>();
			collection.CollectionChanged += (_, args) => changes.Add(args);

			source.InsertRange(1, new[] { 2 }, indexless, payload);
			payload[0] = 3;
			source.InsertRange(2, new[] { 3 }, indexless, payload);

			Assert.Single(collection);
			dispatcher.Drain();
			Assert.Equal(new object[] { 1, 2, 3 }, collection);
			Assert.Collection(changes,
				change => Assert.Equal(2, Assert.Single(change.NewItems.Cast<int>())),
				change => Assert.Equal(3, Assert.Single(change.NewItems.Cast<int>())));
		}

		[Fact]
		public void DeferredIndexedEditsCaptureProjectedRowsBeforeTheNextEdit()
		{
			var dispatcher = new DeferredCollectionDispatcher();
			var source = new RangeCollection { 1, 2 };
			var collection = new MarshalingObservableCollection.OwnedSnapshot(new ProjectedCollection(source), dispatcher);
			var survivor = collection[1];
			var changes = new List<(NotifyCollectionChangedAction Action, object Item)>();
			collection.CollectionChanged += (_, args) => changes.Add((args.Action, collection[1]));

			source.Insert(1, 3);
			source[1] = 4;
			Assert.Same(survivor, collection[1]);

			dispatcher.Drain();
			Assert.Equal(new[]
			{
				(NotifyCollectionChangedAction.Add, (object)"Row 3"),
				(NotifyCollectionChangedAction.Replace, (object)"Row 4")
			}, changes);
			Assert.Same(survivor, collection[2]);
		}

		sealed class ProjectedCollection(RangeCollection source) : IEnumerable, INotifyCollectionChanged
		{
			public event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => source.CollectionChanged += value;
				remove => source.CollectionChanged -= value;
			}

			public IEnumerator GetEnumerator() => source.Select(item => $"Row {item}").GetEnumerator();
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void IndexedProjectedAppendReadsOnlyTheAppendedRow(bool deferred)
		{
			var dispatcher = new DeferredCollectionDispatcher(deferred);
			var source = new RangeCollection { 1, 2, 3 };
			var projection = new IndexedProjection(source);
			var collection = new MarshalingObservableCollection.OwnedSnapshot(projection, dispatcher);
			var previouslyEnumerated = projection.EnumeratedRows;

			source.Add(4);
			dispatcher.Drain();

			Assert.Equal(new object[] { "Row 1", "Row 2", "Row 3", "Row 4" }, collection);
			Assert.Equal(previouslyEnumerated, projection.EnumeratedRows);
			Assert.Equal(1, projection.IndexedReads);
		}

		sealed class IndexedProjection(RangeCollection source) : IReadOnlyList<object>, INotifyCollectionChanged
		{
			public int EnumeratedRows { get; private set; }
			public int IndexedReads { get; private set; }
			public int Count => source.Count;
			public object this[int index]
			{
				get
				{
					IndexedReads++;
					return $"Row {source[index]}";
				}
			}

			public event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => source.CollectionChanged += value;
				remove => source.CollectionChanged -= value;
			}

			public IEnumerator<object> GetEnumerator()
			{
				foreach (var item in source)
				{
					EnumeratedRows++;
					yield return $"Row {item}";
				}
			}

			IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
		}

		[Fact]
		public void DeferredReplacementsCaptureBothReusedPayloads()
		{
			var dispatcher = new DeferredCollectionDispatcher();
			var source = new RangeCollection { 1 };
			var collection = new MarshalingObservableCollection.OwnedSnapshot(source, dispatcher);
			IList oldPayload = new[] { 1 };
			IList newPayload = new[] { 2 };
			var replacements = new List<(int Old, int New, object Item)>();
			collection.CollectionChanged += (_, args) =>
				replacements.Add(((int)args.OldItems[0], (int)args.NewItems[0], collection[0]));

			source.ReplaceRange(0, 1, 1, replacement: new[] { 2 }, oldPayload: oldPayload, newPayload: newPayload);
			oldPayload[0] = 2;
			newPayload[0] = 3;
			source.ReplaceRange(0, 1, 1, replacement: new[] { 3 }, oldPayload: oldPayload, newPayload: newPayload);

			dispatcher.Drain();
			Assert.Equal(new (int, int, object)[] { (1, 2, 2), (2, 3, 3) }, replacements);
		}

		[Fact]
		public void DeferredIndexlessGroupedRootReplaceKeepsPayloadWithoutRecoveringAnIndex()
		{
			var dispatcher = new DeferredCollectionDispatcher();
			var source = new RangeCollection { 1, 2 };
			var collection = new MarshalingObservableCollection.OwnedSnapshot(source, dispatcher, isGroupedRoot: true);
			NotifyCollectionChangedEventArgs delivered = null;
			collection.CollectionChanged += (_, args) => delivered = args;
			IList oldPayload = new[] { 2 };
			IList newPayload = new[] { 3 };

			source.ReplaceRange(1, 1, 1, indexless: true, replacement: new[] { 3 }, oldPayload: oldPayload, newPayload: newPayload);
			oldPayload[0] = 4;
			newPayload[0] = 5;
			dispatcher.Drain();

			var reset = Assert.IsType<MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs>(delivered);
			Assert.Equal(NotifyCollectionChangedAction.Replace, reset.OriginalChange?.Action);
			Assert.Equal(2, reset.OriginalChange.OldItems[0]);
			Assert.Equal(3, reset.OriginalChange.NewItems[0]);
			Assert.Equal(new object[] { 1, 3 }, collection);
			collection.Dispose();
		}

		[Theory]
		[InlineData(9, 1, 0)]
		[InlineData(1, 9, -1)]
		public void DeferredIndexlessGroupedRootMoveUsesFullSnapshot(int second, int third, int expectedSourceIndex)
		{
			var dispatcher = new DeferredCollectionDispatcher();
			var source = new RangeCollection { 1, second, third, 2 };
			var collection = new MarshalingObservableCollection.OwnedSnapshot(source, dispatcher, isGroupedRoot: true);
			NotifyCollectionChangedEventArgs delivered = null;
			collection.CollectionChanged += (_, args) => delivered = args;

			source.ChangeWithoutIndex(NotifyCollectionChangedAction.Move);
			Assert.Null(delivered);
			dispatcher.Drain();

			var reset = Assert.IsType<MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs>(delivered);
			Assert.Equal(expectedSourceIndex, reset.RootEditIndex);
			Assert.Equal(new object[] { second, third, 1, 2 }, collection);
			collection.Dispose();
		}

		sealed class DeferredCollectionDispatcher(bool deferred = true) : IDispatcher, MarshalingObservableCollection.ICollectionChangeDispatcher
		{
			readonly Queue<Action> _pending = new();

			public bool IsDispatchRequired => deferred;
			public bool Dispatch(Action action)
			{
				_pending.Enqueue(action);
				return true;
			}

			public void DispatchChange(Action action, bool preservesIndices, NotifyCollectionChangedEventArgs change, MarshalingObservableCollection snapshot) => Dispatch(action);
			public bool DispatchDelayed(TimeSpan delay, Action action) => throw new NotSupportedException();
			public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

			public void Drain()
			{
				while (_pending.TryDequeue(out var action))
					action();
			}
		}

		class RangeCollection : ObservableCollection<int>
		{
			public void InsertRange(int index, int[] added, bool indexless = false, IList payload = null)
			{
				for (int i = 0; i < added.Length; i++)
					Items.Insert(index + i, added[i]);

				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, payload ?? added, indexless ? -1 : index));
			}

			public void DeleteRange(int index, int count)
			{
				var removed = new int[count];
				for (int i = 0; i < count; i++)
					removed[i] = Items[index + i];
				for (int i = count - 1; i >= 0; i--)
					Items.RemoveAt(index + i);

				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, index));
			}

			public void ChangeWithoutIndex(NotifyCollectionChangedAction action)
			{
				object oldItem = Items[0];
				switch (action)
				{
					case NotifyCollectionChangedAction.Add:
						Items.Add(7);
						OnCollectionChanged(new NotifyCollectionChangedEventArgs(action, 7));
						break;
					case NotifyCollectionChangedAction.Remove:
						Items.RemoveAt(0);
						OnCollectionChanged(new NotifyCollectionChangedEventArgs(action, oldItem));
						break;
					case NotifyCollectionChangedAction.Replace:
						Items[0] = 7;
						OnCollectionChanged(new NotifyCollectionChangedEventArgs(action, 7, oldItem));
						break;
					case NotifyCollectionChangedAction.Move:
						Items.RemoveAt(0);
						Items.Insert(2, (int)oldItem);
						OnCollectionChanged(new NotifyCollectionChangedEventArgs(action, oldItem, 2, -1));
						break;
					default:
						throw new ArgumentOutOfRangeException(nameof(action));
				}
			}

			public void MoveRange(int oldIndex, int newIndex, int count)
			{
				var moved = new List<int>();
				for (int i = 0; i < count; i++)
				{
					moved.Add(Items[oldIndex]);
					Items.RemoveAt(oldIndex);
				}

				for (int i = 0; i < moved.Count; i++)
					Items.Insert(newIndex + i, moved[i]);

				OnCollectionChanged(new NotifyCollectionChangedEventArgs(
					NotifyCollectionChangedAction.Move, moved, newIndex, oldIndex));
			}

			public void ReplaceRange(int index, int oldCount, int newCount, bool indexless = false, int[] replacement = null,
				IList oldPayload = null, IList newPayload = null)
			{
				var oldItems = new List<int>();
				var newItems = new List<int>();
				for (int i = 0; i < oldCount; i++)
				{
					oldItems.Add(Items[index]);
					Items.RemoveAt(index);
				}
				for (int i = 0; i < newCount; i++)
				{
					var item = replacement == null ? 7 + i : replacement[i];
					newItems.Add(item);
					Items.Insert(index + i, item);
				}

				OnCollectionChanged(new NotifyCollectionChangedEventArgs(
					NotifyCollectionChangedAction.Replace, newPayload ?? newItems, oldPayload ?? oldItems, indexless ? -1 : index));
			}
		}

		// This class simulates running a single UI thread with a queue and non-UI threads;
		// this allows us to test IsInvokeRequired/BeginInvoke without having to be on an actual device
		class MarshalingTestDispatcherProvider : IDispatcherProvider
		{
			ThreadLocal<MarshalingTestDispatcher> s_dispatcherInstance = new(() =>
			{
				var dispatcher = new MarshalingTestDispatcher();
				dispatcher.Start();
				return dispatcher;
			}, true);

			public IDispatcher GetForCurrentThread() =>
				s_dispatcherInstance.Value;

			public void StopAllDispatchers()
			{
				foreach (var dispatcher in s_dispatcherInstance.Values)
					dispatcher.Stop();
			}

			class MarshalingTestDispatcher : IDispatcher
			{
				int _threadId;
				bool _running;
				Queue<Action> _todo = new();

				public void Stop()
				{
					_running = false;
				}

				public void Start()
				{
					_running = true;

					Task.Run(() =>
					{
						_threadId = Thread.CurrentThread.ManagedThreadId;

						while (_running)
						{
							try
							{
								Thread.Sleep(100);

								while (_todo.Count > 0)
								{
									_todo.Dequeue().Invoke();
								}
							}
							catch (Exception ex)
							{
								Stop();
							}
						}
					});
				}

				public bool IsDispatchRequired =>
					Thread.CurrentThread.ManagedThreadId != _threadId;

				public bool Dispatch(Action action)
				{
					if (!_running)
						throw new InvalidOperationException("Dispatcher has been stopped.");

					_todo.Enqueue(action);
					return true;
				}

				public bool DispatchDelayed(TimeSpan delay, Action action) =>
					throw new NotImplementedException();

				public IDispatcherTimer CreateTimer() =>
					throw new NotImplementedException();
			}
		}
	}
}