#nullable enable

using System;
using System.Reflection;
using System.Threading;
using BenchmarkDotNet.Attributes;

[assembly: AssemblyMetadata("Microsoft.Maui.ApplicationModel.AppInfo.PackageName", "com.microsoft.maui.benchmark")]
[assembly: AssemblyMetadata("Microsoft.Maui.ApplicationModel.AppInfo.PublisherName", "Microsoft")]
[assembly: AssemblyMetadata("Microsoft.Maui.ApplicationModel.AppInfo.Name", "MAUI Benchmarks")]
[assembly: AssemblyMetadata("Microsoft.Maui.ApplicationModel.AppInfo.Version", "12.0.1.2")]

namespace Microsoft.Maui.Handlers.Benchmarks
{
	[MemoryDiagnoser]
	public class AppInfoWindowsMetadataBenchmarker
	{
		readonly Assembly _assembly = typeof(AppInfoWindowsMetadataBenchmarker).Assembly;
		CachedMetadata _cached = null!;

		[Params(
			MetadataProperty.PackageName,
			MetadataProperty.PublisherName,
			MetadataProperty.Name,
			MetadataProperty.Version)]
		public MetadataProperty Property { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			_cached = new CachedMetadata(_assembly);
			_ = _cached.Read(Property);
		}

		[Benchmark(Baseline = true)]
		public object Baseline() =>
			ReadBaseline(_assembly, Property);

		[Benchmark]
		public object CachedCold() =>
			new CachedMetadata(_assembly).Read(Property);

		[Benchmark]
		public object CachedWarm() =>
			_cached.Read(Property);

		static object ReadBaseline(Assembly assembly, MetadataProperty property) =>
			property switch
			{
				MetadataProperty.PackageName =>
					assembly.GetAppInfoValue("PackageName") ?? assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title ?? string.Empty,
				MetadataProperty.PublisherName =>
					assembly.GetAppInfoValue("PublisherName") ?? assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? string.Empty,
				MetadataProperty.Name =>
					assembly.GetAppInfoValue("Name") ?? assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title ?? string.Empty,
				MetadataProperty.Version =>
					assembly.GetAppInfoVersionValue("Version") ?? assembly.GetName().Version!,
				_ => throw new ArgumentOutOfRangeException(nameof(property)),
			};

		public enum MetadataProperty
		{
			PackageName,
			PublisherName,
			Name,
			Version,
		}

		sealed class CachedMetadata
		{
			readonly Assembly _assembly;
			readonly Lazy<string> _name;
			readonly Lazy<string> _packageName;
			readonly Lazy<string> _publisherName;
			readonly Lazy<string?> _version;

			public CachedMetadata(Assembly assembly)
			{
				_assembly = assembly;
				_packageName = new Lazy<string>(
					() => _assembly.GetAppInfoValue("PackageName") ?? _assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title ?? string.Empty,
					LazyThreadSafetyMode.PublicationOnly);
				_publisherName = new Lazy<string>(
					() => _assembly.GetAppInfoValue("PublisherName") ?? _assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? string.Empty,
					LazyThreadSafetyMode.PublicationOnly);
				_name = new Lazy<string>(
					() => _assembly.GetAppInfoValue("Name") ?? _assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title ?? string.Empty,
					LazyThreadSafetyMode.PublicationOnly);
				_version = new Lazy<string?>(
					() => _assembly.GetAppInfoValue("Version"),
					LazyThreadSafetyMode.PublicationOnly);
			}

			public object Read(MetadataProperty property) =>
				property switch
				{
					MetadataProperty.PackageName => _packageName.Value,
					MetadataProperty.PublisherName => _publisherName.Value,
					MetadataProperty.Name => _name.Value,
					MetadataProperty.Version => GetVersion(),
					_ => throw new ArgumentOutOfRangeException(nameof(property)),
				};

			Version GetVersion()
			{
				var value = _version.Value;
				return !string.IsNullOrEmpty(value)
					? Version.Parse(value)
					: _assembly.GetName().Version!;
			}
		}
	}

	static class AppInfoMetadataExtensions
	{
		public static Version? GetAppInfoVersionValue(this Assembly assembly, string name)
		{
			if (assembly.GetAppInfoValue(name) is string value && !string.IsNullOrEmpty(value))
				return Version.Parse(value);

			return null;
		}

		public static string? GetAppInfoValue(this Assembly assembly, string name) =>
			assembly.GetMetadataAttributeValue("Microsoft.Maui.ApplicationModel.AppInfo." + name);

		static string? GetMetadataAttributeValue(this Assembly assembly, string key)
		{
			foreach (var attr in assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
			{
				if (attr.Key == key)
					return attr.Value;
			}

			return null;
		}
	}
}
