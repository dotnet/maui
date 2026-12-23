using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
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
		public Task InitialCopyUsesCollectionSynchronization() => DispatcherTest.Run(() =>
		{
			var source = new ObservableCollection<object> { "First", "Second" };
			var syncRoot = new object();
			var callbackCount = 0;
			BindingBase.EnableCollectionSynchronization(source, syncRoot, (collection, context, access, writeAccess) =>
			{
				callbackCount++;
				Assert.Same(source, collection);
				Assert.Same(syncRoot, context);
				lock (syncRoot)
					access();
			});

			try
			{
				var snapshot = new MarshalingObservableCollection(source);

				Assert.True(callbackCount > 0);
				Assert.Equal(new object[] { "First", "Second" }, snapshot);
			}
			finally
			{
				BindingBase.DisableCollectionSynchronization(source);
			}
		});

		[Fact]
		public void InitialCopyDoesNotFailWhileCollectionChangesOnAnotherThread()
		{
			var source = new SilentObservableList();
			for (var i = 0; i < 2000; i++)
				source.Add(i);

			var syncRoot = new object();
			BindingBase.EnableCollectionSynchronization(source, syncRoot, (collection, context, access, writeAccess) =>
			{
				lock (syncRoot)
					access();
			});

			using var stop = new CancellationTokenSource();
			var writer = Task.Run(() =>
			{
				var next = 0;
				while (!stop.IsCancellationRequested)
				{
					lock (syncRoot)
					{
						source.Add(next++);
						source.RemoveAt(0);
					}
				}
			});

			try
			{
				for (var i = 0; i < 200; i++)
				{
					var snapshot = new MarshalingObservableCollection(source);
					Assert.Equal(2000, snapshot.Count);
				}
			}
			finally
			{
				stop.Cancel();
				writer.Wait();
				BindingBase.DisableCollectionSynchronization(source);
			}
		}

		class SilentObservableList : List<object>, INotifyCollectionChanged
		{
			public event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add { }
				remove { }
			}
		}

		[Theory]
		[InlineData(0, "Nested", false)]
		[InlineData(0, "First", false)]
		[InlineData(1, "Nested", false)]
		[InlineData(0, "Nested", true)]
		public Task MovedSubscriptionKeepsNewerReplacement(int nestedIndex, string nestedValue, bool replaceRange) => DispatcherTest.Run(() =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new ReentrantReplacementCollection { "First", "Second" };
			MarshalingObservableCollection snapshot = null;
			var first = true;
			source.CollectionChanged += (_, _) =>
			{
				if (!first)
					return;

				first = false;
				snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
				source[nestedIndex] = nestedValue;
			};
			snapshot = new MarshalingObservableCollection(source);
			var updates = new List<int>();
			snapshot.CollectionChanged += (_, args) => updates.Add(args.NewStartingIndex);

			return dispatcher.DispatchAsync(() =>
			{
				if (replaceRange)
					source.ReplaceBoth("Outer", "Other outer");
				else
					source[0] = "Outer";

				Assert.Equal(nestedIndex, Assert.Single(updates));
				Assert.Equal(source[0], snapshot[0]);
				Assert.Equal(source[1], snapshot[1]);
			});
		});

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(true, false, true)]
		[InlineData(true, true, true)]
		public Task MovedSubscriptionKeepsReplacementAfterReentrantInsert(bool replaceRange, bool splitRange, bool repeatedPair) => DispatcherTest.Run(() =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new ReentrantReplacementCollection { "First", repeatedPair ? "First" : "Second" };
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				if (args.Action != NotifyCollectionChangedAction.Replace)
					return;

				snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
				source.Insert(0, "Inserted");
				if (splitRange)
					source.Insert(2, "Between");
			};
			snapshot = new MarshalingObservableCollection(source);
			var actions = new List<NotifyCollectionChangedAction>();
			snapshot.CollectionChanged += (_, args) => actions.Add(args.Action);

			return dispatcher.DispatchAsync(() =>
			{
				if (replaceRange)
					source.ReplaceBoth("Outer", repeatedPair ? "Outer" : "Other outer");
				else
					source[0] = "Outer";

				Assert.Equal(splitRange ? 2 : 1, actions.Count);
				Assert.All(actions, action => Assert.Equal(NotifyCollectionChangedAction.Add, action));
				Assert.Equal<object>(source, snapshot);
			});
		});

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		public Task MovedSubscriptionKeepsEachBoxedReplacementAfterReentrantInsert(int insertIndex) => DispatcherTest.Run(() =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new ReentrantReplacementCollection { 1, 1 };
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				if (args.Action != NotifyCollectionChangedAction.Replace)
					return;

				snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
				source.Insert(insertIndex, "Inserted");
			};
			snapshot = new MarshalingObservableCollection(source);

			return dispatcher.DispatchAsync(() =>
			{
				object first = 2;
				object second = 2;
				Assert.NotSame(first, second);

				source.ReplaceBoth(first, second);

				Assert.Equal(source.Count, snapshot.Count);
				for (var index = 0; index < source.Count; index++)
					Assert.Same(source[index], snapshot[index]);
			});
		});

		[Theory]
		[InlineData(0)]
		[InlineData(2)]
		public Task MovedSubscriptionHandlesNestedInsertBeforeRetiredAdd(int nestedIndex) => DispatcherTest.Run(() =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new ReentrantReplacementCollection { "A" };
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				if (Equals(args.NewItems[0], "B"))
				{
					snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
					source.Insert(nestedIndex, "C");
				}
			};
			snapshot = new MarshalingObservableCollection(source);
			var actions = new List<NotifyCollectionChangedAction>();
			snapshot.CollectionChanged += (_, args) => actions.Add(args.Action);

			return dispatcher.DispatchAsync(() =>
			{
				source.Add("B");

				Assert.Equal<object>(source, snapshot);
				Assert.Equal(NotifyCollectionChangedAction.Reset, Assert.Single(actions));
				source.Add("D");
				Assert.Equal<object>(source, snapshot);
				Assert.Equal(NotifyCollectionChangedAction.Add, actions[1]);
			});
		});

		[Fact]
		public Task MovedSubscriptionResetSupersedesRetiredAdd() => DispatcherTest.Run(() =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new ReentrantReplacementCollection { "A" };
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				if (args.Action == NotifyCollectionChangedAction.Add && Equals(args.NewItems[0], "B"))
				{
					snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
					source.Clear();
				}
			};
			snapshot = new MarshalingObservableCollection(source);
			var actions = new List<NotifyCollectionChangedAction>();
			snapshot.CollectionChanged += (_, args) => actions.Add(args.Action);

			return dispatcher.DispatchAsync(() =>
			{
				source.Add("B");

				Assert.Empty(snapshot);
				Assert.Equal(NotifyCollectionChangedAction.Reset, Assert.Single(actions));
			});
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(null)]
		public Task MovedSubscriptionHandlesNestedEditBeforeRetiredMove(bool? remove) => DispatcherTest.Run(() =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new ReentrantReplacementCollection { "A", "B" };
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				if (args.Action != NotifyCollectionChangedAction.Move)
					return;

				snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
				if (remove == true)
					source.RemoveAt(1);
				else if (remove == false)
					source[0] = "C";
			};
			snapshot = new MarshalingObservableCollection(source);
			var changes = new List<NotifyCollectionChangedAction>();
			snapshot.CollectionChanged += (_, args) => changes.Add(args.Action);

			return dispatcher.DispatchAsync(() =>
			{
				source.Move(0, 1);
				Assert.Equal<object>(source, snapshot);
				if (remove == null)
					Assert.Equal(NotifyCollectionChangedAction.Move, Assert.Single(changes));
				else
					Assert.Equal(NotifyCollectionChangedAction.Reset, changes[^1]);
			});
		});

		[Fact]
		public Task MovedSubscriptionRejectsRetiredMoveWithWrongEqualRowOrder() => DispatcherTest.Run(() =>
		{
			var source = new ReentrantReplacementCollection { new DisplayRow(1, "A"), new DisplayRow(1, "B") };
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				if (args.Action == NotifyCollectionChangedAction.Move)
				{
					snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
					source[0] = new DisplayRow(1, "C");
				}
			};
			snapshot = new MarshalingObservableCollection(source);
			var changes = new List<NotifyCollectionChangedAction>();
			snapshot.CollectionChanged += (_, args) => changes.Add(args.Action);

			return Dispatcher.GetForCurrentThread().DispatchAsync(() =>
			{
				source.Move(0, 1);
				Assert.Same(source[0], snapshot[0]);
				Assert.Same(source[1], snapshot[1]);
				Assert.Equal(NotifyCollectionChangedAction.Reset, changes[^1]);
			});
		});

		[Fact]
		public Task MovedSubscriptionReplaysRetiredMoveOfReboxedIntegers() => DispatcherTest.Run(() =>
		{
			var source = new ObservableCollection<int> { 1, 2 };
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				if (args.Action == NotifyCollectionChangedAction.Move)
					snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
			};
			snapshot = new MarshalingObservableCollection(source);
			var changes = new List<NotifyCollectionChangedAction>();
			snapshot.CollectionChanged += (_, args) => changes.Add(args.Action);

			return Dispatcher.GetForCurrentThread().DispatchAsync(() =>
			{
				source.Move(0, 1);
				Assert.Equal<object>(new object[] { 2, 1 }, snapshot);
				Assert.Equal(NotifyCollectionChangedAction.Move, Assert.Single(changes));
			});
		});

		[Fact]
		public Task SuccessivelyMovedSubscriptionKeepsLatestReplacement() => DispatcherTest.Run(() =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new ReentrantReplacementCollection { "A" };
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
				if (Equals(args.NewItems[0], "B"))
					source[0] = "C";
			};
			snapshot = new MarshalingObservableCollection(source);
			var actions = new List<NotifyCollectionChangedAction>();
			snapshot.CollectionChanged += (_, args) => actions.Add(args.Action);

			return dispatcher.DispatchAsync(() =>
			{
				source[0] = "B";

				Assert.Empty(actions);
				Assert.Equal("C", Assert.Single(snapshot));
			});
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SuccessivelyMovedSubscriptionKeepsLatestReplacementAfterInsertion(bool anotherPendingRow) => DispatcherTest.Run(() =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new ReentrantReplacementCollection { "A" };
			if (anotherPendingRow)
				source.Add("A");
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				if (args.Action != NotifyCollectionChangedAction.Replace)
					return;

				snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
				switch (args.NewItems[0])
				{
					case "D":
						source[0] = "B";
						break;
					case "B":
						source[0] = "C";
						break;
					case "C":
						source.Insert(0, "Y");
						break;
				}
			};
			snapshot = new MarshalingObservableCollection(source);

			return dispatcher.DispatchAsync(() =>
			{
				if (anotherPendingRow)
					source[1] = "D";
				else
					source[0] = "B";
				Assert.Equal<object>(source, snapshot);
			});
		});

		[Theory]
		[InlineData("reference")]
		[InlineData("decimal")]
		[InlineData("dateTimeUnspecified")]
		[InlineData("dateTimeLocal")]
		[InlineData("dateTimeOffset")]
		[InlineData("single")]
		[InlineData("double")]
		[InlineData("row")]
		[InlineData("duplicateRow")]
		public Task MovedSubscriptionRepairsDisplacedReplacements(string itemType) => DispatcherTest.Run(() =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var utc = new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc);
			var utcOffset = new DateTimeOffset(utc);
			(object before, object after) = itemType switch
			{
				"decimal" => (1.0m, 1.00m),
				"dateTimeUnspecified" => (utc, DateTime.SpecifyKind(utc, DateTimeKind.Unspecified)),
				"dateTimeLocal" => (utc, DateTime.SpecifyKind(utc, DateTimeKind.Local)),
				"dateTimeOffset" => (utcOffset, utcOffset.ToOffset(TimeSpan.FromHours(2))),
				"single" => (BitConverter.Int32BitsToSingle(int.MinValue), 0f),
				"double" => (BitConverter.Int64BitsToDouble(long.MinValue), 0d),
				"row" or "duplicateRow" => (new DisplayRow(1, "old"), new DisplayRow(1, "new")),
				_ => (new object(), new object()),
			};
			var nested = itemType == "reference";
			var source = new ReentrantReplacementCollection { before, nested ? before : "B" };
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				if (args.Action != NotifyCollectionChangedAction.Replace)
					return;

				snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
				if (nested && args.NewStartingIndex == 0)
					source[1] = after;
				else
				{
					source.Insert(0, new object());
					source.Insert(0, itemType == "duplicateRow" ? new DisplayRow(1, "prefix") : new object());
				}
			};
			snapshot = new MarshalingObservableCollection(source);

			return dispatcher.DispatchAsync(() =>
			{
				source[0] = after;

				Assert.Equal(source.Count, snapshot.Count);
				for (var index = 0; index < source.Count; index++)
					Assert.Same(source[index], snapshot[index]);
			});
		});

		readonly struct DisplayRow(int id, string text)
		{
			int Id { get; } = id;
			public override bool Equals(object obj) => obj is DisplayRow row && row.Id == Id;
			public override int GetHashCode() => Id;
			public override string ToString() => text;
		}

		[Fact]
		public Task MovedSubscriptionRepairsDisplacedRangeOfEqualRows() => DispatcherTest.Run(() =>
		{
			var source = new ReentrantReplacementCollection { new DisplayRow(1, "old0"), new DisplayRow(1, "old1") };
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				if (args.Action == NotifyCollectionChangedAction.Replace)
				{
					snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
					source.Insert(0, new DisplayRow(1, "prefix"));
				}
			};
			snapshot = new MarshalingObservableCollection(source);

			return Dispatcher.GetForCurrentThread().DispatchAsync(() =>
			{
				source.ReplaceBoth(new DisplayRow(1, "new0"), new DisplayRow(1, "new1"));
				Assert.Equal(source.Count, snapshot.Count);
				for (int index = 0; index < source.Count; index++)
					Assert.Same(source[index], snapshot[index]);
			});
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MovedSubscriptionKeepsReplacementWhenWorkerInsertIsQueued(bool moveAfterInsert) => DispatcherTest.Run(async () =>
		{
			var dispatcher = Dispatcher.GetForCurrentThread();
			var source = new ReentrantReplacementCollection { "First", "Second" };
			MarshalingObservableCollection snapshot = null;
			source.CollectionChanged += (_, args) =>
			{
				if (args.Action != NotifyCollectionChangedAction.Replace)
					return;

				snapshot.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement: true);
				var worker = new Thread(() =>
				{
					source.Insert(0, "Inserted");
					if (moveAfterInsert)
						source.Move(1, 2);
				});
				worker.Start();
				worker.Join();
			};
			snapshot = new MarshalingObservableCollection(source);
			var valuesDuringLastChange = new List<object>();
			snapshot.CollectionChanged += (_, args) =>
			{
				if (args.Action == (moveAfterInsert ? NotifyCollectionChangedAction.Move : NotifyCollectionChangedAction.Add))
					valuesDuringLastChange.AddRange(snapshot);
			};

			await dispatcher.DispatchAsync(() => source[0] = "Outer");
			await dispatcher.DispatchAsync(() =>
			{
				Assert.Equal<object>(source, valuesDuringLastChange);
				Assert.Equal<object>(source, snapshot);
			});
		});

		sealed class ReentrantReplacementCollection : Collection<object>, INotifyCollectionChanged
		{
			public event NotifyCollectionChangedEventHandler CollectionChanged;

			protected override void ClearItems()
			{
				base.ClearItems();
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
			}

			public void Move(int from, int to)
			{
				var item = this[from];
				base.RemoveItem(from);
				base.InsertItem(to, item);
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Move, item, to, from));
			}

			public void ReplaceBoth(object first, object second)
			{
				var previous = new[] { this[0], this[1] };
				base.SetItem(0, first);
				base.SetItem(1, second);
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Replace, new[] { first, second }, previous, 0));
			}

			protected override void SetItem(int index, object item)
			{
				var previous = this[index];
				base.SetItem(index, item);
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Replace, item, previous, index));
			}

			protected override void InsertItem(int index, object item)
			{
				base.InsertItem(index, item);
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, item, index));
			}

			protected override void RemoveItem(int index)
			{
				var previous = this[index];
				base.RemoveItem(index);
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Remove, previous, index));
			}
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