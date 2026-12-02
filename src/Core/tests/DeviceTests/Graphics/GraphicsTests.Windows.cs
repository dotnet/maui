using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Hosting;
using Xunit;
using GraphicsFont = Microsoft.Maui.Graphics.Font;
using W2DCanvas = Microsoft.Maui.Graphics.Win2D.W2DCanvas;

namespace Microsoft.Maui.DeviceTests;

public partial class GraphicsTests
{
	const string DokdoFontFamily = "ms-appx:///dokdo_regular.ttf#Dokdo";
	static string NativeDokdoFontFamily => FontImageSourceService.GetWin2DFontSource(DokdoFontFamily);

	[Fact]
	public Task ConfigureFontsMakesRegisteredFontsAvailableToW2DCanvas() =>
		InvokeOnMainThreadAsync(() =>
		{
			var previousResolver = FontExtensions.FontFamilyResolver;

			try
			{
				const string alias = "configured-dokdo";
				using var canvas = new W2DCanvas();
				FontExtensions.FontFamilyResolver = null;
				var unregistered = MeasureText(canvas, alias);
				var expected = MeasureText(canvas, NativeDokdoFontFamily);
				Assert.NotEqual(unregistered, expected);

				var builder = MauiApp.CreateBuilder(useDefaults: false);
				builder.ConfigureFonts(fonts => fonts.AddFont("dokdo_regular.ttf", alias));
				using var app = builder.Build();

				Assert.Equal(expected, MeasureText(canvas, alias));
			}
			finally
			{
				FontExtensions.FontFamilyResolver = previousResolver;
			}
		});

	static SizeF MeasureText(ICanvas canvas, string name) =>
		canvas.GetStringSize("Maui WWW iii", new GraphicsFont(name), 40);
}
