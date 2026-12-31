using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Xunit;

namespace Tests
{
	public class Utils_Tests
	{
		[Theory]
		[InlineData("9", "9.0", 9, 0)]
		[InlineData("9.0", "9.0", 9, 0)]
		public void ParseVersion(string input, string expected, int major, int minor)
		{
			var version = Utils.ParseVersion(input);
			Assert.Equal(expected, version.ToString());
			Assert.Equal(major, version.Major);
			Assert.Equal(minor, version.Minor);
		}

		[Fact]
		public void DisposedTimeoutTokenSourcesAreNotRetainedByTheCallerToken()
		{
			// A long-lived caller token, e.g. a page's lifetime token passed to Geolocation.GetLocationAsync.
			using var lifetime = new CancellationTokenSource();
			var references = CreateDisposedTimeoutTokenSources(lifetime.Token, 10);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			foreach (var reference in references)
				Assert.False(reference.IsAlive, "Disposed timeout token source should not be alive!");
			GC.KeepAlive(lifetime);
		}

		[Fact]
		public void TimeoutTokenSourceIsCanceledByCallerTokenAndTimeout()
		{
			using var caller = new CancellationTokenSource();
			using var linked = Utils.TimeoutTokenSource(caller.Token, TimeSpan.Zero);
			Assert.False(linked.IsCancellationRequested);
			caller.Cancel();
			Assert.True(linked.IsCancellationRequested);

			using var timed = Utils.TimeoutTokenSource(CancellationToken.None, TimeSpan.FromMilliseconds(1));
			Assert.True(timed.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10)));
		}

		[Fact]
		public async Task WithTimeout_CompletedTaskWinsDeadlineRace()
		{
			var task = Task.FromResult(42);

			Assert.Equal(42, await Utils.WithTimeout(task, TimeSpan.Zero));
		}

		[Fact]
		public async Task WithTimeout_OriginalTaskContinuesAfterTimeout()
		{
			var task = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

			Assert.Equal(0, await Utils.WithTimeout(task.Task, TimeSpan.Zero));
			Assert.False(task.Task.IsCompleted);

			task.SetResult(42);
			Assert.Equal(42, await task.Task);
		}

		[Fact]
		public async Task WithTimeout_CallerCancellationDoesNotCancelOriginalTask()
		{
			var task = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			using var cancellation = new CancellationTokenSource();
			var timeout = Utils.WithTimeout(task.Task, Timeout.InfiniteTimeSpan, cancellation.Token);

			cancellation.Cancel();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await timeout);
			Assert.False(task.Task.IsCompleted);

			task.SetResult(42);
			Assert.Equal(42, await task.Task);
		}

		[Fact]
		public async Task WithTimeout_PreservesFaultAggregation()
		{
			var error = new InvalidOperationException("Failure");
			var task = Task.FromException<int>(error);

			var exception = await Assert.ThrowsAsync<AggregateException>(
				async () => await Utils.WithTimeout(task, Timeout.InfiniteTimeSpan));

			Assert.Same(error, Assert.Single(exception.InnerExceptions));
		}

		[Fact]
		public async Task WithTimeout_PreservesTimeoutFaultAggregation()
		{
			var error = new TimeoutException("Failure");
			var task = Task.FromException<int>(error);

			var exception = await Assert.ThrowsAsync<AggregateException>(
				async () => await Utils.WithTimeout(task, Timeout.InfiniteTimeSpan));

			Assert.Same(error, Assert.Single(exception.InnerExceptions));
		}

		[Fact]
		public async Task WithTimeout_PreservesCancellationAggregation()
		{
			var task = Task.FromCanceled<int>(new CancellationToken(true));

			var exception = await Assert.ThrowsAsync<AggregateException>(
				async () => await Utils.WithTimeout(task, Timeout.InfiniteTimeSpan));

			Assert.IsAssignableFrom<OperationCanceledException>(Assert.Single(exception.InnerExceptions));
		}

		[Fact]
		public async Task WithTimeout_RejectsInvalidTimeout()
		{
			await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
				async () => await Utils.WithTimeout(Task.FromResult(42), TimeSpan.FromMilliseconds(-2)));
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static List<WeakReference> CreateDisposedTimeoutTokenSources(CancellationToken token, int count)
		{
			var references = new List<WeakReference>();
			for (int i = 0; i < count; i++)
			{
				using var source = Utils.TimeoutTokenSource(token, TimeSpan.FromMinutes(5));
				references.Add(new(source));
			}
			return references;
		}
	}
}
