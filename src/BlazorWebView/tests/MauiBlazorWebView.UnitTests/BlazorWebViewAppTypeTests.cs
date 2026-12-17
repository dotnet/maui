using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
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
		public async Task AppTypeAppliesParametersToInteractiveRoot()
		{
			using var services = new ServiceCollection().BuildServiceProvider();
			var view = new BlazorWebView();
			view.SetAppType<HostWithParameterizedBoundary>();

			var render = view.GetAppTypeRenderAsync(services);
			await render.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
			Assert.True(view.TryApplyAppTypeRender(render));

			Assert.Equal("Authored label", Assert.Single(Assert.Single(view.RootComponents).Parameters!).Value);
		}

		[Fact]
		public async Task ReassigningAppTypeReplacesOnlyGeneratedRootComponents()
		{
			using var services = new ServiceCollection().BuildServiceProvider();
			var view = new BlazorWebView { AppType = typeof(HostWithBoundary<LiveBoundary>) };
			var callerRoot = new RootComponent { Selector = "#caller", ComponentType = typeof(LiveBoundary) };
			view.RootComponents.Add(callerRoot);

			var firstRender = view.GetAppTypeRenderAsync(services);
			await firstRender.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
			Assert.True(view.TryApplyAppTypeRender(firstRender));
			AssertRegisteredRoots(typeof(LiveBoundary));

			view.AppType = typeof(HostWithBoundary<ReplacementBoundary>);
			Assert.Same(callerRoot, Assert.Single(view.RootComponents));

			var secondRender = view.GetAppTypeRenderAsync(services);
			await secondRender.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
			Assert.True(view.TryApplyAppTypeRender(secondRender));
			AssertRegisteredRoots(typeof(ReplacementBoundary));

			void AssertRegisteredRoots(Type boundaryType)
			{
				Assert.Equal(3, view.RootComponents.Count);
				Assert.Contains(callerRoot, view.RootComponents);
				var head = Assert.Single(view.RootComponents, root => root.Selector == HybridHostPageRenderer.HeadOutletSelector);
				Assert.Equal(typeof(HeadOutlet), head.ComponentType);
				var body = Assert.Single(view.RootComponents, root => root.Selector?.StartsWith(
					$"[{HybridHostPageRenderer.MountAttribute}=\"", StringComparison.Ordinal) == true);
				Assert.Equal(boundaryType, body.ComponentType);
			}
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

		[Fact]
		public async Task HostRenderResolvesScopedServicesFromItsOwnScope()
		{
			ScopedProbe.Rendered.Clear();
			using var services = new ServiceCollection().AddScoped<ScopedProbe>().BuildServiceProvider();
			using var windowScope = services.CreateScope();
			var windowProbe = windowScope.ServiceProvider.GetRequiredService<ScopedProbe>();
			var view = new BlazorWebView { AppType = typeof(ScopedHost) };

			var render = view.GetAppTypeRenderAsync(windowScope.ServiceProvider);
			await render.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

			var hostProbe = Assert.Single(ScopedProbe.Rendered);
			Assert.NotSame(windowProbe, hostProbe);
			Assert.True(hostProbe.IsDisposed);
			Assert.False(windowProbe.IsDisposed);
		}

		sealed class ScopedProbe : IDisposable
		{
			public static readonly List<ScopedProbe> Rendered = new();

			public bool IsDisposed { get; private set; }

			public void Dispose() => IsDisposed = true;
		}

		sealed class ScopedHost : ComponentBase
		{
			[Inject] public ScopedProbe Probe { get; set; } = default!;

			protected override void OnInitialized() => ScopedProbe.Rendered.Add(Probe);
		}

		sealed class HostWithBoundary<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TBoundary> : ComponentBase
			where TBoundary : IComponent
		{
			protected override void BuildRenderTree(RenderTreeBuilder builder)
			{
				builder.OpenComponent<TBoundary>(0);
				builder.AddComponentRenderMode(RenderMode.InteractiveAuto);
				builder.CloseComponent();
				builder.OpenComponent<HeadOutlet>(1);
				builder.AddComponentRenderMode(RenderMode.InteractiveAuto);
				builder.CloseComponent();
			}
		}

		sealed class ReplacementBoundary : ComponentBase { }
	}
}
