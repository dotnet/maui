using System.Threading.Tasks;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Hosting;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class GraphicsTests
{
	[Fact]
	public async Task CanvasFontResolvesRegisteredEmbeddedFont()
	{
		// https://github.com/dotnet/maui/issues/9252
		var registrar = new FontRegistrar(new EmbeddedFontLoader());
		registrar.Register("dokdo_regular.ttf", "graphics-dokdo", GetType().Assembly);
		var manager = new FontManager(registrar);
		var previous = FontExtensions.FontNameResolver;

		try
		{
			GraphicsFontResolver.Install(registrar, manager);

			var familyName = await InvokeOnMainThreadAsync(() =>
			{
				using var font = new Microsoft.Maui.Graphics.Font("graphics-dokdo").ToCTFont(20);
				return font.FamilyName;
			});

			Assert.Equal("Dokdo", familyName);
		}
		finally
		{
			FontExtensions.FontNameResolver = previous;
		}
	}

	[Fact]
	public async Task ConfigureFontsMakesRegisteredFontsAvailableToCanvas()
	{
		var previous = FontExtensions.FontNameResolver;

		try
		{
			var builder = MauiApp.CreateBuilder(useDefaults: false);
			builder.ConfigureFonts(fonts => fonts.AddEmbeddedResourceFont(GetType().Assembly, "dokdo_regular.ttf", "configured-dokdo"));
			using var app = builder.Build();

			var familyName = await InvokeOnMainThreadAsync(() =>
			{
				using var font = new Microsoft.Maui.Graphics.Font("configured-dokdo").ToCTFont(20);
				return font.FamilyName;
			});

			Assert.Equal("Dokdo", familyName);
		}
		finally
		{
			FontExtensions.FontNameResolver = previous;
		}
	}
}
