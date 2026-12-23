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
	/// Generic.xaml first, then the registered libraries' in registration order. Only after those miss does a
	/// lookup activate eligible referenced libraries. Each dictionary is created the first time a lookup reaches it.
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public static class GenericResourceRegistry
	{
		static readonly object s_lock = new();
		static readonly object s_creationLock = new();
		static volatile Entry? s_application;
		static volatile Entry[] s_libraries = Array.Empty<Entry>();
		static volatile ReferencedLibrary[] s_referencedLibraries = Array.Empty<ReferencedLibrary>();
		static volatile bool s_hasEntries;

		/// <summary>Registers the factory that creates a Generic.xaml resource dictionary.</summary>
		/// <param name="factory">Creates the resource dictionary on first use. The dictionary is cached after successful creation.</param>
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

		/// <summary>Registers a deferred theme-library reference emitted by the XAML source generator.</summary>
		/// <param name="load">Loads the library's registration, if it is still available. May be called concurrently and must be idempotent.</param>
		/// <param name="sortedKeys">The referenced version's complete ordinal-sorted key list, or <see langword="null"/> if unknown. Do not modify the array.</param>
		public static void RegisterReferencedLibrary(Action load, string[]? sortedKeys)
		{
			ArgumentNullException.ThrowIfNull(load);
			lock (s_lock)
			{
				var libraries = new ReferencedLibrary[s_referencedLibraries.Length + 1];
				Array.Copy(s_referencedLibraries, libraries, s_referencedLibraries.Length);
				libraries[^1] = new ReferencedLibrary(load, sortedKeys);
				s_referencedLibraries = libraries;
				s_hasEntries = true;
			}
		}

		internal static bool TryGetApplicationGenericResource(string key, out object? value)
		{
			value = null;
			return s_application is { } application && application.TryGetValueAndSource(key, out value, out _);
		}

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

			var libraries = s_libraries;
			if (TryGetLibraryResource(libraries, 0, key, out value, out source))
				return true;

			// A referenced library can register more references when its module is loaded.
			for (int i = 0; ; i++)
			{
				var references = s_referencedLibraries;
				if (i >= references.Length)
					return false;
				references[i].TryLoad(key);
				var registered = s_libraries;
				if (TryGetLibraryResource(registered, libraries.Length, key, out value, out source))
					return true;
				libraries = registered;
			}
		}

		static bool TryGetLibraryResource(Entry[] libraries, int start, string key, [NotNullWhen(true)] out object? value, out ResourceDictionary? source)
		{
			for (int i = start; i < libraries.Length; i++)
			{
				if (libraries[i].TryGetValueAndSource(key, out value, out source))
					return true;
			}

			value = null;
			source = null;
			return false;
		}

		internal static void ResetForTests()
		{
			lock (s_lock)
			{
				s_application = null;
				s_libraries = Array.Empty<Entry>();
				s_referencedLibraries = Array.Empty<ReferencedLibrary>();
				s_hasEntries = false;
			}
		}

		sealed class ReferencedLibrary(Action load, string[]? sortedKeys)
		{
			[ThreadStatic] static HashSet<ReferencedLibrary>? s_loading;
			Action? _load = load;

			public void TryLoad(string key)
			{
				var activate = Volatile.Read(ref _load);
				if (activate is null || sortedKeys is not null && Array.BinarySearch(sortedKeys, key, StringComparer.Ordinal) < 0)
					return;

				// Loading a module can execute user code. The CLR serializes its initializer.
				var loading = s_loading ??= new();
				if (!loading.Add(this))
					return;
				try
				{
					activate();
					Volatile.Write(ref _load, null);
				}
				finally
				{
					loading.Remove(this);
				}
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

				// A factory can look up another dictionary while creating its own resources.
				lock (s_creationLock)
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
