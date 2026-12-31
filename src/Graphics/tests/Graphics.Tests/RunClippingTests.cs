using Xunit;
using System.Collections.Generic;
using Microsoft.Maui.Graphics.Text;

namespace Microsoft.Maui.Graphics.Tests
{
	public class RunClippingTests
	{
		[Theory]
		[InlineData(-2, 5, 3)]
		[InlineData(-5, 3, 0)]
		[InlineData(2, int.MaxValue, 8)]
		[InlineData(1, -1, 0)]
		public void OnlyTextInsideRunIsStyled(int start, int length, int expected)
		{
			var runs = new List<IAttributedTextRun> { new AttributedTextRun(start, length, null) };
			runs.Optimize(10);
			if (expected == 0)
				Assert.Empty(runs);
			else
			{
				var run = Assert.Single(runs);
				Assert.Equal(expected, run.Length);
				Assert.Equal(System.Math.Max(0, start), run.Start);
			}
		}
	}
}
