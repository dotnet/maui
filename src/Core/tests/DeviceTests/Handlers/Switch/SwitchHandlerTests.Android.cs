using System;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AColor = global::Android.Graphics.Color;
using ASwitch = AndroidX.AppCompat.Widget.SwitchCompat;
using Color = Microsoft.Maui.Graphics.Color;
using MaterialSwitch = Google.Android.Material.MaterialSwitch.MaterialSwitch;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SwitchHandlerTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MaterialSwitchUsesCustomTrackTintWhileDisabled(bool isOn) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var platformView = CreateMaterialSwitch(MauiContext.Context!);
				var customColor = ContrastingTrackColor(platformView, isOn, enabled: false);
				var oppositeTint = GetTrackTint(platformView, !isOn, enabled: false);
				var view = new SwitchStub { IsOn = isOn, TrackColor = customColor };
				platformView.UpdateIsOn(view);
				platformView.UpdateTrackColor(view);

				platformView.Enabled = false;
				Assert.Equal(customColor.ToPlatform().ToArgb(), GetTrackTint(platformView, isOn, enabled: false));
				Assert.Equal(oppositeTint, GetTrackTint(platformView, !isOn, enabled: false));

				var newColor = ContrastingTrackColor(platformView, isOn, enabled: false);
				view.TrackColor = newColor;
				platformView.UpdateTrackColor(view);
				Assert.Equal(newColor.ToPlatform().ToArgb(), GetTrackTint(platformView, isOn, enabled: false));
				Assert.Equal(oppositeTint, GetTrackTint(platformView, !isOn, enabled: false));
			});

		static MaterialSwitch CreateMaterialSwitch(global::Android.Content.Context context) =>
			new(MauiMaterialContextThemeWrapper.Create(context, useMaterial3: true));

		static Color ContrastingTrackColor(MaterialSwitch platformView, bool isOn, bool enabled = true) =>
			GetTrackTint(platformView, isOn, enabled) == AColor.Red.ToArgb() ? Graphics.Colors.Blue : Graphics.Colors.Red;

		static int GetTrackTint(MaterialSwitch platformView, bool isOn, bool enabled = true)
		{
			const int enabledState = global::Android.Resource.Attribute.StateEnabled;
			const int checkedState = global::Android.Resource.Attribute.StateChecked;
			int[] states = enabled
				? (isOn ? [enabledState, checkedState] : [enabledState])
				: (isOn ? [checkedState] : []);
			var tint = platformView.TrackTintList;
			Assert.NotNull(tint);
			return tint.GetColorForState(states, AColor.Transparent);
		}

		[Fact]
		public Task MaterialSwitchKeepsCustomOnTintWhenTurningOffWithoutOffColor() =>
			InvokeOnMainThreadAsync(() =>
			{
				var context = MauiContext.Context!;
				using var platformView = new MaterialSwitch(MauiMaterialContextThemeWrapper.Create(context, useMaterial3: true));
				const int enabled = global::Android.Resource.Attribute.StateEnabled;
				const int checkedState = global::Android.Resource.Attribute.StateChecked;
				var themeTint = platformView.TrackTintList;
				Assert.NotNull(themeTint);
				var defaultOffColor = themeTint.GetColorForState([enabled], AColor.Transparent);
				var defaultOnColor = themeTint.GetColorForState([enabled, checkedState], AColor.Transparent);
				var customOnColor = Color.FromArgb(defaultOnColor == unchecked((int)0xFFDFD8F7) ? "#FF0000" : "#DFD8F7");

				var view = new SwitchStub { IsOn = true, TrackColor = customOnColor };
				platformView.UpdateIsOn(view);
				platformView.UpdateTrackColor(view);

				view.IsOn = false;
				view.TrackColor = null;
				platformView.UpdateIsOn(view);
				platformView.UpdateTrackColor(view);

				var transitionTint = platformView.TrackTintList;
				Assert.NotNull(transitionTint);
				Assert.Equal(customOnColor.ToPlatform().ToArgb(), transitionTint.GetColorForState([enabled, checkedState], AColor.Transparent));
				Assert.Equal(defaultOffColor, transitionTint.GetColorForState([enabled], AColor.Transparent));
			});

		void SetIsOn(SwitchHandler switchHandler, bool value) =>
			GetNativeSwitch(switchHandler).Checked = value;

		ASwitch GetNativeSwitch(SwitchHandler switchHandler) =>
			(ASwitch)switchHandler.PlatformView;

		bool GetNativeIsOn(SwitchHandler switchHandler) =>
			GetNativeSwitch(switchHandler).Checked;

		Task ValidateTrackColor(ISwitch switchStub, Color color, Action action = null, string updatePropertyValue = null) =>
			ValidateHasColor(switchStub, color, action, updatePropertyValue: updatePropertyValue);

		Task ValidateThumbColor(ISwitch switchStub, Color color, Action action = null, string updatePropertyValue = null) =>
			ValidateHasColor(switchStub, color, action, updatePropertyValue: updatePropertyValue);
	}
}