using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace Microsoft.Maui.UnitTests.Dispatching
{
	// All these tests should run in a separate thread/task to avoid polluting the other tests.
	// This is only because the dispatcher and dispatcher provider are both "static" classes.
	// Technically these tests are useless because they cannot test shipping code as they are
	// none of the platforms. However, they sort of do test the test dispatcher...
	[Category(TestCategory.Core, TestCategory.Dispatching)]
	// Serialize mutations of DispatcherProvider.Current with other tests that
	// modify process-wide dispatcher/MainThread state.
	[Collection(MainThreadStaticStateCollection.Name)]
	public class DispatcherTests : IDisposable
	{
		public DispatcherTests()
		{
			DispatcherProvider.SetCurrent(new NonDisposableDispatcherProviderStub());
		}

		public void Dispose()
		{
			// MauiApp service providers created by parallel tests may have captured this
			// provider through DI. Clear the process-wide reference, but leave captured
			// instances usable until their owning service providers are collected.
			DispatcherProvider.SetCurrent(null);
		}

		// just a check to make sure the test dispatcher is working
		[Fact]
		public Task TestImplementationHasDispatcher() =>
			DispatcherTest.Run(() =>
			{
				Assert.False(DispatcherProviderStubOptions.SkipDispatcherCreation);

				var dispatcher = Dispatcher.GetForCurrentThread();

				Assert.NotNull(dispatcher);
				Assert.False(dispatcher.IsDispatchRequired);
			});

		[Fact]
		public Task BackgroundThreadDoesNotHaveDispatcher() =>
			DispatcherTest.Run(() =>
			{
				// act like the real world
				DispatcherProviderStubOptions.SkipDispatcherCreation = true;

				var dispatcher = Dispatcher.GetForCurrentThread();

				Assert.Null(dispatcher);
			});

		[Fact]
		public Task BackgroundThreadDoesNotGetDispatcherFromMainThread() =>
			DispatcherTest.Run(async () =>
			{
				var dispatcher = Dispatcher.GetForCurrentThread();
				Assert.NotNull(dispatcher);

				await Task.Run(() =>
				{
					// SkipDispatcherCreation is [ThreadStatic] and this delegate runs on a pooled
					// thread. Reset it in a finally so the thread is returned to the pool clean.
					// Otherwise the leaked flag makes Dispatcher.GetForCurrentThread() return null
					// for a later test whose async continuation happens to resume on this same
					// pooled thread, producing an intermittent NullReferenceException.
					try
					{
						DispatcherProviderStubOptions.SkipDispatcherCreation = true;

						var dispatcher = Dispatcher.GetForCurrentThread();
						Assert.Null(dispatcher);
					}
					finally
					{
						DispatcherProviderStubOptions.SkipDispatcherCreation = false;
					}

					Assert.NotNull(Dispatcher.GetForCurrentThread());
				});
			});

		[Fact]
		public Task SameDispatcherForSameThread() =>
			DispatcherTest.Run(() =>
			{
				var dispatcher1 = Dispatcher.GetForCurrentThread();
				var dispatcher2 = Dispatcher.GetForCurrentThread();

				Assert.Same(dispatcher1, dispatcher2);
			});

		[Fact]
		public Task DifferentDispatcherForDifferentThread() =>
			DispatcherTest.Run(async () =>
			{
				var outerId = Environment.CurrentManagedThreadId;
				var dispatcher1 = Dispatcher.GetForCurrentThread();

				await Task.Run(() =>
				{
					var innerId = Environment.CurrentManagedThreadId;
					var dispatcher2 = Dispatcher.GetForCurrentThread();

					Assert.NotEqual(outerId, innerId);
					Assert.NotSame(dispatcher1, dispatcher2);
				});
			});

		[Fact]
		public Task DispatchDelayedIsNotImmediate() =>
			DispatcherTest.Run(async () =>
			{
				var dispatcher = Dispatcher.GetForCurrentThread();

				var tcs = new TaskCompletionSource<DateTime>();

				var now = DateTime.Now;

				var result = dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(500), () =>
				{
					var later = DateTime.Now;
					tcs.SetResult(later);
				});

				Assert.True(result);

				var later = await tcs.Task;
				var duration = (later - now).TotalMilliseconds;

				Assert.True(duration > 450);
			});

		[Fact]
		public Task CreateTimerIsNotNull() =>
			DispatcherTest.Run(() =>
			{
				var dispatcher = Dispatcher.GetForCurrentThread();

				var timer = dispatcher.CreateTimer();

				Assert.NotNull(timer);
			});

		[Fact]
		public Task CreateTimerNonRepeatingDoesNotRepeat() =>
			DispatcherTest.Run(async () =>
			{
				var dispatcher = Dispatcher.GetForCurrentThread();

				var ticks = 0;

				var timer = dispatcher.CreateTimer();

				Assert.False(timer.IsRunning);

				timer.Interval = TimeSpan.FromMilliseconds(200);
				timer.IsRepeating = false;

				timer.Tick += (_, _) =>
				{
					ticks++;
				};

				timer.Start();

				Assert.True(timer.IsRunning);

				await Task.Delay(TimeSpan.FromSeconds(1.1));

				Assert.Equal(1, ticks);
			});

		[Fact]
		public Task CreateTimerRepeatingRepeats() =>
			DispatcherTest.Run(async () =>
			{
				var dispatcher = Dispatcher.GetForCurrentThread();

				var ticks = 0;
				var repeated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

				var timer = dispatcher.CreateTimer();

				Assert.False(timer.IsRunning);

				timer.Interval = TimeSpan.FromMilliseconds(200);
				timer.IsRepeating = true;

				timer.Tick += (_, _) =>
				{
					// A second tick proves the timer repeated.
					if (Interlocked.Increment(ref ticks) == 2)
						repeated.TrySetResult();
				};

				try
				{
					timer.Start();

					Assert.True(timer.IsRunning);

					await repeated.Task.WaitAsync(TimeSpan.FromSeconds(10));
				}
				finally
				{
					timer.Stop();
				}

				Assert.True(Volatile.Read(ref ticks) > 1);
			});

		[Fact]
		public async Task CreateTimerQueuedCallbacksDoNotOverlapOrRunAfterStop()
		{
			var pendingCallbacks = new ConcurrentQueue<Action>();
			var dispatcher = new DispatcherStub(null, pendingCallbacks.Enqueue);
			var timer = dispatcher.CreateTimer();
			timer.Interval = TimeSpan.FromMilliseconds(200);
			timer.IsRepeating = true;

			var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var overlappingTick = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var releaseFirst = new ManualResetEventSlim();
			var ticks = 0;
			var first = Task.CompletedTask;
			var second = Task.CompletedTask;

			timer.Tick += (_, _) =>
			{
				if (Interlocked.Increment(ref ticks) == 1)
				{
					firstEntered.SetResult();
					if (!releaseFirst.Wait(TimeSpan.FromSeconds(5)))
						throw new TimeoutException("The first tick was not released.");
					timer.Stop();
				}
				else
				{
					overlappingTick.SetResult();
				}
			};

			try
			{
				timer.Start();
				Assert.True(SpinWait.SpinUntil(() => pendingCallbacks.Count >= 2, TimeSpan.FromSeconds(5)));
				Assert.True(pendingCallbacks.TryDequeue(out var firstCallback));
				Assert.True(pendingCallbacks.TryDequeue(out var secondCallback));
				first = Task.Factory.StartNew(firstCallback!, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
				await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
				second = Task.Factory.StartNew(() =>
				{
					secondStarted.SetResult();
					secondCallback!();
				}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
				await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

				await Task.WhenAny(overlappingTick.Task, Task.Delay(200));
				Assert.False(overlappingTick.Task.IsCompleted);
			}
			finally
			{
				releaseFirst.Set();
				try
				{
					await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));
				}
				finally
				{
					timer.Stop();
				}
			}

			Assert.Equal(1, ticks);
			Assert.False(timer.IsRunning);
		}

#nullable enable
		sealed class NonDisposableDispatcherProviderStub : IDispatcherProvider
		{
			readonly ConditionalWeakTable<Thread, DispatcherHolder> _dispatchers = new();

			public IDispatcher? GetForCurrentThread()
			{
				if (DispatcherProviderStubOptions.SkipDispatcherCreation)
					return null;

				return _dispatchers.GetValue(
					Thread.CurrentThread,
					_ => new DispatcherHolder(
						new DispatcherStub(
							DispatcherProviderStubOptions.IsInvokeRequired,
							DispatcherProviderStubOptions.InvokeOnMainThread)))
					.Dispatcher;
			}

			sealed class DispatcherHolder
			{
				public DispatcherHolder(IDispatcher? dispatcher)
				{
					Dispatcher = dispatcher;
				}

				public IDispatcher? Dispatcher { get; }
			}
		}
#nullable restore
	}
}