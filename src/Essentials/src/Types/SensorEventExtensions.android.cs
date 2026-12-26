#nullable enable
using System;
using System.Collections.Generic;
using Android.Hardware;
using Android.Runtime;

namespace Microsoft.Maui.Devices.Sensors
{
	static class SensorEventExtensions
	{
		internal static bool TryCopyValues(this SensorEvent? sensorEvent, float[] destination) =>
			TryCopyValues(sensorEvent?.Values, destination);

		/// <summary>
		/// Copies the first <c>destination.Length</c> values. Returns <see langword="false"/> without copying
		/// when fewer values are available.
		/// </summary>
		internal static bool TryCopyValues(this IList<float>? values, float[] destination)
		{
			if (values is null || values.Count < destination.Length)
				return false;

			if (values is JavaArray<float> array)
			{
				// The JavaArray indexer boxes each float; copy the prefix with one JNI call instead.
				JNIEnv.CopyArray(array.Handle, destination);
				GC.KeepAlive(array);
				return true;
			}

			for (var i = 0; i < destination.Length; i++)
				destination[i] = values[i];

			return true;
		}
	}
}
