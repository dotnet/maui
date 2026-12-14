using System;
using System.Runtime.Versioning;
using APaint = Android.Graphics.Paint;
using ABlendMode = Android.Graphics.BlendMode;

namespace Microsoft.Maui.Graphics.Platform
{
	internal static class PlatformBlendModes
	{
		internal static bool IsEnabled => OperatingSystem.IsAndroidVersionAtLeast(29);

		internal static bool RequiresSoftware(BlendMode mode) =>
			IsEnabled && mode == BlendMode.PlusDarker;

		internal static void Apply(APaint paint, BlendMode mode)
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(29))
			{
				paint.BlendMode = NativeMode(mode);
			}
		}

		[SupportedOSPlatform("android29.0")]
		static ABlendMode NativeMode(BlendMode mode) => mode switch
		{
			BlendMode.Normal => ABlendMode.SrcOver,
			BlendMode.Multiply => ABlendMode.Multiply,
			BlendMode.Screen => ABlendMode.Screen,
			BlendMode.Overlay => ABlendMode.Overlay,
			BlendMode.Darken => ABlendMode.Darken,
			BlendMode.Lighten => ABlendMode.Lighten,
			BlendMode.ColorDodge => ABlendMode.ColorDodge,
			BlendMode.ColorBurn => ABlendMode.ColorBurn,
			BlendMode.SoftLight => ABlendMode.SoftLight,
			BlendMode.HardLight => ABlendMode.HardLight,
			BlendMode.Difference => ABlendMode.Difference,
			BlendMode.Exclusion => ABlendMode.Exclusion,
			BlendMode.Hue => ABlendMode.Hue,
			BlendMode.Saturation => ABlendMode.Saturation,
			BlendMode.Color => ABlendMode.Color,
			BlendMode.Luminosity => ABlendMode.Luminosity,
			BlendMode.Clear => ABlendMode.Clear,
			BlendMode.Copy => ABlendMode.Src,
			BlendMode.SourceIn => ABlendMode.SrcIn,
			BlendMode.SourceOut => ABlendMode.SrcOut,
			BlendMode.SourceAtop => ABlendMode.SrcAtop,
			BlendMode.DestinationOver => ABlendMode.DstOver,
			BlendMode.DestinationIn => ABlendMode.DstIn,
			BlendMode.DestinationOut => ABlendMode.DstOut,
			BlendMode.DestinationAtop => ABlendMode.DstAtop,
			BlendMode.Xor => ABlendMode.Xor,
			BlendMode.PlusLighter => ABlendMode.Plus,
			BlendMode.PlusDarker => ABlendMode.SrcOver, // Rendered into a source buffer before custom composition.
			_ => throw new ArgumentOutOfRangeException(nameof(mode))
		};
	}
}
