using System.Threading.Tasks;
using Android.Content.Res;
using AndroidX.AppCompat.App;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Microsoft.Maui.MauiBlazorWebView.DeviceTests.Elements;

// https://github.com/dotnet/maui/issues/35270
public partial class BlazorWebViewTests
{
	[Fact]
	public async Task CreatingBlazorWebViewKeepsInPlaceNightMode()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		await InvokeOnMainThreadAsync(() =>
		{
			var activity = Assert.IsAssignableFrom<AppCompatActivity>(GetTestRunnerActivity());
			var resources = activity.Resources;
			var systemNight = global::Android.App.Application.Context.Resources.Configuration.UiMode & UiMode.NightMask;
			var initialNightMode = activity.Delegate.LocalNightMode;

			try
			{
				// Use the opposite of the system theme, applied in place like UserAppTheme at runtime
				activity.Delegate.SetLocalNightMode(systemNight == UiMode.NightYes ? AppCompatDelegate.ModeNightNo : AppCompatDelegate.ModeNightYes);
				var appNight = resources.Configuration.UiMode & UiMode.NightMask;
				Assert.NotEqual(systemNight, appNight);

				// Loading the WebView provider resets the activity's resources to the system uiMode.
				// Reset them here too, in case an earlier test already loaded the provider.
				var config = new Configuration(resources.Configuration);
				config.UiMode = (config.UiMode & ~UiMode.NightMask) | systemNight;
#pragma warning disable CS0618, CA1422 // Type or member is obsolete
				resources.UpdateConfiguration(config, resources.DisplayMetrics);
#pragma warning restore CS0618, CA1422

				CreateHandler<BlazorWebViewHandler>(new BlazorWebView(), CreateMauiContextFor(activity));

				Assert.Equal(appNight, resources.Configuration.UiMode & UiMode.NightMask);
			}
			finally
			{
				activity.Delegate.SetLocalNightMode(initialNightMode);
			}
		});
	}
}
