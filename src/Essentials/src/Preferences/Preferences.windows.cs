using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using Microsoft.Maui.ApplicationModel;
using Windows.Storage;

using PreferencesDictionary = System.Collections.Concurrent.ConcurrentDictionary<string, System.Collections.Concurrent.ConcurrentDictionary<string, string>>;
using ShareNameDictionary = System.Collections.Concurrent.ConcurrentDictionary<string, string>;

namespace Microsoft.Maui.Storage
{
	class PreferencesImplementation : IPreferences
	{
		readonly IPreferences _preferences;

		public PreferencesImplementation()
		{
			_preferences = AppInfoUtils.IsPackagedApp
				? new PackagedPreferencesImplementation()
				: new UnpackagedPreferencesImplementation();
		}

		public bool ContainsKey(string key, string sharedName) =>
			_preferences.ContainsKey(key, sharedName);

		public void Remove(string key, string sharedName) =>
			_preferences.Remove(key, sharedName);

		public void Clear(string sharedName) =>
			_preferences.Clear(sharedName);

		public void Set<T>(string key, T value, string sharedName) =>
			_preferences.Set<T>(key, value, sharedName);

		public T Get<T>(string key, T defaultValue, string sharedName) =>
			_preferences.Get<T>(key, defaultValue, sharedName);
	}

	class PackagedPreferencesImplementation : IPreferences
	{
		static readonly object locker = new object();

		public bool ContainsKey(string key, string sharedName)
		{
			lock (locker)
			{
				var appDataContainer = GetApplicationDataContainer(sharedName);
				return appDataContainer.Values.ContainsKey(key);
			}
		}

		public void Remove(string key, string sharedName)
		{
			lock (locker)
			{
				var appDataContainer = GetApplicationDataContainer(sharedName);
				if (appDataContainer.Values.ContainsKey(key))
					appDataContainer.Values.Remove(key);
			}
		}

		public void Clear(string sharedName)
		{
			lock (locker)
			{
				var appDataContainer = GetApplicationDataContainer(sharedName);
				appDataContainer.Values.Clear();
			}
		}

		public void Set<T>(string key, T value, string sharedName)
		{
			if (typeof(T).IsEnum)
			{
				Set(key, Preferences.EnumToInt64(value), sharedName);
				return;
			}

			Preferences.CheckIsSupportedType<T>();

			lock (locker)
			{
				var appDataContainer = GetApplicationDataContainer(sharedName);

				if (value == null)
				{
					if (appDataContainer.Values.ContainsKey(key))
						appDataContainer.Values.Remove(key);
					return;
				}

				if (value is DateTime dt)
				{
					appDataContainer.Values[key] = dt.ToBinary();
				}
				else if (value is DateTimeOffset dto)
				{
					appDataContainer.Values[key] = dto.ToString("O");
				}
				else
				{
					appDataContainer.Values[key] = value;
				}
			}
		}

		public T Get<T>(string key, T defaultValue, string sharedName)
		{
			lock (locker)
			{
				var appDataContainer = GetApplicationDataContainer(sharedName);
				if (appDataContainer.Values.ContainsKey(key))
				{
					var tempValue = appDataContainer.Values[key];
					if (tempValue != null)
					{
						// New enum writes use Int64. The existing cast below still reads legacy underlying values.
						if (tempValue is long enumValue && typeof(T).IsEnum)
							return (T)Enum.ToObject(typeof(T), enumValue);

						if (defaultValue is DateTime dt)
						{
							return (T)(object)DateTime.FromBinary((long)tempValue);
						}
						else if (defaultValue is DateTimeOffset dto)
						{
							if (DateTimeOffset.TryParse((string)tempValue, out var dateTimeOffset))
							{
								return (T)(object)dateTimeOffset;
							}
						}
						else
						{
							return (T)tempValue;
						}
					}
				}
			}

			return defaultValue;
		}

		static ApplicationDataContainer GetApplicationDataContainer(string sharedName)
		{
			var localSettings = ApplicationData.Current.LocalSettings;
			if (string.IsNullOrWhiteSpace(sharedName))
				return localSettings;

			if (!localSettings.Containers.ContainsKey(sharedName))
				localSettings.CreateContainer(sharedName, ApplicationDataCreateDisposition.Always);

			return localSettings.Containers[sharedName];
		}
	}

	class UnpackagedPreferencesImplementation : IPreferences
	{
		static readonly string AppPreferencesPath = Path.Combine(FileSystem.AppDataDirectory, "..", "Settings", "preferences.dat");

		// Serializes file access within the process; concurrent saves to the same file would otherwise fail.
		static readonly object FileLock = new();

		readonly PreferencesDictionary _preferences = new();
		readonly string _preferencesPath;

		// Save() rewrites the whole file, so calls that don't change anything skip it. A call may only
		// skip when no other change is in flight and the last change reached the disk, so a skipped
		// call can't hide another thread's change or an earlier change whose Save() threw.
		int _changesInFlight;
		long _changeVersion;
		long _savedVersion;

		public UnpackagedPreferencesImplementation()
			: this(AppPreferencesPath)
		{
		}

		internal UnpackagedPreferencesImplementation(string preferencesPath)
		{
			_preferencesPath = preferencesPath ?? throw new ArgumentNullException(nameof(preferencesPath));

			Load();

			_preferences.GetOrAdd(string.Empty, _ => new ShareNameDictionary());
		}

		public bool ContainsKey(string key, string sharedName = null)
		{
			if (_preferences.TryGetValue(CleanSharedName(sharedName), out var inner))
			{
				return inner.ContainsKey(key);
			}

			return false;
		}

		public void Remove(string key, string sharedName = null)
		{
			if (_preferences.TryGetValue(CleanSharedName(sharedName), out var inner))
			{
				if (!inner.ContainsKey(key) && !HasUnsavedChanges)
					return;

				BeginChange();
				inner.TryRemove(key, out _);
				Save();
			}
		}

		public void Clear(string sharedName = null)
		{
			if (_preferences.TryGetValue(CleanSharedName(sharedName), out var prefs))
			{
				if (prefs.IsEmpty && !HasUnsavedChanges)
					return;

				BeginChange();
				prefs.Clear();
				Save();
			}
		}

		public void Set<T>(string key, T value, string sharedName = null)
		{
			if (typeof(T).IsEnum)
			{
				Set(key, Preferences.EnumToInt64(value), sharedName);
				return;
			}

			Preferences.CheckIsSupportedType<T>();

			var prefs = _preferences.GetOrAdd(CleanSharedName(sharedName), _ => new ShareNameDictionary());

			if (value is null)
			{
				if (!prefs.ContainsKey(key) && !HasUnsavedChanges)
					return;

				BeginChange();
				prefs.TryRemove(key, out _);
			}
			else
			{
				var stringValue = FormatValue(value);

				if (prefs.TryGetValue(key, out var existing) && existing == stringValue && !HasUnsavedChanges)
					return;

				BeginChange();
				prefs[key] = stringValue;
			}

			Save();
		}

		static string FormatValue<T>(T value)
		{
			// The (U)(object) casts are removed by the JIT for value types, so these don't box.
			if (typeof(T) == typeof(string))
				return (string)(object)value;
			if (typeof(T) == typeof(int))
				return ((int)(object)value).ToString(CultureInfo.InvariantCulture);
			if (typeof(T) == typeof(bool))
				return ((bool)(object)value).ToString(CultureInfo.InvariantCulture);
			if (typeof(T) == typeof(long))
				return ((long)(object)value).ToString(CultureInfo.InvariantCulture);
			if (typeof(T) == typeof(double))
				return ((double)(object)value).ToString(CultureInfo.InvariantCulture);
			if (typeof(T) == typeof(float))
				return ((float)(object)value).ToString(CultureInfo.InvariantCulture);
			if (typeof(T) == typeof(DateTime))
				return ((DateTime)(object)value).ToBinary().ToString(CultureInfo.InvariantCulture);
			if (typeof(T) == typeof(DateTimeOffset))
				return ((DateTimeOffset)(object)value).ToString("O");

			return string.Format(CultureInfo.InvariantCulture, "{0}", value);
		}

		public T Get<T>(string key, T defaultValue, string sharedName = null)
		{
			if (typeof(T).IsEnum)
				return (T)Enum.ToObject(typeof(T), Get(key, Preferences.EnumToInt64(defaultValue), sharedName));

			if (_preferences.TryGetValue(CleanSharedName(sharedName), out var inner))
			{
				if (inner.TryGetValue(key, out var value) && value is not null)
				{
					if (defaultValue is DateTime dt)
					{
						// long for the .NET 9+ format
						if (long.TryParse(value, CultureInfo.InvariantCulture, out var longValue))
							return (T)(object)DateTime.FromBinary(longValue);
						// DateTime string for the .NET 8 format
						if (DateTime.TryParse(value, CultureInfo.InvariantCulture, out var datetimeValue))
							return (T)(object)datetimeValue;
					}
					else if (defaultValue is DateTimeOffset dto)
					{
						if (DateTimeOffset.TryParse((string)value, CultureInfo.InvariantCulture, out var dateTimeOffset))
						{
							return (T)(object)dateTimeOffset;
						}
					}

					try
					{
						return (T)Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture);
					}
					catch (FormatException)
					{
						// bad get, fall back to default
					}
				}
			}

			return defaultValue;
		}

		void Load()
		{
			lock (FileLock)
			{
				if (!File.Exists(_preferencesPath))
					return;

				try
				{
					using var stream = File.OpenRead(_preferencesPath);

					PreferencesDictionary readPreferences = JsonSerializer.Deserialize(stream, PreferencesJsonSerializerContext.Default.PreferencesDictionary);

					if (readPreferences != null)
					{
						_preferences.Clear();
						foreach (var pair in readPreferences)
							_preferences.TryAdd(pair.Key, pair.Value);
					}
				}
				catch (JsonException)
				{
					// if deserialization fails proceed with empty settings
				}
			}
		}

		// Called after reading _preferences. A change becomes visible there only after it is counted in
		// _changesInFlight, and its version is bumped before it stops being counted. The full fence keeps
		// the earlier dictionary read (a plain load for in-place value updates) ordered before these reads.
		bool HasUnsavedChanges
		{
			get
			{
				Interlocked.MemoryBarrier();
				return Volatile.Read(ref _changesInFlight) != 0 ||
					Volatile.Read(ref _savedVersion) != Volatile.Read(ref _changeVersion);
			}
		}

		// Call before changing _preferences. The matching Save() ends the change.
		void BeginChange() => Interlocked.Increment(ref _changesInFlight);

		void Save()
		{
			try
			{
				// Every change is applied to _preferences before this increment, so a successful write
				// below includes all changes up to this version.
				var version = Interlocked.Increment(ref _changeVersion);

				var dir = Path.GetDirectoryName(AppPreferencesPath);
				Directory.CreateDirectory(dir);

				using (var stream = File.Create(AppPreferencesPath))
				{
					JsonSerializer.Serialize(stream, _preferences, PreferencesJsonSerializerContext.Default.PreferencesDictionary);
				}

				var saved = Volatile.Read(ref _savedVersion);
				while (saved < version)
				{
					var previous = Interlocked.CompareExchange(ref _savedVersion, version, saved);
					if (previous == saved)
						break;
					saved = previous;
				}
			}
			finally
			{
				Interlocked.Decrement(ref _changesInFlight);
			}
		}

		static string CleanSharedName(string sharedName) =>
			string.IsNullOrEmpty(sharedName) ? string.Empty : sharedName;
	}
}

[JsonSerializable(typeof(PreferencesDictionary), TypeInfoPropertyName = nameof(PreferencesDictionary))]
internal partial class PreferencesJsonSerializerContext : JsonSerializerContext
{
}
