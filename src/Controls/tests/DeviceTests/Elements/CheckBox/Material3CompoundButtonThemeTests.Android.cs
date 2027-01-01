using System;
using System.Threading.Tasks;
using Android.Content.PM;
using Android.Content.Res;
using AndroidX.AppCompat.App;
using Google.Android.Material.CheckBox;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests;

[CollectionDefinition(nameof(Material3CompoundButtonThemeTests), DisableParallelization = true)]
public sealed class Material3CompoundButtonThemeTestCollection;

[Collection(nameof(Material3CompoundButtonThemeTests))]
public partial class Material3CompoundButtonThemeTests : ControlsHandlerTestBase
{
	const string Material3Switch = "Microsoft.Maui.RuntimeFeature." + nameof(RuntimeFeature.IsMaterial3Enabled);
	static readonly int[] s_checkedState = [global::Android.Resource.Attribute.StateEnabled, global::Android.Resource.Attribute.StateChecked];

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Category(TestCategory.CheckBox)]
	public Task CheckBoxTintsFollowNightModeWithUnchangedColor(bool useFixedColor) =>
		WithMaterial3ThemeChange(
			() => new CheckBox { IsChecked = true, Color = useFixedColor ? Colors.Red : null },
			checkBox =>
			{
				var platform = Assert.IsAssignableFrom<MaterialCheckBox>(checkBox.Handler.PlatformView);
				var oldIcon = CheckedTint(platform.ButtonIconTintList);
				var oldBox = CheckedTint(platform.ButtonTintList);
				if (useFixedColor)
					Assert.Equal(Colors.Red.ToPlatform().ToArgb(), oldBox);

				return async () =>
				{
					using var theme = new MauiMaterialContextThemeWrapper(checkBox.Handler.MauiContext.Context);
					using var expected = new MaterialCheckBox(theme);
					var expectedIcon = CheckedTint(expected.ButtonIconTintList);
					var expectedBox = useFixedColor ? oldBox : CheckedTint(expected.ButtonTintList);

					Assert.NotEqual(oldIcon, expectedIcon);
					if (!useFixedColor)
						Assert.NotEqual(oldBox, expectedBox);

					await AssertEventually(() => CheckedTint(platform.ButtonIconTintList) == expectedIcon);
					Assert.Equal(expectedBox, CheckedTint(platform.ButtonTintList));
					Assert.Same(platform, checkBox.Handler.PlatformView);
				};
			});

	Task WithMaterial3ThemeChange<T>(Func<T> createContent, Func<T, Func<Task>> captureInitialState)
		where T : View =>
		InvokeOnMainThreadAsync(async () =>
		{
			var app = Assert.IsAssignableFrom<Application>(IPlatformApplication.Current.Application);
			Assert.NotNull(app.Handler);
			var oldApplication = Application.Current;
			var oldTheme = app.UserAppTheme;
			var oldNightModePolicy = AppCompatDelegate.DefaultNightMode;
			var wasMaterial3Enabled = RuntimeFeature.IsMaterial3Enabled;

			try
			{
				Application.Current = app;
				AppContext.SetSwitch(Material3Switch, true);
				EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddControlsHandlers();
					handlers.AddHandler<Window, WindowHandlerStub>();
				}));
				var content = createContent();
				await CreateHandlerAndAddToWindow(content, async () =>
				{
					await OnLoadedAsync(content);
					var context = content.Handler.MauiContext.Context;
					var mode = context.Resources.Configuration.UiMode & UiMode.NightMask;
					var target = mode == UiMode.NightYes ? UiMode.NightNo : UiMode.NightYes;
					var verify = captureInitialState(content);

					app.UserAppTheme = target == UiMode.NightYes ? AppTheme.Dark : AppTheme.Light;
					await AssertEventually(() => (context.Resources.Configuration.UiMode & UiMode.NightMask) == target,
						message: "Android did not apply the destination night mode.");
					await verify();
				});
			}
			finally
			{
				try
				{
					app.UserAppTheme = oldTheme;
				}
				finally
				{
					AppContext.SetSwitch(Material3Switch, wasMaterial3Enabled);
					Application.Current = oldApplication;
					AppCompatDelegate.DefaultNightMode = oldNightModePolicy;
				}
			}
		});

	static int CheckedTint(ColorStateList tint)
	{
		Assert.NotNull(tint);
		return tint.GetColorForState(s_checkedState, new global::Android.Graphics.Color(tint.DefaultColor));
	}
}
