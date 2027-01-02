using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Media;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("TextToSpeech")]
	public class Android_TextToSpeech_Tests
	{
		[Fact]
		public async Task CompletedSpeechDoesNotLeaveCancellationCallbacks()
		{
			using var lifetime = new CancellationTokenSource();
			for (int i = 0; i < 3; i++)
				await TextToSpeech.SpeakAsync("one", lifetime.Token).WaitAsync(TimeSpan.FromSeconds(30));

			var registrations = typeof(CancellationTokenSource)
				.GetField("_registrations", BindingFlags.Instance | BindingFlags.NonPublic)
				.GetValue(lifetime);
			if (registrations is not null)
			{
				var callbacks = registrations.GetType()
					.GetField("Callbacks", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
					.GetValue(registrations);
				Assert.Null(callbacks);
			}
			GC.KeepAlive(lifetime);
		}
	}
}
