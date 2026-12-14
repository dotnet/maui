using System;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Microsoft.Maui.MauiBlazorWebView.UnitTests.HybridHostPageRendererTests;

namespace Microsoft.Maui.MauiBlazorWebView.UnitTests
{
	public class BlazorWebViewAppTypeTests
	{
		sealed class DummyApp { }
		sealed class OtherApp { }

		[Fact]
		public void SettingAppTypeAppliesSyntheticHostPage()
		{
			var bwv = new BlazorWebView { AppType = typeof(DummyApp) };

			Assert.Equal("wwwroot/index.html", bwv.HostPage);
		}

		[Fact]
		public void ClearingAppTypeRemovesSyntheticHostPage()
		{
			var bwv = new BlazorWebView { AppType = typeof(DummyApp) };

			bwv.AppType = null;

			Assert.True(string.IsNullOrEmpty(bwv.HostPage));
		}

		[Fact]
		public void ExplicitHostPageIsNotOverwrittenByAppType()
		{
			var bwv = new BlazorWebView { HostPage = "custom.html", AppType = typeof(DummyApp) };

			Assert.Equal("custom.html", bwv.HostPage);
		}

		[Fact]
		public void ClearingAppTypeKeepsUserHostPageSetAfterAppType()
		{
			var bwv = new BlazorWebView { AppType = typeof(DummyApp) };
			// Caller overrides the synthetic host page after setting AppType.
			bwv.HostPage = "custom.html";

			bwv.AppType = null;

			Assert.Equal("custom.html", bwv.HostPage);
		}

		[Fact]
		public void ReassigningAppTypeDoesNotThrow()
		{
			var bwv = new BlazorWebView { AppType = typeof(DummyApp) };

			bwv.AppType = typeof(OtherApp);
			bwv.AppType = null;
			bwv.AppType = typeof(DummyApp);

			Assert.Equal(typeof(DummyApp), bwv.AppType);
			Assert.Equal("wwwroot/index.html", bwv.HostPage);
		}

		[Fact]
		public void SettingSameAppTypeTwiceIsNoOp()
		{
			var bwv = new BlazorWebView { AppType = typeof(DummyApp) };
			bwv.AppType = typeof(DummyApp);

			Assert.Equal(typeof(DummyApp), bwv.AppType);
			Assert.Equal("wwwroot/index.html", bwv.HostPage);
		}

		[Fact]
		public async Task ObsoleteRenderCannotApplyAfterAppTypeIsReassigned()
		{
			var gate = new RenderGate();
			using var services = new ServiceCollection().AddSingleton(gate).BuildServiceProvider();
			var view = new BlazorWebView { AppType = typeof(AsyncHost) };

			var obsolete = view.GetAppTypeRenderAsync(services);
			view.AppType = typeof(LiveBoundary);
			view.AppType = typeof(AsyncHost);
			var current = view.GetAppTypeRenderAsync(services);
			Assert.Same(current, view.GetAppTypeRenderAsync(services));

			gate.Completion.SetResult();
			await Task.WhenAll(obsolete, current).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
			Assert.False(view.TryApplyAppTypeRender(obsolete));
			Assert.Empty(view.RootComponents);
			Assert.True(view.TryApplyAppTypeRender(current));
			Assert.False(view.TryApplyAppTypeRender(current));
			Assert.Equal(3, view.RootComponents.Count);
		}

		[Fact]
		public async Task FailedHostRenderCanBeRetried()
		{
			var gate = new RenderGate();
			using var services = new ServiceCollection().AddSingleton(gate).BuildServiceProvider();
			var view = new BlazorWebView { AppType = typeof(AsyncHost) };

			var attempt = view.GetAppTypeRenderAsync(services);
			gate.Completion.SetException(new InvalidOperationException("Host initialization failed."));
			await Assert.ThrowsAsync<InvalidOperationException>(() => attempt.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
			Assert.True(view.TryApplyAppTypeRender(attempt));
			Assert.False(view.IsAppTypeRendered);
			Assert.Empty(view.RootComponents);

			gate.Completion = new();
			gate.Completion.SetResult();
			var retry = view.GetAppTypeRenderAsync(services);
			await retry.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
			Assert.True(view.TryApplyAppTypeRender(retry));
			Assert.True(view.IsAppTypeRendered);
			Assert.Equal(3, view.RootComponents.Count);
		}
	}
}
