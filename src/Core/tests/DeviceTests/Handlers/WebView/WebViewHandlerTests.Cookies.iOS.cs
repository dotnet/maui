using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.DeviceTests.Stubs;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WebViewHandlerTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AppCookieIsSentOnFirstLinkedRequestAndRetainedAfterNavigation(bool updateExistingCookie)
		{
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
			using var listener = new TcpListener(IPAddress.Loopback, 0);
			listener.Start();
			var start = new Uri($"http://localhost:{((IPEndPoint)listener.LocalEndpoint).Port}/start");
			var destination = new Uri(start, "/destination");
			var name = $"AppCookie{Guid.NewGuid():N}";
			const string value = "from-app";
			var firstRequestHasCookie = ServeCookieTestAsync(listener, $"{name}={value}", timeout.Token);

			try
			{
				await InvokeOnMainThreadAsync(async () =>
				{
					var webView = new WebViewStub { Cookies = new CookieContainer() };
					if (updateExistingCookie)
						webView.Cookies.Add(start, new Cookie(name, "original", "/"));

					await AttachAndRun(webView, async handler =>
					{
						var loadedStart = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
						var loadedDestination = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
						webView.NavigatedDelegate = (_, url, result) =>
						{
							if (url == start.AbsoluteUri)
								loadedStart.TrySetResult(result);
							else if (url == destination.AbsoluteUri)
								loadedDestination.TrySetResult(result);
						};

						try
						{
							webView.Source = new UrlWebViewSourceStub { Url = start.AbsoluteUri };
							handler.UpdateValue(nameof(IWebView.Source));
							Assert.Equal(WebNavigationResult.Success, await loadedStart.Task.WaitAsync(timeout.Token));
							// Drain the first page's cookie sync before making the app change.
							await handler.SyncPlatformCookiesAsync(start.AbsoluteUri);
							if (updateExistingCookie)
							{
								var initialCookies = await handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore.GetAllCookiesAsync();
								Assert.Contains(initialCookies, cookie => cookie.Name == name && cookie.Value == "original");
							}

							webView.Cookies.Add(start, new Cookie(name, value, "/"));
							await webView.EvaluateJavaScriptAsync("document.getElementById('next').click();");

							Assert.Equal(WebNavigationResult.Success, await loadedDestination.Task.WaitAsync(timeout.Token));
							Assert.True(await firstRequestHasCookie, "The first request to the linked page did not include the app's cookie.");
							await handler.SyncPlatformCookiesAsync(destination.AbsoluteUri);
							Assert.Equal(value, webView.Cookies.GetCookies(destination)[name]?.Value);
						}
						finally
						{
							webView.NavigatedDelegate = null;
							var store = handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore;
							foreach (var cookie in await store.GetAllCookiesAsync())
							{
								if (cookie.Name == name)
									await store.DeleteCookieAsync(cookie);
							}
						}
					});
				});
			}
			finally
			{
				timeout.Cancel();
				try
				{
					await firstRequestHasCookie;
				}
				catch (OperationCanceledException) when (timeout.IsCancellationRequested)
				{
					// The navigation assertions report the timeout if the linked request never arrives.
				}
			}
		}

		[Fact]
		public async Task WebsiteCookieRenewalUpdatesTheManagedExpiration()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var url = new Uri($"https://cookies-{Guid.NewGuid():N}.example.com/");
				const string name = "token";
				var initialExpiry = DateTime.UtcNow.Date.AddDays(1);
				var renewedExpiry = initialExpiry.AddDays(1);
				var webView = new WebViewStub { Cookies = new CookieContainer() };

				await AttachAndRun(webView, async handler =>
				{
					var store = handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore;
					using var initial = new NSHttpCookie(new Cookie(name, "site", "/", url.Host) { Expires = initialExpiry });
					using var renewed = new NSHttpCookie(new Cookie(name, "site", "/", url.Host) { Expires = renewedExpiry });
					try
					{
						await store.SetCookieAsync(initial);
						await handler.SyncPlatformCookiesToVirtualViewAsync(url.AbsoluteUri);
						Assert.Equal(initialExpiry, webView.Cookies.GetCookies(url)[name]?.Expires.ToUniversalTime());

						await store.SetCookieAsync(renewed);
						await handler.SyncPlatformCookiesToVirtualViewAsync(url.AbsoluteUri);
						Assert.Equal(renewedExpiry, webView.Cookies.GetCookies(url)[name]?.Expires.ToUniversalTime());
					}
					finally
					{
						await store.DeleteCookieAsync(renewed);
					}
				});
			});
		}

		[Fact]
		public async Task ImportDoesNotOverwriteAnAppCookieWithADifferentlyCasedName()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var url = new Uri($"https://cookies-{Guid.NewGuid():N}.example.com/");
				var webView = new WebViewStub { Cookies = new CookieContainer() };
				webView.Cookies.Add(url, new Cookie("Token", "app", "/"));

				await AttachAndRun(webView, async handler =>
				{
					var store = handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore;
					using var websiteCookie = new NSHttpCookie("token", "site", "/", url.Host);
					using var appCookie = new NSHttpCookie("Token", "app", "/", url.Host);
					try
					{
						await store.SetCookieAsync(websiteCookie);
						await handler.SyncPlatformCookiesToVirtualViewAsync(url.AbsoluteUri);

						var managed = webView.Cookies.GetCookies(url);
						Assert.Single(managed);
						Assert.Equal("Token", managed[0].Name);
						Assert.Equal("app", managed[0].Value);
						Assert.Contains(await store.GetAllCookiesAsync(),
							cookie => cookie.Domain == url.Host && cookie.Name == "Token" && cookie.Value == "app");
					}
					finally
					{
						await store.DeleteCookieAsync(websiteCookie);
						await store.DeleteCookieAsync(appCookie);
					}
				});
			});
		}

		[Fact]
		public async Task FirstSubdomainSyncDoesNotReimportAnExpiredAppCookie()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var host = $"cookies-{Guid.NewGuid():N}.example.com";
				var parent = new Uri($"https://{host}/account");
				var child = new Uri($"https://child.{host}/account");
				var name = $"AppCookie{Guid.NewGuid():N}";
				var webView = new WebViewStub { Cookies = new CookieContainer() };
				webView.Cookies.Add(parent, new Cookie(name, "parent", "/account", $".{host}"));

				await AttachAndRun(webView, async handler =>
				{
					var store = handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore;
					try
					{
						await handler.SyncPlatformCookiesAsync(parent.AbsoluteUri);
						Assert.Single(await store.GetAllCookiesAsync(), cookie => cookie.Name == name);

						webView.Cookies.GetCookies(parent)[name].Expired = true;
						await handler.SyncPlatformCookiesAsync(child.AbsoluteUri);

						Assert.Null(webView.Cookies.GetCookies(child)[name]);
						Assert.DoesNotContain(await store.GetAllCookiesAsync(), cookie => cookie.Name == name);
					}
					finally
					{
						foreach (var cookie in await store.GetAllCookiesAsync())
						{
							if (cookie.Name == name)
								await store.DeleteCookieAsync(cookie);
						}
					}
				});
			});
		}

		static async Task<bool> ServeCookieTestAsync(TcpListener listener, string expectedCookie, CancellationToken cancellationToken)
		{
			var destinationHasCookie = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			using var registration = cancellationToken.Register(() => destinationHasCookie.TrySetCanceled(cancellationToken));
			_ = AcceptClientsAsync();
			return await destinationHasCookie.Task;

			// WebKit can open speculative connections that stay idle or are reset, so serve each one independently.
			async Task AcceptClientsAsync()
			{
				try
				{
					while (!destinationHasCookie.Task.IsCompleted)
						_ = ServeClientAsync(await listener.AcceptTcpClientAsync(cancellationToken));
				}
				catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
				{
				}
			}

			async Task ServeClientAsync(TcpClient client)
			{
				using var connection = client;
				try
				{
					using var stream = client.GetStream();
					using var reader = new StreamReader(stream, Encoding.ASCII);
					var request = await reader.ReadLineAsync(cancellationToken);
					if (request is null)
						return;

					var hasCookie = false;
					while (await reader.ReadLineAsync(cancellationToken) is { Length: > 0 } header)
					{
						if (header.StartsWith("Cookie: ", StringComparison.OrdinalIgnoreCase))
							hasCookie |= Array.IndexOf(header[8..].Split(';', StringSplitOptions.TrimEntries), expectedCookie) >= 0;
					}

					var isDestination = request.StartsWith("GET /destination ", StringComparison.Ordinal);
					var body = request.StartsWith("GET /start ", StringComparison.Ordinal)
						? """<html><body><a id="next" href="/destination">Next</a></body></html>"""
						: "<html><body>Destination</body></html>";
					var response = $"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";
					await stream.WriteAsync(Encoding.ASCII.GetBytes(response), cancellationToken);
					if (isDestination)
						destinationHasCookie.TrySetResult(hasCookie);
				}
				catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
				{
				}
			}
		}
	}
}
