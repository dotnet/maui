using System;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Hosting;
using Xunit;
using FontExtensions = Microsoft.Maui.Graphics.Platform.FontExtensions;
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

	[Fact]
	public void NativeFontRegistrationReusesSourceUntilReregistered()
	{
		const string alias = "registrar-cache-dokdo";
		var registrar = new FontRegistrar(new EmbeddedFontLoader());
		Assert.Null(registrar.GetFont(alias));

		registrar.Register("dokdo_regular.ttf", alias);
		var source = registrar.GetFont(alias);
		Assert.NotNull(source);
		// Native lookup constructs a new URI string after probing the filesystem.
		Assert.Same(source, registrar.GetFont(alias));

		registrar.Register("LobsterTwo-Regular.ttf", alias);
		var updatedSource = registrar.GetFont(alias);
		Assert.NotNull(updatedSource);
		Assert.EndsWith("/LobsterTwo-Regular.ttf", updatedSource, StringComparison.Ordinal);
		Assert.Same(updatedSource, registrar.GetFont(alias));
	}

	[Fact]
	public Task CanvasResolverNormalizesEachRegisteredFontSourceOnlyOnce() =>
		InvokeOnMainThreadAsync(() =>
		{
			const string name = "cached-dokdo";
			var registrar = new FontRegistrar(new EmbeddedFontLoader());
			registrar.Register("dokdo_regular.ttf", name);
			var manager = new FontManager(registrar);
			var source = manager.GetFontFamily(Font.OfSize(name, 0, enableScaling: false)).Source;
			var expected = FontImageSourceService.GetWin2DFontSource(source);
			var normalizations = 0;
			var resolver = GraphicsFontResolver.CreateFontFamilyResolver(registrar, new(() => manager), rawSource =>
			{
				normalizations++;
				return FontImageSourceService.GetWin2DFontSource(rawSource);
			});

			Assert.Equal(expected, resolver(name));
			Assert.Equal(expected, resolver(name));
			Assert.Null(resolver("unregistered"));
			Assert.Equal(1, normalizations);
		});

	[Fact]
	public Task NativeWindowsFontNamesSwitchPreservesCollidingFamily() =>
		InvokeOnMainThreadAsync(() =>
		{
			const string switchName = GraphicsFontResolver.UseNativeWindowsFontNamesSwitch;
			const string nativeFamily = "Arial";
			AppContext.TryGetSwitch(switchName, out var previousSwitch);
			var previousResolver = FontExtensions.FontFamilyResolver;

			try
			{
				using var canvas = new PlatformCanvas();
				using var win2DCanvas = new W2DCanvas();
				FontExtensions.FontFamilyResolver = null;
				var native = MeasureText(canvas, nativeFamily);
				var dokdo = MeasureText(canvas, NativeDokdoFontFamily);
				var nativeWin2D = MeasureText(win2DCanvas, nativeFamily);
				var dokdoWin2D = MeasureText(win2DCanvas, NativeDokdoFontFamily);
				Assert.NotEqual(native, dokdo);
				Assert.NotEqual(nativeWin2D, dokdoWin2D);

				var registrar = new FontRegistrar(new EmbeddedFontLoader());
				registrar.Register("dokdo_regular.ttf", nativeFamily);
				var manager = new FontManager(registrar);

				AppContext.SetSwitch(switchName, false);
				GraphicsFontResolver.Install(registrar, manager);
				Assert.Equal(dokdo, MeasureText(canvas, nativeFamily));
				Assert.Equal(dokdoWin2D, MeasureText(win2DCanvas, nativeFamily));

				AppContext.SetSwitch(switchName, true);
				GraphicsFontResolver.Install(registrar, manager);
				Assert.Equal(native, MeasureText(canvas, nativeFamily));
				Assert.Equal(nativeWin2D, MeasureText(win2DCanvas, nativeFamily));
			}
			finally
			{
				FontExtensions.FontFamilyResolver = previousResolver;
				AppContext.SetSwitch(switchName, previousSwitch);
			}
		});

	[Theory]
	[InlineData("Arial")]
	[InlineData(DokdoFontFamily)]
	public Task UnregisteredCanvasFontKeepsNativeLookup(string name) =>
		InvokeOnMainThreadAsync(() =>
		{
			var previousResolver = FontExtensions.FontFamilyResolver;

			try
			{
				using var canvas = new W2DCanvas();
				FontExtensions.FontFamilyResolver = null;
				if (name == DokdoFontFamily)
					name = NativeDokdoFontFamily;
				var expected = MeasureText(canvas, name);
				var managerRequests = 0;
				GraphicsFontResolver.Install(new FontRegistrar(new EmbeddedFontLoader()), () =>
				{
					managerRequests++;
					return null;
				});
				Assert.NotNull(FontExtensions.FontFamilyResolver);

				Assert.Equal(expected, MeasureText(canvas, name));
				Assert.Equal(0, managerRequests);
			}
			finally
			{
				FontExtensions.FontFamilyResolver = previousResolver;
			}
		});
}
