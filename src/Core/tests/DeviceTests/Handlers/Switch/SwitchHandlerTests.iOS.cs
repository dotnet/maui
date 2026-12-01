using System;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SwitchHandlerTests
	{
		UISwitch GetNativeSwitch(SwitchHandler switchHandler) =>
			(UISwitch)switchHandler.PlatformView;

		// This will not fire a ValueChanged event on native
		void SetIsOn(SwitchHandler switchHandler, bool value) =>
			switchHandler.PlatformView.SetState(value, true);

		bool GetNativeIsOn(SwitchHandler switchHandler) =>
		  GetNativeSwitch(switchHandler).On;

		async Task ValidateTrackColor(ISwitch switchStub, Color color, Action action = null, string updatePropertyValue = null)
		{
			var expected = await GetValueAsync(switchStub, handler =>
			{
				var native = GetNativeSwitch(handler);
				action?.Invoke();
				if (!string.IsNullOrEmpty(updatePropertyValue))
				{
					handler.UpdateValue(updatePropertyValue);
				}

				return native.OnTintColor.ToColor();
			});
			Assert.Equal(expected, color);
		}

		async Task ValidateThumbColor(ISwitch switchStub, Color color, Action action = null, string updatePropertyValue = null)
		{
			var expected = await GetValueAsync(switchStub, handler =>
			{
				var native = GetNativeSwitch(handler);
				action?.Invoke();
				if (!string.IsNullOrEmpty(updatePropertyValue))
				{
					handler.UpdateValue(updatePropertyValue);
				}

				return native.ThumbTintColor.ToColor();
			});

			Assert.Equal(expected, color);
		}

		async Task ValidateVisualTrackColor(ISwitch switchStub, UIColor color)
		{
			var actualBackgroundColor = await GetValueAsync(switchStub, handler =>
			{
				var uISwitch = GetNativeSwitch(handler);
				var uIView = uISwitch.GetTrackSubview();
				return uIView?.BackgroundColor;
			});

			Assert.NotNull(actualBackgroundColor);

			// Compare the actual RGBA values since UIColor can be picky
			actualBackgroundColor.GetRGBA(out var actualRed, out var actualGreen, out var actualBlue, out var actualAlpha);
			color.GetRGBA(out var colorRed, out var colorGreen, out var colorBlue, out var colorAlpha);

			Assert.True(actualRed == colorRed);
			Assert.True(actualGreen == colorGreen);
			Assert.True(actualBlue == colorBlue);
			Assert.True(actualAlpha == colorAlpha);
		}

		async Task ValidateTrackSubViewExists(ISwitch switchStub)
		{
			var uIView = await GetValueAsync(switchStub, handler =>
			{
				var uISwitch = GetNativeSwitch(handler);
				return uISwitch.GetTrackSubview();
			});

			Assert.NotNull(uIView);
		}

		/// <summary>
		/// If a UISwitch grows beyond 101 pixels it's no longer
		/// clickable via Voice Over
		/// </summary>
		/// <returns></returns>
		[Fact(DisplayName = "Ensure UISwitch Stays Below 101 Width")]
		public async Task EnsureUISwitchStaysBelow101Width()
		{
			var switchStub = new SwitchStub()
			{
				Width = 400,
				Height = 400
			};

			var width = await GetValueAsync(switchStub, handler => GetNativeSwitch(handler).Bounds.Width);

			Assert.True(width < 100, $"UISwitch width is too much {width}");
		}

		[Fact(DisplayName = "Track Color's view is set when toggled on")]
		public async Task OnTrackColorSetVisually()
		{
			var switchStub = new SwitchStub()
			{
				IsOn = false,
				TrackColor = Colors.Red,
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				await ValidatePropertyUpdatesValue(
					view: switchStub,
					property: nameof(ISwitch.IsOn),
					GetPlatformValue: (handler) => handler.PlatformView.On,
					expectedSetValue: true,
					expectedUnsetValue: false);

				await ValidateVisualTrackColor(switchStub, UIColor.Red);
			});
		}

		[Fact(DisplayName = "Track Color's view is default color when toggled off")]
		public async Task OffTrackColorSetToDefaultColor()
		{
			var switchStub = new SwitchStub()
			{
				IsOn = true,
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				await ValidatePropertyUpdatesValue(
					view: switchStub,
					property: nameof(ISwitch.IsOn),
					GetPlatformValue: (handler) => handler.PlatformView.On,
					expectedSetValue: false,
					expectedUnsetValue: true);

				var color = OperatingSystem.IsIOSVersionAtLeast(13) ? UIColor.SecondarySystemFill : UIColor.FromRGBA(120, 120, 128, 40);

				await ValidateVisualTrackColor(switchStub, color);
			});
		}

		[Fact(DisplayName = "Turning the switch on again doesn't set its OnTintColor again")]
		public async Task TurningOnAgainDoesNotSetTheOnTintColorAgain()
		{
			// https://github.com/dotnet/maui/issues/34560
			var switchStub = new SwitchStub
			{
				IsOn = false,
				TrackColor = Colors.Red,
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(switchStub);
				var uISwitch = GetNativeSwitch(handler);

				switchStub.IsOn = true;
				handler.UpdateValue(nameof(ISwitch.IsOn));
				var onTintColor = uISwitch.OnTintColor;

				switchStub.IsOn = false;
				handler.UpdateValue(nameof(ISwitch.IsOn));
				switchStub.IsOn = true;
				handler.UpdateValue(nameof(ISwitch.IsOn));

				// With Liquid Glass, setting the color while the switch animates shows a solid track over the thumb
				Assert.Equal(onTintColor.Handle, uISwitch.OnTintColor.Handle);
				Assert.Equal(Colors.Red, uISwitch.OnTintColor.ToColor());
			});
		}

		[Fact(DisplayName = "Track Color's view is not painted when toggled on with Liquid Glass")]
		public async Task OnTrackColorDoesNotPaintTheTrackSubviewWithLiquidGlass()
		{
			// https://github.com/dotnet/maui/issues/34560
			var switchStub = new SwitchStub
			{
				IsOn = true,
				TrackColor = Colors.Red,
			};

			var trackSubviewColor = await GetValueAsync(switchStub, handler => GetNativeSwitch(handler).GetTrackSubview()?.BackgroundColor);

			if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
			{
				// With Liquid Glass, OnTintColor colors the track, and the track subview covers the thumb while the switch animates
				Assert.NotEqual(Colors.Red, trackSubviewColor?.ToColor());
			}
			else
			{
				Assert.Equal(Colors.Red, trackSubviewColor?.ToColor());
			}
		}

		[Theory(DisplayName = "Track subview is not painted with the checkbox style")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CheckboxStyleDoesNotPaintTheTrackSubview(bool isOn)
		{
			// The checkbox style only exists with the Mac idiom, which device tests don't use: the style is passed explicitly
			var switchStub = new SwitchStub
			{
				IsOn = isOn,
				TrackColor = Colors.Red,
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(switchStub);
				var uISwitch = GetNativeSwitch(handler);
				var trackSubview = uISwitch.GetTrackSubview();
				trackSubview.BackgroundColor = UIColor.Red;

				uISwitch.UpdateTrackColor(switchStub, isCheckbox: true);

				Assert.Null(trackSubview.BackgroundColor);
				if (isOn)
				{
					Assert.Equal(Colors.Red, uISwitch.OnTintColor.ToColor());
				}
			});
		}

		[Fact(DisplayName = "Apple has not changed UITrack Subviews")]
		public async Task UIViewSubviewExists()
		{
			var switchStub = new SwitchStub();

			await InvokeOnMainThreadAsync(async () =>
			{
				await ValidateTrackSubViewExists(switchStub);
			});
		}
	}
}
