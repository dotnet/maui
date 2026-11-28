using System;
using Foundation;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Fonts)]
public partial class FontManagerTests : TestBase
{
	[Theory]
	[InlineData(".SFUI-Bold", ".AppleSystemUIFont")]
	[InlineData(".SFUI-SemiBold", ".AppleSystemUIFont")]
	[InlineData(".SFUI-Black", ".AppleSystemUIFont")]
	[InlineData(".SFUI-Heavy", ".AppleSystemUIFont")]
	[InlineData(".SFUI-Light", ".AppleSystemUIFont")]
	public async System.Threading.Tasks.Task CanLoadSystemFonts(string fontName, string expectedFamilyName)
	{
		var registrar = new FontRegistrar(fontLoader: null);
		var manager = new FontManager(registrar);

		var font = await InvokeOnMainThreadAsync(() =>
			manager.GetFont(Font.OfSize(fontName, manager.DefaultFontSize)));

		Assert.Equal(expectedFamilyName, font.FamilyName);
	}

	[Fact]
	public async System.Threading.Tasks.Task CanLoadEmbeddedFont()
	{
		var registrar = new FontRegistrar(new EmbeddedFontLoader());
		registrar.Register("dokdo_regular.ttf", "embedded-dokdo", GetType().Assembly);
		var manager = new FontManager(registrar);

		var font = await InvokeOnMainThreadAsync(() =>
			manager.GetFont(Font.OfSize("embedded-dokdo", manager.DefaultFontSize)));

		Assert.Equal("Dokdo", font.FamilyName);

		var measuredSize = await InvokeOnMainThreadAsync(() =>
		{
			using var text = new NSString("Maui");
			return text.GetSizeUsingAttributes(new UIStringAttributes { Font = font });
		});
		Assert.True(measuredSize.Width > 0);
		Assert.True(measuredSize.Height > 0);
	}

#nullable enable
	[Fact]
	public async System.Threading.Tasks.Task CanLoadBundledFontRegisteredByTheApp()
	{
		var bundledFont = await InvokeOnMainThreadAsync(() => UIFont.FromName("Dokdo", 10));
		Assert.NotNull(bundledFont);

		var loader = new TrackingEmbeddedFontLoader();
		var registrar = new FontRegistrar(loader);
		registrar.Register("dokdo_regular.ttf", "bundled-dokdo");
		var manager = new FontManager(registrar);

		var font = await InvokeOnMainThreadAsync(() =>
			manager.GetFont(Font.OfSize("bundled-dokdo", manager.DefaultFontSize)));

		Assert.Equal("Dokdo", font.FamilyName);
		Assert.Equal(0, loader.RegistrationAttempts);
	}

	sealed class TrackingEmbeddedFontLoader : EmbeddedFontLoader
	{
		public int RegistrationAttempts { get; private set; }

		internal override NSError? RegisterFont(NSUrl fontUrl)
		{
			RegistrationAttempts++;
			return null;
		}
	}
#nullable restore

}
