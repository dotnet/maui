using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using AndroidX.Security.Crypto;
using Java.Security;
using Javax.Crypto;
using Xamarin.Google.Crypto.Tink.Shaded.Protobuf;

namespace Microsoft.Maui.Storage
{
	partial class SecureStorageImplementation : ISecureStorage
	{
		// AndroidX stores its two Tink keysets alongside the encrypted entries.
		const string KeyKeysetName = "__androidx_security_crypto_encrypted_prefs_key_keyset__";
		const string ValueKeysetName = "__androidx_security_crypto_encrypted_prefs_value_keyset__";

		// Multiple implementations can point at the same alias. Keep the lock through
		// each operation so recovery and disposal cannot race another SecureStorage call.
		static readonly Lock PreferencesLock = new();
		ISharedPreferences encryptedSharedPreferences;
		int backingPreferencesIdentity;
		string keyKeyset;
		string valueKeyset;

		Task<string> PlatformGetAsync(string key)
		{
			return Task.Run(() =>
			{
				lock (PreferencesLock)
				{
					try
					{
						var prefs = GetEncryptedSharedPreferences();
						if (prefs != null)
						{
							return prefs.GetString(key, null);
						}

						System.Diagnostics.Debug.WriteLine(
							"Unable to decrypt a stored value, which is likely due to key corruption. Removing old key and returning null.");
					}
					catch (System.Exception ex) when (ex is GeneralSecurityException or Java.Lang.SecurityException)
					{
						System.Diagnostics.Debug.WriteLine(
							"Unable to decrypt a stored value, which is likely due to an app uninstall. Removing old key and returning null.");
					}

					RemoveUnderLock(key);
					return null;
				}
			});
		}

		Task PlatformSetAsync(string key, string data)
		{
			return Task.Run(() =>
			{
				lock (PreferencesLock)
				{
					using var editor = GetEncryptedSharedPreferences()?.Edit();
					if (data is null)
					{
						editor?.Remove(key);
					}
					else
					{
						editor?.PutString(key, data);
					}

					editor?.Apply();
				}
			});
		}

		bool PlatformRemove(string key)
		{
			lock (PreferencesLock)
				RemoveUnderLock(key);
			return true;
		}

		void RemoveUnderLock(string key)
		{
			using var editor = GetEncryptedSharedPreferences()?.Edit();
			editor?.Remove(key)?.Apply();
		}

		void PlatformRemoveAll()
		{
			lock (PreferencesLock)
			{
				try
				{
					using var editor = GetEncryptedSharedPreferences()?.Edit();
					editor?.Clear()?.Apply();
				}
				finally
				{
					InvalidateEncryptedSharedPreferences();
				}
			}
		}

		void InvalidateEncryptedSharedPreferences()
		{
			var prefs = encryptedSharedPreferences;
			encryptedSharedPreferences = null;
			keyKeyset = valueKeyset = null;
			prefs?.Dispose();
		}

		void DeleteSharedPreferences(ISharedPreferences backingPreferences)
		{
			InvalidateEncryptedSharedPreferences();
			// Open an editor to the preferences we can clear, using the alias for storing encrypted values
			using var editPreferences = backingPreferences.Edit();
			// Commit is synchronous here so we can be sure it's done before trying to create the encrypted preferences again
			editPreferences?.Clear()?.Commit();
		}

		ISharedPreferences GetEncryptedSharedPreferences()
		{
			// Don't retain this context-owned wrapper: Preferences can dispose it.
			var backingPreferences = Application.Context.GetSharedPreferences(Alias, FileCreationMode.Private);

			try
			{
				if (encryptedSharedPreferences != null)
				{
					// A stale primitive can encrypt values that become unreadable after restart.
					if (backingPreferencesIdentity == backingPreferences.JniIdentityHashCode
						&& keyKeyset == backingPreferences.GetString(KeyKeysetName, null)
						&& valueKeyset == backingPreferences.GetString(ValueKeysetName, null))
						return encryptedSharedPreferences;

					InvalidateEncryptedSharedPreferences();
				}

				return CreateAndCacheEncryptedSharedPreferences(backingPreferences);
			}
			catch (System.Exception ex)
			when (ex is InvalidProtocolBufferException or global::Android.Security.KeyStoreException or KeyStoreException or BadPaddingException)
			{
				// If we encounter any of these exceptions, it's likely due to a corrupt key or bad migration between devices
				// There isn't much to do at this point except try to delete the shared preferences so we can recreate them
				try
				{
					System.Diagnostics.Debug.WriteLine(
						"Unable get encrypted shared preferences, which is likely due to corrupt encryption key or bad app cache backup/restore. Removing all keys and returning null.");
					System.Diagnostics.Debug.WriteLine(ex);

					// Delete the shared preferences
					DeleteSharedPreferences(backingPreferences);

					// Try to return a new instance now that we've deleted the old
					return CreateAndCacheEncryptedSharedPreferences(backingPreferences);
				}
				catch (System.Exception ex2)
				{
					// If we still can't create things, we'll have to give up and return null
					System.Diagnostics.Debug.WriteLine("Still unable to create encrypted shared preferences after attempting to deleting them. Returning null.");
					System.Diagnostics.Debug.WriteLine(ex2);
				}
				return null;
			}
		}

		ISharedPreferences CreateAndCacheEncryptedSharedPreferences(ISharedPreferences backingPreferences)
		{
			var prefs = CreateEncryptedSharedPreferences();
			try
			{
				keyKeyset = backingPreferences.GetString(KeyKeysetName, null);
				valueKeyset = backingPreferences.GetString(ValueKeysetName, null);
				backingPreferencesIdentity = backingPreferences.JniIdentityHashCode;
				return encryptedSharedPreferences = prefs;
			}
			catch
			{
				prefs.Dispose();
				throw;
			}
		}

		ISharedPreferences CreateEncryptedSharedPreferences()
		{
			var context = Application.Context;

#pragma warning disable CS0618 // Type or member is obsolete
			using var keyBuilder = new MasterKey.Builder(context, Alias);
			using var prefsMainKey = keyBuilder.SetKeyScheme(MasterKey.KeyScheme.Aes256Gcm).Build();

			return EncryptedSharedPreferences.Create(
				context,
				Alias,
				prefsMainKey,
				EncryptedSharedPreferences.PrefKeyEncryptionScheme.Aes256Siv,
				EncryptedSharedPreferences.PrefValueEncryptionScheme.Aes256Gcm);
#pragma warning restore CS0618 // Type or member is obsolete
		}
	}
}
