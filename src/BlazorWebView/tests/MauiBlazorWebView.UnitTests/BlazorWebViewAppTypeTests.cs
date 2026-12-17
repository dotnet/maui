using System;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Microsoft.Maui.MauiBlazorWebView.UnitTests.HybridHostPageRendererTests;

namespace Microsoft.Maui.MauiBlazorWebView.UnitTests
{
	public class BlazorWebViewAppTypeTests
	{
		[Theory]
		[InlineData(null)]
		[InlineData("wwwroot/index.html")]
		public void AppTypeDoesNotChangePhysicalHostPage(string? hostPage)
		{
			var view = new BlazorWebView();
			view.SetAppType<HostWithParameterizedBoundary>();
			Assert.Null(view.HostPage);

			view.HostPage = hostPage;
			view.AppType = null;
			Assert.Equal(hostPage, view.HostPage);
		}

		[Fact]
		public async Task PreparedHostUsesOwnScopeAndProvidesInitialNavigationContext()
		{
			var origin = new Uri("https://0.0.0.1/");
			var request = new Uri(origin, "forms?compact=true");
			var capture = new RenderCapture();
			var collection = new ServiceCollection().AddSingleton(capture).AddScoped<ScopedProbe>();
			collection.AddMauiBlazorWebView();
			using var services = collection.BuildServiceProvider();
			using var windowScope = services.CreateScope();
			var windowProbe = windowScope.ServiceProvider.GetRequiredService<ScopedProbe>();

			var document = await PreparedHostDocument.RenderAsync(typeof(ScopedHost), windowScope.ServiceProvider, origin, request.PathAndQuery, null);

			Assert.Contains($"action=\"{request.PathAndQuery}\"", document.Page.Html, StringComparison.Ordinal);
			Assert.Equal(origin.AbsoluteUri, capture.BaseUri);
			Assert.NotSame(windowProbe, capture.Probe);
			Assert.True(capture.Probe!.IsDisposed);
			Assert.False(windowProbe.IsDisposed);
		}

		sealed class RenderCapture
		{
			public ScopedProbe? Probe { get; set; }
			public string? BaseUri { get; set; }
		}

		sealed class ScopedProbe : IDisposable
		{
			public bool IsDisposed { get; private set; }

			public void Dispose() => IsDisposed = true;
		}

		sealed class ScopedHost : ComponentBase
		{
			[Inject] public ScopedProbe Probe { get; set; } = default!;
			[Inject] public RenderCapture Capture { get; set; } = default!;
			[Inject] public NavigationManager Navigation { get; set; } = default!;

			protected override void OnInitialized()
			{
				Capture.Probe = Probe;
				Capture.BaseUri = Navigation.BaseUri;
			}

			protected override void BuildRenderTree(RenderTreeBuilder builder)
			{
				builder.OpenElement(0, "form");
				builder.CloseElement();
			}
		}
	}
}
