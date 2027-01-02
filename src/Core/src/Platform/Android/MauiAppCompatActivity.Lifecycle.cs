using System.Collections.Generic;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Android.Views;
using Microsoft.Maui.LifecycleEvents;

namespace Microsoft.Maui
{
	internal interface IMaterialCompoundButton
	{
		void UpdateThemeTints(Configuration configuration);
	}

	public partial class MauiAppCompatActivity
	{
		HashSet<IMaterialCompoundButton>? _materialCompoundButtons;

		internal void AddMaterialCompoundButton(IMaterialCompoundButton button) =>
			(_materialCompoundButtons ??= []).Add(button);

		internal void RemoveMaterialCompoundButton(IMaterialCompoundButton button) =>
			_materialCompoundButtons?.Remove(button);

		protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
		{
			base.OnActivityResult(requestCode, resultCode, data);

			ActivityResultCallbackRegistry.InvokeCallback(requestCode, resultCode, data);
			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnActivityResult>(nameof(AndroidLifecycle.OnActivityResult), del => del(this, requestCode, resultCode, data));
		}

		public override void OnConfigurationChanged(Configuration newConfig)
		{
			base.OnConfigurationChanged(newConfig);

			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnConfigurationChanged>(nameof(AndroidLifecycle.OnConfigurationChanged), del => del(this, newConfig));
		}

		protected override void OnNewIntent(Intent? intent)
		{
			base.OnNewIntent(intent);

			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnNewIntent>(nameof(AndroidLifecycle.OnNewIntent), del => del(this, intent));
		}

		protected override void OnPostCreate(Bundle? savedInstanceState)
		{
			base.OnPostCreate(savedInstanceState);

			// Context flyouts open when a confirm key is held on the focused view
			ContextFlyoutKeyTracker.Observe(Window?.DecorView);

			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnPostCreate>(nameof(AndroidLifecycle.OnPostCreate), del => del(this, savedInstanceState));
		}

		protected override void OnPostResume()
		{
			base.OnPostResume();

			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnPostResume>(nameof(AndroidLifecycle.OnPostResume), del => del(this));
		}

		protected override void OnRestart()
		{
			base.OnRestart();

			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnRestart>(nameof(AndroidLifecycle.OnRestart), del => del(this));
		}

		public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
		{
			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnRequestPermissionsResult>(nameof(AndroidLifecycle.OnRequestPermissionsResult), del => del(this, requestCode, permissions, grantResults));

			base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
		}

		protected override void OnRestoreInstanceState(Bundle savedInstanceState)
		{
			base.OnRestoreInstanceState(savedInstanceState);

			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnRestoreInstanceState>(nameof(AndroidLifecycle.OnRestoreInstanceState), del => del(this, savedInstanceState));
		}

		public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
		{
			var handled = false;
			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnKeyDown>(nameof(AndroidLifecycle.OnKeyDown), del =>
			{
				handled = del(this, keyCode, e) || handled;
			});

			return handled || base.OnKeyDown(keyCode, e);
		}

		public override bool OnKeyLongPress(Keycode keyCode, KeyEvent? e)
		{
			var handled = false;
			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnKeyLongPress>(nameof(AndroidLifecycle.OnKeyLongPress), del =>
			{
				handled = del(this, keyCode, e) || handled;
			});

			return handled || base.OnKeyLongPress(keyCode, e);
		}

		public override bool OnKeyMultiple(Keycode keyCode, int repeatCount, KeyEvent? e)
		{
			var handled = false;
			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnKeyMultiple>(nameof(AndroidLifecycle.OnKeyMultiple), del =>
			{
				handled = del(this, keyCode, repeatCount, e) || handled;
			});

			return handled || base.OnKeyMultiple(keyCode, repeatCount, e);
		}

		public override bool OnKeyShortcut(Keycode keyCode, KeyEvent? e)
		{
			var handled = false;
			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnKeyShortcut>(nameof(AndroidLifecycle.OnKeyShortcut), del =>
			{
				handled = del(this, keyCode, e) || handled;
			});

			return handled || base.OnKeyShortcut(keyCode, e);
		}

		public override bool OnKeyUp(Keycode keyCode, KeyEvent? e)
		{
			var handled = false;
			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnKeyUp>(nameof(AndroidLifecycle.OnKeyUp), del =>
			{
				handled = del(this, keyCode, e) || handled;
			});

			return handled || base.OnKeyUp(keyCode, e);
		}

		/// <summary>
		/// Central handler invoked by <see cref="MauiOnBackPressedCallback"/> when the back button is pressed.
		/// This method only checks whether MAUI lifecycle handlers intercept the back press.
		/// Callers are responsible for invoking <see cref="AndroidX.Activity.OnBackPressedDispatcher.OnBackPressed()"/> as a
		/// fallback when this method returns <see langword="false"/>.
		/// </summary>
		internal void HandleBackNavigation()
		{
			var preventBackPropagation = false;
			IPlatformApplication.Current?.Services?.InvokeLifecycleEvents<AndroidLifecycle.OnBackPressed>(nameof(AndroidLifecycle.OnBackPressed), del =>
			{
				preventBackPropagation = del(this) || preventBackPropagation;
			});

			if (!preventBackPropagation)
			{
				// Disable the callback before dispatching to prevent re-entry
				// through OnBackPressedDispatcher, which would re-invoke this same enabled callback.
				if (_mauiOnBackPressedCallback is not null)
				{
					_mauiOnBackPressedCallback.Enabled = false;
				}

				try
				{
					OnBackPressedDispatcher.OnBackPressed();
				}
				finally
				{
					// Always re-evaluate after propagation so Enabled reflects the new navigation state.
					// Using finally ensures the callback isn't permanently disabled if OnBackPressed throws.
					UpdatePredictiveBackRegistration();
				}
			}
		}
	}
}