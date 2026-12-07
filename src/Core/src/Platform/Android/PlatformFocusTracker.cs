using System;
using System.Runtime.CompilerServices;
using Android.Views;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Keeps <see cref="IView.IsFocused"/> in sync with the platform focus using a global focus listener per window
	/// and early focus callbacks from MAUI platform views.
	/// </summary>
	/// <remarks>
	/// The global listener is additive: views keep their own <see cref="AView.OnFocusChangeListener"/>, so handlers and
	/// user code can still set one or subscribe to <see cref="AView.FocusChange"/>. Android notifies the global listener
	/// after the view's own listener when the focus is lost, so MAUI platform views call
	/// <see cref="OnFocusChanged"/> before their listeners run. Other platform views use a per-view subscription
	/// to preserve that ordering.
	/// </remarks>
	internal static class PlatformFocusTracker
	{
		static readonly ConditionalWeakTable<AView, IViewHandler> s_handlers = new();
		static readonly ConditionalWeakTable<ViewTreeObserver, WindowState> s_windows = new();
		static readonly AttachListener s_attachListener = new();

		internal static void Register(AView platformView, IViewHandler handler)
		{
			var registered = s_handlers.TryGetValue(platformView, out _);
			s_handlers.AddOrUpdate(platformView, handler);
			if (!registered)
			{
				platformView.AddOnAttachStateChangeListener(s_attachListener);
				if (!HasEarlyFocusCallback(platformView))
					platformView.FocusChange += OnViewFocusChange;
			}

			Observe(platformView);
		}

		internal static void Unregister(AView platformView, IViewHandler handler)
		{
			if (s_handlers.TryGetValue(platformView, out var registered) && ReferenceEquals(registered, handler))
			{
				s_handlers.Remove(platformView);
				if (platformView.IsAlive())
				{
					platformView.RemoveOnAttachStateChangeListener(s_attachListener);
					if (!HasEarlyFocusCallback(platformView))
						platformView.FocusChange -= OnViewFocusChange;
				}
			}
		}

		static bool HasEarlyFocusCallback(AView view) =>
			view is MauiMaterialButton or MauiShapeableImageView or MauiTextView or ContentViewGroup or LayoutViewGroup;

		static void OnViewFocusChange(object? sender, AView.FocusChangeEventArgs e)
		{
			if (sender is AView view)
				OnFocusChanged(view, e.HasFocus);
		}

		/// <summary>
		/// Starts following the focus in the window the given view is attached to. Does nothing for detached views.
		/// </summary>
		internal static void Observe(AView view)
		{
			// A detached view returns a temporary observer that is merged into the window's one when it is attached
			if (!view.IsAttachedToWindow || view.ViewTreeObserver is not ViewTreeObserver observer ||
				view.RootView is not AView root || s_windows.TryGetValue(observer, out _))
				return;

			var state = new WindowState(observer, root);
			s_windows.Add(observer, state);
			observer.GlobalFocusChange += state.OnGlobalFocusChange;
			root.ViewDetachedFromWindow += state.OnRootDetached;
		}

		/// <summary>
		/// Updates <see cref="IView.IsFocused"/> from a platform view's own focus change, before its listeners are notified.
		/// </summary>
		internal static void OnFocusChanged(AView view, bool hasFocus)
		{
			if (GetHandler(view) is IViewHandler handler)
				SetIsFocused(handler, hasFocus);
		}

		internal static bool IsObserving(ViewTreeObserver observer) => s_windows.TryGetValue(observer, out _);

		static IViewHandler? GetHandler(AView? view) =>
			view is not null && s_handlers.TryGetValue(view, out var handler) ? handler : null;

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
					Observe(view);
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
				var newHandler = GetHandler(e.NewFocus);

				// Android doesn't always report the view that lost focus: when a cleared focus moves to another view the
				// old focus is null, and when a focused view is removed it's its parent. The last focused view is tracked
				// for these cases.
				if (_focused.TryGetTarget(out var focused) && focused is not null && !ReferenceEquals(focused, newHandler))
					SetIsFocused(focused, false);

				if (GetHandler(e.OldFocus) is IViewHandler oldHandler && !ReferenceEquals(oldHandler, newHandler))
					SetIsFocused(oldHandler, false);

				_focused.SetTarget(newHandler);

				if (newHandler is not null)
					SetIsFocused(newHandler, true);
			}
		}
	}
}
