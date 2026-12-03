using System;
using System.Runtime.CompilerServices;
using Android.Views;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Keeps <see cref="IView.IsFocused"/> in sync with the platform focus using one global focus listener per window,
	/// instead of an <see cref="AView.IOnFocusChangeListener"/> (a Java object with a peer and a GC handle) per view.
	/// </summary>
	/// <remarks>
	/// The global listener is additive: views keep their own <see cref="AView.OnFocusChangeListener"/>, so handlers and
	/// user code can still set one or subscribe to <see cref="AView.FocusChange"/>.
	/// </remarks>
	internal static class PlatformFocusTracker
	{
		static readonly ConditionalWeakTable<AView, IViewHandler> s_handlers = new();
		static readonly ConditionalWeakTable<ViewTreeObserver, WindowState> s_windows = new();

		internal static void Register(AView platformView, IViewHandler handler) =>
			s_handlers.AddOrUpdate(platformView, handler);

		internal static void Unregister(AView platformView, IViewHandler handler)
		{
			if (s_handlers.TryGetValue(platformView, out var registered) && ReferenceEquals(registered, handler))
				s_handlers.Remove(platformView);
		}

		/// <summary>
		/// Starts following the focus in the window the given view is attached to. Does nothing for detached views.
		/// </summary>
		internal static void Observe(AView view)
		{
			// A detached view returns a temporary observer that is merged into the window's one when it is attached
			if (!view.IsAttachedToWindow || view.ViewTreeObserver is not ViewTreeObserver observer ||
				s_windows.TryGetValue(observer, out _))
				return;

			var state = new WindowState(observer);
			s_windows.Add(observer, state);
			observer.GlobalFocusChange += state.OnGlobalFocusChange;
		}

		static IViewHandler? GetHandler(AView? view) =>
			view is not null && s_handlers.TryGetValue(view, out var handler) ? handler : null;

		static void SetIsFocused(IViewHandler handler, bool isFocused)
		{
			if (handler.VirtualView is IView view)
				view.IsFocused = isFocused;
		}

		sealed class WindowState
		{
			// Keeps the observer's peer alive, so that looking it up again returns the same instance
			public ViewTreeObserver Observer { get; }

			WeakReference<IViewHandler>? _focused;

			public WindowState(ViewTreeObserver observer) => Observer = observer;

			public void OnGlobalFocusChange(object? sender, ViewTreeObserver.GlobalFocusChangeEventArgs e)
			{
				var newHandler = GetHandler(e.NewFocus);

				// Android doesn't always report the view that lost focus: when a cleared focus moves to another view the
				// old focus is null, and when a focused view is removed it's its parent. The last focused view is tracked
				// for these cases.
				if (_focused is not null && _focused.TryGetTarget(out var focused) && !ReferenceEquals(focused, newHandler))
					SetIsFocused(focused, false);

				if (GetHandler(e.OldFocus) is IViewHandler oldHandler && !ReferenceEquals(oldHandler, newHandler))
					SetIsFocused(oldHandler, false);

				_focused = newHandler is null ? null : new WeakReference<IViewHandler>(newHandler);

				if (newHandler is not null)
					SetIsFocused(newHandler, true);
			}
		}
	}
}
