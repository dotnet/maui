using System;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	[MemoryDiagnoser]
	[ShortRunJob]
	public class ImageSourceServiceBenchmarker
	{
		MauiApp _app;
		IImageSourceServiceProvider _provider;

		[Params(typeof(IFileImageSource), typeof(FileImageSource))]
		public Type SourceType { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			_app = MauiApp.CreateBuilder().ConfigureImageSources().Build();
			_provider = _app.Services.GetRequiredService<IImageSourceServiceProvider>();
			_provider.GetRequiredImageSourceService(SourceType);
		}

		[Benchmark]
		public IImageSourceService CachedLookup() =>
			_provider.GetRequiredImageSourceService(SourceType);

		[Benchmark]
		public IImageSourceService FirstLookup()
		{
			using var app = MauiApp.CreateBuilder().ConfigureImageSources().Build();
			return app.Services.GetRequiredService<IImageSourceServiceProvider>()
				.GetRequiredImageSourceService(SourceType);
		}

		[GlobalCleanup]
		public void Cleanup() => _app.Dispose();
	}
}
