using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Storage;
using Xunit;

namespace Microsoft.Maui.MauiBlazorWebView.UnitTests
{
	public class StaticWebAssetsManifestTests
	{
		[Fact]
		public async Task GeneratedManifestRoundTripsEscapedLabelAndIgnoresMetadataOrder()
		{
			var valueFirst = await RunManifestGenerator("ValueFirst");
			var nameFirst = await RunManifestGenerator("NameFirst");

			Assert.Equal(valueFirst.Output, nameFirst.Output);
			Assert.True(valueFirst.Manifest.TryResolvePhysicalPath(
				"css/app.abc123.css",
				out var physicalPath));
			Assert.Equal("css/café.css", physicalPath);

			var escaped = await RunManifestGenerator("EscapedLabel");
			Assert.True(escaped.Manifest.TryResolvePhysicalPath(
				"css/app.abc123.css",
				out physicalPath));
			Assert.Equal("css/a b{c}é.css", physicalPath);
		}

		[Fact]
		public async Task GeneratedManifestDuplicateRoutesResolveFirstWins()
		{
			var generated = await RunManifestGenerator("DuplicateRoutes");

			Assert.True(generated.Manifest.TryResolvePhysicalPath("css/dup.abc123.css", out var physicalPath));
			Assert.Equal("css/first.css", physicalPath);
		}

		[Fact]
		public async Task GeneratedManifestUsesOnlyEndpointPropertiesAndSortsAssets()
		{
			var generated = await RunManifestGenerator("MetadataSchema");

			using var json = JsonDocument.Parse(generated.Output);
			var assets = json.RootElement.GetProperty("Assets").EnumerateArray().ToArray();
			Assert.Equal(new[] { "a.css", "z.css" }, assets.Select(asset => asset.GetProperty("Url").GetString()));
			Assert.Equal(
				new (string?, string?)[] { ("label", "normal.css"), ("preloadorder", "1") },
				assets[0].GetProperty("Properties").EnumerateArray().Select(property =>
					(property.GetProperty("Name").GetString(), property.GetProperty("Value").GetString())));
			Assert.Equal(
				new (string?, string?)[] { ("integrity", "sha256-z"), ("preloadas", "style") },
				assets[1].GetProperty("Properties").EnumerateArray().Select(property =>
					(property.GetProperty("Name").GetString(), property.GetProperty("Value").GetString())));
		}

		[Fact]
		public async Task GeneratedManifestWarnsForUnextractableFingerprintButNotAbsentFingerprint()
		{
			var withoutFingerprint = await RunManifestGenerator("NoFingerprint");
			var withFingerprint = await RunManifestGenerator("UnextractableFingerprint");

			Assert.DoesNotContain("BLAZORHYBRID0001", withoutFingerprint.StandardOutput, StringComparison.Ordinal);
			Assert.Contains("BLAZORHYBRID0001", withFingerprint.StandardOutput, StringComparison.Ordinal);
		}

		[Fact]
		public async Task GeneratedManifestWarnsAndSkipsEndpointsWithMalformedMetadata()
		{
			var generated = await RunManifestGenerator("MalformedMetadata");

			Assert.Empty(generated.Manifest.Assets);
			Assert.Contains("BLAZORHYBRID0001: Static web asset endpoint 'not-an-array.css' has invalid 'EndpointProperties' metadata.", generated.StandardOutput, StringComparison.Ordinal);
			Assert.Contains("BLAZORHYBRID0001: Static web asset endpoint 'invalid-properties.css' has invalid 'EndpointProperties' metadata.", generated.StandardOutput, StringComparison.Ordinal);
			Assert.Contains("BLAZORHYBRID0001: Static web asset endpoint 'not-a-selector-array.css' has invalid 'Selectors' metadata.", generated.StandardOutput, StringComparison.Ordinal);
			Assert.Contains("BLAZORHYBRID0001: Static web asset endpoint 'invalid-selectors.css' has invalid 'Selectors' metadata.", generated.StandardOutput, StringComparison.Ordinal);
		}

		private static async Task<(string Output, string StandardOutput, StaticWebAssetsManifest Manifest)>
			RunManifestGenerator(string fixture)
		{
			var outputDirectory = Path.Combine(AppContext.BaseDirectory, "asset-manifest-generator");
			Directory.CreateDirectory(outputDirectory);
			var manifestPath = Path.Combine(outputDirectory, fixture + ".json");
			var targetsPath = Path.Combine(
				AppContext.BaseDirectory,
				"Microsoft.AspNetCore.Components.WebView.Maui.targets");
			var projectPath = Path.Combine(AppContext.BaseDirectory, "AssetManifestGenerator.proj");

			using var process = Process.Start(new ProcessStartInfo("dotnet")
			{
				WorkingDirectory = AppContext.BaseDirectory,
				ArgumentList =
				{
					"msbuild",
					projectPath,
					"/t:Generate",
					"/nologo",
					"/nr:false",
					$"/p:MauiBlazorTargetsPath={targetsPath}",
					$"/p:ManifestOutput={manifestPath}",
					$"/p:Fixture={fixture}",
				},
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
			}) ?? throw new InvalidOperationException("Could not start dotnet msbuild.");

			var standardOutputTask = process.StandardOutput.ReadToEndAsync();
			var standardErrorTask = process.StandardError.ReadToEndAsync();
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
			try
			{
				await process.WaitForExitAsync(timeout.Token);
			}
			catch (OperationCanceledException)
			{
				process.Kill(entireProcessTree: true);
				throw new TimeoutException($"Manifest generator fixture '{fixture}' timed out.");
			}

			var standardOutput = await standardOutputTask;
			var standardError = await standardErrorTask;
			Assert.True(process.ExitCode == 0, $"{standardOutput}{standardError}");

			var output = File.ReadAllText(manifestPath);
			using var stream = File.OpenRead(manifestPath);
			return (output, standardOutput, StaticWebAssetsManifest.Parse(stream));
		}

		static StaticWebAssetsManifest Parse(string json)
		{
			using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
			return StaticWebAssetsManifest.Parse(stream);
		}

		// Builds a manifest entry in the descriptor schema: { "Url": url, "Properties": [ {Name,Value}, ... ] }.
		static string Entry(string? url, params (string Name, string? Value)[] properties)
		{
			static string Esc(string v) => v.Replace("\\", "\\\\", System.StringComparison.Ordinal).Replace("\"", "\\\"", System.StringComparison.Ordinal);
			var props = string.Join(",", properties.Select(p =>
				p.Value is null
					? $"{{\"Name\":\"{Esc(p.Name)}\",\"Value\":null}}"
					: $"{{\"Name\":\"{Esc(p.Name)}\",\"Value\":\"{Esc(p.Value)}\"}}"));
			return url is null
				? $"{{\"Url\":null,\"Properties\":[{props}]}}"
				: $"{{\"Url\":\"{Esc(url)}\",\"Properties\":[{props}]}}";
		}

		static string Manifest(params string[] entries) => "{\"Assets\":[" + string.Join(",", entries) + "]}";

		[Fact]
		public void EmptyAssetsArrayProducesEmptyMap()
		{
			var manifest = Parse("{\"Assets\":[]}");

			Assert.Empty(manifest.RouteToPhysicalPath);
			Assert.Empty(manifest.Assets);
		}

		[Fact]
		public void MissingAssetsPropertyProducesEmptyMap()
		{
			var manifest = Parse("{}");

			Assert.Empty(manifest.RouteToPhysicalPath);
		}

		[Fact]
		public void FingerprintedAssetResolvesRouteToLabel()
		{
			var manifest = Parse(Manifest(Entry("app.abc123.css", ("label", "app.css"))));

			Assert.True(manifest.TryResolvePhysicalPath("app.abc123.css", out var physical));
			Assert.Equal("app.css", physical);
		}

		[Theory]
		[InlineData("")]
		[InlineData("C:/asset.css")]
		[InlineData("css/../asset.css")]
		[InlineData("css/.. /asset.css")]
		public void ManifestRejectsInvalidPhysicalPaths(string label)
		{
			Assert.Throws<InvalidDataException>(() => Parse(Manifest(Entry("app.abc123.css", ("label", label)))));
		}

		[Fact]
		public void ResourceAssetCollectionExposesUrlLabelAndIntegrity()
		{
			var manifest = Parse(Manifest(Entry("app.abc123.css",
				("label", "app.css"),
				("integrity", "sha256-abc"))));

			// @Assets["app.css"] resolves to the fingerprinted URL...
			Assert.Equal("app.abc123.css", manifest.Assets["app.css"]);

			// ...and the descriptor carries the integrity property through, like ResourceCollectionResolver.
			var asset = Assert.Single(manifest.Assets);
			Assert.Equal("app.abc123.css", asset.Url);
			Assert.Contains(asset.Properties!, p => p.Name == "label" && p.Value == "app.css");
			Assert.Contains(asset.Properties!, p => p.Name == "integrity" && p.Value == "sha256-abc");
		}

		[Fact]
		public void PreloadPropertiesArePreserved()
		{
			var manifest = Parse(Manifest(Entry("lib.abc.js",
				("label", "lib.js"),
				("integrity", "sha256-xyz"),
				("preloadrel", "modulepreload"),
				("preloadgroup", "js"))));

			var asset = Assert.Single(manifest.Assets);
			Assert.Contains(asset.Properties!, p => p.Name == "preloadrel" && p.Value == "modulepreload");
			Assert.Contains(asset.Properties!, p => p.Name == "preloadgroup" && p.Value == "js");
		}

		[Fact]
		public void EntryWithoutLabelIsNotAddedToServingMapButStaysInCollection()
		{
			// A non-fingerprinted endpoint (integrity only, no label) is a real ResourceAsset, but there
			// is no fingerprinted route to remap for serving.
			var manifest = Parse(Manifest(Entry("plain.css", ("integrity", "sha256-plain"))));

			Assert.Empty(manifest.RouteToPhysicalPath);
			var asset = Assert.Single(manifest.Assets);
			Assert.Equal("plain.css", asset.Url);
			Assert.Contains(asset.Properties!, p => p.Name == "integrity");
		}

		[Fact]
		public void EntriesWithNullUrlAreSkipped()
		{
			var manifest = Parse(Manifest(
				Entry(null, ("label", "a.css")),
				Entry("c.abc.css", ("label", "c.css"))));

			Assert.Single(manifest.RouteToPhysicalPath);
			Assert.True(manifest.TryResolvePhysicalPath("c.abc.css", out var physical));
			Assert.Equal("c.css", physical);
		}

		[Fact]
		public void DuplicateRoutesResolveFirstWins()
		{
			var manifest = Parse(Manifest(
				Entry("dup.css", ("label", "first.css")),
				Entry("dup.css", ("label", "second.css"))));

			Assert.True(manifest.TryResolvePhysicalPath("dup.css", out var physical));
			Assert.Equal("first.css", physical);
		}

		[Fact]
		public void RouteEqualToLabelDoesNotResolve()
		{
			var manifest = Parse(Manifest(Entry("same.css", ("label", "same.css"))));

			Assert.False(manifest.TryResolvePhysicalPath("same.css", out _));
		}

		[Fact]
		public void LeadingSlashAndBackslashAreNormalized()
		{
			var manifest = Parse(Manifest(Entry("/sub\\x.abc.css", ("label", "/sub/x.css"))));

			Assert.True(manifest.TryResolvePhysicalPath("sub/x.abc.css", out var physical));
			Assert.Equal("sub/x.css", physical);
		}

		[Fact]
		public void UnknownRouteDoesNotResolve()
		{
			var manifest = Parse(Manifest(Entry("app.abc123.css", ("label", "app.css"))));

			Assert.False(manifest.TryResolvePhysicalPath("other.css", out _));
		}

		[Fact]
		public void MalformedJsonThrows()
		{
			Assert.ThrowsAny<JsonException>(() => Parse("{ not valid json"));
		}

		[Fact]
		public async Task TryLoadFromPackageAsync_WhenManifestIsAbsent_ReturnsNullWithoutWarning()
		{
			var logger = new RecordingLogger();
			var package = new AppPackage(null);

			var manifest = await StaticWebAssetsManifest.TryLoadFromPackageAsync(package, logger);

			Assert.Null(manifest);
			Assert.False(package.OpenCalled);
			Assert.Empty(logger.Entries);
		}

		[Fact]
		public async Task TryLoadFromPackageAsync_WhenManifestIsMalformed_ReturnsNullWithWarning()
		{
			using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{ not valid json"));
			var logger = new RecordingLogger();

			var manifest = await StaticWebAssetsManifest.TryLoadFromPackageAsync(new AppPackage(stream), logger);

			Assert.Null(manifest);
			var entry = Assert.Single(logger.Entries);
			Assert.Equal(LogLevel.Warning, entry.Level);
			Assert.IsAssignableFrom<JsonException>(entry.Exception);
			Assert.Contains(StaticWebAssetsManifest.ManifestPackagePath, entry.Message, StringComparison.Ordinal);
			Assert.Contains("asset fingerprinting is disabled", entry.Message, StringComparison.Ordinal);
		}

		[Fact]
		public async Task TryLoadFromPackageAsync_WhenPackageCheckFails_ReturnsNullWithWarning()
		{
			var failure = new IOException("package unavailable");
			var logger = new RecordingLogger();

			var manifest = await StaticWebAssetsManifest.TryLoadFromPackageAsync(
				new AppPackage(null, failure),
				logger);

			Assert.Null(manifest);
			var entry = Assert.Single(logger.Entries);
			Assert.Equal(LogLevel.Warning, entry.Level);
			Assert.Same(failure, entry.Exception);
		}

		private sealed class AppPackage(Stream? manifest, Exception? existsFailure = null) : IFileSystem
		{
			public bool OpenCalled { get; private set; }

			public string CacheDirectory => throw new NotSupportedException();
			public string AppDataDirectory => throw new NotSupportedException();

			public Task<bool> AppPackageFileExistsAsync(string filename)
			{
				Assert.Equal(StaticWebAssetsManifest.ManifestPackagePath, filename);
				if (existsFailure is not null)
				{
					throw existsFailure;
				}

				return Task.FromResult(manifest is not null);
			}

			public Task<Stream> OpenAppPackageFileAsync(string filename)
			{
				Assert.Equal(StaticWebAssetsManifest.ManifestPackagePath, filename);
				OpenCalled = true;
				Assert.NotNull(manifest);
				return Task.FromResult(manifest);
			}
		}

		private sealed class RecordingLogger : ILogger
		{
			public List<(LogLevel Level, Exception? Exception, string Message)> Entries { get; } = new();

			public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(
				LogLevel logLevel,
				EventId eventId,
				TState state,
				Exception? exception,
				Func<TState, Exception?, string> formatter) =>
				Entries.Add((logLevel, exception, formatter(state, exception)));
		}
	}
}
