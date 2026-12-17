using System.Collections.Generic;
using Android.Speech.Tts;
using Microsoft.Maui.Media;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	public class TextToSpeech_Pitch_Tests
	{
		[Theory]
		[InlineData(0f)]
		[InlineData(0.005f)]
		public void PitchBelowMinimumUsesMinimumAfterDifferentPitches(float pitchBelowMinimum)
		{
			var nativePitches = new List<float>();

			foreach (var pitch in new float?[] { 2f, pitchBelowMinimum, 0.5f, pitchBelowMinimum, null })
			{
				TextToSpeechInternalImplementation.ApplyPitch(new SpeechOptions { Pitch = pitch }, value =>
				{
					nativePitches.Add(value);
					return OperationResult.Success;
				});
			}

			Assert.Equal(new[] { 2f, 0.01f, 0.5f, 0.01f, 1f }, nativePitches);
		}
	}
}
