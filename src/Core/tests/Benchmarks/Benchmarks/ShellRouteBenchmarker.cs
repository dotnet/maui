using System;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class ShellRouteBenchmarker
	{
		readonly Uri _relativeUri = new Uri("//animals/domestic/cats/details?name=Tom&age=3", UriKind.Relative);
		readonly Uri _dotDotUri = new Uri("//../../details?id=1", UriKind.Relative);

		[Benchmark]
		public Uri ConvertToStandardFormat() => ShellUriHandler.ConvertToStandardFormat("app", "shell", "route", _relativeUri);

		[Benchmark]
		public int CountLeadingDotDotSegments() => ShellUriHandler.CountLeadingDotDotSegments(_dotDotUri);

		[Benchmark]
		public string GetSegmentParameterName() => RouteTemplate.GetSegmentParameterName("{id:int=5}");

		[Benchmark]
		public string GetMixedSegmentParameterName() => RouteTemplate.GetSegmentParameterName("product-{sku:alpha}");

		[Benchmark]
		public object ParseRouteTemplate() => RouteTemplate.Parse("catalog/product-{sku}/{id:int}/{*rest}", out _);
	}
}
