#nullable enable
using System.Collections.Generic;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls.Handlers.Items;

namespace Microsoft.Maui.Handlers.Benchmarks;

/// <summary>
/// Position lookups of the Android grouped CollectionView source (ObservableGroupedSource): for every flat
/// position, read Count and resolve the group and index, as binding and view-type queries do.
/// - Legacy: copy of the original algorithm (sum all groups for Count, linear group walk per lookup)
/// - Current: the cached GroupOffsetTable used by ObservableGroupedSource, rebuilt once per pass
/// </summary>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 3, iterationCount: 10)]
public class GroupedSourceLookupBenchmarks
{
	[Params(10, 100, 1000, 10000)]
	public int Groups { get; set; }

	[Params(10)]
	public int ItemsPerGroup { get; set; }

	List<IGroupSource> _groups = null!;
	readonly GroupOffsetTable _table = new();

	[GlobalSetup]
	public void Setup()
	{
		_groups = new List<IGroupSource>(Groups);

		for (int g = 0; g < Groups; g++)
		{
			var items = new List<object>(ItemsPerGroup);

			for (int i = 0; i < ItemsPerGroup; i++)
			{
				items.Add(i);
			}

			_groups.Add(new GroupSource(items));
		}
	}

	[Benchmark(Baseline = true)]
	public int Legacy_CountAndGetGroupAndIndex_AllPositions()
	{
		int checksum = 0;
		int count = LegacyCount();

		for (int position = 0; position < count; position++)
		{
			count = LegacyCount();
			var (group, index) = LegacyGetGroupAndIndex(position);
			checksum += group + index;
		}

		return checksum;
	}

	[Benchmark]
	public int Current_CountAndGetGroupAndIndex_AllPositions()
	{
		// Include one rebuild per pass, as after any change to the source.
		_table.Invalidate();

		int checksum = 0;
		int count = CurrentCount();

		for (int position = 0; position < count; position++)
		{
			count = CurrentCount();
			var (group, index) = CurrentGetGroupAndIndex(position);
			checksum += group + index;
		}

		return checksum;
	}

	int LegacyCount()
	{
		var groupContents = 0;

		for (int n = 0; n < _groups.Count; n++)
		{
			groupContents += _groups[n].Count;
		}

		return groupContents;
	}

	(int group, int index) LegacyGetGroupAndIndex(int absolutePosition)
	{
		var lastGroup = _groups.Count - 1;

		for (int group = 0; group < lastGroup; group++)
		{
			var groupCount = _groups[group].Count;

			if (absolutePosition < groupCount)
			{
				return (group, absolutePosition);
			}

			absolutePosition -= groupCount;
		}

		return (System.Math.Max(lastGroup, 0), absolutePosition);
	}

	GroupOffsetTable EnsureTable()
	{
		if (!_table.IsValid)
		{
			_table.Reset(_groups.Count);

			for (int n = 0; n < _groups.Count; n++)
			{
				_table.Append(_groups[n].Count);
			}

			_table.Complete();
		}

		return _table;
	}

	int CurrentCount() => EnsureTable().TotalCount;

	(int group, int index) CurrentGetGroupAndIndex(int position) => EnsureTable().GetGroupAndIndex(position);

	// Mirrors IItemsViewSource.Count for a group with a header and a footer: an interface call over a live list.
	internal interface IGroupSource
	{
		int Count { get; }
	}

	internal sealed class GroupSource : IGroupSource
	{
		readonly System.Collections.IList _items;

		public GroupSource(System.Collections.IList items) => _items = items;

#if COUNT_OPS
		public static long CountReads;

		public int Count { get { CountReads++; return _items.Count + 2; } }
#else
		public int Count => _items.Count + 2;
#endif
	}
}
