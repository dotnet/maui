using Microsoft.Maui.Handlers;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	public static class TransformationExtensions
	{
		public static void UpdateTranslationX(this AView platformView, IView view)
		{
			platformView.TranslationX = platformView.ToPixels(view.TranslationX);
		}

		public static void UpdateTranslationY(this AView platformView, IView view)
		{
			platformView.TranslationY = platformView.ToPixels(view.TranslationY);
		}

		public static void UpdateScale(this AView platformView, IView view)
		{
			platformView.UpdateScaleX(view);
			platformView.UpdateScaleY(view);
		}

		public static void UpdateScaleX(this AView platformView, IView view)
		{
			var scaleX = (float)(view.Scale * view.ScaleX);

			if (!float.IsFinite(scaleX))
				return;

			platformView.ScaleX = scaleX;
		}

		public static void UpdateScaleY(this AView platformView, IView view)
		{
			var scaleY = (float)(view.Scale * view.ScaleY);

			if (!float.IsFinite(scaleY))
				return;

			platformView.ScaleY = scaleY;
		}

		public static void UpdateRotation(this AView platformView, IView view)
		{
			platformView.Rotation = (float)view.Rotation;
		}

		public static void UpdateRotationX(this AView platformView, IView view)
		{
			platformView.RotationX = (float)view.RotationX;
		}

		public static void UpdateRotationY(this AView platformView, IView view)
		{
			platformView.RotationY = (float)view.RotationY;
		}

		public static void UpdateAnchorX(this AView platformView, IView view)
		{
			// A page's MAUI frame can exclude native padding, but its pivot is relative to the whole view.
			var width = view.Handler is IPageHandler ? platformView.Width : platformView.ToPixels(view.Frame.Width);
			var pivotX = (float)(view.AnchorX * width);
			PlatformInterop.SetPivotXIfNeeded(platformView, pivotX);
		}

		public static void UpdateAnchorY(this AView platformView, IView view)
		{
			var height = view.Handler is IPageHandler ? platformView.Height : platformView.ToPixels(view.Frame.Height);
			var pivotY = (float)(view.AnchorY * height);
			PlatformInterop.SetPivotYIfNeeded(platformView, pivotY);
		}
	}
}