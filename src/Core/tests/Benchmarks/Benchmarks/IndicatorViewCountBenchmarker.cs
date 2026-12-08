using System;
using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	[MemoryDiagnoser]
	public class IndicatorViewCountBenchmarker
	{
		[Params(100, 1000, 10000)]
		public int Count { get; set; }

		IndicatorView _indicator;
		IndicatorView _countableIndicator;
		NotificationSource _source;
		ObservableCollection<object> _countableSource;
		NotifyCollectionChangedEventArgs _add;
		NotifyCollectionChangedEventArgs _remove;
		NotifyCollectionChangedEventArgs _move;
		readonly NotifyCollectionChangedEventArgs _reset = new(NotifyCollectionChangedAction.Reset);
		readonly object _item = new();

		[GlobalSetup]
		public void Setup()
		{
			DispatcherProvider.SetCurrent(new BindablePropertyLegacyBenchmarker.InlineDispatcherProvider());
			_source = new NotificationSource(Count, _item);
			_indicator = new IndicatorView { ItemsSource = _source };
			_countableSource = new ObservableCollection<object>();
			for (int i = 0; i < Count; i++)
				_countableSource.Add(_item);
			_countableIndicator = new IndicatorView { ItemsSource = _countableSource };
			_add = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, _item, Count);
			_remove = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, _item, Count);
			_move = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, _item, 1, 0);
		}

		[GlobalCleanup]
		public void Cleanup() => DispatcherProvider.SetCurrent(null);

		[Benchmark]
		public int AddRemove()
		{
			_source.Length++;
			_source.Notify(_add);
			_source.Length--;
			_source.Notify(_remove);
			return _indicator.Count;
		}

		[Benchmark]
		public int Move()
		{
			_source.Notify(_move);
			return _indicator.Count;
		}

		[Benchmark]
		public int Reset()
		{
			_source.Notify(_reset);
			return _indicator.Count;
		}

		[Benchmark]
		public int CountableAddRemove()
		{
			_countableSource.Add(_item);
			_countableSource.RemoveAt(Count);
			return _countableIndicator.Count;
		}

		sealed class NotificationSource(int length, object item) : IEnumerable, INotifyCollectionChanged
		{
			public int Length = length;
			public readonly object Item = item;
			public event NotifyCollectionChangedEventHandler CollectionChanged;
			public void Notify(NotifyCollectionChangedEventArgs args) => CollectionChanged?.Invoke(this, args);
			public IEnumerator GetEnumerator() => new Cursor(this);

			sealed class Cursor(NotificationSource source) : IEnumerator
			{
				int _index = -1;
				public object Current => source.Item;
				public bool MoveNext() => ++_index < source.Length;
				public void Reset() => throw new NotSupportedException();
			}
		}
	}
}
