using System.Xml.Linq;
using Microsoft.Maui.Graphics.Text;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class AttributedTextXmlEscapingTests
{
	[Theory]
	[InlineData("A&B")]
	[InlineData("A\"B")]
	[InlineData("A<B")]
	[InlineData("A&amp;B")]
	[InlineData("A\tB")]
	[InlineData("A\rB")]
	[InlineData("A\nB")]
	[InlineData("A'B > C")]
	[InlineData("Ordinary Font")]
	public void AttributeValuesRoundTripWithoutCorruptingXml(string value)
	{
		const string content = "Hello <world> & ]] >";
		var attributes = new TextAttributes { [TextAttribute.FontName] = value };
		var text = new AttributedText(content, new[] { new AttributedTextRun(0, content.Length, attributes) });
		var xml = new XmlAttributedTextWriter().Write(text);

		var document = XDocument.Parse(xml);
		Assert.Equal(value, document.Root.Element("Run").Attribute("FontName").Value);
		var decoded = new XmlAttributedTextReader().Read(xml);
		Assert.Equal(content, decoded.Text);
		var run = Assert.Single(decoded.Runs);
		Assert.Equal(0, run.Start);
		Assert.Equal(content.Length, run.Length);
		Assert.Equal(value, run.Attributes[TextAttribute.FontName]);
	}
}
