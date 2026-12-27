#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests.Platform;

public class AsyncStreamTests
{
	[Fact]
	public async Task CanceledReadKeepsLateSourceAvailable()
	{
		var source = new TaskCompletionSource<Stream?>(TaskCreationOptions.RunContinuationsAsynchronously);
		await using var stream = new AsyncStream(source.Task, null);
		using var cancellation = new CancellationTokenSource();
		var readTask = stream.ReadAsync(new byte[1], cancellation.Token).AsTask();

		cancellation.Cancel();

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => readTask.WaitAsync(TimeSpan.FromSeconds(5)));
		Assert.Equal(cancellation.Token, exception.CancellationToken);

		source.TrySetResult(new MemoryStream([42]));
		var buffer = new byte[1];

		Assert.Equal(1, await stream.ReadAsync(buffer));
		Assert.Equal(42, buffer[0]);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DisposeBeforeSourceCompletesDisposesLateStream(bool disposeAsync)
	{
		var source = new TaskCompletionSource<Stream?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var result = new TrackingMemoryStream();
		var stream = new AsyncStream(source.Task, null);

		try
		{
			if (disposeAsync)
				await stream.DisposeAsync();
			else
				stream.Dispose();

			source.TrySetResult(result);
			await result.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}
		finally
		{
			source.TrySetResult(result);
			await stream.DisposeAsync();
		}
	}

	sealed class TrackingMemoryStream : MemoryStream
	{
		public TaskCompletionSource Disposed { get; } =
			new(TaskCreationOptions.RunContinuationsAsynchronously);

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				Disposed.TrySetResult();

			base.Dispose(disposing);
		}
	}
}
