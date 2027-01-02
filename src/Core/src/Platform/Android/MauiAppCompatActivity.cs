using System;
using Android.OS;
using Android.Views;
using AndroidX.Activity;
using AndroidX.AppCompat.App;
using AndroidX.Core.Content.Resources;
using AndroidX.Core.View;
using Microsoft.Maui.LifecycleEvents;
using Microsoft.Maui.Platform;

namespace Microsoft.Maui
{
	public partial class MauiAppCompatActivity : AppCompatActivity
	{
		// Override this if you want to handle the default Android behavior of restoring fragments on an application restart
		protected virtual bool AllowFragmentRestore => false;

		protected override void OnCreate(Bundle? savedInstanceState)
		{
			Microsoft.Maui.PlatformMauiAppCompatActivity.OnCreate(
				this,
				savedInstanceState,
				AllowFragmentRestore,
				Resource.Attribute.maui_splash,
				RuntimeFeature.IsMaterial3Enabled
				? Resource.Style.Maui_Material3_Theme_NoActionBar
				: Resource.Style.Maui_MainTheme_NoActionBar);

			base.OnCreate(savedInstanceState);
			WindowCompat.SetDecorFitsSystemWindows(Window, false);

			if (IPlatformApplication.Current?.Application is not null)
			{
				this.CreatePlatformWindow(IPlatformApplication.Current.Application, savedInstanceState);
			}

			// Use OnBackPressedCallback (AndroidX) so the system predictive back-to-home
			// animation plays when the app has nothing to handle (IsEnabled = false).
			// IOnBackInvokedCallback (Android 13+ API) was avoided here because registering
			// one always suppresses the back-to-home animation regardless of IsEnabled.
			AddBackPressedCallback(this);
			UpdatePredictiveBackRegistration();
		}

		protected override void OnDestroy()
		{
			_mauiOnBackPressedCallback?.Remove();
			_mauiOnBackPressedCallback?.Dispose();
			_mauiOnBackPressedCallback = null;
			base.OnDestroy();
		}

		public override bool DispatchTouchEvent(MotionEvent? e)
		{
			// Context flyouts observe touches before they're dispatched; this only consumes the event
			// when a context menu was opened by the current touch.
			if (ContextFlyoutTouchTracker.OnDispatchTouchEvent(Window, e))
				return true;

			// For current purposes this needs to get called before we propagate
			// this message out. In Controls this dispatch call will unfocus the 
			// current focused element which is important for timing if we should
			// hide/show the softkeyboard.
			// If you move this to after the xplat call then the keyboard will show up
			// then close
			bool handled = base.DispatchTouchEvent(e);

			bool implHandled =
				(this.GetWindow() as IPlatformEventsListener)?.DispatchTouchEvent(e) == true;

			return handled || implHandled;
		}

		/// <summary>
		/// Dispatches a key event to the window, after letting context flyouts observe it.
		/// </summary>
		/// <param name="e">The key event.</param>
		/// <returns><see langword="true"/> when the event was handled.</returns>
		/// <remarks>
		/// Holding a confirm key (Enter, D-pad center, ...) on a focused view opens its context flyout, like a native
		/// long click from the keyboard. Keys aren't consumed unless that opened a menu; the rest of that key press is
		/// then swallowed so the view doesn't click. An override that handles a key without calling this method keeps
		/// it from the context flyouts too.
		/// Apps whose view-level key listeners handle confirm keys can set the
		/// <c>Microsoft.Maui.RuntimeFeature.IsAndroidContextFlyoutKeyTrackingEnabled</c> AppContext switch to
		/// <see langword="false"/> before creating their first activity to disable MAUI's confirm-key tracking
		/// without disabling touch or accessibility context flyouts.
		/// </remarks>
		public override bool DispatchKeyEvent(KeyEvent? e)
		{
			if (RuntimeFeature.AreMobileContextFlyoutsEnabled && RuntimeFeature.IsAndroidContextFlyoutKeyTrackingEnabled &&
				ContextFlyoutKeyTracker.OnDispatchKeyEvent(Window, e))
				return true;

			return base.DispatchKeyEvent(e);
		}

		MauiOnBackPressedCallback? _mauiOnBackPressedCallback;

		internal void AddBackPressedCallback(AndroidX.Lifecycle.ILifecycleOwner? owner)
		{
			_mauiOnBackPressedCallback = new MauiOnBackPressedCallback(this);

			if (owner is null)
				OnBackPressedDispatcher.AddCallback(_mauiOnBackPressedCallback);
			else
				OnBackPressedDispatcher.AddCallback(owner, _mauiOnBackPressedCallback);
		}

		// Must be called at every navigation state change so that Enabled reflects the current back
		// stack before the predictive back drag preview starts (Android reads Enabled before commit).
		// Call sites: Page.SendAppearing, Shell.SendNavigated, NavigationPage, Window.
		internal void UpdatePredictiveBackRegistration()
		{
			if (_mauiOnBackPressedCallback is null)
				return;

			_mauiOnBackPressedCallback.Enabled = _modalBackHandler is not null || ShouldRegisterPredictiveBackCallback();
		}

		Action? _modalBackHandler;

		// Callbacks that MAUI registers for pages below the modal must yield while this is true
		internal bool IsDispatchingModalBackPress => _modalBackHandler is not null;

		// An app callback consumed a modal's back press: lifecycle subscribers are still notified,
		// but MAUI must not act on it
		internal bool IsModalBackPressConsumed { get; private set; }

		// A modal is shown in its own dialog, which has its own back press dispatcher. Forward the press
		// to the activity's dispatcher so callbacks registered by the app still run. MAUI's callback stays
		// enabled meanwhile and handles the modal, so the press never reaches the activity's default action,
		// also when an app callback disables itself and dispatches again.
		internal void DispatchModalBackPress(Action modalBackHandler)
		{
			if (_mauiOnBackPressedCallback is null)
			{
				modalBackHandler();
				return;
			}

			var handled = false;
			var previousHandler = _modalBackHandler;
			_modalBackHandler = () =>
			{
				handled = true;
				modalBackHandler();
			};

			try
			{
				_mauiOnBackPressedCallback.Enabled = true;
				OnBackPressedDispatcher.OnBackPressed();
			}
			finally
			{
				_modalBackHandler = previousHandler;
				UpdatePredictiveBackRegistration();
			}

			if (handled)
				return;

			IsModalBackPressConsumed = true;
			try
			{
				modalBackHandler();
			}
			finally
			{
				IsModalBackPressConsumed = false;
			}
		}

		bool ShouldRegisterPredictiveBackCallback()
		{
			var services = IPlatformApplication.Current?.Services;
			if (services is null)
				return false;

			// Early exit after the first match — avoids iterating all registered delegates unnecessarily.
			bool hasAnyHandler = false;
			foreach (var handler in services.GetNamedLifecycleEventDelegates<AndroidLifecycle.OnBackPressed>(nameof(AndroidLifecycle.OnBackPressed)))
			{
				hasAnyHandler = true;
				break;
			}

			if (!hasAnyHandler)
				return false;

			return this.GetWindow() is IBackNavigationState { CanConsumeBackNavigation: true };
		}

		sealed class MauiOnBackPressedCallback : OnBackPressedCallback
		{
			readonly MauiAppCompatActivity _activity;
			public MauiOnBackPressedCallback(MauiAppCompatActivity activity) : base(false)
			{
				_activity = activity;
			}

			public override void HandleOnBackPressed()
			{
				if (_activity._modalBackHandler is { } modalBackHandler)
					modalBackHandler();
				else
					_activity.HandleBackNavigation();
			}
		}
	}
}
