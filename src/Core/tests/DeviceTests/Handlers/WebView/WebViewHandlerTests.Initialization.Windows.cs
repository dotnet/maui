using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Storage;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WebViewHandlerTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeManagedMauiWebViewLoadsHostlessFile(bool withAttachedHandler)
		{
			var path = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}.html");
			try
			{
				await File.WriteAllTextAsync(path, "<html><body>standalone file</body></html>");
				await InvokeOnMainThreadAsync(async () =>
				{
					var handler = withAttachedHandler ? CreateHandler(new WebViewStub()) : new WebViewHandler();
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
							if (!withAttachedHandler)
								Assert.Null(((IElementHandler)handler).VirtualView);
						});
					}
					finally
					{
						platformView.Close();
						if (withAttachedHandler)
							((IElementHandler)handler).DisconnectHandler();
					}
				});
			}
			finally
			{
				File.Delete(path);
			}
		}

		[Theory]
		[InlineData("about:blank")]
		[InlineData("about:blank#second")]
		public async Task StandaloneMauiWebViewLoadsAndClearsHtmlWithoutVirtualView(string url)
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

						navigated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						var blank = new Uri(url);
						platformView.LoadUrl(blank.AbsoluteUri);

						Assert.True(await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));
						Assert.Equal(blank, platformView.Source);
						Assert.Equal("\"\"", await platformView.ExecuteScriptAsync("document.body.innerText"));
					});
				}
				finally
				{
					platformView.Close();
				}
			});
		}

		[Fact]
		public async Task RequestDelegateLogsMalformedUrlWithoutNavigating()
		{
			var logger = new WebViewInitializationLogger();
			EnsureHandlerCreated(builder =>
				builder.Services.AddSingleton<ILogger<WebViewHandler>>(logger));

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(new WebViewStub());
				var platformView = Assert.IsType<MauiWebView>(handler.PlatformView);
				try
				{
					const string malformedUrl = "https://[";
					var headers = new Dictionary<string, string> { ["X-Maui-Test"] = "value" };
					var originalSource = platformView.Source;
					((IWebViewRequestDelegate)platformView).LoadUrl(malformedUrl, headers);

					Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning &&
						entry.Exception is UriFormatException);
					Assert.Equal(originalSource, platformView.Source);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
					platformView.Close();
				}
			});
		}

		[Fact]
		public async Task StandaloneMauiWebViewLoadsDataUrlWithoutVirtualView()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = new WebViewHandler();
				var platformView = new MauiWebView(handler);
				try
				{
					await AttachAndRun(platformView, async () =>
					{
						await platformView.EnsureCoreWebView2Async();
						var navigated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						platformView.CoreWebView2.NavigationCompleted += (_, args) => navigated.TrySetResult(args.IsSuccess);
						platformView.LoadUrl("data:text/html,%3Cbody%3Estandalone%20data%3C/body%3E");

						Assert.True(await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));
						Assert.Equal("\"standalone data\"", await platformView.ExecuteScriptAsync("document.body.innerText"));
						Assert.Null(((IElementHandler)handler).VirtualView);
					});
				}
				finally
				{
					platformView.Close();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SecondNativeManagedMauiWebViewLoadsAndClearsHtml(bool withCookies)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(new WebViewStub { Cookies = withCookies ? new CookieContainer() : null });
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

						navigated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						var blank = new Uri("about:blank");
						secondView.LoadUrl(blank.AbsoluteUri);

						Assert.True(await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));
						Assert.Equal(blank, secondView.Source);
						Assert.Equal("\"\"", await secondView.ExecuteScriptAsync("document.body.innerText"));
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
		public async Task StandaloneMauiWebViewSetsHostlessCustomSchemeWithoutVirtualView()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = new WebViewHandler();
				var platformView = new MauiWebView(handler);
				try
				{
					var uri = new Uri("maui-test:page");
					Assert.Null(((IElementHandler)handler).VirtualView);
					await platformView.LoadUrlAsync(uri.AbsoluteUri, null);

					// WebView2 resolves registered schemes; verify MAUI hands it the requested URI.
					Assert.Equal(uri, platformView.Source);
				}
				finally
				{
					platformView.Close();
				}
			});
		}

		[Fact]
		public async Task SecondNativeManagedMauiWebViewSetsHostedCustomSchemeWithCookieContainer()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(new WebViewStub { Cookies = new CookieContainer() });
				var secondView = new MauiWebView(handler);
				try
				{
					Assert.Null(handler.PlatformView.CoreWebView2);
					var uri = new Uri("maui-test://bundle/index.html");
					await secondView.LoadUrlAsync(uri.AbsoluteUri, null);

					// WebView2 resolves registered schemes; verify MAUI hands it the requested URI.
					Assert.Equal(uri, secondView.Source);
				}
				finally
				{
					secondView.Close();
					var primary = handler.PlatformView;
					((IElementHandler)handler).DisconnectHandler();
					primary.Close();
				}
			});
		}

		[Theory]
		[InlineData(false, null)]
		[InlineData(true, null)]
		[InlineData(true, "other")]
		[InlineData(true, "clear")]
		public Task SecondNativeManagedMauiWebViewLoadsPlainHttpsWithoutAttachedHeaders(bool withCookies, string cookieHost) =>
			RunSecondNativeManagedPlainHttpsLoad(withCookies, cookieHost);

		// The isolated WebView2 profile gets its own test: it starts and tears down a separate browser
		// process, so it is kept apart from the cases that use the shared default environment.
		[Fact]
		public Task SecondNativeManagedMauiWebViewWithIsolatedProfileLoadsPlainHttpsWithoutAttachedHeaders() =>
			RunSecondNativeManagedPlainHttpsLoad(withCookies: true, cookieHost: "second");

		Task RunSecondNativeManagedPlainHttpsLoad(bool withCookies, string cookieHost)
		{
			return InvokeOnMainThreadAsync(async () =>
			{
				var host = $"{Guid.NewGuid():N}.example.test";
				var url = $"https://{host}/second";
				const string header = "X-Maui-Test";
				var webView = new Controls.WebView { Cookies = withCookies ? new CookieContainer() : null };
				if (cookieHost is not null)
					webView.Cookies!.Add(new Uri(cookieHost is "second" or "clear" ? url : $"https://other.{host}/"),
						new Cookie("MauiSecondary", "present", "/"));
				var handler = CreateHandler(webView);
				var secondView = new MauiWebView(handler);
				var profile = cookieHost == "second" ? new IsolatedWebViewProfile() : null;
				try
				{
					await AttachSecondaryWebView(handler, secondView, cookieHost is "second" or "clear", async () =>
					{
						if (cookieHost == "clear")
						{
							await handler.SyncPlatformCookies(url);
							var cookies = await handler.PlatformView.CoreWebView2.CookieManager.GetCookiesAsync(url);
							Assert.Contains(cookies, cookie => cookie.Name == "MauiSecondary");
							webView.Cookies = new CookieContainer();
						}

						if (profile is not null)
							await profile.InitializeAsync(secondView);
						else
							await EnsureCoreWebView2ReadyAsync(secondView, "secondary WebView");
						var core = secondView.CoreWebView2;
						core.AddWebResourceRequestedFilter(url, CoreWebView2WebResourceContext.Document);
						using var html = new MemoryStream("<html><head><link rel='icon' href='data:,'></head><body>second HTTPS view</body></html>"u8.ToArray());
						var request = new TaskCompletionSource<CoreWebView2WebResourceRequest>(TaskCreationOptions.RunContinuationsAsynchronously);
						core.WebResourceRequested += (sender, args) =>
						{
							args.Response = sender.Environment.CreateWebResourceResponse(
								html.AsRandomAccessStream(), 200, "OK", "Content-Type: text/html");
							request.TrySetResult(args.Request);
						};
						var navigated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						secondView.NavigationCompleted += (_, args) => navigated.TrySetResult(args.IsSuccess);
						var state = handler.GetOrCreateRequestHeaders();
						state.BeginRequest(url, new Dictionary<string, string> { [header] = "attached" });
						state.OnNavigationStarting(1, url, isRedirected: false, canceled: false);
						var pending = state.PendingScope;
						Assert.NotNull(pending);

						secondView.LoadUrl(url);

						var requested = await request.Task.WaitAsync(TimeSpan.FromSeconds(10));
						Assert.True(await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));
						Assert.False(requested.Headers.Contains(header));
						if (cookieHost == "second")
						{
							var cookies = await handler.PlatformView.CoreWebView2.CookieManager.GetCookiesAsync(url);
							Assert.Equal("present", Assert.Single(cookies, cookie => cookie.Name == "MauiSecondary").Value);
							var secondaryCookies = await secondView.CoreWebView2.CookieManager.GetCookiesAsync(url);
							Assert.DoesNotContain(secondaryCookies, cookie => cookie.Name == "MauiSecondary");
						}
						else if (cookieHost == "clear")
						{
							var cookies = await handler.PlatformView.CoreWebView2.CookieManager.GetCookiesAsync(url);
							Assert.DoesNotContain(cookies, cookie => cookie.Name == "MauiSecondary");
						}
						Assert.Equal("\"second HTTPS view\"", await secondView.ExecuteScriptAsync("document.body.innerText"));
						Assert.Same(pending, state.PendingScope);
					});
				}
				finally
				{
					secondView.Close();
					((IElementHandler)handler).DisconnectHandler();
					if (profile is not null)
						await profile.DeleteAsync();
				}
			});
		}

		[Theory]
		[InlineData("appdir-subresource-test.html")]
		[InlineData("https://appdir/appdir-subresource-test.html")]
		public Task SecondNativeManagedMauiWebViewLoadsAppDir(string url) =>
			RunSecondNativeManagedAppDirLoad(url, withCookies: false);

		// Cookies use an isolated WebView2 profile, so this case is kept apart from the shared-environment cases.
		[Fact]
		public Task SecondNativeManagedMauiWebViewWithIsolatedProfileLoadsAppDir() =>
			RunSecondNativeManagedAppDirLoad("appdir-subresource-test.html", withCookies: true);

		Task RunSecondNativeManagedAppDirLoad(string url, bool withCookies)
		{
			return InvokeOnMainThreadAsync(async () =>
			{
				var absoluteUri = new Uri("https://appdir/appdir-subresource-test.html");
				var cookieName = $"MauiAppDir{Guid.NewGuid():N}";
				var webView = new Controls.WebView();
				if (withCookies)
				{
					webView.Cookies = new CookieContainer();
					webView.Cookies.Add(absoluteUri, new Cookie(cookieName, "present", "/"));
				}
				var handler = CreateHandler(webView);
				var secondView = new MauiWebView(handler);
				var profile = withCookies ? new IsolatedWebViewProfile() : null;
				try
				{
					await AttachSecondaryWebView(handler, secondView, withCookies, async () =>
					{
						if (profile is not null)
							await profile.InitializeAsync(secondView);
						else
							await EnsureCoreWebView2ReadyAsync(secondView, "secondary WebView");
						var navigated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						secondView.CoreWebView2.NavigationCompleted += (_, args) => navigated.TrySetResult(args.IsSuccess);

						secondView.LoadUrl(url);

						Assert.True(await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));
						Assert.Equal(absoluteUri, new Uri(secondView.CoreWebView2.Source));
						if (withCookies)
						{
							var cookies = await handler.PlatformView.CoreWebView2.CookieManager.GetCookiesAsync(absoluteUri.AbsoluteUri);
							Assert.Equal("present", Assert.Single(cookies, cookie => cookie.Name == cookieName).Value);
							var secondaryCookies = await secondView.CoreWebView2.CookieManager.GetCookiesAsync(absoluteUri.AbsoluteUri);
							Assert.DoesNotContain(secondaryCookies, cookie => cookie.Name == cookieName);
						}
					});
				}
				finally
				{
					secondView.Close();
					((IElementHandler)handler).DisconnectHandler();
					if (profile is not null)
						await profile.DeleteAsync();
				}
			});
		}

		sealed class IsolatedWebViewProfile
		{
			readonly string _userDataFolder = Path.Combine(
				FileSystem.CacheDirectory,
				"Microsoft.Maui.Core.DeviceTests",
				$"WebView2-{Guid.NewGuid():N}");

			CoreWebView2Environment _environment;
			TaskCompletionSource _browserExited;

			public async Task InitializeAsync(MauiWebView view)
			{
				_environment = await CoreWebView2Environment.CreateWithOptionsAsync(
					browserExecutableFolder: null,
					userDataFolder: _userDataFolder,
					options: new CoreWebView2EnvironmentOptions());
				_browserExited = new(TaskCreationOptions.RunContinuationsAsynchronously);
				_environment.BrowserProcessExited += OnBrowserProcessExited;
				await EnsureCoreWebView2ReadyAsync(view, "isolated-profile WebView", _environment);
			}

			void OnBrowserProcessExited(CoreWebView2Environment sender, CoreWebView2BrowserProcessExitedEventArgs args) =>
				_browserExited.TrySetResult();

			public async Task DeleteAsync()
			{
				var stopwatch = Stopwatch.StartNew();
				if (_browserExited is not null)
				{
					try
					{
						await _browserExited.Task.WaitAsync(TimeSpan.FromSeconds(10));
					}
					catch (TimeoutException)
					{
						Trace.TraceWarning("WebView2 did not release its isolated test profile before the cleanup timeout.");
					}
					finally
					{
						_environment.BrowserProcessExited -= OnBrowserProcessExited;
					}
				}

				var exited = _browserExited?.Task.IsCompletedSuccessfully == true;
				var deleted = false;
				if (exited && Directory.Exists(_userDataFolder))
				{
					Directory.Delete(_userDataFolder, recursive: true);
					deleted = true;
				}

				LastIsolatedProfileCleanup = $"browser exited: {exited} after {stopwatch.ElapsedMilliseconds} ms; " +
					$"profile folder deleted: {deleted}; at {DateTime.UtcNow:O}";
			}
		}

		// Recorded so that a later WebView2 initialization failure can be correlated with the last isolated profile teardown.
		static string LastIsolatedProfileCleanup = "none in this run";

		// EnsureCoreWebView2Async can complete with CoreWebView2 still null when initialization fails. Report why,
		// instead of failing later with a NullReferenceException or an empty Assert.NotNull.
		static async Task EnsureCoreWebView2ReadyAsync(Microsoft.UI.Xaml.Controls.WebView2 view, string name,
			CoreWebView2Environment environment = null)
		{
			var initializedRaised = false;
			Exception initializationException = null;
			void OnInitialized(Microsoft.UI.Xaml.Controls.WebView2 sender, Microsoft.UI.Xaml.Controls.CoreWebView2InitializedEventArgs args)
			{
				initializedRaised = true;
				initializationException = args.Exception;
			}

			var stopwatch = Stopwatch.StartNew();
			view.CoreWebView2Initialized += OnInitialized;
			try
			{
				if (environment is null)
					await view.EnsureCoreWebView2Async();
				else
					await view.EnsureCoreWebView2Async(environment);
			}
			catch (Exception exception)
			{
				throw new InvalidOperationException(
					$"{name}: EnsureCoreWebView2Async threw after {stopwatch.ElapsedMilliseconds} ms. {DescribeWebView2(view)}", exception);
			}
			finally
			{
				view.CoreWebView2Initialized -= OnInitialized;
			}

			Assert.True(view.CoreWebView2 is not null,
				$"{name}: CoreWebView2 is null after EnsureCoreWebView2Async ({stopwatch.ElapsedMilliseconds} ms). " +
				$"CoreWebView2Initialized raised: {initializedRaised}; initialization exception: " +
				$"{initializationException?.ToString() ?? "<none>"}; {DescribeWebView2(view)}");
		}

		static string DescribeWebView2(Microsoft.UI.Xaml.Controls.WebView2 view) =>
			$"IsLoaded: {view.IsLoaded}; XamlRoot: {(view.XamlRoot is null ? "null" : "set")}; Source: {view.Source?.ToString() ?? "<null>"}; " +
			$"last isolated profile cleanup: {LastIsolatedProfileCleanup}";

		Task AttachSecondaryWebView(WebViewHandler handler, MauiWebView secondView, bool attachPrimary, Func<Task> action)
		{
			if (!attachPrimary)
				return AttachAndRun(secondView, action);

			var primary = handler.PlatformView;
			var host = new Microsoft.UI.Xaml.Controls.Grid { Children = { primary, secondView } };
			return AttachAndRun(host, async () =>
			{
				await EnsureCoreWebView2ReadyAsync(primary, "primary WebView");
				await action();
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
						Assert.StartsWith("data:text/html", url, StringComparison.Ordinal);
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
			public string UrlDuringCreation { get; set; }

			protected override Microsoft.UI.Xaml.Controls.WebView2 CreatePlatformView()
			{
				if (UrlDuringCreation is not null)
					NativeView.LoadUrl(UrlDuringCreation);
				return NativeView;
			}
		}

		[Theory]
		[InlineData("index.html")]
		[InlineData("https://appdir/index.html")]
		public async Task PreinitializedMauiWebViewLoadsLocalUrlDuringCreation(string url)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = new PreinitializedWebViewHandler { UrlDuringCreation = url };
				handler.SetMauiContext(MauiContext);
				var platformView = handler.NativeView;

				await AttachAndRun(platformView, async () =>
				{
					await platformView.EnsureCoreWebView2Async();
					try
					{
						handler.SetVirtualView(new WebViewStub());
						Assert.Equal("https://appdir/index.html", platformView.Source?.AbsoluteUri);
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
				});
			});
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
			var logger = new WebViewInitializationLogger<WebViewHandler>();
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

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task FailedFirstCookieLoadLogsErrorWithoutNavigating(bool disposeWindowScope)
		{
			var logger = new WebViewInitializationLogger<MauiWebView>();
			EnsureHandlerCreated(builder =>
				builder.Services.AddSingleton<ILogger<MauiWebView>>(logger));

			await InvokeOnMainThreadAsync(async () =>
			{
				using var scope = MauiContext.Services.CreateScope();
				var context = new MauiContext(scope.ServiceProvider);
				context.SetWindowScope(scope);
				var handler = CreateHandler(new WebViewStub { Cookies = new CookieContainer() }, context);
				var platformView = (MauiWebView)handler.PlatformView;
				var initialization = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var failure = new InvalidOperationException("WebView2 initialization failed.");

				try
				{
					Assert.Null(platformView.CoreWebView2);
					var load = platformView.LoadUrlAsync("https://example.invalid/", () => initialization.Task);
					Assert.False(load.IsCompleted);
					if (disposeWindowScope)
					{
						((IElementHandler)handler).DisconnectHandler();
						context.DisposeWindowScope();
					}

					initialization.SetException(failure);
					await load;

					Assert.Null(platformView.Source);
					var entry = Assert.Single(logger.Entries);
					Assert.Equal(LogLevel.Error, entry.Level);
					Assert.Same(failure, entry.Exception);
					Assert.Equal("Failed to initialize WebView2 for URL navigation.", entry.Message);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
					platformView.Close();
				}
			});
		}

		[Fact]
		public Task FirstCookieLoadDoesNotNavigateAfterDisconnect() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(new WebViewStub { Cookies = new CookieContainer() });
				var platformView = (MauiWebView)handler.PlatformView;
				var initialization = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				platformView.NavigationStarting += (_, args) => args.Cancel = true;

				try
				{
					Assert.Null(platformView.CoreWebView2);
					var load = platformView.LoadUrlAsync("https://example.invalid/", () => initialization.Task);
					Assert.False(load.IsCompleted);
					((IElementHandler)handler).DisconnectHandler();
					await platformView.EnsureCoreWebView2Async();
					Assert.NotNull(platformView.CoreWebView2);
					initialization.SetResult();
					await load;

					Assert.Null(platformView.Source);
				}
				finally
				{
					initialization.TrySetCanceled();
					((IElementHandler)handler).DisconnectHandler();
					platformView.Close();
				}
			});

		[Fact]
		public Task FirstCookieLoadDoesNotReplaceNewerSourceAfterCookiesAreCleared() =>
			InvokeOnMainThreadAsync(async () =>
			{
				const string firstUrl = "https://example.invalid/";
				var latestUri = new Uri("about:blank");
				var view = new WebViewStub { Cookies = new CookieContainer() };
				var handler = CreateHandler(view);
				var platformView = (MauiWebView)handler.PlatformView;
				var initialization = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				platformView.NavigationStarting += (_, args) => args.Cancel = args.Uri == firstUrl;

				try
				{
					Assert.Null(platformView.CoreWebView2);
					var load = platformView.LoadUrlAsync(firstUrl, () => initialization.Task);
					Assert.False(load.IsCompleted);
					view.Cookies = null;
					view.Source = new UrlWebViewSourceStub { Url = latestUri.AbsoluteUri };
					handler.UpdateValue(nameof(IWebView.Source));
					await platformView.EnsureCoreWebView2Async();
					Assert.Equal(latestUri, platformView.Source);
					initialization.SetResult();
					await load;

					Assert.Equal(latestUri, platformView.Source);
				}
				finally
				{
					initialization.TrySetCanceled();
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		sealed class WebViewInitializationLogger<T> : ILogger<T>
		{
			public List<(LogLevel Level, Exception Exception, string Message)> Entries { get; } = new();

			public IDisposable BeginScope<TState>(TState state) => null;

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter) =>
				Entries.Add((logLevel, exception, formatter(state, exception)));
		}
	}
}
