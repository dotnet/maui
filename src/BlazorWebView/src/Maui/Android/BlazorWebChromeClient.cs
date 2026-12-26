using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Net;
using Android.OS;
using Android.Webkit;
using Microsoft.Extensions.Logging;
using Microsoft.Maui;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Storage;
using AView = Android.Views.View;
using File = Java.IO.File;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	class BlazorWebChromeClient : WebChromeClient
	{
		readonly global::System.WeakReference<Activity?> _activityReference;
		readonly ILogger _logger;
		readonly WebViewFullScreenPresenter _fullScreenPresenter = new();
		bool _isDisconnected;

		public BlazorWebChromeClient(Activity? activity, ILogger logger)
		{
			_activityReference = new global::System.WeakReference<Activity?>(activity);
			_logger = logger;
		}

		// Overriding OnShowCustomView is what makes the WebView report document.fullscreenEnabled
		// as true; without it, requestFullscreen() rejects and the <video> fullscreen button is disabled.
		public override void OnShowCustomView(AView? view, ICustomViewCallback? callback)
		{
			if (view is null || callback is null)
			{
				base.OnShowCustomView(view, callback);
				return;
			}

			if (_isDisconnected)
			{
				// Nothing would ever hide a view shown now (see Disconnect), so tell the page it stays out of fullscreen.
				callback.OnCustomViewHidden();
				return;
			}

			if (_fullScreenPresenter.IsShowing)
			{
				OnHideCustomView();
				return;
			}

			_activityReference.TryGetTarget(out var activity);
			_fullScreenPresenter.Show(activity, view, callback);
		}

		public override void OnHideCustomView()
		{
			_activityReference.TryGetTarget(out var activity);
			_fullScreenPresenter.Hide(activity);
		}

		/// <summary>
		/// Leaves fullscreen and refuses to enter it again; called when the handler disconnects. The WebView keeps this
		/// client until its components are disposed, so the page can still ask for fullscreen, and the handler then
		/// detaches the client before destroying the WebView, so Chromium's own OnHideCustomView never arrives. A view
		/// shown in that time would leave the fullscreen view, the landscape orientation and the hidden system bars on
		/// the activity.
		/// </summary>
		internal void Disconnect()
		{
			_isDisconnected = true;

			if (_fullScreenPresenter.IsShowing)
			{
				OnHideCustomView();
			}
		}

		public override bool OnCreateWindow(global::Android.Webkit.WebView? view, bool isDialog, bool isUserGesture, Message? resultMsg)
		{
			if (view?.Context is not null)
			{
				// Intercept _blank target <a> tags to always open in device browser
				// regardless of UrlLoadingStrategy.OpenInWebview

				var hitTestResult = view.GetHitTestResult();
				if (hitTestResult?.Type == global::Android.Webkit.HitTestResult.SrcImageAnchorType)
				{
					var handler = new FocusNodeHrefHandler(view.Context);
					view.RequestFocusNodeHref(handler.ObtainMessage());
				}
				else
				{
					TryOpenInExternalBrowser(view.Context, hitTestResult?.Extra);
				}
			}

			// We don't actually want to create a new WebView window so we just return false
			return false;
		}

		static bool IsClearlyNonLaunchableUrl(string url) =>
			url.StartsWith("data:", global::System.StringComparison.OrdinalIgnoreCase) ||
			url.StartsWith("blob:", global::System.StringComparison.OrdinalIgnoreCase) ||
			url.StartsWith("javascript:", global::System.StringComparison.OrdinalIgnoreCase) ||
			url.StartsWith("about:", global::System.StringComparison.OrdinalIgnoreCase);

		static void TryOpenInExternalBrowser(Context context, string? url)
		{
			if (string.IsNullOrWhiteSpace(url) || IsClearlyNonLaunchableUrl(url))
			{
				return;
			}

			try
			{
				var intent = new Intent(Intent.ActionView, Uri.Parse(url));
				context.StartActivity(intent);
			}
			catch (ActivityNotFoundException)
			{
				// No handler available for this URL scheme.
			}
		}

		sealed class FocusNodeHrefHandler : Handler
		{
			readonly Context _context;

			public FocusNodeHrefHandler(Context context) : base(Looper.MainLooper!)
			{
				_context = context;
			}

			public override void HandleMessage(Message msg)
			{
				try
				{
					var url = msg.Data?.GetString("url");
					TryOpenInExternalBrowser(_context, url);
				}
				finally
				{
					Dispose();
				}
			}
		}

		public override bool OnShowFileChooser(global::Android.Webkit.WebView? view, IValueCallback? filePathCallback, FileChooserParams? fileChooserParams)
		{
			if (filePathCallback is null)
			{
				return base.OnShowFileChooser(view, filePathCallback, fileChooserParams);
			}

			CallFilePickerAsync(filePathCallback, fileChooserParams).FireAndForget(_logger);
			return true;
		}

		private static async Task CallFilePickerAsync(IValueCallback filePathCallback, FileChooserParams? fileChooserParams)
		{
			var pickOptions = GetPickOptions(fileChooserParams);
			var fileResults = fileChooserParams?.Mode == ChromeFileChooserMode.OpenMultiple ?
					await FilePicker.PickMultipleAsync(pickOptions) :
					new[] { (await FilePicker.PickAsync(pickOptions))! };

			if (fileResults?.All(f => f is null) ?? true)
			{
				// Task was cancelled, return null to original callback
				filePathCallback.OnReceiveValue(null);
				return;
			}

			var fileUris = new List<Uri>(fileResults.Count());
			foreach (var fileResult in fileResults)
			{
				if (fileResult is null)
				{
					continue;
				}

				var javaFile = new File(fileResult.FullPath);
				var androidUri = Uri.FromFile(javaFile);

				if (androidUri is not null)
				{
					fileUris.Add(androidUri);
				}
			}

			filePathCallback.OnReceiveValue(fileUris.ToArray());
			return;
		}

		private static PickOptions? GetPickOptions(FileChooserParams? fileChooserParams)
		{
			var acceptedFileTypes = fileChooserParams?.GetAcceptTypes();
			if (acceptedFileTypes is null ||
				// When the accept attribute isn't provided GetAcceptTypes returns: [ "" ]
				// this must be filtered out.
				(acceptedFileTypes.Length == 1 && string.IsNullOrEmpty(acceptedFileTypes[0])))
			{
				return null;
			}

			var pickOptions = new PickOptions()
			{
				FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
				{
					{ DevicePlatform.Android, acceptedFileTypes }
				})
			};
			return pickOptions;
		}
	}
}
