#if IOS || MACCATALYST
using CoreText;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Graphics.Text;
using Xunit;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class AttributedTextTests
{
	[Fact]
	public void UnderlineRunPreservesOverlappingBoldFont()
	{
		var text = new MutableAttributedText("abcde");
		text.AddRun(new AttributedTextRun(0, 5, new TextAttributes { [TextAttribute.Bold] = "True" }));
		text.AddRun(new AttributedTextRun(2, 1, new TextAttributes { [TextAttribute.Underline] = "True" }));

		using var nativeText = text.AsNSAttributedString(coreTextCompatible: true);
		using var defaultFont = FontExtensions.GetDefaultCTFont(12);
		using var boldFont = defaultFont.WithSymbolicTraits(12, CTFontSymbolicTraits.Bold, CTFontSymbolicTraits.Bold);
		Assert.NotNull(boldFont);
		using var boldFontName = boldFont.GetAttribute(CTFontDescriptorAttributeKey.Name);
		Assert.NotNull(boldFontName);

		for (var i = 0; i < text.Text.Length; i++)
		{
			using var dictionary = nativeText.GetAttributes(i, out _);
			var attributes = new CTStringAttributes(dictionary);
			using var font = attributes.Font;
			Assert.NotNull(font);
			using var fontName = font.GetAttribute(CTFontDescriptorAttributeKey.Name);
			Assert.Equal(boldFontName.ToString(), fontName?.ToString());
			Assert.Equal(i == 2, attributes.UnderlineStyle == CTUnderlineStyle.Single);
		}
	}
}
#endif
