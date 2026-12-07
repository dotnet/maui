using System.Collections.Generic;
using System.Collections.ObjectModel;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;

#pragma warning disable CS0618 // ListView is obsolete; this benchmark measures it on purpose.

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Measures the grouped ListView global-index lookups used by ItemAppearing/ItemDisappearing,
	/// ItemTapped, ItemSelected and ScrollTo. Each lookup targets the last group/item (worst case).
	/// The "IdealCache" benchmarks model an upper bound for caching group start offsets: a
	/// precomputed group-to-offset map with no maintenance cost.
	/// </summary>
	[MemoryDiagnoser]
	public class ListViewGroupedIndexBenchmarker
	{
		const int ItemsPerGroup = 10;

		[Params(10, 100, 1000, 10000)]
		public int Groups { get; set; }

		Application _previousApplication;
		ListView _listView;
		ITemplatedItemsList<Cell> _lastGroup;
		Group _lastGroupSource;
		object _lastItem;
		Dictionary<object, int> _groupOffsets;
		Dictionary<ITemplatedItemsList<Cell>, int> _groupListOffsets;
		TemplatedItemsList<ItemsView<Cell>, Cell>[] _groupArray;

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

			var source = new ObservableCollection<Group>();
			for (int g = 0; g < Groups; g++)
			{
				var group = new Group($"Group {g}");
				for (int i = 0; i < ItemsPerGroup; i++)
					group.Add($"Item {g}-{i}");
				source.Add(group);
			}

			_listView = new ListView { IsGroupingEnabled = true, ItemsSource = source };
			_lastGroupSource = source[Groups - 1];
			_lastGroup = _listView.TemplatedItems.GetGroup(Groups - 1);
			_lastItem = _lastGroupSource[ItemsPerGroup - 1];

			_groupOffsets = new Dictionary<object, int>(Groups);
			_groupListOffsets = new Dictionary<ITemplatedItemsList<Cell>, int>(Groups);
			_groupArray = new TemplatedItemsList<ItemsView<Cell>, Cell>[Groups];
			int offset = 0;
			for (int g = 0; g < Groups; g++)
			{
				_groupOffsets[source[g]] = offset;
				_groupArray[g] = _listView.TemplatedItems.GetGroup(g);
				_groupListOffsets[_groupArray[g]] = offset;
				offset += source[g].Count + 1;
			}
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
		public int IdealCache_GetGlobalIndexForGroup() => _groupListOffsets[_lastGroup];

		[Benchmark]
		public int IdealCache_GetGlobalIndexOfGroupAndItem() => _groupOffsets[_lastGroupSource] + 1 + _lastGroupSource.IndexOf((string)_lastItem);

		/// <summary>
		/// Upper bound for an offset cache on the item-only lookup: it still has to scan every group's
		/// ListProxy for the item, but skips the OrderedDictionary enumeration and per-group dictionary lookups.
		/// </summary>
		[Benchmark]
		public int OffsetCache_GetGlobalIndexOfItem()
		{
			var groups = _groupArray;
			int count = 0;
			for (int g = 0; g < groups.Length; g++)
			{
				count++;
				var proxy = groups[g].ListProxy;
				int index = proxy.IndexOf(_lastItem);
				if (index != -1)
					return count + index;
				count += proxy.Count;
			}
			return -1;
		}
	}
}
