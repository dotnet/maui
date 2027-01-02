using System;
using AndroidX.Core.View;

namespace Microsoft.Maui.Platform;

internal readonly record struct SafeAreaPadding(int Left, int Top, int Right, int Bottom);

/// <summary>
/// The system bars, display cutout and IME insets of a <see cref="WindowInsetsCompat"/>, read as
/// ints so that no <c>AndroidX.Core.Graphics.Insets</c> peer is created per type and pass.
/// </summary>
internal readonly record struct SafeAreaInsets(SafeAreaPadding SystemBars, SafeAreaPadding DisplayCutout, SafeAreaPadding Ime)
{
	[ThreadStatic]
	static int[]? t_buffer;

	public static SafeAreaInsets Read(WindowInsetsCompat insets)
	{
		// Values are copied out before returning, so a nested read cannot observe a partial buffer.
		var buffer = t_buffer ??= new int[12];
		PlatformInterop.GetSafeAreaInsets(insets, buffer);
		return new(
			new(buffer[0], buffer[1], buffer[2], buffer[3]),
			new(buffer[4], buffer[5], buffer[6], buffer[7]),
			new(buffer[8], buffer[9], buffer[10], buffer[11]));
	}
}
