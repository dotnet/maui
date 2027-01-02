using Android.Content;
using Microsoft.Maui.Graphics.Platform;

namespace Microsoft.Maui.Platform
{
	public class MauiShapeView : PlatformGraphicsView
	{
		internal Graphics.RectF? RenderingBounds => (Drawable as Graphics.ShapeDrawable)?.RenderingBounds;

		public MauiShapeView(Context? context) : base(context)
		{
			ClipToOutline = true;
			MirrorContentForRtl = true;
		}

		internal override float GetDisplayDensity() => Context!.GetDisplayDensity();
	}
}