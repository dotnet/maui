using Microsoft.Maui.Media;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	public class Android_TextToSpeech_Tests
	{
		[Fact]
		public void ConsecutiveSpeechRequestsWaitForTheirOwnUtterances()
		{
			var warmup = new TextToSpeechInternalImplementation.SpeechRequest(new[] { "A.0" });
			warmup.CompleteUtterance("A.0");
			Assert.True(warmup.Completion.Task.IsCompletedSuccessfully);

			var request = new TextToSpeechInternalImplementation.SpeechRequest(new[] { "B.0", "B.1" });
			request.CompleteUtterance("B.0");
			Assert.False(request.Completion.Task.IsCompleted);

			request.CompleteUtterance("B.1");
			Assert.True(request.Completion.Task.IsCompletedSuccessfully);
		}

		[Fact]
		public void LateAndDuplicateCallbacksDoNotCompleteTheCurrentRequest()
		{
			var request = new TextToSpeechInternalImplementation.SpeechRequest(new[] { "B.0", "B.1" });
			request.CompleteUtterance("A.0");
			request.CompleteUtterance("B.0");
			request.CompleteUtterance("B.0");
			Assert.False(request.Completion.Task.IsCompleted);

			request.CompleteUtterance("B.1");
			Assert.True(request.Completion.Task.IsCompletedSuccessfully);
		}
	}
}
