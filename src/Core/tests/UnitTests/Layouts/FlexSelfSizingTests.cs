using System.Collections.Generic;
using Microsoft.Maui.Layouts;
using Xunit;
using Flex = Microsoft.Maui.Layouts.Flex;

namespace Microsoft.Maui.UnitTests.Layouts
{
	[Category(TestCategory.Core, TestCategory.Layout)]
	public class FlexSelfSizingTests
	{
		// In a 100x50 row, a missing main-axis size starts at 0. A missing cross-axis size starts at the
		// container height minus the item's margins, or stays NaN when wrapping because its line decides it.
		[Theory]
		[InlineData(FlexWrap.NoWrap, true)]
		[InlineData(FlexWrap.NoWrap, false)]
		[InlineData(FlexWrap.Wrap, true)]
		[InlineData(FlexWrap.Wrap, false)]
		public void SelfSizingReceivesCurrentSizeAndMode(FlexWrap wrap, bool inMeasureMode)
		{
			var calls = new List<(Flex.Item Item, float Width, float Height, bool InMeasureMode)>();
			Flex.Item.SelfSizingDelegate record = (Flex.Item it, ref float w, ref float h, bool measure) => calls.Add((it, w, h, measure));

			var explicitWidth = new Flex.Item { Width = 30, SelfSizing = record };
			var explicitHeight = new Flex.Item { Height = 20, SelfSizing = record };
			var withMargins = new Flex.Item { MarginTop = 5, MarginBottom = 3, SelfSizing = record };
			var nested = new Flex.Item { SelfSizing = record };
			var container = new Flex.Item(20, 10) { Direction = Flex.Direction.Row };
			container.Add(nested);

			var root = CreateRoot(FlexDirection.Row, 100, 50, wrap);
			root.Add(explicitWidth);
			root.Add(explicitHeight);
			root.Add(withMargins);
			root.Add(container);

			root.Layout(inMeasureMode);

			float crossSize = wrap == FlexWrap.NoWrap ? 50 : float.NaN;
			Assert.Equal(4, calls.Count);
			AssertCall(calls[0], explicitWidth, 30, crossSize, inMeasureMode);
			AssertCall(calls[1], explicitHeight, 0, 20, inMeasureMode);
			AssertCall(calls[2], withMargins, 0, crossSize - 8, inMeasureMode);
			AssertCall(calls[3], nested, 0, 10, inMeasureMode);
		}

		[Theory]
		[InlineData(true, new float[] { 0, 0, 40, 20 }, new float[] { 40, 0, 25, 35 })]
		[InlineData(false, new float[] { 0, 0, 30, 10 }, new float[] { 30, 0, 15, 5 })]
		public void SelfSizingResultsBecomeItemSizes(bool inMeasureMode, float[] expectedFirst, float[] expectedSecond)
		{
			var first = new Flex.Item
			{
				SelfSizing = (Flex.Item it, ref float w, ref float h, bool measure) =>
				{
					w = measure ? 40 : 30;
					h = measure ? 20 : 10;
				}
			};
			var second = new Flex.Item
			{
				SelfSizing = (Flex.Item it, ref float w, ref float h, bool measure) =>
				{
					w = measure ? 25 : 15;
					h = measure ? 35 : 5;
				}
			};

			var root = CreateRoot(FlexDirection.Row, 100, 50);
			root.Add(first);
			root.Add(second);

			root.Layout(inMeasureMode);

			Assert.Equal(expectedFirst, first.Frame);
			Assert.Equal(expectedSecond, second.Frame);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void SelfSizingPreservesResultsAcrossReentrantLayout(bool inMeasureMode)
		{
			var inner = new Flex.Item
			{
				SelfSizing = (Flex.Item it, ref float w, ref float h, bool measure) =>
				{
					w = 11;
					h = 13;
				}
			};
			var innerRoot = CreateRoot(FlexDirection.Row, 100, 50);
			innerRoot.Add(inner);

			var outer = new Flex.Item
			{
				SelfSizing = (Flex.Item it, ref float w, ref float h, bool measure) =>
				{
					w = 40;
					h = 20;
					innerRoot.Layout(measure);
					w += 2;
					h += 3;
				}
			};
			var outerRoot = CreateRoot(FlexDirection.Row, 100, 50);
			outerRoot.Add(outer);

			outerRoot.Layout(inMeasureMode);

			Assert.Equal(new float[] { 0, 0, 42, 23 }, outer.Frame);
			Assert.Equal(new float[] { 0, 0, 11, 13 }, inner.Frame);
		}

		[Fact]
		public void NaNSelfSizingResultKeepsCurrentSize()
		{
			var keepsBoth = new Flex.Item(30, 10)
			{
				SelfSizing = (Flex.Item it, ref float w, ref float h, bool measure) =>
				{
					w = float.NaN;
					h = float.NaN;
				}
			};
			var keepsWidth = new Flex.Item
			{
				Width = 30,
				SelfSizing = (Flex.Item it, ref float w, ref float h, bool measure) =>
				{
					w = float.NaN;
					h = 15;
				}
			};
			var keepsHeight = new Flex.Item
			{
				Height = 10,
				SelfSizing = (Flex.Item it, ref float w, ref float h, bool measure) =>
				{
					w = 25;
					h = float.NaN;
				}
			};

			var root = CreateRoot(FlexDirection.Row, 100, 50);
			root.Add(keepsBoth);
			root.Add(keepsWidth);
			root.Add(keepsHeight);

			root.Layout(false);

			Assert.Equal(new float[] { 0, 0, 30, 10 }, keepsBoth.Frame);
			Assert.Equal(new float[] { 30, 0, 30, 15 }, keepsWidth.Frame);
			Assert.Equal(new float[] { 60, 0, 25, 10 }, keepsHeight.Frame);
		}

		// The item reports 40x20. When stretched along a cross axis that has a size, it keeps the
		// stretched cross size (the container's width or height) and only the main-axis result is used.
		[Theory]
		[InlineData(FlexDirection.Row, FlexAlignSelf.Auto, 100f, 50f, new float[] { 0, 0, 40, 50 })]
		[InlineData(FlexDirection.Row, FlexAlignSelf.Start, 100f, 50f, new float[] { 0, 0, 40, 20 })]
		[InlineData(FlexDirection.Row, FlexAlignSelf.Auto, 100f, 0f, new float[] { 0, 0, 40, 20 })]
		[InlineData(FlexDirection.Column, FlexAlignSelf.Auto, 100f, 50f, new float[] { 0, 0, 100, 20 })]
		[InlineData(FlexDirection.Column, FlexAlignSelf.Start, 100f, 50f, new float[] { 0, 0, 40, 20 })]
		[InlineData(FlexDirection.Column, FlexAlignSelf.Auto, 0f, 50f, new float[] { 0, 0, 40, 20 })]
		public void StretchedItemIgnoresSelfSizedCrossSizeWhenContainerHasOne(FlexDirection direction, FlexAlignSelf alignSelf, float width, float height, float[] expectedFrame)
		{
			var item = new Flex.Item
			{
				AlignSelf = (Flex.AlignSelf)alignSelf,
				SelfSizing = (Flex.Item it, ref float w, ref float h, bool measure) =>
				{
					w = 40;
					h = 20;
				}
			};

			var root = CreateRoot(direction, width, height, alignItems: FlexAlignItems.Stretch);
			root.Add(item);

			root.Layout(true);

			Assert.Equal(expectedFrame, item.Frame);
		}

		static Flex.Item CreateRoot(FlexDirection direction, float width, float height, FlexWrap wrap = FlexWrap.NoWrap, FlexAlignItems alignItems = FlexAlignItems.Start) =>
			new Flex.Item(width, height)
			{
				Direction = (Flex.Direction)direction,
				Wrap = (Flex.Wrap)wrap,
				AlignItems = (Flex.AlignItems)alignItems,
			};

		static void AssertCall((Flex.Item Item, float Width, float Height, bool InMeasureMode) call, Flex.Item item, float width, float height, bool inMeasureMode)
		{
			Assert.Same(item, call.Item);
			Assert.Equal(width, call.Width);
			Assert.Equal(height, call.Height);
			Assert.Equal(inMeasureMode, call.InMeasureMode);
		}
	}
}
