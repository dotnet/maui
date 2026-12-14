using System;
using System.Collections.Generic;
using Microsoft.Maui.Controls.Handlers.Items;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class GroupOffsetTableTests
	{
		[Theory]
		[InlineData(new int[0])]
		[InlineData(new[] { 5 })]
		[InlineData(new[] { 3, 4, 5 })]
		[InlineData(new[] { 0, 2, 0, 0, 3, 0 })]
		[InlineData(new[] { 2, 2, 2, 2, 2, 2, 2, 2, 2 })]
		[InlineData(new[] { 0, 0, 0 })]
		[InlineData(new[] { 1, 0, 7, 1, 0, 0, 12, 3 })]
		public void MatchesLinearGroupWalk(int[] groupCounts)
		{
			var table = Build(groupCounts);
			var total = 0;

			foreach (var count in groupCounts)
			{
				total += count;
			}

			Assert.Equal(total, table.TotalCount);

			// Include positions past the end, which resolve into the last group.
			for (int position = 0; position < total + 3; position++)
			{
				Assert.Equal(LinearGroupAndIndex(groupCounts, position), table.GetGroupAndIndex(position));
			}
		}

		[Fact]
		public void RebuildReflectsChangedCounts()
		{
			var table = Build(new[] { 2, 3 });
			Assert.Equal((1, 0), table.GetGroupAndIndex(2));

			table.Invalidate();
			Assert.False(table.IsValid);

			// A group grows (e.g. an item was dragged into it) and a new, larger group is added.
			var counts = new[] { 4, 3, 50 };
			table.Reset(counts.Length);

			foreach (var count in counts)
			{
				table.Append(count);
			}

			table.Complete();

			Assert.True(table.IsValid);
			Assert.Equal(57, table.TotalCount);
			Assert.Equal(7, table.GetGroupStart(2));

			for (int position = 0; position < 57; position++)
			{
				Assert.Equal(LinearGroupAndIndex(counts, position), table.GetGroupAndIndex(position));
			}
		}

		[Fact]
		public void InvalidationDuringBuildSurvivesCompletion()
		{
			var table = new GroupOffsetTable();
			table.Reset(2);
			table.Invalidate();
			table.Append(2);
			table.Append(1);
			table.Complete();

			Assert.False(table.IsValid);

			table.Reset(2);
			table.Append(3);
			table.Append(1);
			table.Complete();

			Assert.True(table.IsValid);
			Assert.Equal((1, 0), table.GetGroupAndIndex(3));
		}

		[Fact]
		public void ReusedTableIgnoresSpareCapacity()
		{
			var table = new GroupOffsetTable();
			var counts = new List<int>();

			// Groups added one at a time, then removed: the array keeps spare (stale) entries past the last group.
			for (int g = 0; g < 37; g++)
			{
				counts.Add(g % 4);
				Rebuild(table, counts);
			}

			counts.RemoveRange(5, counts.Count - 5);
			Rebuild(table, counts);

			Assert.Equal(5, table.GroupCount);
			Assert.Equal(6, table.TotalCount);

			for (int position = 0; position < 9; position++)
			{
				Assert.Equal(LinearGroupAndIndex(counts.ToArray(), position), table.GetGroupAndIndex(position));
			}
		}

		static void Rebuild(GroupOffsetTable table, List<int> groupCounts)
		{
			table.Invalidate();
			table.Reset(groupCounts.Count);

			foreach (var count in groupCounts)
			{
				table.Append(count);
			}

			table.Complete();
		}

		static GroupOffsetTable Build(int[] groupCounts)
		{
			var table = new GroupOffsetTable();
			table.Reset(groupCounts.Length);

			foreach (var count in groupCounts)
			{
				table.Append(count);
			}

			table.Complete();
			return table;
		}

		// The walk ObservableGroupedSource.GetGroupAndIndex used before the offsets were cached.
		static (int group, int index) LinearGroupAndIndex(int[] groupCounts, int position)
		{
			var lastGroup = groupCounts.Length - 1;

			for (int group = 0; group < lastGroup; group++)
			{
				if (position < groupCounts[group])
				{
					return (group, position);
				}

				position -= groupCounts[group];
			}

			return (Math.Max(lastGroup, 0), position);
		}
	}
}
