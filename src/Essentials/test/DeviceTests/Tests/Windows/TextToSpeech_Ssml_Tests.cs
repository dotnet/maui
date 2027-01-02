using System.Xml.Linq;
using Microsoft.Maui.Media;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	public class TextToSpeech_Ssml_Tests
	{
		[Theory]
		[InlineData("Research & Development")]
		[InlineData("R&D < 5")]
		[InlineData("Read <break/> aloud")]
		public void SpeechTextIsPreservedAsLiteralSsmlText(string text)
		{
			var options = new SpeechOptions { Locale = new Locale("en-US", null, null, null) };

			var ssml = TextToSpeechImplementation.GetSpeakParametersSSMLProsody(text, options);

			XNamespace synthesis = "http://www.w3.org/2001/10/synthesis";
			var speak = XElement.Parse(ssml);
			var prosody = Assert.Single(speak.Elements(synthesis + "prosody"));
			Assert.Equal(text, Assert.IsType<XText>(Assert.Single(prosody.Nodes())).Value);
		}
	}
}
