using System;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Hosting;
using Xunit;
using FontExtensions = Microsoft.Maui.Graphics.Platform.FontExtensions;

namespace Microsoft.Maui.DeviceTests;

public partial class GraphicsTests
{
	[Fact]
	public Task CanvasFontResolverRestoresHostAliasAfterTemporaryAppDisposal() =>
		InvokeOnMainThreadAsync(() =>
		{
			const string alias = "font-lifetime-dokdo";
			var previousResolver = FontExtensions.FontFamilyResolver;
			try
			{
				var builder = MauiApp.CreateBuilder(useDefaults: false)
					.ConfigureFonts(fonts => fonts.AddFont("dokdo_regular.ttf", alias));
				using var host = builder.Build();
				var hostResolver = FontExtensions.FontFamilyResolver;
				var expected = FontExtensions.ResolveFontFamily(alias);
				Assert.NotEqual(alias, expected);

				using (var temporary = MauiApp.CreateBuilder(useDefaults: false)
					.ConfigureFonts(fonts => fonts.AddFont("dokdo_regular.ttf", alias))
					.Build())
				{
					Assert.NotSame(hostResolver, FontExtensions.FontFamilyResolver);
					// Leave the temporary resolver's font manager uninitialized.
				}

				Assert.Equal(expected, FontExtensions.ResolveFontFamily(alias));
				Assert.Same(hostResolver, FontExtensions.FontFamilyResolver);
			}
			finally
			{
				FontExtensions.FontFamilyResolver = previousResolver;
			}
		});

	[Fact]
	public void DisposingOlderOptOutAppDoesNotRestoreHostEarly()
	{
		const string switchName = GraphicsFontResolver.UseNativeWindowsFontNamesSwitch;
		AppContext.TryGetSwitch(switchName, out var previousSwitch);
		var previousResolver = FontExtensions.FontFamilyResolver;
		try
		{
			AppContext.SetSwitch(switchName, false);
			using var host = MauiApp.CreateBuilder(useDefaults: false).ConfigureFonts().Build();
			var hostResolver = FontExtensions.FontFamilyResolver;
			Assert.NotNull(hostResolver);

			AppContext.SetSwitch(switchName, true);
			using var older = MauiApp.CreateBuilder(useDefaults: false).ConfigureFonts().Build();
			using (var newer = MauiApp.CreateBuilder(useDefaults: false).ConfigureFonts().Build())
			{
				older.Dispose();
				Assert.Null(FontExtensions.FontFamilyResolver);
			}

			Assert.Same(hostResolver, FontExtensions.FontFamilyResolver);
		}
		finally
		{
			FontExtensions.FontFamilyResolver = previousResolver;
			AppContext.SetSwitch(switchName, previousSwitch);
		}
	}
}
