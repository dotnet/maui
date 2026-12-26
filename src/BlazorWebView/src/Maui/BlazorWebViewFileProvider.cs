using System;
using System.IO;
using System.Text;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>
	/// Serves the rendered <see cref="BlazorWebView.AppType"/> host page from memory and resolves fingerprinted
	/// asset routes (for example <c>app.abc123.css</c>) to packaged files. Other requests pass through unchanged.
	/// </summary>
	internal sealed class BlazorWebViewFileProvider(IFileProvider inner, string hostPagePath, string hostPageHtml, StaticWebAssetsManifest? manifest) : IFileProvider
	{
		private readonly string _hostPagePath = NormalizePath(hostPagePath);
		private readonly byte[] _hostPageContents = Encoding.UTF8.GetBytes(hostPageHtml);

		public IFileInfo GetFileInfo(string subpath)
		{
			var normalized = NormalizePath(subpath);

			// Platform request paths may not preserve the host page path's casing.
			if (string.Equals(normalized, _hostPagePath, StringComparison.OrdinalIgnoreCase))
				return new InMemoryFileInfo(Path.GetFileName(_hostPagePath), _hostPageContents);

			var fileInfo = inner.GetFileInfo(subpath);
			if (!fileInfo.Exists && manifest is not null && manifest.TryResolvePhysicalPath(normalized, out var physicalPath))
				return inner.GetFileInfo(physicalPath);

			return fileInfo;
		}

		public IDirectoryContents GetDirectoryContents(string subpath) => inner.GetDirectoryContents(subpath);

		public IChangeToken Watch(string filter) => inner.Watch(filter);

		private static string NormalizePath(string path) => path.Replace('\\', '/').TrimStart('/');

		private sealed class InMemoryFileInfo(string name, byte[] contents) : IFileInfo
		{
			public bool Exists => true;
			public long Length => contents.Length;
			public string? PhysicalPath => null;
			public string Name => name;
			// Stable, like the platform asset providers, so caching stays deterministic.
			public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;
			public bool IsDirectory => false;

			public Stream CreateReadStream() => new MemoryStream(contents, writable: false);
		}
	}
}
