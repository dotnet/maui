#nullable enable
using System;
using System.Threading.Tasks;
using Android.Views;
using Android.Webkit;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class HybridWebViewTests_Initialization
{
	[Fact]
	public Task DisconnectHandlerClearsInstalledCustomChromeClient() =>
		RunTest(_ => { }, (handler, _) =>
		{
			using var client = new CustomChromeClient(handler);
			var platformView = handler.PlatformView;
			platformView.SetWebChromeClient(client);
			if (OperatingSystem.IsAndroidVersionAtLeast(26))
				Assert.Same(client, platformView.WebChromeClient);

			((IElementHandler)handler).DisconnectHandler();

			if (OperatingSystem.IsAndroidVersionAtLeast(26))
				Assert.NotSame(client, platformView.WebChromeClient);
		});

	[Fact]
	public Task DisconnectHandlerRemovesClippingContainer() =>
		RunTest(_ => { }, (handler, view) =>
		{
			var platformView = handler.PlatformView;
			var container = Assert.IsType<WrapperView>(handler.ContainerView);
			var parent = Assert.IsAssignableFrom<ViewGroup>(container.Parent);
			Assert.Same(container, platformView.Parent);
			Assert.True(container.ClipChildren);
			Assert.Null(platformView.ClipBounds);

			((IElementHandler)handler).DisconnectHandler();
			Assert.Null(container.Parent);
			Assert.Null(platformView.Parent);
			Assert.Equal(0, container.ChildCount);
			Assert.Null(handler.ContainerView);
			Assert.False(handler.HasContainer);

			handler.SetVirtualView(view);
			var newContainer = Assert.IsType<WrapperView>(handler.ContainerView);
			Assert.NotSame(container, newContainer);
			Assert.NotSame(platformView, handler.PlatformView);
			Assert.Same(newContainer, handler.PlatformView.Parent);
			Assert.True(newContainer.ClipChildren);
			Assert.Null(handler.PlatformView.ClipBounds);
			parent.AddView(newContainer);

			((IElementHandler)handler).DisconnectHandler();
			((IElementHandler)handler).DisconnectHandler();
			Assert.Null(newContainer.Parent);
			Assert.Equal(0, newContainer.ChildCount);
			Assert.Null(handler.ContainerView);
			Assert.False(handler.HasContainer);
		});

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(true, true)]
	[InlineData(false, true)]
	public Task RemovingCustomChromeClientEndsFullscreen(bool replaceClient, bool fromFullscreenCallback) =>
		RunTest(_ => { }, (handler, _) =>
		{
			var platformView = handler.PlatformView;
			var activity = platformView.Context?.GetActivity();
			Assert.NotNull(activity);
			var orientation = activity.RequestedOrientation;
			var insetsController = OperatingSystem.IsAndroidVersionAtLeast(30) ? activity.Window?.InsetsController : null;
			var systemBarsBehavior = OperatingSystem.IsAndroidVersionAtLeast(30) ? insetsController?.SystemBarsBehavior : null;
			using var client = new CustomChromeClient(handler);
			using var replacement = new WebChromeClient();
			using var supersededReplacement = new WebChromeClient();
			using var customView = new View(activity);
			using var callback = new RecordingCustomViewCallback(fromFullscreenCallback ? ChangeClient : null);
			platformView.SetWebChromeClient(client);

			void ChangeClient()
			{
				if (replaceClient)
				{
					platformView.SetWebChromeClient(replacement);
				}
				else
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			}

			try
			{
				client.OnShowCustomView(customView, callback);
				Assert.Same(activity.Window?.DecorView, customView.Parent);

				if (fromFullscreenCallback)
				{
					platformView.SetWebChromeClient(supersededReplacement);
				}
				else
				{
					ChangeClient();
				}

				Assert.Null(customView.Parent);
				Assert.Equal(orientation, activity.RequestedOrientation);
				Assert.Equal(1, callback.HiddenCount);
				if (OperatingSystem.IsAndroidVersionAtLeast(26))
				{
					Assert.Same(replaceClient ? replacement : null, platformView.WebChromeClient);
				}
			}
			finally
			{
				client.OnHideCustomView();
				platformView.SetWebChromeClient(null);
				if (OperatingSystem.IsAndroidVersionAtLeast(30) && insetsController is not null && systemBarsBehavior is { } behavior)
					insetsController.SystemBarsBehavior = behavior;
			}
		});

	sealed class CustomChromeClient(IViewHandler handler) : MauiWebChromeClient(handler)
	{
	}

	sealed class RecordingCustomViewCallback(Action? onHidden) : Java.Lang.Object, WebChromeClient.ICustomViewCallback
	{
		public int HiddenCount { get; private set; }

		public void OnCustomViewHidden()
		{
			HiddenCount++;
			onHidden?.Invoke();
		}
	}
}
