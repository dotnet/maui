using System;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AColor = Android.Graphics.Color;
using ASwitch = AndroidX.AppCompat.Widget.SwitchCompat;
using Color = Microsoft.Maui.Graphics.Color;
using MSwitch = Google.Android.Material.MaterialSwitch.MaterialSwitch;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SwitchHandlerTests
	{
		[Theory]
		[InlineData(true, 0.5f)]
		[InlineData(false, 0.19f)]
		public async Task MaterialSwitchCustomTintsRespectDisabledState(bool isOn, float expectedThumbAlpha)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var switchStub = new SwitchStub { IsOn = isOn };
				var themedContext = MauiMaterialContextThemeWrapper.Create(MauiContext.Context, useMaterial3: true);
				var handler = CreateHandler<SwitchHandler2>(switchStub, new MauiContext(MauiContext.Services, themedContext));
				var platformSwitch = Assert.IsType<MSwitch>(handler.PlatformView);

				try
				{
					var defaultTrackTint = platformSwitch.TrackTintList;
					var defaultThumbTint = platformSwitch.ThumbTintList;
					switchStub.TrackColor = Color.FromRgba(1f, 0f, 0f, 0.5f);
					switchStub.ThumbColor = Color.FromRgba(0f, 0f, 1f, 0.5f);
					handler.UpdateValue(nameof(ISwitch.TrackColor));
					handler.UpdateValue(nameof(ISwitch.ThumbColor));

					var trackTint = Assert.IsType<global::Android.Content.Res.ColorStateList>(platformSwitch.TrackTintList);
					var thumbTint = Assert.IsType<global::Android.Content.Res.ColorStateList>(platformSwitch.ThumbTintList);

					var enabledState = platformSwitch.GetDrawableState();
					Assert.Equal(switchStub.TrackColor.ToPlatform().ToArgb(), trackTint.GetColorForState(enabledState, new AColor(trackTint.DefaultColor)));
					Assert.Equal(switchStub.ThumbColor.ToPlatform().ToArgb(), thumbTint.GetColorForState(enabledState, new AColor(thumbTint.DefaultColor)));

					switchStub.IsEnabled = false;
					handler.UpdateValue(nameof(IView.IsEnabled));
					var disabledState = platformSwitch.GetDrawableState();
					Assert.Equal(Color.FromRgba(1f, 0f, 0f, 0.06f).ToPlatform().ToArgb(), trackTint.GetColorForState(disabledState, new AColor(trackTint.DefaultColor)));
					var expectedDisabledThumbColor = Color.FromRgba(0f, 0f, 1f, expectedThumbAlpha);
					Assert.Equal(expectedDisabledThumbColor.ToPlatform().ToArgb(), thumbTint.GetColorForState(disabledState, new AColor(thumbTint.DefaultColor)));

					switchStub.TrackColor = null;
					switchStub.ThumbColor = null;
					handler.UpdateValue(nameof(ISwitch.TrackColor));
					handler.UpdateValue(nameof(ISwitch.ThumbColor));
					Assert.Equal(defaultTrackTint, platformSwitch.TrackTintList);
					Assert.Equal(defaultThumbTint, platformSwitch.ThumbTintList);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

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