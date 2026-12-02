using System;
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
	public Task UnregisteredCanvasFontKeepsNativeLookup() =>
		InvokeOnMainThreadAsync(() =>
		{
			var previous = FontExtensions.FontNameResolver;
			var registrar = new FontRegistrar(new EmbeddedFontLoader());
			var assetRegistrar = new FontRegistrar(new EmbeddedFontLoader());
			assetRegistrar.Register("dokdo_regular.ttf", "native-dokdo", GetType().Assembly);
			using var assetManager = new FontManager(assetRegistrar);
			var assetName = assetManager.GetFont(Font.OfSize("native-dokdo", 20)).Name;

			try
			{
				var system = new Microsoft.Maui.Graphics.Font("Helvetica");
				var asset = new Microsoft.Maui.Graphics.Font(assetName);
				FontExtensions.FontNameResolver = null;
				using var expectedSystem = system.ToCTFont(20);
				using var expectedAsset = asset.ToCTFont(20);
				Assert.Equal("Dokdo", expectedAsset.FamilyName);

				var managerRequests = 0;
				GraphicsFontResolver.Install(registrar, () =>
				{
					managerRequests++;
					return null;
				});
				Assert.NotNull(FontExtensions.FontNameResolver);

				using var actualSystem = system.ToCTFont(20);
				using var actualAsset = asset.ToCTFont(20);
				Assert.Equal(expectedSystem.PostScriptName, actualSystem.PostScriptName);
				Assert.Equal(expectedAsset.PostScriptName, actualAsset.PostScriptName);
				Assert.Equal(0, managerRequests);
			}
			finally
			{
				FontExtensions.FontNameResolver = previous;
			}
		});

	[Fact]
	public Task NativeAppleFontNamesSwitchPreservesCollidingFace() =>
		InvokeOnMainThreadAsync(() =>
		{
			const string switchName = "Microsoft.Maui.Graphics.UseNativeAppleFontNames";
			const string nativeFace = "Helvetica-Bold";
			AppContext.TryGetSwitch(switchName, out var previousSwitch);
			var previousResolver = FontExtensions.FontNameResolver;

			try
			{
				var registrar = new FontRegistrar(new EmbeddedFontLoader());
				registrar.Register("dokdo_regular.ttf", nativeFace, GetType().Assembly);
				using var manager = new FontManager(registrar);
				var font = new Microsoft.Maui.Graphics.Font(nativeFace);

				AppContext.SetSwitch(switchName, false);
				GraphicsFontResolver.Install(registrar, manager);
				using var configured = font.ToCTFont(20);
				Assert.Equal("Dokdo", configured.FamilyName);

				AppContext.SetSwitch(switchName, true);
				GraphicsFontResolver.Install(registrar, manager);
				using var native = font.ToCTFont(20);
				Assert.Equal(nativeFace, native.PostScriptName);
				Assert.Equal(configured.PostScriptName, manager.GetFont(Font.OfSize(nativeFace, 20)).Name);
			}
			finally
			{
				FontExtensions.FontNameResolver = previousResolver;
				AppContext.SetSwitch(switchName, previousSwitch);
			}
		});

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
