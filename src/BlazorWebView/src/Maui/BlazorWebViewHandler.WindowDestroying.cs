#if ANDROID || IOS || MACCATALYST
using System;
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	// Windows has its own Window_Destroying (BlazorWebView.Windows.cs), and there Window.Destroying already
	// disconnects the page's handlers.
	public partial class BlazorWebViewHandler
	{
		// The handler watches the window rather than an OnPropertyChanged override on BlazorWebView: a subclass
		// compiled before that override existed calls its base past it. Watching lasts as long as the WebViewManager,
		// so the handler a recreated Android activity connects watches the reused window again.
		private IControlsVisualElement? _viewWatchedForWindowChanges;
		private Window? _windowWatchedForDestroying;

		private void StartWatchingWindowForDestroying()
		{
			StopWatchingWindowForDestroying();

			_viewWatchedForWindowChanges = VirtualView as IControlsVisualElement;
			if (_viewWatchedForWindowChanges is null)
			{
				return;
			}

			_viewWatchedForWindowChanges.WindowChanged += OnVirtualViewWindowChanged;
			WatchWindowForDestroying(_viewWatchedForWindowChanges.Window);
		}

		private void StopWatchingWindowForDestroying()
		{
			if (_viewWatchedForWindowChanges is not null)
			{
				_viewWatchedForWindowChanges.WindowChanged -= OnVirtualViewWindowChanged;
				_viewWatchedForWindowChanges = null;
			}

			WatchWindowForDestroying(null);
		}

		private void OnVirtualViewWindowChanged(object? sender, EventArgs e)
		{
			WatchWindowForDestroying(_viewWatchedForWindowChanges?.Window);
		}

		private void WatchWindowForDestroying(Window? window)
		{
			if (_windowWatchedForDestroying is not null)
			{
				_windowWatchedForDestroying.Destroying -= OnWindowDestroying;
			}

			_windowWatchedForDestroying = window;

			if (_windowWatchedForDestroying is not null)
			{
				_windowWatchedForDestroying.Destroying += OnWindowDestroying;
			}
		}

		/// <summary>
		/// Window.Destroying disconnects the window's own handler but not this one: on Android the window
		/// keeps its scope so a recreated activity can reuse it, and on iOS and Mac Catalyst the page stays
		/// connected (https://github.com/dotnet/maui/issues/40928). Nothing else disposes the WebViewManager
		/// then, so the Razor components, their timers and JS calls would keep running next to the app the
		/// next window starts, for the life of the process (https://github.com/dotnet/maui/issues/40056).
		/// </summary>
		private void OnWindowDestroying(object? sender, EventArgs e)
		{
			// An earlier Destroying subscriber can move the page into another window or disconnect this handler.
			// The event still reaches this callback, because it was raised before either unsubscribed it.
			if (!ReferenceEquals(sender, _windowWatchedForDestroying) || IsHandlerDisconnectPolicyManual())
			{
				return;
			}

			VirtualView.DisconnectHandlers();
		}

		private bool IsHandlerDisconnectPolicyManual()
		{
			// RealParent, not Parent: a ContentPresenter makes its templated page the Parent of the view it hosts,
			// while a page-level DisconnectHandlers() walks down through the presenter and stops at its policy.
			for (var element = VirtualView as Element; element is not null and not Window; element = element.RealParent)
			{
				if (HandlerProperties.GetDisconnectPolicy(element) == HandlerDisconnectPolicy.Manual)
				{
					return true;
				}
			}

			return false;
		}
	}
}
#endif
