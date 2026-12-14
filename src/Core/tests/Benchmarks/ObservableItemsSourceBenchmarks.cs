#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls.Handlers.Items;

namespace Microsoft.Maui.Handlers.Benchmarks;

[MemoryDiagnoser]
public class ObservableItemsSourceBenchmarks
{
	IEnumerable _source = null!;
	object _target = null!;
	int _count;

	[Params(10, 100, 1000, 10000)]
	public int N { get; set; }

	[Params(false, true)]
	public bool UseList { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		var items = new ObservableCollection<object>();
		for (int i = 0; i < N; i++)
			items.Add(new object());
		_target = items[N - 1];
		_source = UseList ? items : new ObservableEnumerable(items);
		_count = N;
	}

	// Copy of the iOS lookup algorithm at 3c8059e012c400d6041c15bebee7960959eb682f.
	[Benchmark]
	public int BeforeIOS()
	{
		for (int n = 0; n < _count; n++)
		{
			if (Equals(ElementAt(n), _target))
				return n;
		}
		return -1;
	}

	[Benchmark]
	public int BeforeCount() => ItemsCount();

	[Benchmark]
	public int AfterLookup() => ItemsSourceHelper.IndexOf(_source, _target, _count);

	// Mirrors Android's live count without materializing the elements of an enumerable.
	[Benchmark]
	public int AfterCount()
	{
		if (_source is ICollection collection)
			return collection.Count;
		int count = 0;
		var enumerator = _source.GetEnumerator();
		try
		{
			while (enumerator.MoveNext())
				count++;
		}
		finally
		{
			(enumerator as IDisposable)?.Dispose();
		}
		return count;
	}

	int ItemsCount()
	{
		if (_source is IList list)
			return list.Count;
		int count = 0;
		foreach (var item in _source)
			count++;
		return count;
	}

	object? ElementAt(int index)
	{
		if (_source is IList list)
			return index >= 0 && index < list.Count ? list[index] : null;
		int count = 0;
		foreach (var item in _source)
		{
			if (count == index)
				return item;
			count++;
		}
		return null;
	}

	sealed class ObservableEnumerable(ObservableCollection<object> items) : IEnumerable, INotifyCollectionChanged
	{
		public event NotifyCollectionChangedEventHandler? CollectionChanged
		{
			add => items.CollectionChanged += value;
			remove => items.CollectionChanged -= value;
		}

		public IEnumerator GetEnumerator() => ((IEnumerable)items).GetEnumerator();
	}
}
