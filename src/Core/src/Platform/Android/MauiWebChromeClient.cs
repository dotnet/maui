#nullable disable
using System;
using System.Collections.Generic;
using Android.App;
using Android.Content;
using Android.Views;
using Android.Webkit;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Storage;
using Object = Java.Lang.Object;
using AndroidUri = Android.Net.Uri;

namespace Microsoft.Maui.Platform
{
	public class MauiWebChromeClient : WebChromeClient
	{
		WeakReference<Activity> _activityRef;
		Dictionary<int, IValueCallback> _fileChooserCallbacks;
		readonly WebViewFullScreenPresenter _fullScreenPresenter = new();

		public MauiWebChromeClient(IWebViewHandler handler)
			: this((IViewHandler)handler)
		{
		}

		/// <summary>
		/// Initializes an Android WebChromeClient using the MAUI context of a view handler.
		/// </summary>
		/// <param name="handler">The connected view handler used to locate the Android activity.</param>
		/// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
		/// <remarks>
		/// This overload supports both WebView and HybridWebView handlers.
		/// For HybridWebView, pass the <see cref="IHybridWebViewHandler"/> directly and install the
		/// client on its <see cref="IHybridWebViewHandler.PlatformView"/> instead of casting to
		/// <see cref="IWebViewHandler"/>. A custom client subclass should accept an
		/// <see cref="IViewHandler"/> and pass it to this constructor.
		/// The default Android HybridWebView ends the outgoing client's fullscreen session and cancels
		/// pending file chooser callbacks when the client is replaced or cleared. The app that creates
		/// the client still owns its disposal.
		/// </remarks>
		public MauiWebChromeClient(IViewHandler handler)
		{
			_ = handler ?? throw new ArgumentNullException(nameof(handler));

			SetContext(handler);
		}

		public override bool OnShowFileChooser(WebView webView, IValueCallback filePathCallback, FileChooserParams fileChooserParams)
		{
			base.OnShowFileChooser(webView, filePathCallback, fileChooserParams);
			return ChooseFile(filePathCallback, fileChooserParams.CreateIntent(), fileChooserParams.Title);
		}

		public void UnregisterCallbacks() => DetachFileChooserCallbacks();

		Dictionary<int, IValueCallback> DetachFileChooserCallbacks()
		{
			var pendingCallbacks = _fileChooserCallbacks;
			_fileChooserCallbacks = null;
			if (pendingCallbacks is null)
				return null;

			foreach (int requestCode in pendingCallbacks.Keys)
			{
				ActivityResultCallbackRegistry.UnregisterActivityResultCallback(requestCode);
			}

			return pendingCallbacks;
		}

		protected bool ChooseFile(IValueCallback filePathCallback, Intent intent, string title)
		{
			if (!_activityRef.TryGetTarget(out Activity activity))
				return false;

			var requestCode = RegisterFileChooserCallback(filePathCallback);
			try
			{
				activity.StartActivityForResult(Intent.CreateChooser(intent, title), requestCode);
			}
			catch
			{
				ActivityResultCallbackRegistry.UnregisterActivityResultCallback(requestCode);
				_fileChooserCallbacks?.Remove(requestCode);
				throw;
			}

			return true;
		}

		internal int RegisterFileChooserCallback(IValueCallback filePathCallback)
		{
			var pendingCallbacks = _fileChooserCallbacks ??= new();
			int requestCode = 0;
			requestCode = ActivityResultCallbackRegistry.RegisterActivityResultCallback((resultCode, intentData) =>
			{
				if (_fileChooserCallbacks != pendingCallbacks ||
					!pendingCallbacks.Remove(requestCode, out var callback) || callback is null)
					return;

				Object result = IsFileChooserResultValid(intentData)
					? ParseResult(resultCode, intentData)
					: null;
				callback.OnReceiveValue(result);
			});
			pendingCallbacks.Add(requestCode, filePathCallback);
			return requestCode;
		}

		internal static bool IsFileChooserResultValid(Intent intent)
		{
			if (intent is null)
				return true;

			if (!IsFileChooserUriValid(intent.Data))
				return false;

			var clipData = intent.ClipData;
			if (clipData is null)
				return true;

			for (var i = 0; i < clipData.ItemCount; i++)
			{
				if (!IsFileChooserUriValid(clipData.GetItemAt(i)?.Uri))
					return false;
			}

			return true;
		}

		static bool IsFileChooserUriValid(AndroidUri uri)
		{
			if (uri is null || !string.Equals(uri.Scheme, FileSystemUtils.UriSchemeFile, StringComparison.OrdinalIgnoreCase))
				return true;

			return FileSystemUtils.TryGetValidatedPhysicalPath(uri.Path, out _);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				UnregisterCallbacks();

			base.Dispose(disposing);
		}

		// OnShowCustomView operate the perform call back to video view functionality
		// is visible in the view.
		public override void OnShowCustomView(View view, ICustomViewCallback callback)
		{
			if (_fullScreenPresenter.IsShowing)
			{
				OnHideCustomView();
				return;
			}

			_activityRef.TryGetTarget(out Activity context);
			_fullScreenPresenter.Show(context, view, callback);
		}


		// OnHideCustomView is the WebView call back when the load view in full screen
		// and hide the custom container view.
		public override void OnHideCustomView() => HideFullScreen();

		void HideFullScreen()
		{
			if (_activityRef?.TryGetTarget(out Activity context) == true)
				_fullScreenPresenter.Hide(context);
		}

		internal void CleanUpDetachedView()
		{
			// Fullscreen and file chooser callbacks can reenter client replacement.
			var pendingCallbacks = DetachFileChooserCallbacks();
			HideFullScreen();
			if (pendingCallbacks is not null)
			{
				foreach (var callback in pendingCallbacks.Values)
				{
					callback?.OnReceiveValue(null);
				}
			}
		}

		internal void Disconnect()
		{
			UnregisterCallbacks();
			_activityRef = null;
		}

		protected virtual Object ParseResult(Result resultCode, Intent data)
		{
			return FileChooserParams.ParseResult((int)resultCode, data);
		}

		void SetContext(IViewHandler handler)
		{
			var activity = (handler?.MauiContext?.Context?.GetActivity()) ?? ApplicationModel.Platform.CurrentActivity;

			if (activity is null)
				handler?.MauiContext?.CreateLogger<WebViewHandler>()?.LogWarning($"Failed to set the activity of the WebChromeClient, can't show pickers on the Webview");

			_activityRef = new WeakReference<Activity>(activity);
		}
	}
}