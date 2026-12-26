using System.Collections.Generic;
using Microsoft.Maui.Graphics.Text;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class AttributedRunClippingTests
{
	[Theory]
	[InlineData(5, 1, true)]
	[InlineData(3, 3, false)]
	public void OptimizedOverlappingRunsPreserveBothStylesInBlocks(int boldLength, int italicLength, bool lastIsBold)
	{
		var source = new AttributedText("abcde", new[]
		{
			new AttributedTextRun(0, boldLength, new TextAttributes { [TextAttribute.Bold] = "True" }),
			new AttributedTextRun(2, italicLength, new TextAttributes { [TextAttribute.Italic] = "True" })
		});

		Assert.Collection(source.Optimize().CreateBlocks(),
			block =>
			{
				Assert.Equal("ab", block.Text);
				Assert.True(block.Attributes.GetBoolAttribute(TextAttribute.Bold));
				Assert.False(block.Attributes.GetBoolAttribute(TextAttribute.Italic));
			},
			block =>
			{
				Assert.Equal("c", block.Text);
				Assert.True(block.Attributes.GetBoolAttribute(TextAttribute.Bold));
				Assert.True(block.Attributes.GetBoolAttribute(TextAttribute.Italic));
			},
			block =>
			{
				Assert.Equal("de", block.Text);
				Assert.Equal(lastIsBold, block.Attributes.GetBoolAttribute(TextAttribute.Bold));
				Assert.Equal(!lastIsBold, block.Attributes.GetBoolAttribute(TextAttribute.Italic));
			});
	}

	[Theory]
	[InlineData(5, 10, 10, 5, 0, 5)]
	[InlineData(5, 5, 7, 5, 0, 3)]
	[InlineData(5, 10, 7, 3, 0, 3)]
	[InlineData(7, 3, 5, 10, 2, 3)]
	[InlineData(5, 5, 5, 5, 0, 5)]
	public void ParagraphRunIsClippedToBothSourceAndParagraph(int runStart, int runLength, int paragraphStart, int paragraphLength, int expectedStart, int expectedLength)
	{
		var source = new AttributedText("abcdefghijklmnopqrst", new[] { new AttributedTextRun(runStart, runLength, new TextAttributes { [TextAttribute.Bold] = "True" }) });
		var runs = new List<IAttributedTextRun>();
		source.CreateParagraphRun(paragraphStart, paragraphLength, runs);
		var run = Assert.Single(runs);
		Assert.Equal(expectedStart, run.Start);
		Assert.Equal(expectedLength, run.Length);
		Assert.True(run.GetEnd() <= paragraphLength);
	}

	[Fact]
	public void ASpanningRunRemainsAvailableForFollowingParagraphs()
	{
		var source = new AttributedText("abcdefghijklmnopqrst", new[] { new AttributedTextRun(2, 16, new TextAttributes { [TextAttribute.Bold] = "True" }) });
		var first = new List<IAttributedTextRun>();
		var next = source.CreateParagraphRun(5, 5, first);
		Assert.Equal(0, next);
		Assert.Equal(5, Assert.Single(first).Length);
		var second = new List<IAttributedTextRun>();
		source.CreateParagraphRun(10, 5, second, next);
		Assert.Equal(5, Assert.Single(second).Length);
	}

	[Fact]
	public void RunStartingAtTheBoundaryBelongsToTheFollowingParagraph()
	{
		var source = new AttributedText("abcdefghij", new[] { new AttributedTextRun(5, 5, new TextAttributes { [TextAttribute.Bold] = "True" }) });
		var first = new List<IAttributedTextRun>();
		var next = source.CreateParagraphRun(0, 5, first);
		Assert.Empty(first);
		Assert.Equal(0, next);
		var second = new List<IAttributedTextRun>();
		source.CreateParagraphRun(5, 5, second, next);
		Assert.Equal(5, Assert.Single(second).Length);
	}

	[Fact]
	public void SpanningRunDoesNotHideOverlappingStyles()
	{
		var source = new AttributedText("abcdefghijklmnopqrst", new[]
		{
			new AttributedTextRun(2, 16, new TextAttributes { [TextAttribute.Bold] = "True" }),
			new AttributedTextRun(8, 4, new TextAttributes { [TextAttribute.Italic] = "True" })
		});
		var first = new List<IAttributedTextRun>();
		var next = source.CreateParagraphRun(5, 5, first);
		Assert.Equal(0, next);
		Assert.Equal(2, first.Count);
		Assert.Equal(3, first[1].Start);
		Assert.Equal(2, first[1].Length);
		var second = new List<IAttributedTextRun>();
		source.CreateParagraphRun(10, 5, second, next);
		Assert.Equal(2, second.Count);
		Assert.Equal(0, second[1].Start);
		Assert.Equal(2, second[1].Length);
	}
}
