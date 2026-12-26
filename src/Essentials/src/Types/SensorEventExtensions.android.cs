#nullable enable
using System;
using Android.Hardware;
using Android.Runtime;

namespace Microsoft.Maui.Devices.Sensors
{
	static class SensorEventExtensions
	{
		internal static int CopyValues(this SensorEvent? sensorEvent, float[] destination, int minimumCount)
		{
			var values = sensorEvent?.Values;
			var count = values?.Count ?? 0;
			if (values is null || count < minimumCount)
				return 0;

			if (count >= destination.Length && values is JavaArray<float> array)
			{
				// The JavaArray indexer boxes each float; copy the prefix with one JNI call instead.
				JNIEnv.CopyArray(array.Handle, destination);
				GC.KeepAlive(array);
				return destination.Length;
			}

			var copied = Math.Min(count, destination.Length);
			for (var i = 0; i < copied; i++)
				destination[i] = values[i];

			return copied;
		}
	}
}
