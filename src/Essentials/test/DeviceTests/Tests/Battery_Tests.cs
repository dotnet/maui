using System.Threading.Tasks;
using Microsoft.Maui.Devices;
using Xunit;
#if ANDROID
using System.Collections.Generic;
using System.Reflection;
using Android.Content;
using Android.OS;
using Microsoft.Maui.ApplicationModel;
#endif

namespace Microsoft.Maui.Essentials.DeviceTests
{
	// TEST NOTES:
	//   - these tests require a battery to be present
	[Category("Battery")]
	public class Battery_Tests
	{
		[Fact
#if WINDOWS
			(Skip = "Somehow reports -1 on the CI test runner")
#endif
			]
		[Trait(Traits.Hardware.Battery, Traits.FeatureSupport.Supported)]
		public void Charge_Level()
		{
			// TODO: the test runner app (UI version) should do this, until then...
			if (!HardwareSupport.HasBattery)
				return;

			if (Battery.State == BatteryState.Unknown || Battery.State == BatteryState.NotPresent)
				Assert.Equal(-1.0, Battery.ChargeLevel);
			else
				Assert.InRange(Battery.ChargeLevel, 0, 1.0);
		}

		[Fact]
		[Trait(Traits.Hardware.Battery, Traits.FeatureSupport.Supported)]
		public void Charge_State()
		{
			// TODO: the test runner app (UI version) should do this, until then...
			if (!HardwareSupport.HasBattery)
				return;

			Assert.NotEqual(BatteryState.Unknown, Battery.State);
		}

		[Fact]
		[Trait(Traits.Hardware.Battery, Traits.FeatureSupport.Supported)]
		public void Charge_Power()
		{
			// TODO: the test runner app (UI version) should do this, until then...
			if (!HardwareSupport.HasBattery)
				return;

			Assert.NotEqual(BatteryPowerSource.Unknown, Battery.PowerSource);
		}

		[Fact]
		public void App_Is_Not_Lower_Power_mode()
		{
			Assert.Equal(EnergySaverStatus.Off, Battery.EnergySaverStatus);
		}

		[Fact]
		public void Unsubscribe_BatteryInfoChanged_Does_Not_Crash()
		{
			// TODO: the test runner app (UI version) should do this, until then...
			if (!HardwareSupport.HasBattery)
				return;

			Battery.BatteryInfoChanged -= (sender, args) => { };
		}

		[Fact]
		public async Task EnergySaverStatusChanged_Does_Not_Crash()
		{
			Battery.EnergySaverStatusChanged += Battery_EnergySaverStatusChanged;

			// just ensure there is no need for the OS to "respond" to a new subscription
			await Task.Delay(1000);

			Battery.EnergySaverStatusChanged -= Battery_EnergySaverStatusChanged;

			static void Battery_EnergySaverStatusChanged(object sender, EnergySaverStatusChangedEventArgs e)
			{
				// do nothing
			}
		}

		[Fact]
		public async Task BatteryInfoChanged_Does_Not_Crash()
		{
			Battery.BatteryInfoChanged += Battery_BatteryInfoChanged;

			// just ensure there is no need for the OS to "respond" to a new subscription
			await Task.Delay(1000);

			Battery.BatteryInfoChanged -= Battery_BatteryInfoChanged;

			static void Battery_BatteryInfoChanged(object sender, BatteryInfoChangedEventArgs e)
			{
				// do nothing
			}
		}

#if ANDROID
		[Fact]
		public Task BatteryInfoChanged_UsesBroadcastSnapshotAndSkipsDuplicates() =>
			MainThread.InvokeOnMainThreadAsync(() =>
			{
				var battery = new BatteryImplementation();
				var changes = new List<BatteryInfoChangedEventArgs>();
				battery.BatteryInfoChanged += OnBatteryInfoChanged;
				try
				{
					var receiverField = typeof(BatteryImplementation).GetField("batteryReceiver", BindingFlags.Instance | BindingFlags.NonPublic);
					var receiver = Assert.IsType<BatteryBroadcastReceiver>(receiverField?.GetValue(battery));

					using var intent = new Intent(Intent.ActionBatteryChanged);
					intent.PutExtra(BatteryManager.ExtraScale, 100);
					intent.PutExtra(BatteryManager.ExtraLevel, 0);
					intent.PutExtra(BatteryManager.ExtraStatus, (int)BatteryStatus.Charging);
					intent.PutExtra(BatteryManager.ExtraPlugged, (int)BatteryPlugged.Usb);
					receiver.OnReceive(null, intent);
					changes.Clear();

					intent.PutExtra(BatteryManager.ExtraLevel, 37);
					receiver.OnReceive(null, intent);
					receiver.OnReceive(null, intent);

					var change = Assert.Single(changes);
					Assert.Equal(0.37, change.ChargeLevel);
					Assert.Equal(BatteryState.Charging, change.State);
					Assert.Equal(BatteryPowerSource.Usb, change.PowerSource);
				}
				finally
				{
					battery.BatteryInfoChanged -= OnBatteryInfoChanged;
				}

				void OnBatteryInfoChanged(object sender, BatteryInfoChangedEventArgs args) => changes.Add(args);
			});
#endif
	}
}
