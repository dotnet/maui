using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Foundation;
using ObjCRuntime;

namespace Microsoft.Maui.Storage
{
	class PreferencesImplementation : IPreferences
	{
		static readonly object locker = new object();
		static readonly NativeHandle objectForKeySelector = Selector.GetHandle("objectForKey:");

		// Callers can supply arbitrary suite names; bound the number of native peers we retain.
		static (string Name, NSUserDefaults Defaults)[] cachedSuites;
		static int nextSuiteSlot;

		public bool ContainsKey(string key, string sharedName)
		{
			lock (locker)
			{
				return HasValue(GetUserDefaults(sharedName), key);
			}
		}

		public void Remove(string key, string sharedName)
		{
			lock (locker)
			{
				var userDefaults = GetUserDefaults(sharedName);
				if (HasValue(userDefaults, key))
					userDefaults.RemoveObject(key);
			}
		}

		public void Clear(string sharedName)
		{
			lock (locker)
			{
				var userDefaults = GetUserDefaults(sharedName);
				var items = userDefaults.ToDictionary();

				foreach (var item in items.Keys)
				{
					if (item is NSString nsString)
						userDefaults.RemoveObject(nsString);
				}
			}
		}

		public void Set<T>(string key, T value, string sharedName)
		{
			var type = typeof(T);
			if (type.IsEnum)
			{
				Set(key, Preferences.EnumToInt64(value), sharedName);
				return;
			}

			Preferences.CheckIsSupportedType<T>();

			lock (locker)
			{
				var userDefaults = GetUserDefaults(sharedName);
				if (type == typeof(string))
				{
					var text = (string)(object)value;
					if (text != null)
						userDefaults.SetString(text, key);
					else if (HasValue(userDefaults, key))
						userDefaults.RemoveObject(key);
				}
				else if (type == typeof(int))
					userDefaults.SetInt((int)(object)value, key);
				else if (type == typeof(bool))
					userDefaults.SetBool((bool)(object)value, key);
				else if (type == typeof(long))
					userDefaults.SetString(((long)(object)value).ToString(CultureInfo.InvariantCulture), key);
				else if (type == typeof(double))
					userDefaults.SetDouble((double)(object)value, key);
				else if (type == typeof(float))
					userDefaults.SetFloat((float)(object)value, key);
				else if (type == typeof(DateTime))
					userDefaults.SetString(((DateTime)(object)value).ToBinary().ToString(CultureInfo.InvariantCulture), key);
				else if (type == typeof(DateTimeOffset))
					userDefaults.SetString(((DateTimeOffset)(object)value).ToString("O"), key);
			}
		}

		public T Get<T>(string key, T defaultValue, string sharedName)
		{
			var type = typeof(T);
			if (type.IsEnum)
				return (T)Enum.ToObject(type, Get(key, Preferences.EnumToInt64(defaultValue), sharedName));

			lock (locker)
			{
				var userDefaults = GetUserDefaults(sharedName);

				// Keep Foundation's conversions, including values written under a different type.
				// Only check existence when the native result could also mean a missing key.
				if (type == typeof(int))
				{
					var value = (int)(nint)userDefaults.IntForKey(key);
					return value != 0 || HasValue(userDefaults, key) ? (T)(object)value : defaultValue;
				}
				if (type == typeof(bool))
				{
					var value = userDefaults.BoolForKey(key);
					return value || HasValue(userDefaults, key) ? (T)(object)value : defaultValue;
				}
				if (type == typeof(double))
				{
					var value = userDefaults.DoubleForKey(key);
					return value != 0 || HasValue(userDefaults, key) ? (T)(object)value : defaultValue;
				}
				if (type == typeof(float))
				{
					var value = userDefaults.FloatForKey(key);
					return value != 0 || HasValue(userDefaults, key) ? (T)(object)value : defaultValue;
				}
				if (type == typeof(string) || type == typeof(long) || type == typeof(DateTime) || type == typeof(DateTimeOffset))
				{
					var text = userDefaults.StringForKey(key);
					if (text == null && !HasValue(userDefaults, key))
						return defaultValue;

					if (type == typeof(string))
						return (T)(object)text;
					if (type == typeof(long))
						return (T)(object)Convert.ToInt64(text, CultureInfo.InvariantCulture);
					if (type == typeof(DateTime))
						return (T)(object)DateTime.FromBinary(Convert.ToInt64(text, CultureInfo.InvariantCulture));
					if (DateTimeOffset.TryParse(text, out var value))
						return (T)(object)value;

					return (T)(object)null;
				}

				if (!HasValue(userDefaults, key))
					return defaultValue;

				// Nullable defaults read the stored value only when the default has a value, as before.
				// The JIT elides (T)(object) round-trips between identical types, so these don't box.
				if (type == typeof(int?))
					return (T)(object)(((int?)(object)defaultValue).HasValue ? (int)(nint)userDefaults.IntForKey(key) : (int?)null);
				if (type == typeof(bool?))
					return (T)(object)(((bool?)(object)defaultValue).HasValue ? userDefaults.BoolForKey(key) : (bool?)null);
				if (type == typeof(long?))
					return (T)(object)(((long?)(object)defaultValue).HasValue ? Convert.ToInt64(userDefaults.StringForKey(key), CultureInfo.InvariantCulture) : (long?)null);
				if (type == typeof(double?))
					return (T)(object)(((double?)(object)defaultValue).HasValue ? userDefaults.DoubleForKey(key) : (double?)null);
				if (type == typeof(float?))
					return (T)(object)(((float?)(object)defaultValue).HasValue ? userDefaults.FloatForKey(key) : (float?)null);
				if (type == typeof(DateTime?))
					return (T)(object)(((DateTime?)(object)defaultValue).HasValue ? DateTime.FromBinary(Convert.ToInt64(userDefaults.StringForKey(key), CultureInfo.InvariantCulture)) : (DateTime?)null);
				if (type == typeof(DateTimeOffset?))
				{
					DateTimeOffset? result = ((DateTimeOffset?)(object)defaultValue).HasValue && DateTimeOffset.TryParse(userDefaults.StringForKey(key), out var parsed) ? parsed : null;
					return (T)(object)result;
				}

				// Reference-typed T (e.g. object) receives a supported value boxed in the default; the result must be boxed.
				object boxedValue = defaultValue switch
				{
					int => (int)(nint)userDefaults.IntForKey(key),
					bool => userDefaults.BoolForKey(key),
					long => Convert.ToInt64(userDefaults.StringForKey(key), CultureInfo.InvariantCulture),
					double => userDefaults.DoubleForKey(key),
					float => userDefaults.FloatForKey(key),
					DateTime => DateTime.FromBinary(Convert.ToInt64(userDefaults.StringForKey(key), CultureInfo.InvariantCulture)),
					DateTimeOffset when DateTimeOffset.TryParse(userDefaults.StringForKey(key), out var offset) => offset,
					string => userDefaults.StringForKey(key),
					_ => null,
				};
				return (T)boxedValue;
			}
		}

		static NSUserDefaults GetUserDefaults(string sharedName)
		{
			if (string.IsNullOrWhiteSpace(sharedName))
				return NSUserDefaults.StandardUserDefaults;

			var suites = cachedSuites ??= new (string, NSUserDefaults)[8];
			foreach (var (name, defaults) in suites)
			{
				if (name == sharedName)
					return defaults;
			}

			var suite = new NSUserDefaults(sharedName, NSUserDefaultsType.SuiteName);
			// An evicted peer can still be in use by a reentrant defaults callback.
			suites[nextSuiteSlot] = (sharedName, suite);
			nextSuiteSlot = (nextSuiteSlot + 1) % suites.Length;
			return suite;
		}

		static bool HasValue(NSUserDefaults userDefaults, string key)
		{
			ArgumentNullException.ThrowIfNull(key);
			var nativeKey = NSString.CreateNative(key);
			try
			{
				// SAFETY: Both native objects stay live to the end of this call. The borrowed result is only compared with nil.
				return unsafe (ObjectForKey(userDefaults.Handle, objectForKeySelector, nativeKey)) != NativeHandle.Zero;
			}
			finally
			{
				GC.KeepAlive(userDefaults);
				NSString.ReleaseNative(nativeKey);
			}
		}

		/// <safety>The receiver must be a live NSUserDefaults and the key a live NSString. The selector must be objectForKey:.</safety>
		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static unsafe extern NativeHandle ObjectForKey(NativeHandle receiver, NativeHandle selector, NativeHandle key);
	}
}
