using System;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	[MemoryDiagnoser]
	[ShortRunJob]
	[SimpleJob(RunStrategy.ColdStart, launchCount: 3, warmupCount: 0, iterationCount: 1, invocationCount: 1000)]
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

		[GlobalCleanup]
		public void Cleanup() => _app.Dispose();
	}
}
