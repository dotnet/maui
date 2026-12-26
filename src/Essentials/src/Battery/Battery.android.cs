#nullable enable

using System;
using Android.App;
using Android.Content;
using Android.OS;
using Microsoft.Maui.ApplicationModel;

namespace Microsoft.Maui.Devices
{
	partial class BatteryImplementation : IBattery
	{
		static readonly IntentFilter BatteryChangedFilter = new(Intent.ActionBatteryChanged);

		static PowerManager? PowerManager => Application.Context.GetSystemService(Context.PowerService) as PowerManager;

		BatteryBroadcastReceiver? batteryReceiver;
		EnergySaverBroadcastReceiver? powerReceiver;

		void StartEnergySaverListeners()
		{
			powerReceiver = new EnergySaverBroadcastReceiver(OnEnergySaverChanged);
			PlatformUtils.RegisterBroadcastReceiver(powerReceiver, new IntentFilter(PowerManager.ActionPowerSaveModeChanged));
		}

		void StopEnergySaverListeners()
		{
			try
			{
				Application.Context.UnregisterReceiver(powerReceiver);
			}
			catch (Java.Lang.IllegalArgumentException)
			{
				System.Diagnostics.Debug.WriteLine("Energy saver receiver already unregistered. Disposing of it.");
			}
			powerReceiver?.Dispose();
			powerReceiver = null;
		}

		public EnergySaverStatus EnergySaverStatus
		{
			get
			{
				var status = PowerManager?.IsPowerSaveMode ?? false;
				return status ? EnergySaverStatus.On : EnergySaverStatus.Off;
			}
		}

		void StartBatteryListeners()
		{
			Permissions.EnsureDeclared<Permissions.Battery>();

			batteryReceiver = new BatteryBroadcastReceiver(OnBatteryInfoChanged);
			using var sticky = PlatformUtils.RegisterBroadcastReceiver(batteryReceiver, BatteryChangedFilter);
		}

		void StopBatteryListeners()
		{
			try
			{
				Application.Context.UnregisterReceiver(batteryReceiver);
			}
			catch (Java.Lang.IllegalArgumentException)
			{
				System.Diagnostics.Debug.WriteLine("Battery receiver already unregistered. Disposing of it.");
			}
			batteryReceiver?.Dispose();
			batteryReceiver = null;
		}

		public double ChargeLevel
		{
			get
			{
				using var battery = GetBatteryIntent();
				return GetChargeLevel(battery);
			}
		}

		public BatteryState State
		{
			get
			{
				using var battery = GetBatteryIntent();
				return GetBatteryState(battery);
			}
		}

		public BatteryPowerSource PowerSource
		{
			get
			{
				using var battery = GetBatteryIntent();
				return GetPowerSource(battery);
			}
		}

		static Intent? GetBatteryIntent()
		{
			Permissions.EnsureDeclared<Permissions.Battery>();
			return PlatformUtils.RegisterBroadcastReceiver(null, BatteryChangedFilter);
		}

		static double GetChargeLevel(Intent? battery)
		{
			if (battery is null)
				return -1;

			var level = battery.GetIntExtra(BatteryManager.ExtraLevel, -1);
			var scale = battery.GetIntExtra(BatteryManager.ExtraScale, -1);
			return scale <= 0 ? 1.0 : (double)level / scale;
		}

		static BatteryState GetBatteryState(Intent? battery) =>
			battery?.GetIntExtra(BatteryManager.ExtraStatus, -1) switch
			{
				(int)BatteryStatus.Charging => BatteryState.Charging,
				(int)BatteryStatus.Discharging => BatteryState.Discharging,
				(int)BatteryStatus.Full => BatteryState.Full,
				(int)BatteryStatus.NotCharging => BatteryState.NotCharging,
				_ => BatteryState.Unknown
			};

		static BatteryPowerSource GetPowerSource(Intent? battery)
		{
			if (battery is null)
				return BatteryPowerSource.Unknown;

			return battery.GetIntExtra(BatteryManager.ExtraPlugged, -1) switch
			{
				(int)BatteryPlugged.Usb => BatteryPowerSource.Usb,
				(int)BatteryPlugged.Ac => BatteryPowerSource.AC,
				(int)BatteryPlugged.Wireless => BatteryPowerSource.Wireless,
				_ => BatteryPowerSource.Battery
			};
		}

		void OnBatteryInfoChanged(Intent battery) =>
			OnBatteryInfoChanged(GetChargeLevel(battery), GetBatteryState(battery), GetPowerSource(battery));
	}

	[BroadcastReceiver(Enabled = true, Exported = false, Label = "Essentials Battery Broadcast Receiver")]
	class BatteryBroadcastReceiver : BroadcastReceiver
	{
		readonly Action<Intent>? onChanged;

		public BatteryBroadcastReceiver()
		{
		}

		public BatteryBroadcastReceiver(Action<Intent> onChanged) =>
			this.onChanged = onChanged;

		public override void OnReceive(Context? context, Intent? intent)
		{
			if (intent is not null)
				onChanged?.Invoke(intent);
		}
	}

	[BroadcastReceiver(Enabled = true, Exported = false, Label = "Essentials Energy Saver Broadcast Receiver")]
	class EnergySaverBroadcastReceiver : BroadcastReceiver
	{
		readonly Action? onChanged;

		public EnergySaverBroadcastReceiver()
		{
		}

		public EnergySaverBroadcastReceiver(Action onChanged) =>
			this.onChanged = onChanged;

		public override void OnReceive(Context? context, Intent? intent) =>
			onChanged?.Invoke();
	}
}
