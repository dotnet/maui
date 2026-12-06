using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Storage;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WebViewHandlerTests
	{
		[Fact]
		public async Task StandaloneMauiWebViewLoadsFileUrlWithoutVirtualView()
		{
			var path = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}.html");
			try
			{
				await File.WriteAllTextAsync(path, "<html><body>standalone file</body></html>");
				await InvokeOnMainThreadAsync(async () =>
				{
					var handler = new WebViewHandler();
					var platformView = new MauiWebView(handler);
					try
					{
						await AttachAndRun(platformView, async () =>
						{
							var navigated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
							platformView.NavigationCompleted += (_, args) => navigated.TrySetResult(args.IsSuccess);

							var uri = new Uri(path);
							platformView.LoadUrl(uri.AbsoluteUri);

							Assert.True(await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));
							Assert.Equal(uri, platformView.Source);
							Assert.Equal("\"standalone file\"", await platformView.ExecuteScriptAsync("document.body.innerText"));
							Assert.Null(((IElementHandler)handler).VirtualView);
						});
					}
					finally
					{
						platformView.Close();
					}
				});
			}
			finally
			{
				File.Delete(path);
			}
		}

		[Fact]
		public async Task StandaloneMauiWebViewLoadsHtmlWithoutVirtualView()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = new WebViewHandler();
				var platformView = new MauiWebView(handler);
				try
				{
					await AttachAndRun(platformView, async () =>
					{
						var navigated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						platformView.NavigationCompleted += (_, args) => navigated.TrySetResult(args.IsSuccess);

						platformView.LoadHtml("<html><body>standalone</body></html>", null);

						Assert.True(await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));
						Assert.Equal("\"standalone\"", await platformView.ExecuteScriptAsync("document.body.innerText"));
						Assert.Null(((IElementHandler)handler).VirtualView);
					});
				}
				finally
				{
					platformView.Close();
				}
			});
		}

		[Fact]
		public async Task SecondNativeManagedMauiWebViewLoadsHtml()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(new WebViewStub());
				var secondView = new MauiWebView(handler);
				try
				{
					await AttachAndRun(secondView, async () =>
					{
						var navigated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						secondView.NavigationCompleted += (_, args) => navigated.TrySetResult(args.IsSuccess);

						secondView.LoadHtml("<html><body>second view</body></html>", null);

						Assert.True(await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));
						Assert.Equal("\"second view\"", await secondView.ExecuteScriptAsync("document.body.innerText"));
					});
				}
				finally
				{
					secondView.Close();
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task PreinitializedMauiWebViewRaisesNavigatingAfterConnecting()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = new PreinitializedWebViewHandler();
				handler.SetMauiContext(MauiContext);
				var platformView = handler.NativeView;

				await AttachAndRun(platformView, async () =>
				{
					await platformView.EnsureCoreWebView2Async();
					var navigating = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
					var webView = new WebViewStub
					{
						NavigatingDelegate = (_, url) =>
						{
							navigating.TrySetResult(url);
							return false;
						}
					};

					try
					{
						handler.SetVirtualView(webView);
						platformView.LoadHtml("<html><body>connected</body></html>", null);
						var url = await navigating.Task.WaitAsync(TimeSpan.FromSeconds(10));
						Assert.StartsWith("data:text/html", url);
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
				});
			});
		}

		sealed class PreinitializedWebViewHandler : WebViewHandler
		{
			public PreinitializedWebViewHandler() => NativeView = new MauiWebView(this);

			public MauiWebView NativeView { get; }

			protected override Microsoft.UI.Xaml.Controls.WebView2 CreatePlatformView() => NativeView;
		}

		[Fact]
		public async Task DisconnectDiscardsRequestHeadersBeforeHandlerReuse()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				const string url = "https://example.test/page";
				var handler = CreateHandler(new WebViewStub());
				var platformView = handler.PlatformView;
				Assert.Null(handler.RequestHeaders);
				var state = handler.GetOrCreateRequestHeaders();
				var headers = new Dictionary<string, string> { ["X-Maui-Test"] = "first" };
				state.BeginRequest(url, headers);
				state.OnNavigationStarting(1, url, isRedirected: false, canceled: false);
				state.OnWindowsContentLoading(1, url);
				state.BeginRequest(url, headers);
				state.OnNavigationStarting(2, url, isRedirected: false, canceled: false);

				try
				{
					Assert.NotNull(state.GetReloadHeaders(url));
					Assert.NotNull(state.GetPendingHeaders(url));

					((IElementHandler)handler).DisconnectHandler();
					handler.SetVirtualView(new WebViewStub());

					Assert.Null(handler.RequestHeaders);
				}
				finally
				{
					var currentPlatformView = ((IElementHandler)handler).PlatformView as Microsoft.UI.Xaml.Controls.WebView2;
					((IElementHandler)handler).DisconnectHandler();
					currentPlatformView?.Close();
					platformView.Close();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task FailedCoreWebView2InitializationLogsErrorWithoutThrowing(bool hasException)
		{
			var logger = new WebViewInitializationLogger();
			EnsureHandlerCreated(builder =>
				builder.Services.AddSingleton<ILogger<WebViewHandler>>(logger));

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(new WebViewStub());
				var platformView = handler.PlatformView;
				var exception = hasException ? new InvalidOperationException("WebView2 initialization failed.") : null;

				try
				{
					Assert.Null(platformView.CoreWebView2);
					logger.Entries.Clear();

					handler.ProcessCoreWebView2Initialized(platformView, exception);

					Assert.Null(platformView.CoreWebView2);
					var entry = Assert.Single(logger.Entries);
					Assert.Equal(LogLevel.Error, entry.Level);
					Assert.Same(exception, entry.Exception);
					Assert.Equal("Failed to initialize WebView2.", entry.Message);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
					platformView.Close();
				}
			});
		}

		sealed class WebViewInitializationLogger : ILogger<WebViewHandler>
		{
			public List<(LogLevel Level, Exception Exception, string Message)> Entries { get; } = new();

			public IDisposable BeginScope<TState>(TState state) => null;

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter) =>
				Entries.Add((logLevel, exception, formatter(state, exception)));
		}
	}
}
