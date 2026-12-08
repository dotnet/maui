using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Media;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	public class TextToSpeech_Tests
	{
		[Fact]
		public Task CancelingQueuedSpeechDoesNotLetNextSpeechFinishFirst() =>
			MainThread.InvokeOnMainThreadAsync(async () =>
			{
				using var playbackCancellation = new CancellationTokenSource();
				using var queuedCancellation = CancellationTokenSource.CreateLinkedTokenSource(playbackCancellation.Token);
				var timeout = TimeSpan.FromSeconds(60);
				var token = playbackCancellation.Token;
				const string longSpeech =
					"This is the first announcement. It should finish before the next announcement begins. " +
					"This longer message gives the speech engine time to keep the first announcement active. " +
					"We can now verify that canceling a queued message does not interrupt the current message.";

				var active = TextToSpeech.SpeakAsync(longSpeech, new SpeechOptions { Rate = 0.7f }, token);
				Task next = Task.CompletedTask;
				try
				{
					var queued = TextToSpeech.SpeakAsync("This should not be spoken.", cancelToken: queuedCancellation.Token);
					Assert.False(queued.IsCompleted, "The second request should still be queued.");

					queuedCancellation.Cancel();
					await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.WaitAsync(timeout, token));
					Assert.True(queued.IsCanceled);
					Assert.False(active.IsCompleted, "The first utterance should still be active when the third request is made.");

					next = TextToSpeech.SpeakAsync("Done.", cancelToken: token);
					var firstToComplete = await Task.WhenAny(active, next).WaitAsync(timeout, token);
					await firstToComplete;
					Assert.Same(active, firstToComplete);
					await next.WaitAsync(timeout, token);
				}
				finally
				{
					if (!active.IsCompleted || !next.IsCompleted)
						playbackCancellation.Cancel();
				}
			});
	}
}
