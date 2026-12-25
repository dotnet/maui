using Microsoft.Maui.Graphics.Text;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class ListMarkerTests
{
	[Theory]
	[InlineData(MarkerType.ClosedCircle)]
	[InlineData(MarkerType.OpenCircle)]
	[InlineData(MarkerType.Hyphen)]
	public void MarkerAndListMembershipSurviveXmlRoundTrip(MarkerType marker)
	{
		var attributes = new TextAttributes();
		attributes.SetUnorderedList(true);
		attributes.SetMarker(marker);
		var text = new AttributedText("Item", new[] { new AttributedTextRun(0, 4, attributes) });
		var restored = new XmlAttributedTextReader().Read(new XmlAttributedTextWriter().Write(text));
		var style = Assert.Single(restored.Runs).Attributes;
		Assert.True(style.GetUnorderedList());
		Assert.Equal(marker, style.GetMarker());
	}

	[Fact]
	public void LegacyMarkerCanStillBeRead()
	{
		var style = new TextAttributes { [TextAttribute.UnorderedList] = "Hyphen" };
		Assert.Equal(MarkerType.Hyphen, style.GetMarker());
		Assert.True(style.GetUnorderedList());
		style.SetMarker(MarkerType.ClosedCircle);
		Assert.True(style.GetUnorderedList());
		Assert.Equal(MarkerType.ClosedCircle, style.GetMarker());
	}
}
