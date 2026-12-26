using AndroidX.Core.Graphics;

namespace Microsoft.Maui.Platform;

internal readonly record struct SafeAreaPadding(int Left, int Top, int Right, int Bottom)
{
	public static SafeAreaPadding FromInsets(Insets? insets) =>
		insets is null ? default : new(insets.Left, insets.Top, insets.Right, insets.Bottom);
}
