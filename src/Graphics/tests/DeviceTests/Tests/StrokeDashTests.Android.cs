#if ANDROID
using Android.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Xunit;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class StrokeDashTests
{
	[Fact]
	public void EquivalentScaledDashesReuseEffectUntilPatternOrOffsetChanges()
	{
		using var state = new PlatformCanvasState();
		float[] pattern = [3, 2];
		state.SetStrokeDashPattern(pattern, 2, 2);
		var first = Assert.IsType<DashPathEffect>(state.StrokePaintWithAlpha.PathEffect);

		state.SetStrokeDashPattern([6, 4], 4, 1);
		Assert.Same(first, state.StrokePaintWithAlpha.PathEffect);

		pattern[0] = 5;
		state.SetStrokeDashPattern(pattern, 2, 2);
		var changedPattern = Assert.IsType<DashPathEffect>(state.StrokePaintWithAlpha.PathEffect);
		Assert.NotSame(first, changedPattern);
		Assert.False(first.PeerReference.IsValid);

		state.SetStrokeDashPattern(pattern, 1, 2);
		Assert.NotSame(changedPattern, state.StrokePaintWithAlpha.PathEffect);
		Assert.False(changedPattern.PeerReference.IsValid);

		state.SetStrokeDashPattern([], 1, 2);
		Assert.Null(state.StrokePaintWithAlpha.PathEffect);
	}

	[Fact]
	public void DisposingCanvasReleasesDashEffectInUnrestoredState()
	{
		using var bitmap = Bitmap.CreateBitmap(40, 20, Bitmap.Config.Argb8888);
		using var nativeCanvas = new Canvas(bitmap);
		using var canvas = new StateExposingCanvas();
		canvas.BeginDirectDraw(nativeCanvas);
		canvas.StrokeDashPattern = [3, 2];
		canvas.DrawLine(1, 8, 39, 8);
		var effect = Assert.IsType<DashPathEffect>(canvas.StrokePaint.PathEffect);

		canvas.SaveState();
		canvas.Dispose();

		Assert.False(effect.PeerReference.IsValid);
	}

	sealed class StateExposingCanvas : PlatformCanvas
	{
		public global::Android.Graphics.Paint StrokePaint => CurrentState.StrokePaintWithAlpha;
	}
}
#endif
