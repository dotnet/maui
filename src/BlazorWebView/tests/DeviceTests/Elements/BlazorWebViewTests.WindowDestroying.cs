using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.MauiBlazorWebView.DeviceTests.Components;
using Xunit;

namespace Microsoft.Maui.MauiBlazorWebView.DeviceTests.Elements;

public partial class BlazorWebViewTests
{
	[Fact]
	public async Task DestroyingWindowDisposesRootComponents()
	{
		// https://github.com/dotnet/maui/issues/40056
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		var disposed = CreateDisposedSignal();
		var bwv = CreateDisposalTrackingBlazorWebView(disposed);
		IWindow window = new Window(new ContentPage { Content = bwv });

		await InvokeOnMainThreadAsync(async () =>
		{
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			await WebViewHelpers.WaitForWebViewReady(bwvHandler.PlatformView);
			await WebViewHelpers.WaitForControlDiv(bwvHandler.PlatformView, controlValueToWaitFor: "Rendered");

			window.Destroying();

			await disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Null(bwv.Handler);
		});
	}

	[Fact]
	public async Task DestroyingWindowKeepsBlazorWebViewWithManualDisconnectPolicy()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		var disposed = CreateDisposedSignal();
		var bwv = CreateDisposalTrackingBlazorWebView(disposed);
		var page = new ContentPage { Content = bwv };
		HandlerProperties.SetDisconnectPolicy(page, HandlerDisconnectPolicy.Manual);
		IWindow window = new Window(page);

		await InvokeOnMainThreadAsync(async () =>
		{
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			try
			{
				await WebViewHelpers.WaitForWebViewReady(bwvHandler.PlatformView);
				await WebViewHelpers.WaitForControlDiv(bwvHandler.PlatformView, controlValueToWaitFor: "Rendered");

				window.Destroying();

				await Task.Delay(TimeSpan.FromSeconds(1));
				Assert.Same(bwvHandler, bwv.Handler);
				Assert.False(disposed.Task.IsCompleted);
			}
			finally
			{
				((IElementHandler)bwvHandler).DisconnectHandler();
			}
		});
	}

#if !WINDOWS
	// Windows keeps its own teardown: Window.Destroying disconnects the handlers of its Page even after that page moved
	// to another window, and BlazorWebView.Windows.cs stays subscribed to a destroyed window.
	[Fact]
	public async Task DestroyingPreviousWindowKeepsBlazorWebViewShownInNewWindow()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		var disposed = CreateDisposedSignal();
		var bwv = CreateDisposalTrackingBlazorWebView(disposed);
		var page = new ContentPage { Content = bwv };
		var previousWindow = new Window(page);

		await InvokeOnMainThreadAsync(async () =>
		{
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			try
			{
				await WebViewHelpers.WaitForWebViewReady(bwvHandler.PlatformView);
				await WebViewHelpers.WaitForControlDiv(bwvHandler.PlatformView, controlValueToWaitFor: "Rendered");

				// The page is reused in a new window while the previous one still exists (replacing the
				// previous window's Page would disconnect it before this test gets to the point).
				var newWindow = new Window(page);
				Assert.Same(newWindow, bwv.Window);

				((IWindow)previousWindow).Destroying();

				await Task.Delay(TimeSpan.FromSeconds(1));
				Assert.Same(bwvHandler, bwv.Handler);
				Assert.False(disposed.Task.IsCompleted);
			}
			finally
			{
				((IElementHandler)bwvHandler).DisconnectHandler();
			}
		});
	}

	[Fact]
	public Task DestroyingRecreatedWindowDisconnectsNewBlazorWebViewHandler()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		return InvokeOnMainThreadAsync(() =>
		{
			var bwv = CreateBlazorWebViewWithHostPage();
			var window = new Window(new ContentPage { Content = bwv });
			IWindow lifecycle = window;
			try
			{
				var firstHandler = CreateHandler<BlazorWebViewHandler>(bwv);
				lifecycle.Created();
				lifecycle.Destroying();
				Assert.Null(bwv.Handler);

				var secondHandler = CreateHandler<BlazorWebViewHandler>(bwv);
				Assert.NotSame(firstHandler, secondHandler);
				Assert.Same(secondHandler, bwv.Handler);
				Assert.Same(window, bwv.Window);

				lifecycle.Created();
				lifecycle.Destroying();
				Assert.Null(bwv.Handler);
			}
			finally
			{
				bwv.Handler?.DisconnectHandler();
			}
		});
	}

	[Fact]
	public async Task DestroyedWindowNoLongerReachesDisconnectedHandler()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		var disposed = CreateDisposedSignal();
		var bwv = CreateDisposalTrackingBlazorWebView(disposed);
		var page = new ContentPage { Content = bwv };
		var window = new Window(page);

		await InvokeOnMainThreadAsync(async () =>
		{
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			await WebViewHelpers.WaitForWebViewReady(bwvHandler.PlatformView);
			await WebViewHelpers.WaitForControlDiv(bwvHandler.PlatformView, controlValueToWaitFor: "Rendered");
			Assert.Single(GetDestroyingSubscriptions(window, bwvHandler));

			((IWindow)window).Destroying();

			await disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Null(bwv.Handler);
			Assert.Empty(GetDestroyingSubscriptions(window, bwvHandler));

			// The disconnected handler no longer follows the view into another window either.
			var newWindow = new Window(page);
			Assert.Same(newWindow, bwv.Window);
			Assert.Empty(GetDestroyingSubscriptions(newWindow, bwvHandler));
		});
	}

	[Fact]
	public Task DestroyingWindowKeepsBlazorWebViewInManualContentPresenter()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		return InvokeOnMainThreadAsync(() =>
		{
			var bwv = CreateBlazorWebViewWithHostPage();
			var page = new ContentPage
			{
				ControlTemplate = new ControlTemplate(() =>
				{
					var presenter = new ContentPresenter();
					HandlerProperties.SetDisconnectPolicy(presenter, HandlerDisconnectPolicy.Manual);
					return presenter;
				}),
				Content = bwv,
			};
			var window = new Window(page);
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			try
			{
				// The presenter makes the page the view's Parent, so the policy sits on an element Parent skips.
				Assert.Same(page, bwv.Parent);
				Assert.Same(window, bwv.Window);
				Assert.Single(GetDestroyingSubscriptions(window, bwvHandler));

				((IWindow)window).Destroying();

				Assert.Same(bwvHandler, bwv.Handler);
			}
			finally
			{
				((IElementHandler)bwvHandler).DisconnectHandler();
			}
		});
	}

	[Fact]
	public Task DestroyingWindowKeepsBlazorWebViewMovedByEarlierDestroyingSubscriber()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		return InvokeOnMainThreadAsync(() =>
		{
			var bwv = CreateBlazorWebViewWithHostPage();
			var page = new ContentPage { Content = bwv };
			var previousWindow = new Window();
			Window newWindow = null;
			EventHandler movePageToNewWindow = (sender, args) => newWindow = new Window(page);

			// Subscribed before the handler starts watching the window, so it runs before the handler's callback.
			previousWindow.Destroying += movePageToNewWindow;
			previousWindow.Page = page;
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			try
			{
				((IWindow)previousWindow).Destroying();

				Assert.Same(newWindow, bwv.Window);
				Assert.Same(bwvHandler, bwv.Handler);
				Assert.Single(GetDestroyingSubscriptions(newWindow, bwvHandler));
			}
			finally
			{
				previousWindow.Destroying -= movePageToNewWindow;
				((IElementHandler)bwvHandler).DisconnectHandler();
			}
		});
	}

	[Fact]
	public Task DestroyingWindowDisconnectsBlazorWebViewAddedWhileWindowDisappears()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		return InvokeOnMainThreadAsync(() =>
		{
			var page = new ContentPage { Content = new Label() };
			var window = new Window(page);
			IWindow lifecycle = window;
			lifecycle.Activated();
			var bwv = CreateBlazorWebViewWithHostPage();
			BlazorWebViewHandler bwvHandler = null;

			// Destroying() deactivates the window after it marks it destroyed and before it raises Destroying, the
			// point where it also sends the page's Disappearing (which needs a window inside an application).
			PropertyChangedEventHandler addBlazorWebView = (sender, args) =>
			{
				if (args.PropertyName == nameof(Window.IsActivated))
				{
					page.Content = bwv;
					bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
				}
			};
			window.PropertyChanged += addBlazorWebView;
			try
			{
				lifecycle.Destroying();

				Assert.NotNull(bwvHandler);
				Assert.Null(bwv.Handler);
			}
			finally
			{
				window.PropertyChanged -= addBlazorWebView;
				bwv.Handler?.DisconnectHandler();
			}
		});
	}

	[Fact]
	public Task BlazorWebViewHandlerFollowsItsViewIntoEachWindow()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		return InvokeOnMainThreadAsync(() =>
		{
			var bwv = CreateBlazorWebViewWithHostPage();
			var page = new ContentPage { Content = bwv };
			var previousWindow = new Window(page);
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			try
			{
				Assert.Single(GetDestroyingSubscriptions(previousWindow, bwvHandler));

				var newWindow = new Window(page);
				Assert.Empty(GetDestroyingSubscriptions(previousWindow, bwvHandler));
				Assert.Single(GetDestroyingSubscriptions(newWindow, bwvHandler));

				page.Content = null;
				Assert.Null(bwv.Window);
				Assert.Empty(GetDestroyingSubscriptions(newWindow, bwvHandler));

				((IElementHandler)bwvHandler).DisconnectHandler();
				page.Content = bwv;
				Assert.Same(newWindow, bwv.Window);
				Assert.Empty(GetDestroyingSubscriptions(newWindow, bwvHandler));
			}
			finally
			{
				((IElementHandler)bwvHandler).DisconnectHandler();
			}
		});
	}

	// The handler watches the window once it starts its WebViewManager, which needs a host page.
	static BlazorWebView CreateBlazorWebViewWithHostPage() =>
		new() { HostPage = "wwwroot/index.html" };

	static Delegate[] GetDestroyingSubscriptions(Window window, BlazorWebViewHandler bwvHandler)
	{
		var field = typeof(Window).GetField(nameof(Window.Destroying), BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.NotNull(field);
		var destroying = (EventHandler)field.GetValue(window);
		return Array.FindAll(destroying?.GetInvocationList() ?? Array.Empty<Delegate>(),
			callback => ReferenceEquals(callback.Target, bwvHandler));
	}
#endif

	// One signal per rendered component: a component from an earlier test that disposes late cannot complete it.
	static TaskCompletionSource CreateDisposedSignal() =>
		new(TaskCreationOptions.RunContinuationsAsynchronously);

	static BlazorWebViewWithCustomFiles CreateDisposalTrackingBlazorWebView(TaskCompletionSource disposed)
	{
		var bwv = new BlazorWebViewWithCustomFiles
		{
			HostPage = "wwwroot/index.html",
			CustomFiles = new Dictionary<string, string>
			{
				{ "index.html", TestStaticFilesContents.DefaultMauiIndexHtmlContent },
			},
		};
		bwv.RootComponents.Add(new RootComponent
		{
			ComponentType = typeof(DisposalTrackingComponent),
			Selector = "#app",
			Parameters = new Dictionary<string, object>
			{
				{ nameof(DisposalTrackingComponent.Disposed), disposed },
			},
		});
		return bwv;
	}
}
