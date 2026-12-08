using System.Collections;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	[MemoryDiagnoser]
	public class ListProxyEnumerationBenchmarker
	{
		[Params(100, 1000, 10000)]
		public int Count { get; set; }

		IEnumerable _source;
		ListProxy _cached;
		ListProxy _indexed;

		[GlobalSetup]
		public void Setup()
		{
			DispatcherProvider.SetCurrent(new BindablePropertyLegacyBenchmarker.InlineDispatcherProvider());
			var items = new object[Count];
			var item = new object();
			for (int i = 0; i < items.Length; i++)
				items[i] = item;
			_source = Enumerate(items);
			_cached = new ListProxy(_source);
			_indexed = new ListProxy(items);
			_ = _cached[0];
			_ = _indexed[0];
		}

		[GlobalCleanup]
		public void Cleanup() => DispatcherProvider.SetCurrent(null);

		[Benchmark]
		public object FirstNonindexedAccess() => new ListProxy(_source)[0];

		[Benchmark]
		public object CachedNonindexedAccess() => _cached[Count - 1];

		[Benchmark]
		public object IndexedAccess() => _indexed[Count - 1];

		static IEnumerable Enumerate(object[] items)
		{
			for (int i = 0; i < items.Length; i++)
				yield return items[i];
		}
	}
}
