using System.Linq;
using Microsoft.Maui.Layouts;
using Xunit;
using Flex = Microsoft.Maui.Layouts.Flex;

namespace Microsoft.Maui.UnitTests.Layouts
{
	[Category(TestCategory.Core, TestCategory.Layout)]
	public class FlexWrapTests
	{
		[Theory]
		[InlineData(128)]
		[InlineData(129)]
		public void OrderedChildrenKeepStableOrder(int count)
		{
			var root = new Flex.Item(count, 10) { Direction = Flex.Direction.Row };
			int[] orders = { int.MaxValue, -1, int.MinValue, 0, -1 };
			for (int i = 0; i < count; i++)
			{
				root.Add(new Flex.Item(1, 1) { Order = orders[i % orders.Length] });
			}

			root.Layout(false);

			var expected = Enumerable.Range(0, count).OrderBy(index => root[index].Order).ToArray();
			for (int i = 0; i < expected.Length; i++)
			{
				Assert.Equal((float)i, root[expected[i]].Frame[0]);
			}
		}

		// Six lines of two 50-wide items in a 100x315 row. Line k is 5 * (k + 1) tall, so the lines
		// total 105 and leave 210 of free cross-axis space.
		[Theory]
		[InlineData(FlexWrap.Wrap, FlexAlignContent.Start, new float[] { 0, 5, 15, 30, 50, 75 })]
		[InlineData(FlexWrap.Wrap, FlexAlignContent.End, new float[] { 210, 215, 225, 240, 260, 285 })]
		[InlineData(FlexWrap.Wrap, FlexAlignContent.Center, new float[] { 105, 110, 120, 135, 155, 180 })]
		[InlineData(FlexWrap.Wrap, FlexAlignContent.SpaceBetween, new float[] { 0, 47, 99, 156, 218, 285 })]
		[InlineData(FlexWrap.Wrap, FlexAlignContent.SpaceAround, new float[] { 17.5f, 57.5f, 102.5f, 152.5f, 207.5f, 267.5f })]
		[InlineData(FlexWrap.Wrap, FlexAlignContent.SpaceEvenly, new float[] { 30, 65, 105, 150, 200, 255 })]
		[InlineData(FlexWrap.Wrap, FlexAlignContent.Stretch, new float[] { 0, 40, 85, 135, 190, 250 })]
		[InlineData(FlexWrap.Reverse, FlexAlignContent.Start, new float[] { 310, 300, 285, 265, 240, 210 })]
		[InlineData(FlexWrap.Reverse, FlexAlignContent.End, new float[] { 100, 90, 75, 55, 30, 0 })]
		[InlineData(FlexWrap.Reverse, FlexAlignContent.Center, new float[] { 205, 195, 180, 160, 135, 105 })]
		[InlineData(FlexWrap.Reverse, FlexAlignContent.SpaceBetween, new float[] { 310, 258, 201, 139, 72, 0 })]
		[InlineData(FlexWrap.Reverse, FlexAlignContent.SpaceAround, new float[] { 292.5f, 247.5f, 197.5f, 142.5f, 82.5f, 17.5f })]
		[InlineData(FlexWrap.Reverse, FlexAlignContent.SpaceEvenly, new float[] { 280, 240, 195, 145, 90, 30 })]
		[InlineData(FlexWrap.Reverse, FlexAlignContent.Stretch, new float[] { 310, 265, 215, 160, 100, 35 })]
		public void AlignContentPositionsWrappedLinesInOrder(FlexWrap wrap, FlexAlignContent alignContent, float[] expectedLineTops)
		{
			var root = CreateRow(100, 315, wrap, alignContent);
			for (int line = 0; line < 6; line++)
			{
				root.Add(new Flex.Item(50, 5 * (line + 1)));
				root.Add(new Flex.Item(50, 5 * (line + 1)));
			}

			root.Layout(false);

			var lineTops = new float[6];
			for (int line = 0; line < 6; line++)
			{
				lineTops[line] = root[2 * line].Frame[1];
			}

			Assert.Equal(expectedLineTops, lineTops);

			for (int line = 0; line < 6; line++)
			{
				float height = 5 * (line + 1);
				Assert.Equal(new float[] { 0, lineTops[line], 50, height }, root[2 * line].Frame);
				Assert.Equal(new float[] { 50, lineTops[line], 50, height }, root[2 * line + 1].Frame);
			}
		}

		[Theory]
		[InlineData(false, FlexWrap.Wrap)]
		[InlineData(false, FlexWrap.Reverse)]
		[InlineData(true, FlexWrap.Wrap)]
		[InlineData(true, FlexWrap.Reverse)]
		public void SpaceEvenlyPositionsWrappedColumns(bool reverse, FlexWrap wrap)
		{
			var root = new Flex.Item(315, 100)
			{
				Direction = reverse ? Flex.Direction.ColumnReverse : Flex.Direction.Column,
				Wrap = (Flex.Wrap)wrap,
				AlignContent = Flex.AlignContent.SpaceEvenly,
			};

			for (int line = 0; line < 6; line++)
			{
				root.Add(new Flex.Item(5 * (line + 1), 50));
				root.Add(new Flex.Item(5 * (line + 1), 50));
			}

			root.Layout(false);

			var expectedLineLefts = wrap == FlexWrap.Reverse
				? new float[] { 280, 240, 195, 145, 90, 30 }
				: new float[] { 30, 65, 105, 150, 200, 255 };
			float firstTop = reverse ? 50 : 0;
			for (int line = 0; line < 6; line++)
			{
				float width = 5 * (line + 1);
				Assert.Equal(new float[] { expectedLineLefts[line], firstTop, width, 50 }, root[2 * line].Frame);
				Assert.Equal(new float[] { expectedLineLefts[line], 50 - firstTop, width, 50 }, root[2 * line + 1].Frame);
			}
		}

		public static TheoryData<FlexWrap, int> LineCounts
		{
			get
			{
				var data = new TheoryData<FlexWrap, int>();
				foreach (var wrap in new[] { FlexWrap.Wrap, FlexWrap.Reverse })
				{
					foreach (var lineCount in new[] { 1, 2, 3, 4, 5, 6, 9, 20 })
					{
						data.Add(wrap, lineCount);
					}
				}

				return data;
			}
		}

		// One full-width item per line, with line heights cycling 1, 2, 3. The free space is 3 * (lines + 1),
		// so SpaceEvenly leaves exactly 3 between and around the lines only when every line is counted once.
		[Theory]
		[MemberData(nameof(LineCounts))]
		public void SpaceEvenlySpacesEveryWrappedLine(FlexWrap wrap, int lineCount)
		{
			var heights = new float[lineCount];
			float linesHeight = 0;
			for (int line = 0; line < lineCount; line++)
			{
				heights[line] = 1 + line % 3;
				linesHeight += heights[line];
			}

			float containerHeight = linesHeight + 3 * (lineCount + 1);
			var root = CreateRow(100, containerHeight, wrap, FlexAlignContent.SpaceEvenly);
			for (int line = 0; line < lineCount; line++)
			{
				root.Add(new Flex.Item(100, heights[line]));
			}

			root.Layout(false);

			// Lines are stacked from the cross-start edge, which is the bottom edge when wrapping in reverse.
			var expectedTops = new float[lineCount];
			var lineTops = new float[lineCount];
			float offset = 3;
			for (int line = 0; line < lineCount; line++)
			{
				expectedTops[line] = wrap == FlexWrap.Reverse ? containerHeight - offset - heights[line] : offset;
				offset += heights[line] + 3;
				lineTops[line] = root[line].Frame[1];
			}

			Assert.Equal(expectedTops, lineTops);
		}

		[Fact]
		public void RemeasureRebuildsLinesAfterWidthChanges()
		{
			var root = CreateRow(100, 98, FlexWrap.Wrap, FlexAlignContent.SpaceEvenly);
			for (int i = 0; i < 6; i++)
			{
				root.Add(new Flex.Item(50, 10));
			}

			root.Layout(false);
			for (int i = 0; i < 6; i++)
			{
				Assert.Equal(17 + 27 * (i / 2), root[i].Frame[1]);
			}

			root.Width = 150;
			root.Layout(false);
			for (int i = 0; i < 6; i++)
			{
				Assert.Equal(26 + 36 * (i / 3), root[i].Frame[1]);
			}

			root.Width = 100;
			root.Layout(false);
			for (int i = 0; i < 6; i++)
			{
				Assert.Equal(17 + 27 * (i / 2), root[i].Frame[1]);
			}
		}

		[Fact]
		public void StretchSplitsFreeSpaceBetweenLinesOfItemsWithoutCrossSize()
		{
			var root = CreateRow(100, 120, FlexWrap.Wrap, FlexAlignContent.Stretch);
			for (int i = 0; i < 6; i++)
			{
				root.Add(new Flex.Item { Width = 50 });
			}

			root.Layout(false);

			// Three lines without a cross size share the full 120 height.
			for (int i = 0; i < 6; i++)
			{
				Assert.Equal(new float[] { 50 * (i % 2), 40 * (i / 2), 50, 40 }, root[i].Frame);
			}
		}

		// Six 10-tall lines overflow the 40-tall container, so there's no free space to distribute.
		[Theory]
		[InlineData(FlexWrap.Wrap, FlexAlignContent.Center, new float[] { 0, 10, 20, 30, 40, 50 })]
		[InlineData(FlexWrap.Wrap, FlexAlignContent.Stretch, new float[] { 0, 10, 20, 30, 40, 50 })]
		[InlineData(FlexWrap.Reverse, FlexAlignContent.End, new float[] { 30, 20, 10, 0, -10, -20 })]
		[InlineData(FlexWrap.Reverse, FlexAlignContent.SpaceEvenly, new float[] { 30, 20, 10, 0, -10, -20 })]
		public void AlignContentIsIgnoredWhenLinesOverflowCrossAxis(FlexWrap wrap, FlexAlignContent alignContent, float[] expectedLineTops)
		{
			var root = CreateRow(100, 40, wrap, alignContent);
			for (int i = 0; i < 12; i++)
			{
				root.Add(new Flex.Item(50, 10));
			}

			root.Layout(false);

			var lineTops = new float[6];
			for (int line = 0; line < 6; line++)
			{
				lineTops[line] = root[2 * line].Frame[1];
				Assert.Equal(lineTops[line], root[2 * line + 1].Frame[1]);
			}

			Assert.Equal(expectedLineTops, lineTops);
		}

		[Fact]
		public void OversizedFirstItemDoesNotAddEmptyLine()
		{
			// The first item is wider than the container, so the line before it would be empty. Only three
			// 10-tall lines may be counted: they leave 70 of free space, which SpaceEvenly splits into gaps of 17.5.
			var root = CreateRow(100, 100, FlexWrap.Wrap, FlexAlignContent.SpaceEvenly);
			root.Add(new Flex.Item(150, 10));
			root.Add(new Flex.Item(50, 10));
			root.Add(new Flex.Item(50, 10));
			root.Add(new Flex.Item(50, 10));

			root.Layout(false);

			Assert.Equal(new float[] { 0, 17.5f, 100, 10 }, root[0].Frame);
			Assert.Equal(new float[] { 0, 45, 50, 10 }, root[1].Frame);
			Assert.Equal(new float[] { 50, 45, 50, 10 }, root[2].Frame);
			Assert.Equal(new float[] { 0, 72.5f, 50, 10 }, root[3].Frame);
		}

		[Fact]
		public void NestedWrappedItemsKeepTheirOwnLines()
		{
			// Each container wraps its own three lines while the root is still collecting its two lines.
			var root = CreateRow(100, 100, FlexWrap.Wrap, FlexAlignContent.SpaceEvenly);
			for (int i = 0; i < 4; i++)
			{
				var container = CreateRow(50, 20, FlexWrap.Wrap, FlexAlignContent.SpaceBetween);
				for (int j = 0; j < 6; j++)
				{
					container.Add(new Flex.Item(25, 2));
				}

				root.Add(container);
			}

			root.Layout(false);

			for (int i = 0; i < 4; i++)
			{
				// Two 20-tall root lines leave 60 of free space: SpaceEvenly gaps of 20.
				Assert.Equal(new float[] { 50 * (i % 2), 20 + 40 * (i / 2), 50, 20 }, root[i].Frame);

				// Three 2-tall container lines leave 14 of free space: SpaceBetween gaps of 7.
				for (int j = 0; j < 6; j++)
				{
					Assert.Equal(new float[] { 25 * (j % 2), 9 * (j / 2), 25, 2 }, root[i][j].Frame);
				}
			}
		}

		static Flex.Item CreateRow(float width, float height, FlexWrap wrap, FlexAlignContent alignContent) =>
			new Flex.Item(width, height)
			{
				Direction = Flex.Direction.Row,
				Wrap = (Flex.Wrap)wrap,
				AlignContent = (Flex.AlignContent)alignContent,
			};
	}
}
