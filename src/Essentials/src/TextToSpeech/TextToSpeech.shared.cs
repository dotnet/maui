#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Interop;
using Debug = System.Diagnostics.Debug;

namespace Microsoft.Maui.Media
{
	/// <summary>
	/// The TextToSpeech API enables an application to utilize the built-in text-to-speech engines to speak back text from the device and also to query available languages that the engine can support.
	/// </summary>
	public interface ITextToSpeech
	{
		/// <summary>
		/// Gets a list of languages supported by text-to-speech.
		/// </summary>
		/// <returns>A collection of <see cref="Locale"/> objects with languages supported by text-to-speech on this device.</returns>
		[HybridAction("speech.locales", MainThread = true)]
		Task<IEnumerable<Locale>> GetLocalesAsync();

		/// <summary>
		/// Speaks the given text through the device's speech-to-text.
		/// </summary>
		/// <param name="text">The text to speak.</param>
		/// <param name="options">The options to use for speaking.</param>
		/// <param name="cancelToken">Optional cancellation token to stop speaking.</param>
		/// <returns>A <see cref="Task"/> object with the current status of the asynchronous operation.</returns>
		[HybridAction("speech.speak", MainThread = true, Interactive = true)]
		Task SpeakAsync(string text, SpeechOptions? options = default, CancellationToken cancelToken = default);
	}

	/// <summary>
	/// The TextToSpeech API enables an application to utilize the built-in text-to-speech engines to speak back text from the device and also to query available languages that the engine can support.
	/// </summary>
	/// <remarks>When using this on Android targeting Android 11 (R API 30) you must update your Android Manifest with queries that are used with the new package visibility requirements. See the conceptual docs for more information.</remarks>
	public static partial class TextToSpeech
	{
		/// <summary>
		/// Gets a list of languages supported by text-to-speech.
		/// </summary>
		/// <returns>A collection of <see cref="Locale"/> objects with languages supported by text-to-speech on this device.</returns>
		public static Task<IEnumerable<Locale>> GetLocalesAsync() =>
			Default.GetLocalesAsync();

		/// <summary>
		/// Speaks the given text through the device's speech-to-text.
		/// </summary>
		/// <param name="text">The text to speak.</param>
		/// <param name="cancelToken">Optional cancellation token to stop speaking.</param>
		/// <returns>A <see cref="Task"/> object with the current status of the asynchronous operation.</returns>
		public static Task SpeakAsync(string text, CancellationToken cancelToken = default) =>
			Default.SpeakAsync(text, default, cancelToken);

		/// <summary>
		/// Speaks the given text through the device's speech-to-text.
		/// </summary>
		/// <param name="text">The text to speak.</param>
		/// <param name="options">The options to use for speaking.</param>
		/// <param name="cancelToken">Optional cancellation token to stop speaking.</param>
		/// <returns>A <see cref="Task"/> object with the current status of the asynchronous operation.</returns>
		public static Task SpeakAsync(string text, SpeechOptions? options, CancellationToken cancelToken = default) =>
			Default.SpeakAsync(text, options, cancelToken);

		static ITextToSpeech? defaultImplementation;

		/// <summary>
		/// Provides the default implementation for static usage of this API.
		/// </summary>
		public static ITextToSpeech Default =>
			EssentialsImplementation.GetOrCreate(ref defaultImplementation, static () => new TextToSpeechImplementation());

		internal static void SetDefault(ITextToSpeech? implementation) =>
			EssentialsImplementation.Set(ref defaultImplementation, implementation);

		internal static List<string> SplitSpeak(string text, int max)
		{
			var parts = new List<string>();
			if (text.Length <= max)
			{
				// no need to split
				parts.Add(text);
			}
			else
			{
				var positionbegin = 0;
				var positionend = max;
				var position = positionbegin;

				var p = string.Empty;
				while (position != text.Length)
				{
					while (positionend > positionbegin)
					{
						if (positionend >= text.Length)
						{
							// we just need the rest of it
							p = text.Substring(positionbegin, text.Length - positionbegin);
							parts.Add(p);
							return parts;
						}

						var ch = text[positionend];
						if (char.IsWhiteSpace(ch) || char.IsPunctuation(ch))
						{
							p = text.Substring(positionbegin, positionend - positionbegin);
							break;
						}
						else if (positionend == positionbegin)
						{
							// no whitespace or punctuation found
							// grab the whole buffer (max)
							p = text.Substring(positionbegin, positionbegin + max);
							break;
						}

						positionend--;
					}

					Debug.WriteLine($"p             = {p}");
					Debug.WriteLine($"p.Length      = {p.Length}");
					Debug.WriteLine($"positionbegin = {positionbegin}");
					Debug.WriteLine($"positionend   = {positionend}");
					Debug.WriteLine($"position      = {position}");

					positionbegin = positionbegin + p.Length + 1;
					positionend = positionbegin + max;
					position = positionbegin;

					Debug.WriteLine($"------------------------------");
					Debug.WriteLine($"positionbegin = {positionbegin}");
					Debug.WriteLine($"positionend   = {positionend}");
					Debug.WriteLine($"position      = {position}");

					parts.Add(p);
				}
			}

			return parts;
		}
	}

	partial class TextToSpeechImplementation : ITextToSpeech
	{
		internal const float PitchMax = 2.0f;
		internal const float PitchDefault = 1.0f;
		internal const float PitchMin = 0.0f;

		internal const float VolumeMax = 1.0f;
		internal const float VolumeDefault = 0.5f;
		internal const float VolumeMin = 0.0f;

		internal const float RateMax = 2.0f;
		internal const float RateDefault = 1.0f;
		internal const float RateMin = 0.1f;

		internal static float NormalizeRate(float rate, float platformMin, float platformMax, float platformNormal)
		{
			const float min = RateMin, normal = RateDefault, max = RateMax;

			if (rate <= min)
			{
				return platformMin;
			}

			if (rate >= max)
			{
				return platformMax;
			}

			return rate <= normal
				? platformMin + ((rate - min) / (normal - min)) * (platformNormal - platformMin)
				: platformNormal + ((rate - normal) / (max - normal)) * (platformMax - platformNormal);
		}

		internal static string ProsodyRate(float rate)
		{
			// Map MAUI rate range [0.1, 2.0] to Windows SSML rate constants
			// 1.0 should be "medium" (normal speed)
			if (rate <= 0.25f)
			{
				return "x-slow";
			}

			if (rate <= 0.75f)
			{
				return "slow";
			}

			if (rate <= 1.25f)
			{
				return "medium";
			}

			if (rate <= 1.75f)
			{
				return "fast";
			}

			return "x-fast";
		}

		SemaphoreSlim? semaphore;

		public Task<IEnumerable<Locale>> GetLocalesAsync() =>
			PlatformGetLocalesAsync();

		public async Task SpeakAsync(string text, SpeechOptions? options = default, CancellationToken cancelToken = default)
		{
			if (string.IsNullOrEmpty(text))
				throw new ArgumentNullException(nameof(text), "Text cannot be null or empty string");

			if (options?.Volume.HasValue ?? false)
			{
				if (options.Volume.Value < VolumeMin || options.Volume.Value > VolumeMax)
					throw new ArgumentOutOfRangeException($"Volume must be >= {VolumeMin} and <= {VolumeMax}");
			}

			if (options?.Pitch.HasValue ?? false)
			{
				if (options.Pitch.Value < PitchMin || options.Pitch.Value > PitchMax)
					throw new ArgumentOutOfRangeException($"Pitch must be >= {PitchMin} and <= {PitchMin}");
			}

			if (options?.Rate.HasValue ?? false)
			{
				if (options.Rate.Value < RateMin || options.Rate.Value > RateMax)
					throw new ArgumentOutOfRangeException($"Rate must be >= {RateMin} and <= {RateMin}");
			}

			if (semaphore == null)
				semaphore = new SemaphoreSlim(1, 1);

			try
			{
				await semaphore.WaitAsync(cancelToken);
				await PlatformSpeakAsync(text, options, cancelToken);
			}
			finally
			{
				if (semaphore.CurrentCount == 0)
					semaphore.Release();
			}
		}
	}

	/// <summary>
	/// Represents a specific geographical, political, or cultural region.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Instances are normally obtained from <see cref="ITextToSpeech.GetLocalesAsync"/>. The constructor is
	/// public so that text-to-speech backends which live outside of .NET MAUI can implement
	/// <see cref="ITextToSpeech"/> and return values that .NET MAUI understands.
	/// </para>
	/// <para>
	/// The exact meaning of <see cref="Language"/>, <see cref="Country"/>, <see cref="Name"/> and <see cref="Id"/>
	/// is defined by the text-to-speech engine that produced the locale, so values are stored verbatim: they are
	/// not parsed, validated, trimmed, or case normalized. The only normalization performed is that
	/// <see langword="null"/> is converted to <see cref="string.Empty"/>, so every property is guaranteed to be
	/// non-<see langword="null"/>.
	/// </para>
	/// <para>
	/// Locales are immutable. Although values are stored verbatim, the built-in platform backends treat a
	/// property that is empty or entirely white-space as "not specified" and fall back accordingly — for
	/// example, an empty <see cref="Id"/> causes a voice to be selected from <see cref="Language"/> instead.
	/// </para>
	/// </remarks>
	public class Locale
	{
		/// <summary>
		/// Gets the language name or code.
		/// </summary>
		/// <remarks>
		/// <para>This value may vary between platforms and is never <see langword="null"/>; an unknown language is represented by <see cref="string.Empty"/>.</para>
		/// <para>
		/// For Android this used the ISO 639 alpha-2 or alpha-3 language code, or registered language subtags up to 8 alpha letters (for future enhancements).
		/// When a language has both an alpha-2 code and an alpha-3 code, the alpha-2 code must be used.
		/// </para>
		/// <para>For iOS and Windows this uses the BCP-47 language code.</para>
		/// </remarks>
		public string Language { get; }

		/// <summary>
		/// Gets the country/region name or code.
		/// </summary>
		/// <remarks>
		/// <para>This value may vary between platforms and is never <see langword="null"/>; an unknown or unused country is represented by <see cref="string.Empty"/>.</para>
		/// <para>For Android this used the ISO 3166 alpha-2 country/region code or UN M.49 numeric-3 area code.</para>
		/// <para>For iOS and Windows this field is not used and is <see cref="string.Empty"/>. On those platforms the region is already part of <see cref="Language"/> (for example <c>en-US</c>).</para>
		/// </remarks>
		public string Country { get; }

		/// <summary>
		/// Gets the display name of the locale.
		/// </summary>
		/// <remarks>This value is never <see langword="null"/>; engines that do not provide a display name report <see cref="string.Empty"/>.</remarks>
		public string Name { get; }

		/// <summary>
		/// Gets the unique identifier of the locale.
		/// </summary>
		/// <remarks>
		/// <para>This identifier is only meaningful to the text-to-speech engine that produced it and is never <see langword="null"/>; engines that do not expose an identifier report <see cref="string.Empty"/>.</para>
		/// <para>When this value is empty, platforms fall back to selecting a voice using <see cref="Language"/> and <see cref="Country"/>.</para>
		/// </remarks>
		public string Id { get; }

		/// <summary>
		/// Initializes a new instance of the <see cref="Locale"/> class.
		/// </summary>
		/// <param name="language">The language name or code, as described by <see cref="Language"/>.</param>
		/// <param name="country">The country name or code, as described by <see cref="Country"/>. Pass <see langword="null"/> when the language already carries the region, or when the engine does not report one.</param>
		/// <param name="name">The display name of the locale, as described by <see cref="Name"/>.</param>
		/// <param name="id">The engine specific identifier of the locale, as described by <see cref="Id"/>.</param>
		/// <remarks>
		/// No argument is required and none are validated. A <see langword="null"/> argument is normalized to
		/// <see cref="string.Empty"/>; every other value is stored exactly as supplied.
		/// </remarks>
		public Locale(string? language, string? country, string? name, string? id)
		{
			Language = language ?? string.Empty;
			Country = country ?? string.Empty;
			Name = name ?? string.Empty;
			Id = id ?? string.Empty;
		}
	}

	/// <summary>
	/// Represents options that can be used to influence the <see cref="ITextToSpeech"/> behavior.
	/// </summary>
	public class SpeechOptions
	{
		/// <summary>
		/// Gets or sets the locale to use with text-to-speech.
		/// </summary>
		/// <remarks>The <see cref="Locale.Language"/> property should match a <see cref="Locale.Language"/> value returned by <see cref="ITextToSpeech.GetLocalesAsync"/>.</remarks>
		public Locale? Locale { get; set; }

		/// <summary>
		/// The pitch to use when speaking.
		/// </summary>
		/// <remarks>This value should be between <c>0f</c> and <c>2.0f</c>.</remarks>
		public float? Pitch { get; set; }

		/// <summary>
		/// The volume to use when speaking.
		/// </summary>
		/// <remarks>This value should be between <c>0f</c> and <c>1.0f</c>.</remarks>
		public float? Volume { get; set; }

		/// <summary>
		/// The speech rate to use when speaking.
		/// </summary>
		/// <remarks>This value should be between <c>0.1f</c> and <c>2.0f</c>.</remarks>
		public float? Rate { get; set; }
	}
}
