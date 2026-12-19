using System;
using System.Collections.Generic;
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
	[Fact]
	public void SubclassPropertyChangeInfersPropertyName()
	{
		var bwv = new BlazorWebViewWithStatus();

		Assert.PropertyChanged(bwv, nameof(BlazorWebViewWithStatus.Status), () => bwv.Status = "Ready");
	}

	sealed class BlazorWebViewWithStatus : BlazorWebView
	{
		public string Status
		{
			get;
			set
			{
				field = value;
				OnPropertyChanged();
			}
		} = string.Empty;
	}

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
			var bwv = new BlazorWebView();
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
	public async Task DestroyedWindowNoLongerReachesBlazorWebView()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		var disposed = CreateDisposedSignal();
		var bwv = CreateDisposalTrackingBlazorWebView(disposed);
		var window = new Window(new ContentPage { Content = bwv });
		Assert.Single(GetDestroyingSubscriptions(window, bwv));

		await InvokeOnMainThreadAsync(async () =>
		{
			var firstHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			await WebViewHelpers.WaitForWebViewReady(firstHandler.PlatformView);
			await WebViewHelpers.WaitForControlDiv(firstHandler.PlatformView, controlValueToWaitFor: "Rendered");

			((IWindow)window).Destroying();

			await disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Empty(GetDestroyingSubscriptions(window, bwv));

			// The view is still in the destroyed window's page. Raising that window's Destroying again must
			// leave a handler connected later alone.
			var secondDisposed = CreateDisposedSignal();
			bwv.RootComponents[0].Parameters[nameof(DisposalTrackingComponent.Disposed)] = secondDisposed;
			var secondHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			try
			{
				await WebViewHelpers.WaitForWebViewReady(secondHandler.PlatformView);
				await WebViewHelpers.WaitForControlDiv(secondHandler.PlatformView, controlValueToWaitFor: "Rendered");

				RaiseDestroying(window);

				await Task.Delay(TimeSpan.FromSeconds(1));
				Assert.Same(secondHandler, bwv.Handler);
				Assert.False(secondDisposed.Task.IsCompleted);
			}
			finally
			{
				((IElementHandler)secondHandler).DisconnectHandler();
			}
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
			var bwv = new BlazorWebView();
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
			IWindow window = new Window(page);
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			try
			{
				// The presenter makes the page the view's Parent, so the policy sits on an element Parent skips.
				Assert.Same(page, bwv.Parent);
				Assert.Same(window, bwv.Window);

				window.Destroying();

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
			var bwv = new BlazorWebView();
			var page = new ContentPage { Content = bwv };
			var previousWindow = new Window();
			Window newWindow = null;
			EventHandler movePageToNewWindow = (sender, args) => newWindow = new Window(page);

			// Subscribed before the page arrives, so it runs before the view's own Destroying callback.
			previousWindow.Destroying += movePageToNewWindow;
			previousWindow.Page = page;
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			try
			{
				((IWindow)previousWindow).Destroying();

				Assert.Same(newWindow, bwv.Window);
				Assert.Same(bwvHandler, bwv.Handler);
				Assert.Single(GetDestroyingSubscriptions(newWindow, bwv));
			}
			finally
			{
				previousWindow.Destroying -= movePageToNewWindow;
				((IElementHandler)bwvHandler).DisconnectHandler();
			}
		});
	}

	static void RaiseDestroying(Window window)
	{
		// IWindow.Destroying throws for a destroyed window, so the subscribers are invoked directly.
		GetDestroyingDelegate(window)?.Invoke(window, EventArgs.Empty);
	}
#endif

	[Fact]
	public void BlazorWebViewFollowsItsWindowForDestroying()
	{
		var bwv = new BlazorWebView();
		var page = new ContentPage { Content = bwv };
		var previousWindow = new Window(page);
		Assert.Single(GetDestroyingSubscriptions(previousWindow, bwv));

		var newWindow = new Window(page);
		Assert.Empty(GetDestroyingSubscriptions(previousWindow, bwv));
		Assert.Single(GetDestroyingSubscriptions(newWindow, bwv));

		page.Content = null;
		Assert.Null(bwv.Window);
		Assert.Empty(GetDestroyingSubscriptions(newWindow, bwv));
	}

	static Delegate[] GetDestroyingSubscriptions(Window window, BlazorWebView bwv)
	{
		var destroying = GetDestroyingDelegate(window);
		return Array.FindAll(destroying?.GetInvocationList() ?? Array.Empty<Delegate>(),
			callback => ReferenceEquals(callback.Target, bwv));
	}

	static EventHandler GetDestroyingDelegate(Window window)
	{
		var field = typeof(Window).GetField(nameof(Window.Destroying), BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.NotNull(field);
		return (EventHandler)field.GetValue(window);
	}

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
