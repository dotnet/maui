using System.Collections;
using System.Collections.ObjectModel;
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
		IEnumerable _synchronizedSource;
		ListProxy _cached;
		ListProxy _indexed;
		ObservableCollection<object> _observable;
		ListProxy _observableProxy;

		[GlobalSetup]
		public void Setup()
		{
			DispatcherProvider.SetCurrent(new BindablePropertyLegacyBenchmarker.InlineDispatcherProvider());
			var items = new object[Count];
			var item = new object();
			for (int i = 0; i < items.Length; i++)
				items[i] = item;
			_source = Enumerate(items);
			_synchronizedSource = Enumerate(items);
			BindingBase.EnableCollectionSynchronization(_synchronizedSource, null, (collection, context, access, writeAccess) => access());
			_cached = new ListProxy(_source);
			_indexed = new ListProxy(items);
			_ = _cached[0];
			_ = _indexed[0];
			_observable = new ObservableCollection<object>(items);
			_observableProxy = new ListProxy(_observable);
		}

		[GlobalCleanup]
		public void Cleanup()
		{
			BindingBase.DisableCollectionSynchronization(_synchronizedSource);
			System.GC.KeepAlive(_observableProxy);
			DispatcherProvider.SetCurrent(null);
		}

		[Benchmark]
		public object FirstNonindexedAccess() => new ListProxy(_source)[0];

		[Benchmark]
		public object FirstSynchronizedNonindexedAccess() => new ListProxy(_synchronizedSource)[0];

		[Benchmark]
		public object CachedNonindexedAccess() => _cached[Count - 1];

		[Benchmark]
		public object IndexedAccess() => _indexed[Count - 1];

		[Benchmark]
		public void IndexedCollectionChanged()
		{
			_observable[0] = _observable[1];
		}

		static IEnumerable Enumerate(object[] items)
		{
			for (int i = 0; i < items.Length; i++)
				yield return items[i];
		}
	}
}
