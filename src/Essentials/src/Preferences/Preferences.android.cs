using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using Android.App;
using Android.Content;
using Android.Preferences;

namespace Microsoft.Maui.Storage
{
	class PreferencesImplementation : IPreferences
	{
		readonly object locker = new object();

		public bool ContainsKey(string key, string sharedName)
		{
			lock (locker)
			{
				return GetSharedPreferences(sharedName).Contains(key);
			}
		}

		public void Remove(string key, string sharedName)
		{
			lock (locker)
			{
				using (var editor = GetSharedPreferences(sharedName).Edit())
				{
					editor.Remove(key).Apply();
				}
			}
		}

		public void Clear(string sharedName)
		{
			lock (locker)
			{
				using (var editor = GetSharedPreferences(sharedName).Edit())
				{
					editor.Clear().Apply();
				}
			}
		}

		public void Set<T>(string key, T value, string sharedName)
		{
			if (typeof(T).IsEnum)
			{
				Set(key, EnumStorage<T>.ToInt64(value), sharedName);
				return;
			}

			Preferences.CheckIsSupportedType<T>();

			lock (locker)
			{
				using (var editor = GetSharedPreferences(sharedName).Edit())
				{
					if (value == null)
					{
						editor.Remove(key);
					}
					else
					{
						switch (value)
						{
							case string s:
								editor.PutString(key, s);
								break;
							case int i:
								editor.PutInt(key, i);
								break;
							case bool b:
								editor.PutBoolean(key, b);
								break;
							case long l:
								editor.PutLong(key, l);
								break;
							case double d:
								var valueString = Convert.ToString(d, CultureInfo.InvariantCulture);
								editor.PutString(key, valueString);
								break;
							case float f:
								editor.PutFloat(key, f);
								break;
							case DateTime dt:
								editor.PutLong(key, dt.ToBinary());
								break;
							case DateTimeOffset dt:
								editor.PutString(key, dt.ToString("O"));
								break;
						}
					}
					editor.Apply();
				}
			}
		}

		public T Get<T>(string key, T defaultValue, string sharedName)
		{
			if (typeof(T).IsEnum)
				return EnumStorage<T>.FromInt64(Get(key, EnumStorage<T>.ToInt64(defaultValue), sharedName));

			lock (locker)
			{
				var sharedPreferences = GetSharedPreferences(sharedName);

				if (typeof(T) == typeof(int))
					return (T)(object)sharedPreferences.GetInt(key, (int)(object)defaultValue);
				if (typeof(T) == typeof(bool))
					return (T)(object)sharedPreferences.GetBoolean(key, (bool)(object)defaultValue);
				if (typeof(T) == typeof(long))
					return (T)(object)sharedPreferences.GetLong(key, (long)(object)defaultValue);
				if (typeof(T) == typeof(double))
					return (T)(object)(GetDouble(sharedPreferences, key) ?? (double)(object)defaultValue);
				if (typeof(T) == typeof(float))
					return (T)(object)sharedPreferences.GetFloat(key, (float)(object)defaultValue);
				if (typeof(T) == typeof(string))
					return (T)(object)sharedPreferences.GetString(key, (string)(object)defaultValue);
				if (typeof(T) == typeof(DateTime))
					return (T)(object)GetDateTime(sharedPreferences, key, (DateTime)(object)defaultValue);
				if (typeof(T) == typeof(DateTimeOffset))
					return (T)(object)(GetDateTimeOffset(sharedPreferences, key, (DateTimeOffset)(object)defaultValue)
						?? throw new NullReferenceException());

				return GetByDefaultValue(sharedPreferences, key, defaultValue);
			}
		}

		// Preserve runtime-type dispatch for callers such as Get<object>(key, 0).
		static T GetByDefaultValue<T>(ISharedPreferences preferences, string key, T defaultValue) =>
			(T)(defaultValue switch
			{
				int i => (object)preferences.GetInt(key, i),
				bool b => preferences.GetBoolean(key, b),
				long l => preferences.GetLong(key, l),
				double => (object)GetDouble(preferences, key) ?? defaultValue,
				float f => preferences.GetFloat(key, f),
				DateTime dt => GetDateTime(preferences, key, dt),
				DateTimeOffset dto => GetDateTimeOffset(preferences, key, dto),
				string or null => preferences.GetString(key, defaultValue as string),
				_ => null,
			});

		static double? GetDouble(ISharedPreferences preferences, string key)
		{
			var savedDouble = preferences.GetString(key, null);
			if (string.IsNullOrWhiteSpace(savedDouble))
				return null;

			if (double.TryParse(savedDouble, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var value))
				return value;

			var maxString = Convert.ToString(double.MaxValue, CultureInfo.InvariantCulture);
			return savedDouble.Equals(maxString, StringComparison.Ordinal) ? double.MaxValue : double.MinValue;
		}

		static DateTime GetDateTime(ISharedPreferences preferences, string key, DateTime defaultValue) =>
			DateTime.FromBinary(preferences.GetLong(key, defaultValue.ToBinary()));

		static DateTimeOffset? GetDateTimeOffset(ISharedPreferences preferences, string key, DateTimeOffset defaultValue)
		{
			var saved = preferences.GetString(key, null);
			if (saved is null)
				return defaultValue;

			// Preserve the old null parse result for boxed defaults.
			return DateTimeOffset.TryParse(saved, out var value) ? value : null;
		}

		static class EnumStorage<T>
		{
			static readonly TypeCode s_typeCode = Type.GetTypeCode(typeof(T));

			internal static long ToInt64(T value)
			{
				unsafe
				{
					// SAFETY: Only called for enums, and each cast uses the actual underlying type of T.
					return s_typeCode switch
					{
						TypeCode.SByte => Unsafe.As<T, sbyte>(ref value),
						TypeCode.Byte => Unsafe.As<T, byte>(ref value),
						TypeCode.Int16 => Unsafe.As<T, short>(ref value),
						TypeCode.UInt16 => Unsafe.As<T, ushort>(ref value),
						TypeCode.Int32 => Unsafe.As<T, int>(ref value),
						TypeCode.UInt32 => Unsafe.As<T, uint>(ref value),
						TypeCode.Int64 => Unsafe.As<T, long>(ref value),
						TypeCode.UInt64 => unchecked((long)Unsafe.As<T, ulong>(ref value)),
						_ => throw new NotSupportedException($"Preferences using '{typeof(T)}' type is not supported"),
					};
				}
			}

			internal static T FromInt64(long value)
			{
				unsafe
				{
					// SAFETY: T is an enum; each local has the same size as its underlying type.
					unchecked
					{
						switch (s_typeCode)
						{
							case TypeCode.SByte:
							case TypeCode.Byte:
								var byteValue = (byte)value;
								return Unsafe.As<byte, T>(ref byteValue);
							case TypeCode.Int16:
							case TypeCode.UInt16:
								var shortValue = (ushort)value;
								return Unsafe.As<ushort, T>(ref shortValue);
							case TypeCode.Int32:
							case TypeCode.UInt32:
								var intValue = (uint)value;
								return Unsafe.As<uint, T>(ref intValue);
							case TypeCode.Int64:
							case TypeCode.UInt64:
								return Unsafe.As<long, T>(ref value);
							default:
								throw new NotSupportedException($"Preferences using '{typeof(T)}' type is not supported");
						}
					}
				}
			}
		}

		// Android caches the native store by file. Let Java.Interop reuse its managed peer rather
		// than disposing it per call or holding a separate cache that can outlive a deleted store.
		internal static ISharedPreferences GetSharedPreferences(string sharedName)
		{
			var context = Application.Context;

#pragma warning disable CA1416 // Validate platform compatibility
#pragma warning disable CA1422 // Validate platform compatibility
			return string.IsNullOrWhiteSpace(sharedName) ?
#pragma warning disable CS0618 // Type or member is obsolete
				PreferenceManager.GetDefaultSharedPreferences(context) :
#pragma warning restore CS0618 // Type or member is obsolete
					context.GetSharedPreferences(sharedName, FileCreationMode.Private);
#pragma warning restore CA1422 // Validate platform compatibility
#pragma warning restore CA1416 // Validate platform compatibility
		}
	}
}
