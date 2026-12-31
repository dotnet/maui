using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Android.Views;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// A platform view that reports its focus changes to <see cref="PlatformFocusTracker"/> from its
	/// <c>View.OnFocusChanged</c> override, so that it doesn't need a focus listener.
	/// </summary>
	internal interface IReportsFocusChanges
	{
	}

	/// <summary>
	/// Keeps <see cref="IView.IsFocused"/> in sync with the platform focus using a global focus listener per window
	/// and early focus callbacks from MAUI platform views.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The handler of a focused platform view is resolved when the focus changes, by walking up the platform hierarchy to
	/// the nearest MAUI layout and back down the visual tree (see <see cref="VisualTreeElementExtensions.GetVisualTreeElement(AView, bool)"/>).
	/// Focusable views are remembered after initial property mapping. Views that are focused programmatically or have
	/// no MAUI visual parent may also be remembered. This avoids a dependent GC handle for every connected view.
	/// </para>
	/// The global listener is additive: views keep their own <see cref="AView.OnFocusChangeListener"/>, so handlers and
	/// user code can still set one or subscribe to <see cref="AView.FocusChange"/>. Android notifies the global listener
	/// after the view's own listener when the focus is lost, so MAUI platform views normally call
	/// <see cref="OnFocusChanged"/> before their listeners run. Other focusable platform views can use an early
	/// subscription if the app has not already installed a listener; otherwise they rely on the global listener.
	/// Set <c>Microsoft.Maui.Platform.Android.UseLegacyNativeBlurOrder</c> to <see langword="true"/> to run
	/// native blur callbacks (including overrides) before MAUI's Unfocused on window-observed ContentView, Layout,
	/// Label and fallback views such as Switch.
	/// </remarks>
	internal static class PlatformFocusTracker
	{
		internal const string UseLegacyNativeBlurOrderSwitch = "Microsoft.Maui.Platform.Android.UseLegacyNativeBlurOrder";

		internal static bool NotifyBeforeNativeFocusCallback(bool gainFocus) =>
			gainFocus || !AppContext.TryGetSwitch(UseLegacyNativeBlurOrderSwitch, out var useLegacyOrder) || !useLegacyOrder;

		// Views that may not be found through a MAUI layout
		static readonly ConditionalWeakTable<AView, IViewHandler> s_remembered = new();
		static readonly ConditionalWeakTable<ViewTreeObserver, WindowState> s_windows = new();
		static readonly ConditionalWeakTable<AView, AView.IOnFocusChangeListener> s_focusSubscriptions = new();
		static readonly AttachListener s_attachListener = new();

		[ThreadStatic]
		static List<IViewHandler>? s_connecting;

		internal static void StartTracking(AView platformView, IViewHandler handler)
		{
			// A directly connected view may be hosted in a native window with no MAUI layout to look it up.
			if (platformView is not IVisualTreeElementProvidable &&
				(handler.VirtualView is not IVisualTreeElement element || element.GetVisualParent() is null))
				Remember(platformView, handler);

			// Layouts and content views report their own attachment, which saves two JNI callbacks per attach/detach
			if (!ReportsOwnAttachment(platformView))
				platformView.AddOnAttachStateChangeListener(s_attachListener);
			SubscribeToFocusChangesIfNeeded(platformView);
		}

		internal static void SubscribeToFocusChangesIfNeeded(AView platformView)
		{
			if (!HasEarlyFocusCallback(platformView) && platformView.Focusable &&
				!s_focusSubscriptions.TryGetValue(platformView, out _) && platformView.OnFocusChangeListener is null)
			{
				platformView.FocusChange += OnViewFocusChange;
				if (platformView.OnFocusChangeListener is { } subscription)
					s_focusSubscriptions.AddOrUpdate(platformView, subscription);
			}
		}

		internal static void StopTracking(AView platformView, IViewHandler handler)
		{
			Forget(platformView, handler);
			if (platformView.IsAlive())
			{
				if (!ReportsOwnAttachment(platformView))
					platformView.RemoveOnAttachStateChangeListener(s_attachListener);
				if (s_focusSubscriptions.TryGetValue(platformView, out var subscription))
				{
					s_focusSubscriptions.Remove(platformView);
					var current = platformView.OnFocusChangeListener;
					platformView.FocusChange -= OnViewFocusChange;
					// Removing the last managed subscriber can clear the slot even if the app replaced it.
					if (current is not null && !ReferenceEquals(current, subscription) &&
						platformView.OnFocusChangeListener is null)
						platformView.OnFocusChangeListener = current;
				}
			}
		}

		// Views connected before parenting can be found through the visual tree once attached.
		static void ForgetIfFoundThroughVisualTree(AView view)
		{
			if (!s_remembered.TryGetValue(view, out var remembered) || view.Focusable)
				return;

			s_remembered.Remove(view);
			if (!ReferenceEquals(GetHandler(view), remembered))
				s_remembered.AddOrUpdate(view, remembered);
		}

		static bool ReportsOwnAttachment(AView view) => view is ContentViewGroup or LayoutViewGroup;

		/// <summary>
		/// Called when a tracked platform view is attached to a window.
		/// </summary>
		internal static void OnAttachedToWindow(AView view)
		{
			ForgetIfFoundThroughVisualTree(view);
			ObserveAttached(view);
		}

		static bool HasEarlyFocusCallback(AView view) =>
			view is MauiMaterialButton or MauiShapeableImageView or MauiTextView or MauiFrameworkTextView or ContentViewGroup or LayoutViewGroup or IReportsFocusChanges;

		/// <summary>
		/// Reports a focus change of a platform view that has no focus listener of its own, from its
		/// <c>View.OnFocusChanged</c> override, in the order that a focus listener would.
		/// </summary>
		/// <returns>Whether to report the change again after the base call, using <see cref="OnFocusChangedAfterNativeCallbacks"/>.</returns>
		internal static bool OnFocusChangedBeforeNativeCallbacks(AView view, bool gainFocus)
		{
			if (!NotifyBeforeNativeFocusCallback(gainFocus))
				return true;

			OnFocusChanged(view, gainFocus);
			return false;
		}

		internal static void OnFocusChangedAfterNativeCallbacks(AView view, bool gainFocus)
		{
			if (!HasWindowFocusObserver(view))
				OnFocusChanged(view, gainFocus);
		}

		static void OnViewFocusChange(object? sender, AView.FocusChangeEventArgs e)
		{
			// Defer legacy blur only when the window observer can report it after the native subscribers run.
			if (sender is AView view &&
				(NotifyBeforeNativeFocusCallback(e.HasFocus) || !HasWindowFocusObserver(view)))
				OnFocusChanged(view, e.HasFocus);
		}

		internal static bool HasWindowFocusObserver(AView view) =>
			view.IsAlive() && view.IsAttachedToWindow &&
			view.ViewTreeObserver is ViewTreeObserver observer && IsObserving(observer);

		internal readonly ref struct ConnectingHandlerScope
		{
			readonly List<IViewHandler>? _connecting;

			internal ConnectingHandlerScope(IViewHandler handler)
			{
				_connecting = s_connecting ??= new();
				_connecting.Add(handler);
			}

			public void Dispose()
			{
				if (_connecting is not null)
					_connecting.RemoveAt(_connecting.Count - 1);
			}
		}

		/// <summary>
		/// Remembers a platform view's handler when it may not be found through the MAUI visual tree.
		/// </summary>
		internal static void Remember(AView platformView, IViewHandler handler) =>
			s_remembered.AddOrUpdate(platformView, handler);

		internal static bool IsRemembered(AView platformView) => s_remembered.TryGetValue(platformView, out _);

		internal static void Forget(AView platformView, IViewHandler handler)
		{
			if (s_remembered.TryGetValue(platformView, out var remembered) && ReferenceEquals(remembered, handler))
				s_remembered.Remove(platformView);
		}

		/// <summary>
		/// Starts following the focus in the window the given view is attached to. Does nothing for detached views.
		/// </summary>
		internal static void Observe(AView view)
		{
			// A detached view returns a temporary observer that is merged into the window's one when it is attached
			if (view.IsAttachedToWindow)
				ObserveAttached(view);
		}

		static void ObserveAttached(AView view)
		{
			// Most views are attached to an observed window, so the root view is only looked up for a new window
			if (view.ViewTreeObserver is not ViewTreeObserver observer || s_windows.TryGetValue(observer, out _) ||
				view.RootView is not AView root)
				return;

			var state = new WindowState(observer, root);
			s_windows.Add(observer, state);
			observer.GlobalFocusChange += state.OnGlobalFocusChange;
			root.ViewDetachedFromWindow += state.OnRootDetached;
		}

		/// <summary>
		/// Updates <see cref="IView.IsFocused"/> from a platform view's own focus change.
		/// </summary>
		internal static void OnFocusChanged(AView view, bool hasFocus)
		{
			// The global notification can run first and a MAUI Focused callback can move focus again.
			if (view.IsAlive() && view.IsFocused == hasFocus && GetHandler(view) is IViewHandler handler)
				SetIsFocused(handler, hasFocus);
		}

		internal static bool IsObserving(ViewTreeObserver observer) => s_windows.TryGetValue(observer, out _);

		static IViewHandler? GetHandler(AView? view)
		{
			if (view is null)
				return null;

			// Custom connection code or initial mappings can attach and focus the view synchronously.
			if (s_connecting is { } connecting)
			{
				for (var i = connecting.Count - 1; i >= 0; i--)
				{
					if (IsHandlerOf(connecting[i], view))
						return connecting[i];
				}
			}

			// A compatibility renderer can report its child's native view as its own platform view.
			if (s_remembered.TryGetValue(view, out var remembered) && IsHandlerOf(remembered, view))
				return remembered;

			if (view is IVisualTreeElementProvidable provider &&
				provider.GetElement() is IElement { Handler: IViewHandler ownHandler } && IsHandlerOf(ownHandler, view))
				return ownHandler;

			var element = view.GetVisualTreeElement(searchAncestors: false);
			if (element is not IElement { Handler: IViewHandler handler } || !IsHandlerOf(handler, view))
				return null;

			return GetNativeOwner(element, handler, view);
		}

		static IViewHandler GetNativeOwner(IVisualTreeElement element, IViewHandler handler, AView view)
		{
			if (handler is Handlers.ViewHandler)
				return handler;

			// Compatibility renderers can expose their content's platform view instead of their own.
			var children = element.GetVisualChildren();
			for (var i = 0; i < children.Count; i++)
			{
				if (children[i] is IElement { Handler: IViewHandler childHandler } && IsHandlerOf(childHandler, view))
					return GetNativeOwner(children[i], childHandler, view);
			}

			return handler;
		}

		static bool IsHandlerOf(IViewHandler handler, AView view) =>
			ReferenceEquals(handler.PlatformView, view) && handler.VirtualView is not null;

		static void SetIsFocused(IViewHandler handler, bool isFocused)
		{
			if (handler.VirtualView is IView view)
				view.IsFocused = isFocused;
		}

		sealed class AttachListener : Java.Lang.Object, AView.IOnAttachStateChangeListener
		{
			public void OnViewAttachedToWindow(AView? view)
			{
				if (view is not null)
					PlatformFocusTracker.OnAttachedToWindow(view);
			}

			public void OnViewDetachedFromWindow(AView? view)
			{
			}
		}

		sealed class WindowState
		{
			// Kept alive while the window is attached, so that looking the observer up again returns the same peer
			readonly ViewTreeObserver _observer;
			readonly AView _root;
			// Reused across focus changes to avoid allocating a weak GC handle per move
			readonly WeakReference<IViewHandler?> _focused = new(null);

			public WindowState(ViewTreeObserver observer, AView root)
			{
				_observer = observer;
				_root = root;
			}

			// The window was closed: its observer is discarded, so stop listening and release it
			public void OnRootDetached(object? sender, AView.ViewDetachedFromWindowEventArgs e)
			{
				_root.ViewDetachedFromWindow -= OnRootDetached;
				if (_observer.IsAlive)
					_observer.GlobalFocusChange -= OnGlobalFocusChange;
				s_windows.Remove(_observer);
				_focused.SetTarget(null);
			}

			public void OnGlobalFocusChange(object? sender, ViewTreeObserver.GlobalFocusChangeEventArgs e)
			{
				var newFocus = e.NewFocus;
				if (newFocus is { IsFocused: false })
					return;

				// Android doesn't always report the view that lost focus: when a cleared focus moves to another view the
				// old focus is null, and when a focused view is removed it's its parent. The last focused view is tracked
				// for these cases.
				var newHandler = GetHandler(newFocus);
				var hasFocused = _focused.TryGetTarget(out var focused) && focused is not null;
				// An Unfocused callback can move focus again; don't overwrite the nested notification's target.
				_focused.SetTarget(newHandler);

				if (hasFocused && !ReferenceEquals(focused, newHandler))
					SetIsFocused(focused!, false);

				// The old focus usually is the last focused view, which doesn't need to be looked up again
				if (e.OldFocus is { IsFocused: false } oldFocus &&
					(!hasFocused || !ReferenceEquals(focused!.PlatformView, oldFocus)) &&
					GetHandler(oldFocus) is IViewHandler oldHandler && !ReferenceEquals(oldHandler, newHandler))
					SetIsFocused(oldHandler, false);

				if (newHandler is not null && newFocus is { IsFocused: true } && IsHandlerOf(newHandler, newFocus))
					SetIsFocused(newHandler, true);
			}
		}
	}
}
