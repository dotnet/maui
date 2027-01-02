using Microsoft.Maui.Graphics;
using System;
using System.Threading.Tasks;
using Microsoft.Maui.Media;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
#if (NETSTANDARD || !PLATFORM) || (NET6_0_OR_GREATER && !IOS && !ANDROID)
using IPlatformViewHandler = Microsoft.Maui.IViewHandler;
#endif
#if IOS || MACCATALYST
using PlatformView = UIKit.UIView;
using ParentView = UIKit.UIView;
#elif ANDROID
using PlatformView = Android.Views.View;
using ParentView = Android.Views.IViewParent;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;
using ParentView = Microsoft.UI.Xaml.DependencyObject;
#else
using PlatformView = System.Object;
using ParentView = System.Object;
#endif

namespace Microsoft.Maui
{
	public static partial class ViewExtensions
	{
		[ThreadStatic]
		static HandlerDisconnectTraversal? _disconnectTraversal;

		internal static HandlerDisconnectTraversal? GetDisconnectTraversal(IElementHandler handler, IElement view) =>
			_disconnectTraversal is { } traversal &&
			ReferenceEquals(traversal.CurrentHandler, handler) &&
			ReferenceEquals(traversal.CurrentView, view) ? traversal : null;

		internal sealed class HandlerDisconnectTraversal(List<IView> views)
		{
			HashSet<IView>? _scheduledViews;

			internal IView? CurrentView { get; set; }
			internal IElementHandler? CurrentHandler { get; set; }

			internal bool Contains(IView view) =>
				(_scheduledViews ??= new(views, ViewReferenceComparer.Instance)).Contains(view);

			sealed class ViewReferenceComparer : IEqualityComparer<IView>
			{
				internal static readonly ViewReferenceComparer Instance = new();

				public bool Equals(IView? x, IView? y) => ReferenceEquals(x, y);

				public int GetHashCode(IView obj) => RuntimeHelpers.GetHashCode(obj);
			}
		}

		public static void DisconnectHandlers(this IView view)
		{
			// For our first go here
			// My thinking is to build a flat list of all views in the tree
			// And then iterate down the list disconnecting handlers.
			// This gives me a stable list of views to call disconnecthandler on
			// I'm assuming as this PR evolves we'll probably add some interfaces
			// that allow handlers to manage their own children and disconnect flow
			List<IView> _flatList = new List<IView>();
			BuildFlatList(view, _flatList);

			var previousTraversal = _disconnectTraversal;
			var traversal = new HandlerDisconnectTraversal(_flatList);
			_disconnectTraversal = traversal;
			try
			{
				foreach (var viewToDisconnect in _flatList)
				{
					traversal.CurrentView = viewToDisconnect;
					traversal.CurrentHandler = viewToDisconnect.Handler;
					traversal.CurrentHandler?.DisconnectHandler();
				}
			}
			finally
			{
				_disconnectTraversal = previousTraversal;
			}

			// Non-IView IVisualTreeElement nodes (e.g. ShellItem/ShellSection) can't be added to
			// the flat list, but traversal must continue through them since their descendants
			// (e.g. pages hosted inside a Shell) can still be IView.
			static void BuildFlatList(object element, List<IView> flatList)
			{
				if (element is IHandlerDisconnectPolicies handlerProperties && handlerProperties.DisconnectPolicy == HandlerDisconnectPolicy.Manual)
				{
					return;
				}

				if (element is IView elementView)
				{
					flatList.Add(elementView);
				}

				if (element is IVisualTreeElement vte)
				{
					foreach (var child in vte.GetVisualChildren())
					{
						BuildFlatList(child, flatList);
					}
				}
			}
		}

		/// <summary>
		/// Captures a screenshot of the specified <paramref name="view"/>.
		/// </summary>
		/// <remarks>
		/// On non-built-in platform TFMs (e.g. <c>net10.0-macos</c> AppKit backends,
		/// <c>net10.0</c> Linux/GTK backends) where MAUI does not ship a screenshot
		/// implementation, capture is routed through the registered screenshot service.
		/// Third-party platform backends opt in by registering an <see cref="IScreenshot"/>
		/// implementation that also implements <see cref="IViewScreenshot"/> in the app's
		/// <see cref="System.IServiceProvider"/>:
		/// <code>
		/// builder.Services.AddSingleton&lt;IScreenshot, AppKitScreenshotImplementation&gt;();
		/// </code>
		/// The dispatch resolves that service from the handler's
		/// <see cref="IElementHandler.MauiContext"/> and forwards the view's container view
		/// (or, failing that, its platform view) to
		/// <see cref="IViewScreenshot.CaptureViewAsync(object)"/>. When no capable service is
		/// registered (or the <see cref="IElementHandler.PlatformView"/> is
		/// <see langword="null"/>), the returned task resolves to <see langword="null"/>.
		/// </remarks>
		public static Task<IScreenshotResult?> CaptureAsync(this IView view)
		{
#if PLATFORM
			if (view?.ToPlatform() is not PlatformView platformView)
				return Task.FromResult<IScreenshotResult?>(null);

			if (!Screenshot.Default.IsCaptureSupported)
				return Task.FromResult<IScreenshotResult?>(null);

#if WINDOWS
			// RenderTargetBitmap cannot capture the WebView2 surface inside its wrapper.
			// Pass the initialized control to the WebView2 capture path in Essentials.
			if (platformView is Platform.WrapperView { Child: Microsoft.UI.Xaml.Controls.WebView2 { CoreWebView2: not null } webView })
				return CaptureAsync(webView);
#endif
			return CaptureAsync(platformView);
#else
			// Prefer the container view (clip/shadow/border) like the #if PLATFORM path's
			// view.ToPlatform() does; fall back to the raw platform view. The shared dispatch
			// helper resolves the registered IViewScreenshot and stays graceful (returns null
			// when capture is unavailable) to preserve this path's contract.
			var handler = view?.Handler;
			var captureView = (handler as IViewHandler)?.ContainerView ?? handler?.PlatformView;
			return ScreenshotDispatch.CaptureAsync(handler, captureView);
#endif
		}


#if PLATFORM
		async static Task<IScreenshotResult?> CaptureAsync(PlatformView window) =>
			await Screenshot.Default.CaptureAsync(window);
#endif

		internal static bool NeedsContainer(this IView? view)
		{
			if (view?.Clip != null || view?.Shadow != null)
				return true;

#if ANDROID
			if (view?.InputTransparent == true)
				return true;
#endif

#if ANDROID || IOS
#pragma warning disable CS0618 // Type or member is obsolete
			if (view is IBorder border && border.Border != null)
				return true;
#pragma warning restore CS0618 // Type or member is obsolete
#elif WINDOWS
			if (view is IBorderView border)
				return border?.Shape != null || border?.Stroke != null;
#endif
			return false;
		}

	}
}
