using System;

namespace Microsoft.Maui.Devices
{
	partial class BatteryImplementation : IBattery
	{
		IOKit.PowerSourceNotification powerSourceNotification;

		void StartBatteryListeners()
		{
			powerSourceNotification = IOKit.CreatePowerSourceNotification(PowerSourceNotification);
		}

		void StopBatteryListeners()
		{
			if (powerSourceNotification != null)
			{
				powerSourceNotification.Dispose();
				powerSourceNotification = null;
			}
		}

		void PowerSourceNotification()
			=> MainThread.BeginInvokeOnMainThread(OnBatteryInfoChanged);

		public double ChargeLevel => IOKit.GetInternalBatteryChargeLevel();

		public BatteryState State => IOKit.GetInternalBatteryState();

		public BatteryPowerSource PowerSource => IOKit.GetProvidingPowerSource();

		void StartEnergySaverListeners()
		{
		}

		void StopEnergySaverListeners()
		{
		}

		public EnergySaverStatus EnergySaverStatus => EnergySaverStatus.Off;
	}
}
