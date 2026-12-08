using System.Collections.ObjectModel;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;

#pragma warning disable CS0618 // ListView is obsolete; this benchmark measures it on purpose.

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Measures the grouped ListView global-index lookups used by ItemAppearing/ItemDisappearing,
	/// ItemTapped, ItemSelected and ScrollTo, and the per-row group lookup the Android adapter
	/// performs while binding rows. Single lookups target the last group/item (worst case).
	/// </summary>
	[MemoryDiagnoser]
	public class ListViewGroupedIndexBenchmarker
	{
		const int ItemsPerGroup = 10;
		const int SampledRows = 100;

		[Params(10, 100, 1000, 10000)]
		public int Groups { get; set; }

		Application _previousApplication;
		ListView _listView;
		ObservableCollection<Group> _source;
		ITemplatedItemsList<Cell> _lastGroup;
		Group _lastGroupSource;
		object _lastItem;
		int _rowCount;
		Cadenza.Collections.OrderedDictionary<object, TemplatedItemsList<ItemsView<Cell>, Cell>> _groupedItems;

		public class Group : ObservableCollection<string>
		{
			public Group(string name) => Name = name;
			public string Name { get; }
		}

		[GlobalSetup]
		public void Setup()
		{
			Microsoft.Maui.Benchmarks.SynchronousDispatcherProvider.Register();
			_previousApplication = Application.Current;
			Application.Current = new Application();

			_source = new ObservableCollection<Group>();
			for (int g = 0; g < Groups; g++)
			{
				var group = new Group($"Group {g}");
				for (int i = 0; i < ItemsPerGroup; i++)
					group.Add($"Item {g}-{i}");
				_source.Add(group);
			}

			_listView = new ListView { IsGroupingEnabled = true, ItemsSource = _source };
			_groupedItems = new Cadenza.Collections.OrderedDictionary<object, TemplatedItemsList<ItemsView<Cell>, Cell>>();
			for (int g = 0; g < Groups; g++)
				_groupedItems.Add(_source[g], _listView.TemplatedItems.GetGroup(g));
			_lastGroupSource = _source[Groups - 1];
			_lastGroup = _listView.TemplatedItems.GetGroup(Groups - 1);
			_lastItem = _lastGroupSource[ItemsPerGroup - 1];
			_rowCount = _listView.TemplatedItems.GetDescendantCount();
		}

		[GlobalCleanup]
		public void Cleanup()
		{
			Application.Current = _previousApplication;
			Microsoft.Maui.Benchmarks.SynchronousDispatcherProvider.Unregister();
		}

		[Benchmark]
		public int GetGlobalIndexForGroup() => _listView.TemplatedItems.GetGlobalIndexForGroup(_lastGroup);

		[Benchmark]
		public int GetGlobalIndexOfItem() => _listView.TemplatedItems.GetGlobalIndexOfItem(_lastItem);

		[Benchmark]
		public int GetGlobalIndexOfGroupAndItem() => _listView.TemplatedItems.GetGlobalIndexOfItem(_lastGroupSource, _lastItem);

		[Benchmark]
		public int GetDescendantCount() => _listView.TemplatedItems.GetDescendantCount();

		[Benchmark]
		public int GetGroupIndexFromGlobal() => _listView.TemplatedItems.GetGroupIndexFromGlobal(_rowCount - 1, out _);

		/// <summary>
		/// Average cost per bound row while scrolling: the Android adapter calls GetGroupIndexFromGlobal
		/// for every row it binds. Rows are sampled evenly across the whole list.
		/// </summary>
		[Benchmark(OperationsPerInvoke = SampledRows)]
		public int BindRow()
		{
			var items = _listView.TemplatedItems;
			int sum = 0;
			for (int i = 0; i < SampledRows; i++)
			{
				int row = (int)((long)_rowCount * i / SampledRows);
				sum += items.GetGroupIndexFromGlobal(row, out int leftOver) + leftOver;
			}
			return sum;
		}

		[Benchmark(OperationsPerInvoke = SampledRows)]
		public int BaselineBindRow()
		{
			int sum = 0;
			for (int i = 0; i < SampledRows; i++)
			{
				int row = (int)((long)_rowCount * i / SampledRows);
				sum += BaselineGetGroupIndexFromGlobal(row, out int leftOver) + leftOver;
			}
			return sum;
		}

		// Pre-cache algorithm from TemplatedItemsList, using the same ordered map and child lists.
		int BaselineGetGroupIndexFromGlobal(int globalIndex, out int leftOver)
		{
			leftOver = 0;

			var index = 0;
			for (var i = 0; i < _groupedItems.Count; i++)
			{
				if (index == globalIndex)
					return i;

				TemplatedItemsList<ItemsView<Cell>, Cell> group = _groupedItems[i];
				int count = group.GetDescendantCount();

				if (index + count >= globalIndex)
				{
					leftOver = globalIndex - index;
					return i;
				}

				index += count + 1;
			}

			return -1;
		}

		/// <summary>
		/// A mutation of one group followed by a lookup: includes any cache invalidation and rebuild cost.
		/// </summary>
		[Benchmark]
		public int MutateThenLookup()
		{
			var first = _source[0];
			first.Add("transient");
			int index = _listView.TemplatedItems.GetGlobalIndexOfItem(_lastGroupSource, _lastItem);
			first.RemoveAt(first.Count - 1);
			return index;
		}
	}
}
