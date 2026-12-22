using System;
using System.Threading.Tasks;
using Android.App;
using Android.Content.PM;
using Android.Content.Res;
using AndroidX.AppCompat.Widget;
using Google.Android.Material.CheckBox;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.Maui.TestUtils.DeviceTests.Runners.HeadlessRunner;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CheckBoxHandlerTests
	{
		[Fact(DisplayName = "Disabled unchecked color is used when pressed state is present")]
		public void DisabledUncheckedColorIsUsedWhenPressed()
		{
			const int disabledUnchecked = unchecked((int)0xFF123456);
			const int fallback = unchecked((int)0xFF654321);
			using var colorStateList = PlatformInterop.GetCheckBoxColorStateList(
				unchecked((int)0xFF111111),
				unchecked((int)0xFF222222),
				unchecked((int)0xFF333333),
				disabledUnchecked);

			var color = colorStateList.GetColorForState(
				new[]
				{
					-global::Android.Resource.Attribute.StateEnabled,
					-global::Android.Resource.Attribute.StateChecked,
					global::Android.Resource.Attribute.StatePressed
				},
				new global::Android.Graphics.Color(fallback));

			Assert.Equal(disabledUnchecked, color);
		}

		[Theory(DisplayName = "Color (Foreground) Updates Correctly")]
		[InlineData(0xFFFF0000)]
		[InlineData(0xFF0000FF)]
		public async Task ColorUpdatesCorrectly(uint color)
		{
			var layout = new LayoutStub();

			var checkBox = new CheckBoxStub
			{
				Foreground = new SolidPaint(Colors.Black),
				IsChecked = true
			};

			var button = new ButtonStub
			{
				Text = "Change Foreground"
			};

			layout.Add(checkBox);
			layout.Add(button);

			var clicked = false;

			var expected = Color.FromUint(color);

			button.Clicked += delegate
			{
				checkBox.Foreground = new SolidPaint(expected);
				clicked = true;
			};

			await PerformClick(button);

			Assert.True(clicked);

			await ValidateHasColor(checkBox, expected);
		}

		[Fact(DisplayName = "Material 3 checkmark and default box tint follow night mode changes")]
		public Task Material3TintsFollowNightModeChanges() =>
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

					using var platformCheckBox = new MaterialCheckBox(MauiMaterialContextThemeWrapper.Create(activity));
					var checkBox = new CheckBoxStub();
					platformCheckBox.UpdateForeground(checkBox);

					var noColor = new global::Android.Graphics.Color(0);
					var checkedState = new[] { global::Android.Resource.Attribute.StateEnabled, global::Android.Resource.Attribute.StateChecked };
					var lightCheckmark = platformCheckBox.ButtonIconTintList.GetColorForState(checkedState, noColor);
					var lightBox = platformCheckBox.ButtonTintList.GetColorForState(checkedState, noColor);

					await SetNightModeAsync(activity, true);
					platformCheckBox.UpdateForeground(checkBox);

					using var nightCheckBox = new MaterialCheckBox(MauiMaterialContextThemeWrapper.Create(activity));
					var nightCheckmark = nightCheckBox.ButtonIconTintList.GetColorForState(checkedState, noColor);
					var nightBox = nightCheckBox.ButtonTintList.GetColorForState(checkedState, noColor);

					Assert.NotEqual(lightCheckmark, nightCheckmark);
					Assert.NotEqual(lightBox, nightBox);
					Assert.Equal(nightCheckmark, platformCheckBox.ButtonIconTintList.GetColorForState(checkedState, noColor));
					Assert.Equal(nightBox, platformCheckBox.ButtonTintList.GetColorForState(checkedState, noColor));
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

		AppCompatCheckBox GetNativeCheckBox(CheckBoxHandler checkBoxHandler) =>
			(AppCompatCheckBox)checkBoxHandler.PlatformView;

		bool GetNativeIsChecked(CheckBoxHandler checkBoxHandler) =>
			GetNativeCheckBox(checkBoxHandler).Checked;

		Task ValidateColor(ICheckBox checkBoxStub, Color color, Action action = null) =>
			ValidateHasColor(checkBoxStub, color, action);

		AppCompatButton GetNativeButton(ButtonHandler buttonHandler) =>
			buttonHandler.PlatformView;

		Task PerformClick(IButton button)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				GetNativeButton(CreateHandler<ButtonHandler>(button)).PerformClick();
			});
		}
	}
}