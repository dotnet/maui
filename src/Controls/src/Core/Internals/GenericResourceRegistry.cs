#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>
	/// Holds the Generic.xaml resource dictionaries of the application and of the libraries it uses.
	/// </summary>
	/// <remarks>
	/// Resource lookups fall back to these dictionaries after <see cref="Application.Resources"/>: the application's
	/// Generic.xaml first, then the libraries' in registration order. Each dictionary is created the first time
	/// a lookup reaches it. The XAML source generator registers each Generic.xaml from a module initializer.
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public static class GenericResourceRegistry
	{
		static readonly object s_lock = new();
		static Entry? s_application;
		static Entry[] s_libraries = Array.Empty<Entry>();
		static volatile bool s_hasEntries;

		/// <summary>Registers the factory that creates a Generic.xaml resource dictionary.</summary>
		/// <param name="factory">Creates the resource dictionary. It is called at most once, on first use.</param>
		/// <param name="isApplication"><see langword="true"/> for the application's Generic.xaml, which is searched before the libraries'.</param>
		public static void Register(Func<ResourceDictionary> factory, bool isApplication)
		{
			if (factory is null)
				throw new ArgumentNullException(nameof(factory));

			lock (s_lock)
			{
				var entry = new Entry(factory);
				if (isApplication && s_application is null)
					s_application = entry;
				else
				{
					var libraries = new Entry[s_libraries.Length + 1];
					Array.Copy(s_libraries, libraries, s_libraries.Length);
					libraries[s_libraries.Length] = entry;
					s_libraries = libraries;
				}
				s_hasEntries = true;
			}
		}

		/// <summary>Gets the application's Generic.xaml resource dictionary.</summary>
		/// <remarks>The source generator uses it for <c>{StaticResource}</c> references it resolves at build time.</remarks>
		/// <exception cref="InvalidOperationException">No application Generic.xaml is registered.</exception>
		public static ResourceDictionary ApplicationResources
			=> s_application is { } entry && entry.TryGetResources(out var resources)
				? resources
				: throw new InvalidOperationException("The application's Generic.xaml resource dictionary is not available.");

		/// <summary>Gets a resource from the application's Generic.xaml, including its sourced and merged dictionaries.</summary>
		/// <param name="key">The resource key.</param>
		/// <exception cref="KeyNotFoundException">The dictionary and its merges do not contain the key.</exception>
		public static object GetApplicationResource(string key)
			=> ApplicationResources.TryGetValue(key, out var value)
				? value
				: throw new KeyNotFoundException($"The application's Generic.xaml does not contain the key '{key}'.");

		internal static bool TryGetValue(string key, [NotNullWhen(true)] out object? value)
			=> TryGetValueAndSource(key, out value, out _);

		internal static bool TryGetValueAndSource(string key, [NotNullWhen(true)] out object? value, out ResourceDictionary? source)
		{
			value = null;
			source = null;
			if (!s_hasEntries || key is null)
				return false;

			if (s_application is { } application && application.TryGetValueAndSource(key, out value, out source))
				return true;

			foreach (var library in s_libraries)
			{
				if (library.TryGetValueAndSource(key, out value, out source))
					return true;
			}

			return false;
		}

		internal static void ResetForTests()
		{
			lock (s_lock)
			{
				s_application = null;
				s_libraries = Array.Empty<Entry>();
				s_hasEntries = false;
			}
		}

		sealed class Entry(Func<ResourceDictionary> factory)
		{
			Func<ResourceDictionary>? _factory = factory;
			ResourceDictionary? _resources;
			bool _creating;

			public bool TryGetValueAndSource(string key, [NotNullWhen(true)] out object? value, out ResourceDictionary? source)
			{
				value = null;
				source = null;
				return TryGetResources(out var resources)
					&& resources.TryGetValueAndSource(key, out value!, out source!);
			}

			public bool TryGetResources([NotNullWhen(true)] out ResourceDictionary? resources)
			{
				resources = Volatile.Read(ref _resources);
				if (resources is not null)
					return true;

				lock (this)
				{
					resources = _resources;
					if (resources is not null)
						return true;

					// Lookups made while the dictionary is being created (its own {StaticResource}s) skip it.
					if (_creating)
						return false;

					_creating = true;
					try
					{
						resources = _factory!();
						_factory = null;
						Volatile.Write(ref _resources, resources);
					}
					finally
					{
						_creating = false;
					}
				}

				return resources is not null;
			}
		}
	}
}
