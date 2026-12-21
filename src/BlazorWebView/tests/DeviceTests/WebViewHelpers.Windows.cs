using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace Microsoft.Maui.MauiBlazorWebView.DeviceTests
{
	public static partial class WebViewHelpers
	{
#nullable enable
		public static async Task WaitForWebViewReady(WebView2 wv2)
		{
			ArgumentNullException.ThrowIfNull(wv2);

			var coreOnEntry = wv2.CoreWebView2;
			var loadedOnEntry = wv2.IsLoaded;
			var hasXamlRootOnEntry = wv2.XamlRoot is not null;
			var initializationObserved = false;
			Exception? initializationFailure = null;
			string? processFailure = null;
			string? browserExit = null;
			CoreWebView2Environment? environment = null;

			// WinUI can report initialization failure through the event without faulting EnsureCoreWebView2Async.
			wv2.CoreWebView2Initialized += OnInitialized;
			wv2.CoreProcessFailed += OnProcessFailed;
			try
			{
				if (coreOnEntry is null)
				{
					string version = CoreWebView2Environment.GetAvailableBrowserVersionString(null);
					if (string.IsNullOrEmpty(version))
					{
						throw new InvalidOperationException("WebView2 runtime is not installed.");
					}
					await wv2.EnsureCoreWebView2Async();
				}
				else
				{
					ObserveBrowserExit(coreOnEntry);
				}

				await Retry(
					() => Task.FromResult(wv2.CoreWebView2 is not null),
					timeoutInMS =>
					{
						var initialization = initializationFailure is { } failure
							? $"{failure.GetType().Name} (0x{failure.HResult:X8}): {failure.Message}"
							: initializationObserved ? "succeeded" : "not observed";
						return Task.FromResult(new Exception(
							$"Waited {timeoutInMS}ms but couldn't get CoreWebView2 to be available. " +
							$"On entry: CoreWebView2 present={coreOnEntry is not null}, IsLoaded={loadedOnEntry}, XamlRoot present={hasXamlRootOnEntry}. " +
							$"At timeout: IsLoaded={wv2.IsLoaded}, XamlRoot present={wv2.XamlRoot is not null}. " +
							$"CoreWebView2Initialized: {initialization}. CoreProcessFailed: {processFailure ?? "not observed"}. " +
							$"BrowserProcessExited: {browserExit ?? (environment is null ? "environment unavailable" : "not observed")}.",
							initializationFailure));
					});
			}
			finally
			{
				wv2.CoreWebView2Initialized -= OnInitialized;
				wv2.CoreProcessFailed -= OnProcessFailed;
				if (environment is not null)
					environment.BrowserProcessExited -= OnBrowserProcessExited;
			}

			var domLoaded = false;
			var sem = new SemaphoreSlim(1);
			await sem.WaitAsync();
			wv2.CoreWebView2.DOMContentLoaded += (s, e) =>
			{
				domLoaded = true;
				sem.Release();
			};

			await Task.WhenAny(Task.Delay(1000), sem.WaitAsync());

			if (!domLoaded)
			{
				// It's possible that the DOMContentLoaded event won't fire because it's already loaded by the time we got here. To check
				// for that, we inspect an arbitrary custom HTML element attribute to see if we can find it. If we can find it, then surely
				// the DOM content is loaded, so we can continue with the test.

				await Retry(
					async () =>
					{
						var testHtmlLoadedAttributeValue = await wv2.CoreWebView2.ExecuteScriptAsync("(document.head.attributes['testhtmlloaded']?.value === 'true')");

						// If the event didn't fire, AND we couldn't find the custom HTML element attribute, then the test content didn't load
						return testHtmlLoadedAttributeValue == "true";
					},
					timeoutInMS =>
					{
						return Task.FromResult(new Exception($"Waited {timeoutInMS}ms but couldn't get CoreWebView2.DOMContentLoaded to complete."));
					});
			}

			void OnInitialized(WebView2 sender, CoreWebView2InitializedEventArgs args)
			{
				initializationObserved = true;
				if (args.Exception is { } exception)
					initializationFailure ??= exception;
				else if (sender.CoreWebView2 is { } core)
					ObserveBrowserExit(core);
			}

			void ObserveBrowserExit(CoreWebView2 core)
			{
				if (environment is null && core.Environment is { } coreEnvironment)
				{
					coreEnvironment.BrowserProcessExited += OnBrowserProcessExited;
					environment = coreEnvironment;
				}
			}

			void OnProcessFailed(WebView2 sender, CoreWebView2ProcessFailedEventArgs args) =>
				processFailure = $"{args.ProcessFailedKind}, reason={args.Reason}, exit code={args.ExitCode}";

			void OnBrowserProcessExited(CoreWebView2Environment sender, CoreWebView2BrowserProcessExitedEventArgs args) =>
				browserExit = $"{args.BrowserProcessExitKind}, PID={args.BrowserProcessId}";
		}
#nullable restore

		public static async Task<string> ExecuteScriptAsync(WebView2 webView2, string script)
		{
			return await webView2.CoreWebView2.ExecuteScriptAsync(javaScript: script);
		}
	}
}
