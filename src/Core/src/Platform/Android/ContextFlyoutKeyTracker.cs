using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Android.OS;
using Android.Views;
using Android.Views.Accessibility;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Opens context flyouts when a confirm key (Enter, D-pad center, ...) is held on the focused view, which is
	/// how Android performs a long click from the keyboard.
	/// </summary>
	/// <remarks>
	/// Keys are observed while the window dispatches them, before they reach the views, so the key listeners of
	/// views (and their <see cref="AView.KeyPress"/> subscribers) keep working as they do without a context
	/// flyout. Keys aren't consumed unless a menu was opened: the view still shows its pressed state and clicks
	/// when the key is released early. Once the menu opened, the view gets a cancelled release, like it does when
	/// another window takes the keyboard, and the rest of the key press is swallowed, so it doesn't click.
	/// </remarks>
	internal static class ContextFlyoutKeyTracker
	{
		static readonly ConditionalWeakTable<AView, object> s_observedRoots = new();

		// Windows whose callback is wrapped, so other wrappers installed later (like crash reporters') aren't wrapped again
		static readonly ConditionalWeakTable<Window, object> s_keyWindows = new();

		static WeakReference<AView>? s_pendingView;

		// Where the long press is scheduled: the view's handler goes away when it's detached, but the callback stays queued
		static Handler? s_pendingHandler;
		// Held strongly while a key is held, like the touch tracker holds its window
		static Window? s_pendingWindow;
		static Java.Lang.Runnable? s_pendingLongPress;
		static PressedKey s_pendingKey;

		// The key press that opened a menu: the rest of it (repeats, release) is swallowed
		static PressedKey? s_consumedKey;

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
			observer.GlobalFocusChange += OnGlobalFocusChange;
		}

		/// <summary>
		/// Observes the keys an activity's window dispatches, by wrapping its <see cref="Window.ICallback"/> like
		/// AppCompat does. Only windows with context flyouts are observed.
		/// </summary>
		internal static void ObserveKeys(Window? window)
		{
			if (!RuntimeFeature.AreMobileContextFlyoutsEnabled || window is null || s_keyWindows.TryGetValue(window, out _) ||
				window.Callback is not Window.ICallback callback || callback is KeyDispatchCallback)
				return;

			window.Callback = new KeyDispatchCallback(window, callback);
			s_keyWindows.AddOrUpdate(window, s_keyWindows);
		}

		/// <summary>
		/// Stops observing the keys of a window, if <see cref="ObserveKeys"/> wrapped its callback and nothing wrapped it since.
		/// </summary>
		internal static void StopObservingKeys(Window? window)
		{
			if (window?.Callback is KeyDispatchCallback wrapper && wrapper.Wrapped is Window.ICallback inner)
			{
				window.Callback = inner;
				s_keyWindows.Remove(window);
			}
		}

		/// <summary>
		/// Follows the focused view again, e.g. after a context flyout was added to the focused view or an ancestor.
		/// </summary>
		internal static void Refresh(AView view)
		{
			if (view.IsAttachedToWindow && view.RootView is AView root && root.FindFocus() is AView focused)
				ContextFlyoutTextMenus.Prepare(focused);
		}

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

					OnKeyDown(window, e);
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
		}

		static void OnKeyDown(Window window, KeyEvent e)
		{
			Cancel();

			// A new press of the key that opened a menu means its release went elsewhere (like to the menu)
			if (s_consumedKey is { } consumed && consumed.KeyCode == e.KeyCode)
				s_consumedKey = null;

			// Like views do natively: from Android 13 only without modifiers (Shift+Enter isn't a long click).
			// Whether a menu opens is decided when the key is pressed, so flyouts that get items later work too.
			if (!e.KeyCode.IsConfirmKey() || (OperatingSystem.IsAndroidVersionAtLeast(33) && !e.HasNoModifiers) ||
				window.CurrentFocus is not AView focused || ContextFlyoutManager.FindForFocusedView(focused) is null)
				return;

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
			if (ContextFlyoutManager.FindForFocusedView(focused) is not { } manager || !manager.ShowForKey(focused))
				return;

			s_consumedKey = key;
			manager.PerformHapticFeedback();

			// Release the view without a click, like when another window takes the keyboard. This goes straight to
			// the views: key listeners and gestures see a cancelled release.
			if (window is not null && window.IsAlive())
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

		/// <summary>
		/// Passes everything on to the window's callback (the activity), and the keys to the tracker first, like
		/// AppCompat wraps the callback of its windows.
		/// </summary>
		sealed class KeyDispatchCallback : Java.Lang.Object, Window.ICallback
		{
			// Held strongly: the .NET peer of the window could otherwise be collected while the window keeps this
			// callback. The window owns the callback, so this doesn't keep the window alive any longer.
			readonly Window _window;

			public KeyDispatchCallback(Window window, Window.ICallback wrapped)
			{
				_window = window;
				Wrapped = wrapped;
			}

			public Window.ICallback Wrapped { get; }

			public bool DispatchKeyEvent(KeyEvent? e) =>
				OnDispatchKeyEvent(_window, e) || Wrapped.DispatchKeyEvent(e);

			public bool DispatchGenericMotionEvent(MotionEvent? e) => Wrapped.DispatchGenericMotionEvent(e);

			public bool DispatchKeyShortcutEvent(KeyEvent? e) => Wrapped.DispatchKeyShortcutEvent(e);

			public bool DispatchPopulateAccessibilityEvent(AccessibilityEvent? e) => Wrapped.DispatchPopulateAccessibilityEvent(e);

			public bool DispatchTouchEvent(MotionEvent? e) => Wrapped.DispatchTouchEvent(e);

			public bool DispatchTrackballEvent(MotionEvent? e) => Wrapped.DispatchTrackballEvent(e);

			public void OnActionModeFinished(ActionMode? mode) => Wrapped.OnActionModeFinished(mode);

			public void OnActionModeStarted(ActionMode? mode) => Wrapped.OnActionModeStarted(mode);

			public void OnAttachedToWindow() => Wrapped.OnAttachedToWindow();

			public void OnContentChanged() => Wrapped.OnContentChanged();

			public bool OnCreatePanelMenu(int featureId, IMenu menu) => Wrapped.OnCreatePanelMenu(featureId, menu);

			public AView? OnCreatePanelView(int featureId) => Wrapped.OnCreatePanelView(featureId);

			public void OnDetachedFromWindow() => Wrapped.OnDetachedFromWindow();

			public bool OnMenuItemSelected(int featureId, IMenuItem item) => Wrapped.OnMenuItemSelected(featureId, item);

			public bool OnMenuOpened(int featureId, IMenu menu) => Wrapped.OnMenuOpened(featureId, menu);

			public void OnPanelClosed(int featureId, IMenu menu) => Wrapped.OnPanelClosed(featureId, menu);

			public bool OnPreparePanel(int featureId, AView? view, IMenu menu) => Wrapped.OnPreparePanel(featureId, view, menu);

			public bool OnSearchRequested() => Wrapped.OnSearchRequested();

			public bool OnSearchRequested(SearchEvent? searchEvent) => Wrapped.OnSearchRequested(searchEvent);

			public void OnWindowAttributesChanged(WindowManagerLayoutParams? attrs) => Wrapped.OnWindowAttributesChanged(attrs);

			public void OnWindowFocusChanged(bool hasFocus) => Wrapped.OnWindowFocusChanged(hasFocus);

			public ActionMode? OnWindowStartingActionMode(ActionMode.ICallback? callback) => Wrapped.OnWindowStartingActionMode(callback);

			public ActionMode? OnWindowStartingActionMode(ActionMode.ICallback? callback, ActionModeType type) =>
				Wrapped.OnWindowStartingActionMode(callback, type);

			// Default methods of the interface: without these the wrapper would answer instead of the activity
			public void OnProvideKeyboardShortcuts(IList<KeyboardShortcutGroup>? data, IMenu? menu, int deviceId) =>
				Wrapped.OnProvideKeyboardShortcuts(data, menu, deviceId);

			[System.Runtime.Versioning.SupportedOSPlatform("android26.0")]
			public void OnPointerCaptureChanged(bool hasCapture) => Wrapped.OnPointerCaptureChanged(hasCapture);
		}
	}
}
