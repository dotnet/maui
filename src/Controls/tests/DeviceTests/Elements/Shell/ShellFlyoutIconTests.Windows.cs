using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using static Microsoft.Maui.DeviceTests.ShellTests;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;

namespace Microsoft.Maui.DeviceTests
{
	[CollectionDefinition(nameof(ShellFlyoutIconTests), DisableParallelization = true)]
	public class ShellFlyoutIconTestsCollection
	{
	}

	[Category(TestCategory.Shell)]
	[Collection(nameof(ShellFlyoutIconTests))]
	public class ShellFlyoutIconTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ShellFlyoutIconForegroundColorRequiresOptIn(bool optIn)
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.TintShellFlyoutIcon";
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, optIn);

			try
			{
				EnsureHandlerCreated(builder => builder.SetupShellHandlers());
				var shell = await InvokeOnMainThreadAsync(() =>
				{
					var shell = new Shell { FlyoutBehavior = FlyoutBehavior.Flyout, FlyoutIcon = "red.png" };
					Shell.SetForegroundColor(shell, Colors.Blue);
					shell.Items.Add(new ContentPage());
					return shell;
				});

				await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
				{
					if (!optIn)
					{
						await AssertEventually(() => GetNativeAnimatedIcon(handler)?.FallbackIconSource is ImageIconSource);
						var original = GetNativeAnimatedIcon(handler).FallbackIconSource;
						Shell.SetForegroundColor(shell, Colors.Red);
						Assert.Same(original, GetNativeAnimatedIcon(handler).FallbackIconSource);
						return;
					}

					await AssertEventually(() => GetNativeAnimatedIcon(handler)?.FallbackIconSource is BitmapIconSource);
					var icon = GetNativeAnimatedIcon(handler);
					var tintedSource = Assert.IsType<BitmapIconSource>(icon.FallbackIconSource);
					Assert.True(tintedSource.ShowAsMonochrome);
					Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(tintedSource.Foreground).Color);

					Shell.SetForegroundColor(shell, Colors.Red);
					await AssertEventually(() => icon.FallbackIconSource is BitmapIconSource source &&
						source.Foreground is WSolidColorBrush brush && brush.Color == Colors.Red.ToWindowsColor());

					Shell.SetForegroundColor(shell, null);
					await AssertEventually(() => icon.FallbackIconSource is ImageIconSource);
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}
	}
}
