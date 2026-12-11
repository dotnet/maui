using System;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("DeviceDisplay")]
	public class DeviceDisplay_Tests
	{
		[Fact]
		public Task Screen_Metrics_Are_Not_Null()
		{
			return Utils.OnMainThread(() =>
			{
				var metrics = DeviceDisplay.MainDisplayInfo;

				Assert.True(metrics.Width > 0);
				Assert.True(metrics.Height > 0);
				Assert.True(metrics.Density > 0);
			});
		}

#if ANDROID
		[Fact]
		public Task Screen_Metrics_Are_Read_Once_Until_The_Configuration_Changes()
		{
			return Utils.OnMainThread(() =>
			{
				var display = new DeviceDisplayImplementation();
				var metrics = display.MainDisplayInfo;

				// Reading the info anew creates Java objects (the window manager, display, metrics and configuration).
				var peers = CountJavaPeers();
				var allReadsEqual = true;
				for (var i = 0; i < 10; i++)
					allReadsEqual &= metrics.Equals(display.MainDisplayInfo);

				Assert.True(allReadsEqual);
				Assert.Equal(peers, CountJavaPeers());

				display.InvalidateMainDisplayInfo();
				Assert.Equal(metrics, display.MainDisplayInfo);
				Assert.Equal(DeviceDisplay.MainDisplayInfo, display.MainDisplayInfo);
			});
		}

		static int CountJavaPeers() =>
			Java.Interop.JniEnvironment.Runtime.ValueManager.GetSurfacedPeers().Count;
#endif

		[Fact]
		[Trait(Traits.UI, Traits.FeatureSupport.Supported)]
		public Task ScreenLock_Locks()
		{
			return Utils.OnMainThread(() =>
			{
				Assert.False(DeviceDisplay.KeepScreenOn);

				DeviceDisplay.KeepScreenOn = true;
				Assert.True(DeviceDisplay.KeepScreenOn);

				DeviceDisplay.KeepScreenOn = false;
				Assert.False(DeviceDisplay.KeepScreenOn);
			});
		}

		[Fact]
		[Trait(Traits.UI, Traits.FeatureSupport.Supported)]
		public Task ScreenLock_Unlocks_Without_Locking()
		{
			return Utils.OnMainThread(() =>
			{
				Assert.False(DeviceDisplay.KeepScreenOn);

				DeviceDisplay.KeepScreenOn = false;
				Assert.False(DeviceDisplay.KeepScreenOn);
			});
		}

		[Fact]
		[Trait(Traits.UI, Traits.FeatureSupport.Supported)]
		public Task ScreenLock_Locks_Only_Once()
		{
			return Utils.OnMainThread(() =>
			{
				Assert.False(DeviceDisplay.KeepScreenOn);

				DeviceDisplay.KeepScreenOn = true;
				Assert.True(DeviceDisplay.KeepScreenOn);
				DeviceDisplay.KeepScreenOn = true;
				Assert.True(DeviceDisplay.KeepScreenOn);

				DeviceDisplay.KeepScreenOn = false;
				Assert.False(DeviceDisplay.KeepScreenOn);
			});
		}
	}
}
