using System.Threading.Tasks;
#if ANDROID
using System;
using Android.Hardware;
#endif
using Microsoft.Maui.Devices.Sensors;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	// TEST NOTES:
	//   - these tests require a compass to be present
	[Category("Compass")]
	public class Compass_Tests
	{
		[Fact]
		public void IsSupported()
		{
			Assert.Equal(HardwareSupport.HasCompass, Compass.IsSupported);
		}

#if ANDROID
		[Theory]
		[InlineData(0f, 0f, 9.81f, 0f, 30f, -15f)]
		[InlineData(0f, 0f, 9.81f, 0f, -30f, -15f)]
		[InlineData(3f, -4f, 8f, -17f, 35f, -12f)]
		[InlineData(0f, 0f, 0.5f, 10f, 30f, -15f)]
		[InlineData(0f, 0f, 9.81f, 0f, 0.001f, -20f)]
		public void ManagedAzimuthMatchesAndroid(float ax, float ay, float az, float mx, float my, float mz)
		{
			float[] accelerometer = [ax, ay, az];
			float[] magnetometer = [mx, my, mz];
			var rotation = new float[9];
			var expectedValid = SensorManager.GetRotationMatrix(rotation, null, accelerometer, magnetometer);

			var valid = SensorListener.TryGetAzimuth(accelerometer, magnetometer, out var azimuth);

			Assert.Equal(expectedValid, valid);
			if (valid)
			{
				var orientation = new float[3];
				SensorManager.GetOrientation(rotation, orientation);
				var difference = MathF.IEEERemainder(azimuth - orientation[0], 2 * MathF.PI);
				Assert.InRange(difference, -0.00001f, 0.00001f);
			}
		}
#endif

		[Theory]
		[InlineData(SensorSpeed.Fastest)]
		[Trait(Traits.Hardware.Compass, Traits.FeatureSupport.Supported)]
		public async Task Monitor(SensorSpeed sensorSpeed)
		{
			// TODO: the test runner app (UI version) should do this, until then...
			if (!HardwareSupport.HasCompass)
				return;

			var tcs = new TaskCompletionSource<CompassData>(TaskCreationOptions.RunContinuationsAsynchronously);

			Compass.ReadingChanged += Compass_ReadingChanged;
			void Compass_ReadingChanged(object sender, CompassChangedEventArgs e)
			{
				tcs.TrySetResult(e.Reading);
			}
			Compass.Start(sensorSpeed);

			var d = await tcs.Task;

			Assert.True(d.HeadingMagneticNorth >= 0);
			Compass.Stop();
			Compass.ReadingChanged -= Compass_ReadingChanged;
		}

		[Theory]
		[InlineData(SensorSpeed.Fastest)]
		[Trait(Traits.Hardware.Compass, Traits.FeatureSupport.Supported)]
		public async Task IsMonitoring(SensorSpeed sensorSpeed)
		{
			// TODO: the test runner app (UI version) should do this, until then...
			if (!HardwareSupport.HasCompass)
				return;

			var tcs = new TaskCompletionSource<CompassData>(TaskCreationOptions.RunContinuationsAsynchronously);
			Compass.ReadingChanged += Compass_ReadingChanged;
			void Compass_ReadingChanged(object sender, CompassChangedEventArgs e)
			{
				tcs.TrySetResult(e.Reading);
			}
			Compass.Start(sensorSpeed);

			var d = await tcs.Task;
			Assert.True(Compass.IsMonitoring);

			Compass.Stop();
			Compass.ReadingChanged -= Compass_ReadingChanged;
		}

		[Theory]
		[InlineData(SensorSpeed.Fastest)]
		[Trait(Traits.Hardware.Compass, Traits.FeatureSupport.Supported)]
		public async Task Stop_Monitor(SensorSpeed sensorSpeed)
		{
			// TODO: the test runner app (UI version) should do this, until then...
			if (!HardwareSupport.HasCompass)
				return;

			var tcs = new TaskCompletionSource<CompassData>(TaskCreationOptions.RunContinuationsAsynchronously);
			Compass.ReadingChanged += Compass_ReadingChanged;
			void Compass_ReadingChanged(object sender, CompassChangedEventArgs e)
			{
				tcs.TrySetResult(e.Reading);
			}
			Compass.Start(sensorSpeed);

			var d = await tcs.Task;

			Compass.Stop();
			Compass.ReadingChanged -= Compass_ReadingChanged;

			Assert.False(Compass.IsMonitoring);
		}
	}
}
