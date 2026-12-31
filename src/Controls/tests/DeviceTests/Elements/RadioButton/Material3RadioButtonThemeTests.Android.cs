using System.Threading.Tasks;
using Google.Android.Material.RadioButton;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests;

public partial class Material3CompoundButtonThemeTests
{
	[Fact]
	[Category(TestCategory.RadioButton)]
	public Task RadioButtonTintFollowsNightModeWithUnchangedTextColor() =>
		WithMaterial3ThemeChange(
			() => new VerticalStackLayout
			{
				new RadioButton { Content = "Attached", TextColor = Colors.Red, IsChecked = true },
				new RadioButton { Content = "Reattached", TextColor = Colors.Red }
			},
			layout =>
			{
				var radioButton = Assert.IsType<RadioButton>(layout.Children[0]);
				var reattached = Assert.IsType<RadioButton>(layout.Children[1]);
				var handler = Assert.IsType<RadioButtonHandler2>(radioButton.Handler);
				var platform = Assert.IsAssignableFrom<MaterialRadioButton>(handler.PlatformView);
				var oldTint = CheckedTint(platform.ButtonTintList);
				var detachedPlatform = Assert.IsAssignableFrom<MaterialRadioButton>(reattached.Handler.PlatformView);
				var oldDetachedTint = CheckedTint(detachedPlatform.ButtonTintList);
				layout.Children.Remove(reattached);
				Assert.False(detachedPlatform.IsAttachedToWindow);
				Assert.Same(detachedPlatform, reattached.Handler.PlatformView);

				return async () =>
				{
					using var theme = new MauiMaterialContextThemeWrapper(handler.MauiContext.Context);
					using var expected = new MaterialRadioButton(theme);
					var expectedTint = CheckedTint(expected.ButtonTintList);
					Assert.NotEqual(oldTint, expectedTint);
					await AssertEventually(() => CheckedTint(platform.ButtonTintList) == expectedTint);
					Assert.Same(platform, radioButton.Handler.PlatformView);
					Assert.Equal(Colors.Red, radioButton.TextColor);
					Assert.Equal(oldDetachedTint, CheckedTint(detachedPlatform.ButtonTintList));

					layout.Children.Add(reattached);
					await OnLoadedAsync(reattached);
					Assert.Same(detachedPlatform, reattached.Handler.PlatformView);
					Assert.Equal(expectedTint, CheckedTint(detachedPlatform.ButtonTintList));
				};
			});
}
