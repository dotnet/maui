using System;
using System.Threading.Tasks;
using Android.Graphics.Drawables;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class FontImageSourceServiceTests
	{
		[Theory]
		[InlineData(typeof(FileImageSourceStub))]
		[InlineData(typeof(StreamImageSourceStub))]
		[InlineData(typeof(UriImageSourceStub))]
		public async Task ThrowsForIncorrectTypes(Type type)
		{
			var service = new FontImageSourceService(null);

			var imageSource = (ImageSourceStub)Activator.CreateInstance(type);

			await Assert.ThrowsAsync<InvalidCastException>(() => service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext));
		}

		[Theory]
		[InlineData("#FF0000")]
		[InlineData("#00FF00")]
		[InlineData("#000000")]
		public async Task GetDrawableAsync(string colorHex)
		{
			var expectedColor = Color.FromArgb(colorHex);

			var mauiApp = MauiApp.CreateBuilder()
				.ConfigureFonts()
				.ConfigureImageSources()
				.Build();

			var images = mauiApp.Services.GetRequiredService<IImageSourceServiceProvider>();
			var service = images.GetRequiredImageSourceService<FontImageSourceStub>();

			var imageSource = new FontImageSourceStub
			{
				Glyph = "X",
				Font = Font.Default,
				Color = expectedColor,
			};

			using var result = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);

			var bitmapDrawable = Assert.IsType<BitmapDrawable>(result.Value.UnwrapDrawable());

			var bitmap = bitmapDrawable.Bitmap;

			await bitmap.AssertContainsColor(expectedColor.ToPlatform()).ConfigureAwait(false);
		}

		[Theory]
		[InlineData("25d0", "\u25d0")]
		[InlineData("25d025d1", "\u25d0\u25d1")]
		[InlineData(null, null)]
		public void GetGlyphHexSerializesCorrectly(string expected, string input)
		{
			Assert.Equal(expected, PlatformInterop.GetGlyphHex(input));
		}

		[Fact]
		public async Task GetDrawableAsyncWithCustomFont()
		{
			var mauiApp = MauiApp.CreateBuilder()
				.ConfigureFonts(fonts =>
				{
					fonts.AddFont("dokdo_regular.ttf", "Dokdo");
				})
				.ConfigureImageSources()
				.Build();

			var images = mauiApp.Services.GetRequiredService<IImageSourceServiceProvider>();
			var service = images.GetRequiredImageSourceService<FontImageSourceStub>();

			var imageSource = new FontImageSourceStub
			{
				Glyph = "X",
				Font = Font.OfSize("Dokdo", 24),
				Color = Colors.Red,
			};

			using var result = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);

			var bitmapDrawable = Assert.IsType<BitmapDrawable>(result.Value.UnwrapDrawable());

			var bitmap = bitmapDrawable.Bitmap;

			await bitmap.AssertContainsColor(Colors.Red.ToPlatform()).ConfigureAwait(false);
		}

		[Fact]
		public async Task GetDrawableAsyncIncludesGlyphBoundsAboveFontAscender()
		{
			const double fontSize = 100;
			const string fontFamily = "Issue25673OverhangTest";

			using var mauiApp = MauiApp.CreateBuilder()
				.ConfigureFonts(fonts =>
				{
					fonts.AddFont("issue25673-overhang-test.ttf", fontFamily);
				})
				.ConfigureImageSources()
				.Build();

			var images = mauiApp.Services.GetRequiredService<IImageSourceServiceProvider>();
			var service = images.GetRequiredImageSourceService<FontImageSourceStub>();

			var imageSource = new FontImageSourceStub
			{
				Glyph = "\uE000",
				Font = Font.OfSize(fontFamily, fontSize, enableScaling: false),
				Color = Colors.Magenta,
			};

			using var result = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);

			var bitmapDrawable = Assert.IsType<BitmapDrawable>(result.Value.UnwrapDrawable());
			var bitmap = bitmapDrawable.Bitmap;

			await bitmap.AssertContainsColor(Colors.Magenta.ToPlatform()).ConfigureAwait(false);

			// This original test-only glyph has yMax=1100 while the font's OS/2 ascender
			// and Windows ascent are 800. Calculate the exact metrics-only height that
			// the old decoder would allocate, then require room for the overhanging glyph.
			var density = MauiProgram.DefaultContext.Resources.DisplayMetrics.Density;
			using var paint = new global::Android.Graphics.Paint
			{
				TextSize = (float)(fontSize * density),
			};
			paint.SetTypeface(mauiApp.Services.GetRequiredService<IFontManager>().GetTypeface(imageSource.Font));
			var baseline = (int)(-paint.Ascent() + .5f);
			var legacyHeight = (int)(baseline + paint.Descent() + .5f);
			var minimumHeight = (int)Math.Ceiling(fontSize * density * 1.25);

			Assert.True(
				legacyHeight < minimumHeight,
				$"The fixture must extend beyond the old decoder's metrics-only bitmap: legacy height={legacyHeight}px, required height={minimumHeight}px.");
			Assert.True(
				bitmap.Height >= minimumHeight,
				$"Expected the rendered bitmap to include the glyph's overhang. Original decoder height={legacyHeight}px, required height={minimumHeight}px, actual bounds={bitmap.Width}x{bitmap.Height}px at density {density}.");

			// The cap widens above the ascender; the stem cannot color this pixel
			// if the bitmap grows but the drawing baseline is not shifted.
			var capX = (int)(fontSize * density * .1);
			var capY = (int)(fontSize * density * .25);
			Assert.Equal(Colors.Magenta.ToPlatform(), bitmap.GetPixel(capX, capY));
		}

		[Theory]
		[InlineData("\uE001")]
		[InlineData("\uE002")]
		public async Task GetDrawableAsyncPreservesAdvanceWidthForHorizontalOverhang(string glyph)
		{
			const double fontSize = 100;
			const string fontFamily = "Issue25673OverhangTest";

			using var mauiApp = MauiApp.CreateBuilder()
				.ConfigureFonts(fonts => fonts.AddFont("issue25673-overhang-test.ttf", fontFamily))
				.ConfigureImageSources()
				.Build();

			var service = mauiApp.Services.GetRequiredService<IImageSourceServiceProvider>()
				.GetRequiredImageSourceService<FontImageSourceStub>();
			var imageSource = new FontImageSourceStub
			{
				Glyph = glyph,
				Font = Font.OfSize(fontFamily, fontSize, enableScaling: false),
				Color = Colors.Magenta,
			};

			using var result = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);
			var bitmap = Assert.IsType<BitmapDrawable>(result.Value.UnwrapDrawable()).Bitmap;

			// These glyphs have only horizontal overhang and a one-em advance.
			var textSize = fontSize * MauiProgram.DefaultContext.Resources.DisplayMetrics.Density;
			Assert.Equal((int)(textSize + .5), bitmap.Width);
			Assert.Equal((int)(textSize + .5), bitmap.Height);
			var sampleX = glyph == "\uE001" ? .1 : .9;
			Assert.Equal(Colors.Magenta.ToPlatform(), bitmap.GetPixel((int)(textSize * sampleX), (int)(textSize * .5)));
		}
	}
}