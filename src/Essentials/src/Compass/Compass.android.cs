using System;
using System.Numerics;
using Android.App;
using Android.Content;
using Android.Hardware;

namespace Microsoft.Maui.Devices.Sensors
{
	partial class CompassImplementation : ICompass
	{
		static Sensor _accelerometer;
		static Sensor _magnetic;

		static SensorManager SensorManager =>
			Application.Context.GetSystemService(Context.SensorService) as SensorManager;

		static Sensor Accelerometer =>
			_accelerometer ??= SensorManager?.GetDefaultSensor(SensorType.Accelerometer);

		static Sensor MagneticField =>
			_magnetic ??= SensorManager?.GetDefaultSensor(SensorType.MagneticField);

		bool PlatformIsSupported => Accelerometer is not null && MagneticField is not null;

		SensorListener listener;

		void PlatformStart(SensorSpeed sensorSpeed, bool applyLowPassFilter)
		{
			var delay = sensorSpeed.ToPlatform();
			listener = new SensorListener(applyLowPassFilter, RaiseReadingChanged);
			SensorManager.RegisterListener(listener, Accelerometer, delay);
			SensorManager.RegisterListener(listener, MagneticField, delay);
		}

		void PlatformStop()
		{
			if (listener == null)
				return;

			SensorManager.UnregisterListener(listener, Accelerometer);
			SensorManager.UnregisterListener(listener, MagneticField);
			listener.Dispose();
			listener = null;
		}
	}

	class SensorListener : Java.Lang.Object, ISensorEventListener, IDisposable
	{
		readonly LowPassFilter filter = new LowPassFilter();
		readonly float[] lastAccelerometer = new float[3];
		readonly float[] lastMagnetometer = new float[3];
		bool lastAccelerometerSet;
		bool lastMagnetometerSet;
		float lastAzimuth;

		readonly bool applyLowPassFilter;

		readonly Action<CompassData> callback;

		internal SensorListener(bool applyLowPassFilter, Action<CompassData> callback)
		{
			this.applyLowPassFilter = applyLowPassFilter;
			this.callback = callback;
		}

		void ISensorEventListener.OnAccuracyChanged(Sensor sensor, SensorStatus accuracy)
		{
		}

		void ISensorEventListener.OnSensorChanged(SensorEvent e)
		{
			switch (e.Sensor.Type)
			{
				case SensorType.Accelerometer when !lastAccelerometerSet:
					e.Values.CopyTo(lastAccelerometer, 0);
					lastAccelerometerSet = true;
					break;
				case SensorType.MagneticField when !lastMagnetometerSet:
					e.Values.CopyTo(lastMagnetometer, 0);
					lastMagnetometerSet = true;
					break;
			}

			if (lastAccelerometerSet && lastMagnetometerSet)
			{
				// Android leaves its rotation matrix unchanged when the sample pair is invalid.
				if (TryGetAzimuth(lastAccelerometer, lastMagnetometer, out var azimuth))
					lastAzimuth = azimuth;

				var azimuthInRadians = lastAzimuth;
				if (applyLowPassFilter)
				{
					filter.Add(azimuthInRadians);
					azimuthInRadians = filter.Average();
				}
				var azimuthInDegrees = (azimuthInRadians * (180.0 / Math.PI) + 360.0) % 360.0;

				var data = new CompassData(azimuthInDegrees);
				callback?.Invoke(data);
				lastMagnetometerSet = false;
				lastAccelerometerSet = false;
			}
		}

		internal static bool TryGetAzimuth(ReadOnlySpan<float> accelerometer, ReadOnlySpan<float> magnetometer, out float azimuth)
		{
			const float standardGravity = 9.81f;
			var gravity = new Vector3(accelerometer[0], accelerometer[1], accelerometer[2]);
			var magneticField = new Vector3(magnetometer[0], magnetometer[1], magnetometer[2]);
			var east = Vector3.Cross(magneticField, gravity);
			var gravitySquared = gravity.LengthSquared();
			var eastLength = east.Length();
			azimuth = 0;

			// Match SensorManager.GetRotationMatrix's free-fall and magnetic-pole checks.
			if (gravitySquared < 0.01f * standardGravity * standardGravity || eastLength < 0.1f)
				return false;

			east /= eastLength;
			var up = gravity / MathF.Sqrt(gravitySquared);
			var north = Vector3.Cross(up, east);
			azimuth = (float)Math.Atan2(east.Y, north.Y);
			return true;
		}
	}
}
