using System.Collections.Generic;
using Microsoft.Maui.Graphics.Text;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class RunOverlapTests
{
	[Theory]
	[InlineData(4)]
	[InlineData(6)]
	public void NonOverlappingRunsKeepTheirOriginalRanges(int secondStart)
	{
		var first = new AttributedTextRun(0, 4, new TextAttributes());
		var second = new AttributedTextRun(secondStart, 2, new TextAttributes());
		Assert.Equal(new[] { first, second }, second.CalculatedIntersections(first));
	}

	[Theory]
	[InlineData(0, 5, 3, 6, 3, 2, 4)]
	[InlineData(3, 6, 0, 5, 3, 2, 4)]
	[InlineData(1, 9, 4, 2, 3, 2, 4)]
	[InlineData(4, 2, 1, 9, 3, 2, 4)]
	[InlineData(0, 6, 4, 5, 4, 2, 3)]
	public void OptimizedRunsCoverEachCharacterOnce(int a, int lengthA, int b, int lengthB, int prefix, int overlap, int suffix)
	{
		var runs = new List<IAttributedTextRun>
		{
			new AttributedTextRun(a, lengthA, new TextAttributes { [TextAttribute.Bold] = "True" }),
			new AttributedTextRun(b, lengthB, new TextAttributes { [TextAttribute.Italic] = "True" })
		};
		runs.Optimize(12);
		Assert.Equal(3, runs.Count);
		Assert.Equal(prefix, runs[0].Length);
		Assert.Equal(overlap, runs[1].Length);
		Assert.Equal(suffix, runs[2].Length);
		Assert.Equal(runs[0].GetEnd(), runs[1].Start);
		Assert.Equal(runs[1].GetEnd(), runs[2].Start);
		Assert.True(runs[1].Attributes.GetBold());
		Assert.True(runs[1].Attributes.GetItalic());
		Assert.Equal(a + lengthA > b + lengthB, runs[2].Attributes.GetBold());
		Assert.Equal(b + lengthB > a + lengthA, runs[2].Attributes.GetItalic());
	}
}
