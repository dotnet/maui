using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Hosting;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Fonts)]
public class TextPathServiceTests : TestBase
{
	[Fact]
	public void ConfigureFontsRegistersFontManagerTextPathService()
	{
		var mauiApp = MauiApp.CreateBuilder(useDefaults: false)
			.ConfigureFonts()
			.Build();

		Assert.IsType<FontManagerTextPathService>(mauiApp.Services.GetRequiredService<ITextPathService>());
	}

	[Fact]
	public async Task ResolvesRegisteredFontAlias()
	{
		var registrar = new FontRegistrar(new EmbeddedFontLoader());
		registrar.Register("dokdo_regular.ttf", "TextPathDokdo");
		var service = new FontManagerTextPathService(new FontManager(registrar));

		var (aliased, platformDefault) = await InvokeOnMainThreadAsync(() =>
		(
			service.GetTextPath("Maui", new Graphics.Font("TextPathDokdo"), 40).GetBoundsByFlattening(),
			new PlatformTextPathService().GetTextPath("Maui", null, 40).GetBoundsByFlattening()
		));

		Assert.True(aliased.Width > 0 && aliased.Height > 0, $"Aliased bounds {aliased}.");
		Assert.True(Math.Abs(aliased.Width - platformDefault.Width) > 1, $"Aliased {aliased}, default {platformDefault}.");
	}

	[Fact]
	public void ValidatesArgumentsBeforeResolvingFonts()
	{
		var service = new FontManagerTextPathService(new FontManager(new FontRegistrar(new EmbeddedFontLoader())));

		Assert.Throws<ArgumentOutOfRangeException>(() => service.GetTextPath("Maui", null, 0));
		Assert.Equal(0, service.GetTextPath("  ", null, 24).Count);
	}
}
