using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Android.App;
using Android.Content.PM;
using Android.Content.Res;
using AndroidX.AppCompat.Widget;
using Microsoft.Maui.Platform;
using Microsoft.Maui.TestUtils.DeviceTests.Runners.HeadlessRunner;

namespace Microsoft.Maui.DeviceTests
{
	public partial class RadioButtonHandlerTests
	{
		[Fact(DisplayName = "Material 3 button tint follows night mode changes")]
		public Task Material3ButtonTintFollowsNightModeChanges() =>
			InvokeOnMainThreadAsync(async () =>
			{
				const string Material3Switch = "Microsoft.Maui.RuntimeFeature." + nameof(RuntimeFeature.IsMaterial3Enabled);
				var wasMaterial3Enabled = RuntimeFeature.IsMaterial3Enabled;
				var wasNightMode = (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity.Resources.Configuration.UiMode & UiMode.NightMask) == UiMode.NightYes;
				var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
				AppContext.SetSwitch(Material3Switch, true);

				try
				{
					await SetNightModeAsync(activity, false);

					using var platformRadioButton = new AppCompatRadioButton(MauiMaterialContextThemeWrapper.Create(activity));
					var noColor = new global::Android.Graphics.Color(0);
					var checkedState = new[] { global::Android.Resource.Attribute.StateEnabled, global::Android.Resource.Attribute.StateChecked };
					var lightTint = platformRadioButton.ButtonTintList.GetColorForState(checkedState, noColor);

					await SetNightModeAsync(activity, true);
					platformRadioButton.UpdateButtonTint();

					using var nightRadioButton = new AppCompatRadioButton(MauiMaterialContextThemeWrapper.Create(activity));
					var nightTint = nightRadioButton.ButtonTintList.GetColorForState(checkedState, noColor);

					Assert.NotEqual(lightTint, nightTint);
					Assert.Equal(nightTint, platformRadioButton.ButtonTintList.GetColorForState(checkedState, noColor));
				}
				finally
				{
					await SetNightModeAsync(activity, wasNightMode);
					AppContext.SetSwitch(Material3Switch, wasMaterial3Enabled);
				}
			});

		static async Task SetNightModeAsync(Activity activity, bool night)
		{
			var expected = night ? UiMode.NightYes : UiMode.NightNo;
			using var output = MauiTestInstrumentation.Current.UiAutomation.ExecuteShellCommand($"cmd uimode night {(night ? "yes" : "no")}");
			using var reader = new global::System.IO.StreamReader(new global::Android.Runtime.InputStreamInvoker(new global::Android.OS.ParcelFileDescriptor.AutoCloseInputStream(output)));
			await reader.ReadToEndAsync();

			for (var i = 0; i < 50 && (activity.Resources.Configuration.UiMode & UiMode.NightMask) != expected; i++)
			{
				await Task.Delay(100);
			}

			Assert.Equal(expected, activity.Resources.Configuration.UiMode & UiMode.NightMask);
		}

		AppCompatRadioButton GetNativeRadioButton(RadioButtonHandler radioButtonHandler) =>
			(AppCompatRadioButton)radioButtonHandler.PlatformView;

		bool GetNativeIsChecked(RadioButtonHandler radioButtonHandler) =>
			GetNativeRadioButton(radioButtonHandler).Checked;
	}
}
