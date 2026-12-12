using System;
using System.Numerics;

namespace Microsoft.Maui.Graphics.Platform
{
	// Pixels enter and leave this helper as unpremultiplied Android ARGB values.
	internal static class BlendModeCompositor
	{
		internal static int PlusDarker(int source, int destination, float coverage)
		{
			float sa = (uint)source >> 24;
			sa /= 255;
			if (sa == 0 || coverage == 0)
				return destination;

			float da = ((uint)destination >> 24) / 255f;
			var s = Unpack(source);
			var d = Unpack(destination);

			// PlusDarker uses premultiplied components and additive alpha, not source-over alpha.
			sa = Math.Min(1, sa / coverage);
			float alpha = Math.Min(1, sa + da);
			var result = Vector3.Max(Vector3.Zero, s * sa + d * da - new Vector3(Math.Max(0, sa + da - 1)));
			result = result * coverage + d * da * (1 - coverage);
			alpha = alpha * coverage + da * (1 - coverage);

			result /= alpha;
			return (Byte(alpha) << 24) | (Byte(result.X) << 16) | (Byte(result.Y) << 8) | Byte(result.Z);
		}

		static Vector3 Unpack(int pixel) =>
			new Vector3((pixel >> 16) & 255, (pixel >> 8) & 255, pixel & 255) / 255;

		static int Byte(float value) => (int)(Math.Clamp(value, 0, 1) * 255 + 0.5f);
	}
}
