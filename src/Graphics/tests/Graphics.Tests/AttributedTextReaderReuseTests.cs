using Microsoft.Maui.Graphics.Text;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class AttributedTextReaderReuseTests
{
	[Theory]
	[InlineData("<AttributedText><Content><![CDATA[Second]]></Content></AttributedText>")]
	[InlineData("<AttributedText><Content><![CDATA[Second]]></Content><Run Start=\"0\" Length=\"6\" Bold=\"True\" /></AttributedText>")]
	public void ReusingReaderDoesNotMutateEarlierResults(string secondXml)
	{
		var reader = new XmlAttributedTextReader();
		var first = reader.Read("<AttributedText><Content><![CDATA[First]]></Content><Run Start=\"0\" Length=\"5\" Italic=\"True\" /></AttributedText>");
		reader.Read(secondXml);
		Assert.Equal("First", first.Text);
		var run = Assert.Single(first.Runs);
		Assert.Equal(5, run.Length);
		Assert.Equal("True", run.Attributes[TextAttribute.Italic]);
	}
}
