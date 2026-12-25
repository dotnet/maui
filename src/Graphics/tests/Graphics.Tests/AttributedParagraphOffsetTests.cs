using Microsoft.Maui.Graphics.Text;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class AttributedParagraphOffsetTests
{
	[Theory]
	[InlineData("\r\n")]
	[InlineData("\n")]
	[InlineData("\r")]
	public void ParagraphStylesUseOriginalNewlineLength(string newline)
	{
		var text = "One" + newline + "Two" + newline + "Three";
		var run = new AttributedTextRun(3 + newline.Length, 3, new TextAttributes { [TextAttribute.Bold] = "True" });
		var paragraphs = new AttributedText(text, new[] { run }).CreateParagraphs();
		Assert.Equal(3, paragraphs.Count);
		var actual = Assert.Single(paragraphs[1].Runs);
		Assert.Equal(0, actual.Start);
		Assert.Equal(3, actual.Length);
		Assert.Empty(paragraphs[0].Runs);
		Assert.Empty(paragraphs[2].Runs);
	}

	[Fact]
	public void StyleSpanningCrLfCreatesBlocksInBothParagraphs()
	{
		const string text = "One\r\nTwo";
		var attributes = new TextAttributes { [TextAttribute.Bold] = "True" };
		var run = new AttributedTextRun(0, text.Length, attributes);
		var paragraphs = new AttributedText(text, new[] { run }).CreateParagraphs();

		Assert.Collection(paragraphs,
			first =>
			{
				var block = Assert.Single(first.CreateBlocks());
				Assert.Equal("One", block.Text);
				Assert.Same(attributes, block.Attributes);
			},
			second =>
			{
				var block = Assert.Single(second.CreateBlocks());
				Assert.Equal("Two", block.Text);
				Assert.Same(attributes, block.Attributes);
			});
	}

	[Fact]
	public void StyleStartingAtParagraphEndCarriesToNextParagraph()
	{
		const string text = "Zero\r\nOne\r\nTwo";
		var attributes = new TextAttributes { [TextAttribute.Bold] = "True" };
		var run = new AttributedTextRun(9, 5, attributes);
		var paragraphs = new AttributedText(text, new[] { run }).CreateParagraphs();

		Assert.Equal(3, paragraphs.Count);
		Assert.Empty(paragraphs[0].Runs);
		Assert.Empty(paragraphs[1].Runs);
		var block = Assert.Single(paragraphs[2].CreateBlocks());
		Assert.Equal("Two", block.Text);
		Assert.Same(attributes, block.Attributes);
	}

	[Fact]
	public void StyleStartingInsideParagraphCarriesAcrossEmptyParagraph()
	{
		const string text = "A\r\nB\r\nCD\n\nEF";
		var attributes = new TextAttributes { [TextAttribute.Bold] = "True" };
		var run = new AttributedTextRun(7, 4, attributes);
		var paragraphs = new AttributedText(text, new[] { run }).CreateParagraphs();

		Assert.Equal(5, paragraphs.Count);
		Assert.Collection(paragraphs[2].CreateBlocks(),
			block =>
			{
				Assert.Equal("C", block.Text);
				Assert.Null(block.Attributes);
			},
			block =>
			{
				Assert.Equal("D", block.Text);
				Assert.Same(attributes, block.Attributes);
			});
		Assert.Empty(paragraphs[3].Runs);
		Assert.Collection(paragraphs[4].CreateBlocks(),
			block =>
			{
				Assert.Equal("E", block.Text);
				Assert.Same(attributes, block.Attributes);
			},
			block =>
			{
				Assert.Equal("F", block.Text);
				Assert.Null(block.Attributes);
			});
	}

	[Fact]
	public void MixedNewlinesAndEmptyParagraphsKeepOffsets()
	{
		const string text = "One\r\n\rTwo\nThree";
		var run = new AttributedTextRun(10, 5, new TextAttributes { [TextAttribute.Italic] = "True" });
		var paragraphs = new AttributedText(text, new[] { run }).CreateParagraphs();
		Assert.Equal(4, paragraphs.Count);
		Assert.Equal("", paragraphs[1].Text);
		Assert.Equal("Three", paragraphs[3].Text);
		var actual = Assert.Single(paragraphs[3].Runs);
		Assert.Equal(0, actual.Start);
		Assert.Equal(5, actual.Length);
	}

	[Theory]
	[InlineData(4, true)]
	[InlineData(2, false)]
	public void OverlappingStylesArePreservedWhenEarlierRunReachesParagraphEnd(int boldLength, bool continues)
	{
		var bold = new TextAttributes { [TextAttribute.Bold] = "True" };
		var underline = new TextAttributes { [TextAttribute.Underline] = "True" };
		var runs = new[] { new AttributedTextRun(1, boldLength, bold), new AttributedTextRun(2, 1, underline) };
		var paragraphs = new AttributedText("abc\ndef", runs).CreateParagraphs();

		Assert.Equal(2, paragraphs.Count);
		Assert.Collection(paragraphs[0].Runs,
			run =>
			{
				Assert.Equal(1, run.Start);
				Assert.Equal(2, run.Length);
				Assert.Same(bold, run.Attributes);
			},
			run =>
			{
				Assert.Equal(2, run.Start);
				Assert.Equal(1, run.Length);
				Assert.Same(underline, run.Attributes);
			});
		Assert.Collection(paragraphs[0].CreateBlocks(),
			block =>
			{
				Assert.Equal("a", block.Text);
				Assert.Null(block.Attributes);
			},
			block =>
			{
				Assert.Equal("b", block.Text);
				Assert.Same(bold, block.Attributes);
			},
			block =>
			{
				Assert.Equal("c", block.Text);
				Assert.True(block.Attributes.GetBold());
				Assert.True(block.Attributes.GetUnderline());
			});
		if (continues)
		{
			var run = Assert.Single(paragraphs[1].Runs);
			Assert.Equal(0, run.Start);
			Assert.Equal(1, run.Length);
			Assert.Same(bold, run.Attributes);
		}
		else
		{
			Assert.Empty(paragraphs[1].Runs);
		}
	}

	[Fact]
	public void CrossingStylesEndIndependentlyInParagraphBlocks()
	{
		var bold = new TextAttributes { [TextAttribute.Bold] = "True" };
		var underline = new TextAttributes { [TextAttribute.Underline] = "True" };
		var runs = new[] { new AttributedTextRun(0, 3, bold), new AttributedTextRun(1, 3, underline) };
		var paragraph = new AttributedText("abcde\nf", runs).CreateParagraphs()[0];

		Assert.Collection(paragraph.CreateBlocks(),
			block =>
			{
				Assert.Equal("a", block.Text);
				Assert.Same(bold, block.Attributes);
			},
			block =>
			{
				Assert.Equal("bc", block.Text);
				Assert.True(block.Attributes.GetBold());
				Assert.True(block.Attributes.GetUnderline());
			},
			block =>
			{
				Assert.Equal("d", block.Text);
				Assert.Same(underline, block.Attributes);
			},
			block =>
			{
				Assert.Equal("e", block.Text);
				Assert.Null(block.Attributes);
			});
	}
}
