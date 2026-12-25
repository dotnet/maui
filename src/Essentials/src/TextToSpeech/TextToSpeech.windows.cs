using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;

namespace Microsoft.Maui.Media
{
	partial class TextToSpeechImplementation : ITextToSpeech
	{
		Task<IEnumerable<Locale>> PlatformGetLocalesAsync() =>
			Task.FromResult(SpeechSynthesizer.AllVoices.Select(v => new Locale(v.Language, null, v.DisplayName, v.Id)));

		async Task PlatformSpeakAsync(string text, SpeechOptions options, CancellationToken cancelToken = default)
		{
			var tcsUtterance = new TaskCompletionSource<bool>();

			try
			{
				var player = new MediaPlayer();

				var ssml = GetSpeakParametersSSMLProsody(text, options);

				var speechSynthesizer = new SpeechSynthesizer();

				if (!string.IsNullOrWhiteSpace(options?.Locale?.Id))
				{
					var voiceInfo = SpeechSynthesizer.AllVoices.FirstOrDefault(v => v.Id == options.Locale.Id) ?? SpeechSynthesizer.DefaultVoice;
					speechSynthesizer.Voice = voiceInfo;
				}

				var stream = await speechSynthesizer.SynthesizeSsmlToStreamAsync(ssml);

				player.MediaEnded += PlayerMediaEnded;
				player.Source = MediaSource.CreateFromStream(stream, stream.ContentType);
				player.Play();

				void OnCancel()
				{
					player.PlaybackSession.PlaybackRate = 0;
					tcsUtterance.TrySetResult(true);
				}

				using (cancelToken.Register(OnCancel))
				{
					await tcsUtterance.Task;
				}

				player.MediaEnded -= PlayerMediaEnded;
				player.Dispose();

				void PlayerMediaEnded(MediaPlayer sender, object args)
				{
					tcsUtterance.TrySetResult(true);
				}
			}
			catch (Exception ex)
			{
				Debug.WriteLine("Unable to playback stream: " + ex);
				tcsUtterance.TrySetException(ex);
			}
		}

		internal static string GetSpeakParametersSSMLProsody(string text, SpeechOptions options)
		{
			var volume = "default";
			var pitch = "default";
			var rate = "medium";

			// Look for the specified language, otherwise the default voice
			var locale = string.IsNullOrWhiteSpace(options?.Locale?.Language)
				? SpeechSynthesizer.DefaultVoice.Language
				: options.Locale.Language;

			if (options?.Volume.HasValue ?? false)
				volume = (options.Volume.Value * 100f).ToString(CultureInfo.InvariantCulture);

			if (options?.Pitch.HasValue ?? false)
				pitch = ProsodyPitch(options.Pitch);

			if (options?.Rate.HasValue ?? false)
				rate = ProsodyRate(options.Rate.Value);

			const string synthesisNamespace = "http://www.w3.org/2001/10/synthesis";
			var ssml = new StringBuilder();
			using (var writer = XmlWriter.Create(ssml, new XmlWriterSettings
			{
				OmitXmlDeclaration = true,
				NewLineHandling = NewLineHandling.Entitize
			}))
			{
				writer.WriteStartElement("speak", synthesisNamespace);
				writer.WriteAttributeString("version", "1.0");
				writer.WriteAttributeString("xml", "lang", null, locale);
				writer.WriteStartElement("prosody", synthesisNamespace);
				writer.WriteAttributeString("pitch", pitch);
				writer.WriteAttributeString("rate", rate);
				writer.WriteAttributeString("volume", volume);
				writer.WriteString(text);
				writer.WriteEndElement();
				writer.WriteEndElement();
			}

			return ssml.ToString();
		}

		static string ProsodyPitch(float? pitch)
		{
			if (!pitch.HasValue)
				return "default";

			if (pitch.Value <= 0.25f)
				return "x-low";
			else if (pitch.Value > 0.25f && pitch.Value <= 0.75f)
				return "low";
			else if (pitch.Value > 0.75f && pitch.Value <= 1.25f)
				return "medium";
			else if (pitch.Value > 1.25f && pitch.Value <= 1.75f)
				return "high";
			else if (pitch.Value > 1.75f)
				return "x-high";

			return "default";
		}
	}
}
