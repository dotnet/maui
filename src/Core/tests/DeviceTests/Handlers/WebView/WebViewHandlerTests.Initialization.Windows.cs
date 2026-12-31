using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WebViewHandlerTests
	{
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
