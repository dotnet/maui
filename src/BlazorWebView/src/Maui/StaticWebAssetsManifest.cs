using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Storage;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>
	/// The asset manifest MAUI generates at build time from the static web asset endpoint descriptors. Blazor Web
	/// Apps build their <see cref="ResourceAssetCollection"/> from the same descriptors in <c>MapStaticAssets</c>.
	/// It is bundled outside the web root, so it is never served, and contains no machine-specific data, so
	/// multi-RID app bundles can merge it.
	/// </summary>
	internal sealed class StaticWebAssetsManifest
	{
		internal const string ManifestPackagePath = "_maui/blazor-asset-manifest.json";

		// Immutable build output, so the first result, including "not present", is reused.
		private static Task<StaticWebAssetsManifest?>? s_load;

		private StaticWebAssetsManifest(ResourceAssetCollection assets, IReadOnlyDictionary<string, string> routeToPhysicalPath)
		{
			Assets = assets;
			RouteToPhysicalPath = routeToPhysicalPath;
		}

		/// <summary>Resolves <c>@Assets["logical"]</c> to fingerprinted URLs.</summary>
		public ResourceAssetCollection Assets { get; }

		/// <summary>Maps fingerprinted routes to physical files under the web root.</summary>
		public IReadOnlyDictionary<string, string> RouteToPhysicalPath { get; }

		public static Task<StaticWebAssetsManifest?> TryLoadAsync(ILogger? logger = null) =>
			s_load ??= TryLoadFromPackageAsync(FileSystem.Current, logger);

		internal static async Task<StaticWebAssetsManifest?> TryLoadFromPackageAsync(IFileSystem fileSystem, ILogger? logger)
		{
			try
			{
				if (!await fileSystem.AppPackageFileExistsAsync(ManifestPackagePath).ConfigureAwait(false))
					return null;

				using var stream = await fileSystem.OpenAppPackageFileAsync(ManifestPackagePath).ConfigureAwait(false);
				return Parse(stream);
			}
			catch (Exception ex)
			{
				// The manifest is optional. Log failures so the resulting asset 404s are diagnosable.
				logger?.LogWarning(ex, "Failed to load the Blazor static web assets manifest '{ManifestPath}'; asset fingerprinting is disabled.", ManifestPackagePath);
				return null;
			}
		}

		internal static StaticWebAssetsManifest Parse(Stream stream)
		{
			var data = JsonSerializer.Deserialize(stream, StaticWebAssetsManifestContext.Default.ManifestData);
			var resources = new List<ResourceAsset>();
			var routeToPhysical = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

			foreach (var asset in data?.Assets ?? [])
			{
				if (asset.Url is not { } url)
					continue;

				// Rebuild the ResourceAsset like the framework's ResourceCollectionResolver.
				var properties = new List<ResourceAssetProperty>();
				string? label = null;
				foreach (var property in asset.Properties ?? [])
				{
					if (property.Name is null || property.Value is null)
						continue;

					properties.Add(new ResourceAssetProperty(property.Name, property.Value));
					if (string.Equals(property.Name, "label", StringComparison.OrdinalIgnoreCase))
						label = property.Value;
				}

				resources.Add(new ResourceAsset(url, properties.Count > 0 ? properties.ToArray() : null));

				// A fingerprinted route is served from the physical file at its logical label.
				if (label is not null)
				{
					var route = NormalizePath(url);
					var physical = NormalizePath(label);
					if (!string.Equals(route, physical, StringComparison.OrdinalIgnoreCase))
					{
						if (physical.Length == 0 || physical.AsSpan().IndexOfAny(':', '\0') >= 0 || !FileSystemUtils.IsValidRelativePath(physical))
							throw new InvalidDataException($"Static web asset '{url}' has an invalid physical path.");

						foreach (var segment in physical.Split('/'))
						{
							// Windows can normalize away trailing spaces in a path segment.
							if (segment.AsSpan().TrimEnd(' ') is "..")
								throw new InvalidDataException($"Static web asset '{url}' has an invalid physical path.");
						}

						routeToPhysical.TryAdd(route, physical);
					}
				}
			}

			return new StaticWebAssetsManifest(resources.Count > 0 ? new ResourceAssetCollection(resources) : ResourceAssetCollection.Empty, routeToPhysical);
		}

		public bool TryResolvePhysicalPath(string requestedPath, out string physicalPath)
		{
			if (RouteToPhysicalPath.TryGetValue(NormalizePath(requestedPath), out var mapped))
			{
				physicalPath = mapped;
				return true;
			}

			physicalPath = requestedPath;
			return false;
		}

		private static string NormalizePath(string path) => path.Replace('\\', '/').TrimStart('/');

		internal sealed class ManifestData
		{
			public List<AssetEntry>? Assets { get; set; }
		}

		internal sealed class AssetEntry
		{
			public string? Url { get; set; }
			public List<AssetPropertyEntry>? Properties { get; set; }
		}

		internal sealed class AssetPropertyEntry
		{
			public string? Name { get; set; }
			public string? Value { get; set; }
		}
	}

	[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
	[JsonSerializable(typeof(StaticWebAssetsManifest.ManifestData))]
	internal sealed partial class StaticWebAssetsManifestContext : JsonSerializerContext
	{
	}
}
