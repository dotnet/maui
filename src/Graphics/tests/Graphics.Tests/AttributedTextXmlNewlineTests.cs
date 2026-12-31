using Microsoft.Maui.Graphics.Text;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class AttributedTextXmlNewlineTests
{
	[Theory]
	[InlineData("One\r\nTwo", 5)]
	[InlineData("One\rTwo", 4)]
	[InlineData("One\nTwo", 4)]
	[InlineData("One]]>Two", 6)]
	public void XmlRoundTripPreservesTextAndStyleOffsets(string content, int start)
	{
		var text = new AttributedText(content, new[] { new AttributedTextRun(start, 3, new TextAttributes { [TextAttribute.Bold] = "True" }) });
		var xml = new XmlAttributedTextWriter().Write(text);
		var decoded = new XmlAttributedTextReader().Read(xml);
		Assert.Equal(content, decoded.Text);
		var run = Assert.Single(decoded.Runs);
		Assert.Equal(start, run.Start);
		Assert.Equal(3, run.Length);
		Assert.Equal("Two", decoded.Text.Substring(run.Start, run.Length));
	}
}
