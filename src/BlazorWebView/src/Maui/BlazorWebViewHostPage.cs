using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Extensions.FileProviders;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>
	/// The page a <see cref="BlazorWebView"/> connection starts with: either a <see cref="BlazorWebView.HostPage"/>
	/// file, or a document rendered from <see cref="BlazorWebView.AppType"/> with the root components it declares.
	/// </summary>
	internal sealed class BlazorWebViewHostPage
	{
		private BlazorWebViewHostPage(string contentRoot, string hostPath, string? html, IReadOnlyList<HybridRootComponentRegistration> roots, StaticWebAssetsManifest? manifest)
		{
			ContentRoot = contentRoot;
			HostPath = hostPath;
			Html = html;
			Roots = roots;
			Manifest = manifest;
		}

		/// <summary>The content root directory. Platform handlers serve static files relative to it.</summary>
		public string ContentRoot { get; }

		/// <summary>The host page path relative to <see cref="ContentRoot"/>.</summary>
		public string HostPath { get; }

		/// <summary>The rendered document, or <see langword="null"/> when the host page is a file.</summary>
		public string? Html { get; }

		/// <summary>The root components the page declares.</summary>
		public IReadOnlyList<HybridRootComponentRegistration> Roots { get; }

		/// <summary>Maps fingerprinted asset routes to packaged files, when known.</summary>
		public StaticWebAssetsManifest? Manifest { get; }

		/// <summary>Creates a page for a host page file, which is assumed to be in the root of the content directory.</summary>
		public static BlazorWebViewHostPage FromFile(string hostPage)
		{
			var contentRoot = Path.GetDirectoryName(hostPage) ?? string.Empty;
			var hostPath = contentRoot.Length == 0 ? hostPage : Path.GetRelativePath(contentRoot, hostPage);
			return new(contentRoot, hostPath, null, Array.Empty<HybridRootComponentRegistration>(), null);
		}

		/// <summary>Creates a page served from memory. A unique path avoids colliding with the app's own index.html.</summary>
		public static BlazorWebViewHostPage FromHtml(string html, IReadOnlyList<HybridRootComponentRegistration> roots, StaticWebAssetsManifest? manifest) =>
			new("wwwroot", $"__maui_app_{Guid.NewGuid():N}.html", html, roots, manifest);

		public IFileProvider WrapFileProvider(IFileProvider files) =>
			Html is null ? files : new BlazorWebViewFileProvider(files, HostPath, Html, Manifest);

		/// <summary>Throws if the page's root components conflict with each other or with the caller's.</summary>
		public bool OwnsSelector(string? selector)
		{
			foreach (var root in Roots)
			{
				if (string.Equals(root.Selector, selector, StringComparison.Ordinal))
					return true;
			}

			return false;
		}

		public void ValidateRootComponents(IEnumerable<RootComponent>? userRoots)
		{
			var selectors = new HashSet<string>(StringComparer.Ordinal);
			if (userRoots is not null)
			{
				foreach (var root in userRoots)
				{
					if (root?.Selector is { } selector)
						selectors.Add(selector);
				}
			}

			foreach (var root in Roots)
			{
				if (!selectors.Add(root.Selector))
					throw new InvalidOperationException($"The BlazorWebView AppType host has more than one root component for selector '{root.Selector}'.");
			}
		}

		/// <summary>Registers the page's root components. No page is attached yet, so this completes synchronously.</summary>
		public void AddRootComponents(WebViewManager manager)
		{
			foreach (var root in Roots)
			{
				var parameters = root.Parameters is null ? ParameterView.Empty : ParameterView.FromDictionary(root.Parameters);
				_ = manager.AddRootComponentAsync(root.ComponentType, root.Selector, parameters);
			}
		}
	}
}
