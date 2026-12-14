using System;
using System.Runtime.CompilerServices;
using Android.OS;
using Android.Views;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Opens context flyouts when a confirm key (Enter, D-pad center, ...) is held on the focused view, which is
	/// how Android performs a long click from the keyboard.
	/// </summary>
	/// <remarks>
	/// Keys are observed as the activity dispatches them (see <see cref="MauiAppCompatActivity.DispatchKeyEvent"/>), after
	/// the app's own activity overrides and before they reach the views, so the key listeners of views (and their
	/// <see cref="AView.KeyPress"/> subscribers) keep working as they do without a context flyout. Keys aren't consumed unless a menu was opened: the view still shows its pressed state and clicks
	/// when the key is released early. Once the menu opened, the view gets a cancelled release, like it does when
	/// another window takes the keyboard, and the rest of the key press is swallowed, so it doesn't click.
	/// Embedded windows without a MAUI dispatch hook instead listen on the focused view and defer to native long
	/// clicks when they can open the applicable flyout.
	/// </remarks>
	internal static class ContextFlyoutKeyTracker
	{
		static readonly ConditionalWeakTable<AView, object> s_observedRoots = new();
		static readonly ConditionalWeakTable<AView, EmbeddedFocus> s_embeddedRoots = new();

		static WeakReference<AView>? s_pendingView;

		// Where the long press is scheduled: the view's handler goes away when it's detached, but the callback stays queued
		static Handler? s_pendingHandler;
		// Held strongly while a key is held, like the touch tracker holds its window
		static Window? s_pendingWindow;
		static Java.Lang.Runnable? s_pendingLongPress;
		static PressedKey s_pendingKey;

		// The key press that opened a menu: the rest of it (repeats, release) is swallowed
		static PressedKey? s_consumedKey;
		static PressedKey? s_embeddedConsumedKey;

		/// <summary>
		/// Starts following the focus in the window of the given root view, so the text toolbars of focused text
		/// show the flyout items. Without context flyouts this only costs a check when the focus changes.
		/// </summary>
		internal static void Observe(AView? root)
		{
			if (!RuntimeFeature.AreMobileContextFlyoutsEnabled || root is null || s_observedRoots.TryGetValue(root, out _) ||
				root.ViewTreeObserver is not ViewTreeObserver observer)
				return;

			s_observedRoots.Add(root, s_observedRoots);
			if (s_embeddedRoots.TryGetValue(root, out var embedded))
			{
				embedded.Update(null);
				s_embeddedRoots.Remove(root);
			}
			else
			{
				observer.GlobalFocusChange += OnGlobalFocusChange;
			}
		}

		/// <summary>
		/// Follows the focused view again, e.g. after a context flyout was added to the focused view or an ancestor.
		/// </summary>
		internal static void Refresh(AView view)
		{
			if (!view.IsAttachedToWindow || view.RootView is not AView root)
				return;

			var focused = root.FindFocus();
			ContextFlyoutTextMenus.Prepare(focused);

			if (s_observedRoots.TryGetValue(root, out _))
				return;

			if (!s_embeddedRoots.TryGetValue(root, out var embedded))
			{
				if (!ContextFlyoutManager.HasFlyoutFor(focused) || root.ViewTreeObserver is not ViewTreeObserver observer)
					return;

				embedded = new EmbeddedFocus();
				s_embeddedRoots.Add(root, embedded);
				observer.GlobalFocusChange += OnGlobalFocusChange;
			}

			embedded.Update(focused);
		}

		internal static bool IsEmbeddedFlyoutKeyUp(KeyEvent e) =>
			e.Action == KeyEventActions.Up && s_embeddedConsumedKey is { } consumed && consumed.Matches(e);

		/// <summary>
		/// Observes a key event before the window dispatches it to its views.
		/// </summary>
		/// <returns><see langword="true"/> when the event completes a key press that opened a context menu, so it
		/// must not be dispatched.</returns>
		internal static bool OnDispatchKeyEvent(Window? window, KeyEvent? e)
		{
			if (e is null || window is null || (s_pendingLongPress is null && s_consumedKey is null && !ContextFlyoutManager.HasAny))
				return false;

			switch (e.Action)
			{
				case KeyEventActions.Down:
					if (e.RepeatCount != 0)
						return s_consumedKey is { } held && held.Matches(e);

					OnKeyDown(window.CurrentFocus, window, e);
					return false;

				case KeyEventActions.Up:
					if (s_pendingLongPress is not null && s_pendingKey.Matches(e))
						Cancel();

					if (s_consumedKey is not { } consumed || !consumed.Matches(e))
						return false;

					// The cancelled release the window sends when the menu takes the keyboard may come first
					if (!e.IsCanceled)
						s_consumedKey = null;

					return true;

				default:
					return false;
			}
		}

		static void OnGlobalFocusChange(object? sender, ViewTreeObserver.GlobalFocusChangeEventArgs e)
		{
			// The focus moving away from the view stops a long press, like natively
			if (s_pendingView is not null && (!s_pendingView.TryGetTarget(out var pending) || pending == e.OldFocus))
				Cancel();

			// Text can also be selected with the keyboard, which shows its toolbars
			if (ContextFlyoutManager.HasAny)
				ContextFlyoutTextMenus.Prepare(e.NewFocus);

			if ((e.NewFocus ?? e.OldFocus)?.RootView is AView root && s_embeddedRoots.TryGetValue(root, out var embedded))
				embedded.Update(e.NewFocus);
		}

		static void OnEmbeddedKeyPress(object? sender, AView.KeyEventArgs e)
		{
			if (sender is not AView view || e.Event is not KeyEvent key)
				return;

			// KeyPress defaults to handled. Keep the original embedded fallback behavior for keys it doesn't own.
			e.Handled = false;
			if (!RuntimeFeature.IsAndroidContextFlyoutKeyTrackingEnabled)
				return;

			if (key.Action == KeyEventActions.Down && key.RepeatCount == 0)
			{
				s_embeddedConsumedKey = null;
				OnKeyDown(view, null, key);
			}
			else if (key.Action == KeyEventActions.Up)
			{
				if (s_pendingLongPress is not null && s_pendingKey.Matches(key))
					Cancel();

				if (IsEmbeddedFlyoutKeyUp(key))
				{
					view.Pressed = false;
					e.Handled = true;
				}
			}
		}

		static void OnKeyDown(AView? focused, Window? window, KeyEvent e)
		{
			Cancel();

			// A new press of the key that opened a menu means its release went elsewhere (like to the menu)
			if (s_consumedKey is { } consumed && consumed.KeyCode == e.KeyCode)
				s_consumedKey = null;

			// Like views do natively: from Android 13 only without modifiers (Shift+Enter isn't a long click).
			// Whether a menu opens is decided when the key is pressed, so flyouts that get items later work too.
			if (!e.KeyCode.IsConfirmKey() || (OperatingSystem.IsAndroidVersionAtLeast(33) && !e.HasNoModifiers) ||
				focused is null || ContextFlyoutManager.FindForFocusedView(focused) is null)
				return;

			ScheduleLongPress(focused, window, e);
		}

		static void ScheduleLongPress(AView focused, Window? window, KeyEvent e)
		{
			s_pendingKey = new PressedKey(e);
			s_pendingView = new WeakReference<AView>(focused);
			s_pendingWindow = window;
			Java.Lang.Runnable? runnable = null;
			runnable = new Java.Lang.Runnable(() => OnLongPress(runnable!));
			s_pendingLongPress = runnable;

			// Scheduled for the time the press started, like the long click of the view
			if (focused.Handler is Handler handler && handler.PostAtTime(s_pendingLongPress, e.DownTime + ViewConfiguration.LongPressTimeout))
				s_pendingHandler = handler;
			else
				focused.PostDelayed(s_pendingLongPress, ViewConfiguration.LongPressTimeout);
		}

		static void OnLongPress(Java.Lang.Runnable runnable)
		{
			// A long press that was cancelled while its callback stayed queued
			if (s_pendingLongPress != runnable)
				return;

			// Don't dispose the runnable here: it is the one currently running
			s_pendingLongPress = null;
			s_pendingHandler = null;
			var key = s_pendingKey;
			var window = s_pendingWindow;
			s_pendingWindow = null;

			// The window may have lost the keyboard to another one (like a dialog) while the key was held
			if (s_pendingView is null || !s_pendingView.TryGetTarget(out var focused) || !focused.IsAlive() || !focused.HasFocus ||
				!focused.HasWindowFocus)
			{
				s_pendingView = null;
				return;
			}

			s_pendingView = null;

			// Look up the menu again: it may have been removed while the key was held
			if (ContextFlyoutManager.FindForFocusedView(focused) is not { } manager ||
				(window is null && ContextFlyoutManager.GetNativeLongClickManager(focused) == manager) ||
				!manager.ShowForKey(focused))
				return;

			manager.PerformHapticFeedback();

			if (window is null)
			{
				s_embeddedConsumedKey = key;
				return;
			}

			s_consumedKey = key;
			// Release the view without a click, like when another window takes the keyboard. This goes straight to
			// the views: key listeners and gestures see a cancelled release.
			if (window.IsAlive())
			{
				using var cancel = key.CreateCancelledRelease();
				window.SuperDispatchKeyEvent(cancel);
			}
		}

		static void Cancel()
		{
			if (s_pendingLongPress is null)
				return;

			var removed = false;
			if (s_pendingHandler is not null && s_pendingHandler.IsAlive())
			{
				s_pendingHandler.RemoveCallbacks(s_pendingLongPress);
				removed = true;
			}
			else if (s_pendingView is not null && s_pendingView.TryGetTarget(out var view) && view.IsAlive())
			{
				removed = view.RemoveCallbacks(s_pendingLongPress);
			}

			// A callback that may still be queued must stay usable; it does nothing once it's no longer the pending one
			if (removed)
				s_pendingLongPress.Dispose();

			s_pendingLongPress = null;
			s_pendingHandler = null;
			s_pendingView = null;
			s_pendingWindow = null;
		}

		sealed class EmbeddedFocus
		{
			WeakReference<AView>? _listenedView;

			internal void Update(AView? focused)
			{
				// Keep tracking when an ancestor can supply a flyout: the focused view's own menu may be emptied
				// without a focus change.
				if (!RuntimeFeature.IsAndroidContextFlyoutKeyTrackingEnabled ||
					!ContextFlyoutManager.HasFlyoutFor(focused) ||
					ContextFlyoutTextMenus.IsTextView(focused) ||
					(ContextFlyoutManager.GetNativeLongClickManager(focused) is not null &&
						!ContextFlyoutManager.HasFlyoutFor(focused.Parent as AView)))
					focused = null;

				if (_listenedView is not null && _listenedView.TryGetTarget(out var listened))
				{
					if (listened == focused)
						return;

					if (listened.IsAlive())
						listened.KeyPress -= OnEmbeddedKeyPress;

					if (s_pendingView is not null && s_pendingView.TryGetTarget(out var pending) && pending == listened)
						Cancel();
				}

				_listenedView = null;
				if (focused is not null)
				{
					focused.KeyPress += OnEmbeddedKeyPress;
					_listenedView = new WeakReference<AView>(focused);
				}
			}
		}

		readonly struct PressedKey
		{
			readonly long _downTime;
			readonly Keycode _keyCode;
			readonly int _deviceId;
			readonly int _scanCode;
			readonly KeyEventFlags _flags;
			readonly InputSourceType _source;

			public PressedKey(KeyEvent down)
			{
				_downTime = down.DownTime;
				_keyCode = down.KeyCode;
				_deviceId = down.DeviceId;
				_scanCode = down.ScanCode;
				_flags = down.Flags;
				_source = down.Source;
			}

			public Keycode KeyCode => _keyCode;

			public bool Matches(KeyEvent e) =>
				e.KeyCode == _keyCode && e.DownTime == _downTime;

			public KeyEvent CreateCancelledRelease() =>
				new KeyEvent(_downTime, SystemClock.UptimeMillis(), KeyEventActions.Up, _keyCode, 0, 0, _deviceId, _scanCode,
					_flags | KeyEventFlags.Canceled, _source);
		}
	}
}
