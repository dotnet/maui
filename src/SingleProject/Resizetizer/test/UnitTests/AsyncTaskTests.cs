using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Build.Framework;
using Xunit;

namespace Microsoft.Maui.Resizetizer.Tests
{
	public class AsyncTaskTests : MSBuildTaskTestFixture<AsyncTask>
	{
		public AsyncTaskTests(ITestOutputHelper output)
			: base(output)
		{
		}

		[Fact]
		public void CompletedTaskDrainsTerminalDiagnosticsInEnqueueOrder()
		{
			var task = new PrecompletedTask
			{
				BuildEngine = this,
			};

			Assert.False(task.ExecuteAfterCompletion());
			Assert.Equal(
				new[]
				{
					"message:message",
					"warning:warning",
					"error:error",
					"custom:custom",
				},
				LogEventOrder);
		}

		[Fact]
		public async Task CancellationWaitsForCompletionAndDrainsTerminalDiagnostics()
		{
			var task = new BlockingCancellationTask
			{
				BuildEngine = this,
			};
			var cancellationToken = TestContext.Current.CancellationToken;
			var execution = Task.Run(task.Execute, cancellationToken);

			try
			{
				await task.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
				task.Cancel();
				await task.CancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

				try
				{
					var completed = await Task.WhenAny(
						execution,
						Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken));
					Assert.NotSame(
						execution,
						completed);
				}
				finally
				{
					task.Cancel();
					task.ReleaseCompletion.TrySetResult(true);
				}

				Assert.False(await execution.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken));
				Assert.Contains(LogErrorEvents, e => e.Message == "terminal error");
			}
			finally
			{
				task.ReleaseCompletion.TrySetResult(true);
			}
		}

		sealed class PrecompletedTask : AsyncTask
		{
			public bool ExecuteAfterCompletion()
			{
				var producer = new Thread(() =>
				{
					LogMessage("message");
					LogWarning("warning");
					LogError("error");
					LogCustomBuildEvent(new TestCustomBuildEventArgs("custom"));
					Complete();
				});

				producer.Start();
				producer.Join();

				return base.Execute();
			}
		}

		sealed class BlockingCancellationTask : MauiAsyncTask
		{
			public TaskCompletionSource<bool> Started { get; } =
				new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			public TaskCompletionSource<bool> CancellationObserved { get; } =
				new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			public TaskCompletionSource<bool> ReleaseCompletion { get; } =
				new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

			public override Task ExecuteAsync()
			{
				Started.TrySetResult(true);
				CancellationToken.WaitHandle.WaitOne();
				CancellationObserved.TrySetResult(true);
				LogError("terminal error");
				ReleaseCompletion.Task.GetAwaiter().GetResult();
				return Task.CompletedTask;
			}
		}

		sealed class TestCustomBuildEventArgs : CustomBuildEventArgs
		{
			public TestCustomBuildEventArgs(string message)
				: base(message, null, "PrecompletedTask")
			{
			}
		}
	}
}
