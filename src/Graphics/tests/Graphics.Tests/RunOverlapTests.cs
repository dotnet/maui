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

	[Fact]
	public void EmptyRunDoesNotInterruptOverlappingStyles()
	{
		var runs = new List<IAttributedTextRun>
		{
			new AttributedTextRun(0, 10, new TextAttributes { [TextAttribute.Bold] = "True" }),
			new AttributedTextRun(3, 0, new TextAttributes()),
			new AttributedTextRun(5, 5, new TextAttributes { [TextAttribute.Italic] = "True" })
		};

		runs.Optimize(10);

		Assert.Collection(runs,
			prefix =>
			{
				Assert.Equal(0, prefix.Start);
				Assert.Equal(5, prefix.Length);
				Assert.True(prefix.Attributes.GetBold());
				Assert.False(prefix.Attributes.GetItalic());
			},
			overlap =>
			{
				Assert.Equal(5, overlap.Start);
				Assert.Equal(5, overlap.Length);
				Assert.True(overlap.Attributes.GetBold());
				Assert.True(overlap.Attributes.GetItalic());
			});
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

	[Fact]
	public void OverlappingColorsKeepTheirPrecedenceWhenBoldEnds()
	{
		var runs = new List<IAttributedTextRun>
		{
			new AttributedTextRun(3, 3, new TextAttributes { [TextAttribute.Color] = "#0000FF" }),
			new AttributedTextRun(0, 10, new TextAttributes { [TextAttribute.Color] = "#FF0000" }),
			new AttributedTextRun(2, 2, new TextAttributes { [TextAttribute.Bold] = "True" }),
		};

		runs.Optimize(10);

		Assert.Collection(runs,
			run => AssertRun(run, 0, 2, bold: false, italic: false, color: "#FF0000"),
			run => AssertRun(run, 2, 1, bold: true, italic: false, color: "#FF0000"),
			run => AssertRun(run, 3, 1, bold: true, italic: false, color: "#0000FF"),
			run => AssertRun(run, 4, 2, bold: false, italic: false, color: "#0000FF"),
			run => AssertRun(run, 6, 4, bold: false, italic: false, color: "#FF0000"));
	}

	[Fact]
	public void OverlappingSuffixesPreserveStylesAfterSorting()
	{
		var runs = new List<IAttributedTextRun>
		{
			new AttributedTextRun(0, 5, new TextAttributes { [TextAttribute.Bold] = "True" }),
			new AttributedTextRun(3, 6, new TextAttributes { [TextAttribute.Italic] = "True" }),
			new AttributedTextRun(3, 7, new TextAttributes { [TextAttribute.Color] = "#FF0000" })
		};

		runs.Optimize(10);

		Assert.Collection(runs,
			run => AssertRun(run, 0, 3, bold: true, italic: false, color: null),
			run => AssertRun(run, 3, 2, bold: true, italic: true, color: "#FF0000"),
			run => AssertRun(run, 5, 4, bold: false, italic: true, color: "#FF0000"),
			run => AssertRun(run, 9, 1, bold: false, italic: false, color: "#FF0000"));
	}

	static void AssertRun(IAttributedTextRun run, int start, int length, bool bold, bool italic, string color)
	{
		Assert.Equal(start, run.Start);
		Assert.Equal(length, run.Length);
		Assert.Equal(bold, run.Attributes.GetBold());
		Assert.Equal(italic, run.Attributes.GetItalic());
		Assert.Equal(color, run.Attributes.GetForegroundColor());
	}
}
