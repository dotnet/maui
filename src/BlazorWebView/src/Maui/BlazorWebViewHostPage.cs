using System.Collections.Generic;
using System.IO;
using Microsoft.Extensions.FileProviders;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>
	/// The page a <see cref="BlazorWebView"/> connection starts with, and everything it contributes to startup.
	/// </summary>
	internal abstract class BlazorWebViewHostPage
	{
		/// <summary>The content root directory. Platform handlers serve static files relative to it.</summary>
		public abstract string ContentRoot { get; }

		/// <summary>The host page path relative to <see cref="ContentRoot"/>.</summary>
		public abstract string HostPath { get; }

		/// <summary>Maps fingerprinted asset routes to packaged files, when known.</summary>
		public virtual StaticWebAssetsManifest? Manifest => null;

		public virtual IFileProvider WrapFileProvider(IFileProvider files) => files;

		/// <summary>Throws if the page's own root components conflict with the caller's.</summary>
		public virtual void ValidateRootComponents(IEnumerable<RootComponent>? userRoots)
		{
		}

		/// <summary>Registers the page's own root components. No page is attached yet, so this completes synchronously.</summary>
		public virtual void AddRootComponents(WebViewManager manager)
		{
		}

		/// <summary>Whether the page, rather than the caller, owns the root component for a selector.</summary>
		public virtual bool OwnsSelector(string? selector) => false;
	}

	/// <summary>A host page file supplied through <see cref="BlazorWebView.HostPage"/>.</summary>
	internal sealed class StaticHostPage : BlazorWebViewHostPage
	{
		public StaticHostPage(string hostPage)
		{
			// The host page is assumed to be in the root of the content directory.
			ContentRoot = Path.GetDirectoryName(hostPage) ?? string.Empty;
			HostPath = ContentRoot.Length == 0 ? hostPage : Path.GetRelativePath(ContentRoot, hostPage);
		}

		public override string ContentRoot { get; }

		public override string HostPath { get; }
	}
}
