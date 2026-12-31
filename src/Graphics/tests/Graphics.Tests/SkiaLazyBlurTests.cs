using Xunit;
using Microsoft.Maui.Graphics.Skia;

namespace Microsoft.Maui.Graphics.Tests
{
	public class SkiaLazyBlurTests
	{
		[Fact]
		public void BlurAppliesToPaintCreatedAfterSettingBlur()
		{
			using var state = new SkiaCanvasState();
			state.SetBlur(3);
			Assert.NotNull(state.FillPaintWithAlpha.MaskFilter);
			Assert.NotNull(state.StrokePaintWithAlpha.MaskFilter);
			Assert.NotNull(state.FontPaint.MaskFilter);
			state.SetBlur(0);
			Assert.Null(state.FillPaintWithAlpha.MaskFilter);
		}
	}
}
