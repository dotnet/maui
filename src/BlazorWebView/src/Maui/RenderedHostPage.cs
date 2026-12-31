using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>Renders <see cref="BlazorWebView.AppType"/> to a host page.</summary>
	internal static class RenderedHostPage
	{
		private static readonly object s_interactiveNavigationKey = new();

		internal static void AddNavigationServices(IServiceCollection services)
		{
			if (services.Any(descriptor => ReferenceEquals(descriptor.ServiceKey, s_interactiveNavigationKey)))
				return;

			var navigation = services.Last(descriptor => descriptor.ServiceType == typeof(NavigationManager) && !descriptor.IsKeyedService);
			var interactive = navigation.ImplementationType is { } type
				? ServiceDescriptor.DescribeKeyed(navigation.ServiceType, s_interactiveNavigationKey, type, navigation.Lifetime)
				: navigation.ImplementationFactory is { } factory
					? ServiceDescriptor.DescribeKeyed(navigation.ServiceType, s_interactiveNavigationKey, (provider, _) => factory(provider), navigation.Lifetime)
					: ServiceDescriptor.KeyedSingleton(navigation.ServiceType, s_interactiveNavigationKey, navigation.ImplementationInstance!);

			services.Add(interactive);
			services.AddScoped<HostNavigationContext>();
			services[services.IndexOf(navigation)] = ServiceDescriptor.Scoped<NavigationManager>(static provider =>
				provider.GetRequiredService<HostNavigationContext>().Navigation
				?? provider.GetRequiredKeyedService<NavigationManager>(s_interactiveNavigationKey));
		}

		internal static async Task<BlazorWebViewHostPage> RenderAsync(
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
			scope.ServiceProvider.GetRequiredService<HostNavigationContext>().Navigation = new HostNavigationManager(appOrigin, startUri);
			var (html, roots) = await HybridHostPageRenderer.RenderAsync(scope.ServiceProvider, appType, manifest?.Assets, rootElementId).ConfigureAwait(false);
			return BlazorWebViewHostPage.FromHtml(html, roots, manifest);
		}

		// Set before the renderer resolves components or their scoped dependencies.
		private sealed class HostNavigationContext
		{
			public NavigationManager? Navigation { get; set; }
		}

		private sealed class HostNavigationManager : NavigationManager
		{
			public HostNavigationManager(Uri appOrigin, Uri startUri) => Initialize(appOrigin.AbsoluteUri, startUri.AbsoluteUri);

			protected override void NavigateToCore(string uri, NavigationOptions options) =>
				throw new InvalidOperationException("Navigation requires an interactive BlazorWebView component.");
		}
	}
}
