using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>A host page rendered from <see cref="BlazorWebView.AppType"/>.</summary>
	internal sealed class RenderedHostPage : BlazorWebViewHostPage
	{
		private RenderedHostPage(HybridHostPageResult page, StaticWebAssetsManifest? manifest)
		{
			Page = page;
			Manifest = manifest;
		}

		internal HybridHostPageResult Page { get; }

		public override StaticWebAssetsManifest? Manifest { get; }

		public override string ContentRoot => "wwwroot";

		// The static web assets provider can precede the supplied provider. Do not reuse the app's index.html.
		public override string HostPath { get; } = $"__maui_app_{Guid.NewGuid():N}.html";

		public override IFileProvider WrapFileProvider(IFileProvider files) =>
			new BlazorWebViewFileProvider(files, HostPath, Page.Html, Manifest);

		public override void ValidateRootComponents(IEnumerable<RootComponent>? userRoots)
		{
			var selectors = new HashSet<string>(StringComparer.Ordinal);
			foreach (var root in Page.Registrations)
			{
				if (!selectors.Add(root.Selector) || userRoots?.Any(userRoot => userRoot?.Selector == root.Selector) == true)
					throw new InvalidOperationException($"The BlazorWebView AppType host has more than one root component for selector '{root.Selector}'.");
			}
		}

		public override void AddRootComponents(WebViewManager manager)
		{
			foreach (var root in Page.Registrations)
			{
				var parameters = root.Parameters is null ? ParameterView.Empty : ParameterView.FromDictionary(root.Parameters);
				_ = manager.AddRootComponentAsync(root.ComponentType, root.Selector, parameters);
			}
		}

		public override bool OwnsSelector(string? selector)
		{
			foreach (var root in Page.Registrations)
			{
				if (root.Selector == selector)
					return true;
			}
			return false;
		}

		internal static async Task<RenderedHostPage> RenderAsync(
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type appType,
			IServiceProvider services, Uri appOrigin, string startPath, string? rootElementId, ILogger? logger = null)
		{
			var manifest = await StaticWebAssetsManifest.TryLoadAsync(logger).ConfigureAwait(false);
			// Static rendering and the interactive page each own their scoped services.
			await using var scope = services.CreateAsyncScope();
			var startUri = new Uri(appOrigin, startPath);
			// A navigation outside the app has no corresponding Razor host document URL.
			if (!appOrigin.IsBaseOf(startUri))
				startUri = appOrigin;
			var hostServices = new HostServices(scope.ServiceProvider, new HostNavigationManager(appOrigin, startUri));
			var page = await HybridHostPageRenderer.RenderAsync(hostServices, appType, manifest?.Assets, rootElementId).ConfigureAwait(false);
			return new RenderedHostPage(page, manifest);
		}

		// The stock WebView NavigationManager isn't initialized until the interactive page attaches.
		// Only the static renderer and its components get this read-only navigation context.
		private sealed class HostServices(IServiceProvider scoped, NavigationManager navigation) : IKeyedServiceProvider
		{
			public object? GetService(Type serviceType)
			{
				if (serviceType == typeof(NavigationManager))
					return navigation;
				if (serviceType == typeof(IServiceProvider))
					return this;
				return scoped.GetService(serviceType);
			}

			public object? GetKeyedService(Type serviceType, object? serviceKey) =>
				(scoped as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey);

			public object GetRequiredKeyedService(Type serviceType, object? serviceKey) =>
				scoped.GetRequiredKeyedService(serviceType, serviceKey);
		}

		private sealed class HostNavigationManager : NavigationManager
		{
			public HostNavigationManager(Uri appOrigin, Uri startUri) => Initialize(appOrigin.AbsoluteUri, startUri.AbsoluteUri);

			protected override void NavigateToCore(string uri, NavigationOptions options) =>
				throw new InvalidOperationException("Navigation requires an interactive BlazorWebView component.");
		}
	}
}
