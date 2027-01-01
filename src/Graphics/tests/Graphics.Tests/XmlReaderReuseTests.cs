using Xunit;
using Microsoft.Maui.Graphics.Text;

namespace Microsoft.Maui.Graphics.Tests
{
	public class XmlReaderReuseTests
	{
		[Fact]
		public void EmptyContentDoesNotCaptureFollowingText()
		{
			var reader = new XmlAttributedTextReader();
			Assert.Empty(reader.Read("<Text><Content/>outside</Text>").Text);
			Assert.Empty(reader.Read("<Text>outside</Text>").Text);
		}

		[Fact]
		public void IncompleteDocumentDoesNotAffectNextRead()
		{
			var reader = new XmlAttributedTextReader();
			reader.Read("<Text><Content>unfinished");
			Assert.Empty(reader.Read("<Text>outside</Text>").Text);
		}
	}
}
