#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Extensions.Logging;

namespace Microsoft.Maui
{
	/// <inheritdoc cref="IFontRegistrar"/>
	public partial class FontRegistrar : IFontRegistrar
	{
		// Reference-typed values avoid Dictionary<__Canon, ValueTuple<...>> instantiations under Native AOT.
		readonly Dictionary<string, RegisteredFont> _embeddedFonts = new(StringComparer.Ordinal);
		readonly Dictionary<string, RegisteredFont> _nativeFonts = new(StringComparer.Ordinal);
		readonly Dictionary<string, string?> _fontLookupCache = new(StringComparer.Ordinal);
		readonly IServiceProvider? _serviceProvider;

		IEmbeddedFontLoader _fontLoader;

		/// <summary>
		/// Creates a new instance of <see cref="FontRegistrar"/>.
		/// </summary>
		/// <param name="fontLoader">An instance of <see cref="IEmbeddedFontLoader"/> that is responsible for actually loading fonts.</param>
		/// <param name="serviceProvider">A reference to the app <see cref="IServiceProvider"/>.
		/// Typically this should be provided through dependency injection for logging purposes, otherwise can be ignored.</param>
		public FontRegistrar(IEmbeddedFontLoader fontLoader, IServiceProvider? serviceProvider = null)
		{
			_fontLoader = fontLoader;
			_serviceProvider = serviceProvider;
		}

		/// <inheritdoc/>
		public void Register(string filename, string? alias, Assembly assembly)
		{
			var registeredFont = new RegisteredFont(filename, alias, assembly);
			_embeddedFonts[filename] = registeredFont;

			if (!string.IsNullOrWhiteSpace(alias))
				_embeddedFonts[alias!] = registeredFont;
		}

		/// <inheritdoc/>
		public void Register(string filename, string? alias)
		{
			var registeredFont = new RegisteredFont(filename, alias, null);
			_nativeFonts[filename] = registeredFont;

			if (!string.IsNullOrWhiteSpace(alias))
				_nativeFonts[alias!] = registeredFont;
		}

		/// <inheritdoc/>
		public string? GetFont(string font)
		{
			if (_fontLookupCache.TryGetValue(font, out var foundResult))
				return foundResult;

			try
			{
				if (_embeddedFonts.TryGetValue(font, out var foundFont))
				{
					using var stream = GetEmbeddedResourceStream(foundFont);

					return LoadEmbeddedFont(font, foundFont.Filename, foundFont.Alias, stream);
				}
				else if (_nativeFonts.TryGetValue(font, out var foundNativeFont))
				{
#if WINDOWS
					return _fontLookupCache[font] = LoadNativeAppFont(font, foundNativeFont.Filename, foundNativeFont.Alias);
#else
					return LoadNativeAppFont(font, foundNativeFont.Filename, foundNativeFont.Alias);
#endif
				}
			}
			catch (Exception ex)
			{
				_serviceProvider?.CreateLogger<FontRegistrar>()?.LogWarning(ex, "Unable to load font '{Font}'.", font);
			}

			return _fontLookupCache[font] = null;
		}

		string? LoadFileSystemFont(string cacheKey, string filename, string? alias)
		{
			var font = new EmbeddedFont { FontName = filename };

			if (_fontLoader == null)
				throw new InvalidOperationException("Font loader was not set on the font registrar.");

			var result = _fontLoader.LoadFont(font);

			return _fontLookupCache[cacheKey] = result;
		}

		string? LoadEmbeddedFont(string cacheKey, string filename, string? alias, Stream stream)
		{
			var font = new EmbeddedFont { FontName = filename, ResourceStream = stream };

			if (_fontLoader == null)
				throw new InvalidOperationException("Font loader was not set on the font registrar.");

			var result = _fontLoader.LoadFont(font);

			return _fontLookupCache[cacheKey] = result;
		}

		static Stream GetEmbeddedResourceStream(RegisteredFont embeddedFont)
		{
			var assembly = embeddedFont.Assembly!;
			var resourceNames = assembly.GetManifestResourceNames();
			var searchName = "." + embeddedFont.Filename;

			foreach (var name in resourceNames)
			{
				if (name.EndsWith(searchName, StringComparison.CurrentCultureIgnoreCase))
					return assembly.GetManifestResourceStream(name)!;
			}

			throw new FileNotFoundException($"Resource ending with {embeddedFont.Filename} not found.");
		}

		sealed class RegisteredFont
		{
			public RegisteredFont(string filename, string? alias, Assembly? assembly)
			{
				Filename = filename;
				Alias = alias;
				Assembly = assembly;
			}

			public string Filename { get; }

			public string? Alias { get; }

			public Assembly? Assembly { get; }
		}
	}
}