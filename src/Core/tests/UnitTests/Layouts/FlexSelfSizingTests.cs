using Microsoft.Maui.Layouts.Flex;
using Xunit;

namespace Microsoft.Maui.UnitTests.Layouts
{

	public class FlexSelfSizingTests
	{
		[Theory]
		[InlineData(false, false, false, 20, 30)]
		[InlineData(true, false, false, 20, 30)]
		[InlineData(false, true, false, 20, 50)]
		[InlineData(true, true, false, 40, 30)]
		[InlineData(false, false, true, 40, 50)]
		[InlineData(true, false, true, 40, 50)]
		public void SelfSizingPreservesNaNAndStretchRules(bool vertical, bool stretch, bool returnNaN, float expectedWidth, float expectedHeight)
		{
			var root = new Item
			{
				Width = 300,
				Height = 200,
				Direction = vertical ? Direction.Column : Direction.Row,
				AlignItems = stretch ? AlignItems.Stretch : AlignItems.Start,
			};
			var calls = 0;
			var child = new Item { Width = 40, Height = 50, Shrink = 0 };
			child.SelfSizing = (Item item, ref float width, ref float height, bool inMeasureMode) =>
			{
				Assert.Same(child, item);
				Assert.True(inMeasureMode);
				Assert.Equal(40, width);
				Assert.Equal(50, height);
				width = returnNaN ? float.NaN : 20;
				height = returnNaN ? float.NaN : 30;
				calls++;
			};
			root.Add(child);

			root.Layout(inMeasureMode: true);

			Assert.Equal(1, calls);
			Assert.Equal(expectedWidth, child.Frame[2]);
			Assert.Equal(expectedHeight, child.Frame[3]);
		}
	}
}
