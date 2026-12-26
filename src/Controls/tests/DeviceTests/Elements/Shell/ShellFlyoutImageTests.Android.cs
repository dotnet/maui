using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	[Trait(RendererHandlerVariant.TraitName, RendererHandlerVariant.AndroidShellRenderer)]
	public class ShellFlyoutImageTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(false, false, true)]
		public async Task LateFlyoutImageCannotReplaceCurrentBackground(bool clear, bool staleNull, bool reloadSameSource)
		{
			var service = new FlyoutImageService();
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(SetupShellHandlers);
				builder.ConfigureImageSources(services => services.AddService<IFontImageSource>(_ => service));
			});
			var page = new ContentPage();
			var shell = await InvokeOnMainThreadAsync(() => new Shell
			{
				Items = { new FlyoutItem { Items = { new ShellContent { Content = page } } } }
			});
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(page);
				var flyout = ((IShellContext)shell.Handler).CurrentDrawerLayout.GetChildrenOfType<ShellFlyoutLayout>().Single();
				shell.FlyoutBackgroundImage = new FontImageSource { Glyph = "A" };
				var old = service.Loads.Last();
				if (reloadSameSource)
					shell.FlyoutBackgroundColor = Colors.Green;
				else
					shell.FlyoutBackgroundImage = clear ? null : new FontImageSource { Glyph = "B" };
				using var current = new ColorDrawable(Colors.Blue.ToPlatform());
				var currentResult = new ImageSourceServiceResult(current);
				if (!clear)
				{
					Assert.NotSame(old, service.Loads.Last());
					service.Loads.Last().SetResult(currentResult);
					Assert.Contains(flyout.GetChildrenOfType<ImageView>(), view => view.Drawable == current);
				}
				using var stale = new ColorDrawable(Colors.Red.ToPlatform());
				var disposals = 0;
				old.SetResult(staleNull ? null : new ImageSourceServiceResult(stale, () => disposals++));
				Assert.DoesNotContain(flyout.GetChildrenOfType<ImageView>(), view => view.Drawable == stale);
				Assert.Equal(!clear, flyout.GetChildrenOfType<ImageView>().Any(view => view.Drawable == current));
				Assert.Equal(staleNull ? 0 : 1, disposals);
				Assert.False(currentResult.IsDisposed);
				shell.FlyoutBackgroundImage = null;
				Assert.Equal(!clear, currentResult.IsDisposed);
			});
		}

		sealed class FlyoutImageService : ImageSourceService, IImageSourceService<IFontImageSource>
		{
			public List<TaskCompletionSource<IImageSourceServiceResult<Drawable>>> Loads { get; } = new();

			public override Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(IImageSource imageSource, Context context, CancellationToken cancellationToken = default)
			{
				var load = new TaskCompletionSource<IImageSourceServiceResult<Drawable>>();
				Loads.Add(load);
				return load.Task;
			}
		}
	}
}
