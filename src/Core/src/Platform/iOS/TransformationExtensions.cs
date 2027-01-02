using System;
using CoreAnimation;
using CoreGraphics;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public static class TransformationExtensions
	{
		public static void UpdateTransformation(this UIView platformView, IView? view)
		{
			if (view is null)
				return;

			if (!TryCreateTransform(view, out var anchorX, out var anchorY, out var transform))
				return;

			// UIView.Layer surfaces a new managed CALayer wrapper whenever the previous one was
			// collected, which allocates and uses reflection in the Objective-C runtime bridge on every
			// arrange. UIView exposes the layer's anchor point and 3D transform directly on iOS 16+.
			if (Foundation.NSThread.IsMain && (OperatingSystem.IsIOSVersionAtLeast(16) || OperatingSystem.IsMacCatalystVersionAtLeast(16)))
			{
				platformView.AnchorPoint = new CGPoint(anchorX, anchorY);
				platformView.Transform3D = transform;
				return;
			}

			ApplyTransform(platformView.Layer, anchorX, anchorY, transform);
		}

		public static void UpdateTransformation(this UIView platformView, IView? view, CALayer? layer, CGPoint? originalAnchor)
		{
			if (view == null)
				return;

			if (TryCreateTransform(view, out var anchorX, out var anchorY, out var transform))
				ApplyTransform(layer, anchorX, anchorY, transform);
		}

		static bool TryCreateTransform(IView view, out float anchorX, out float anchorY, out CATransform3D transform)
		{
			TransformationDiagnostics.OnRebuilt(view);

			anchorX = (float)view.AnchorX;
			anchorY = (float)view.AnchorY;
			var translationX = (float)view.TranslationX;
			var translationY = (float)view.TranslationY;
			var rotationX = (float)view.RotationX;
			var rotationY = (float)view.RotationY;
			var rotation = (float)view.Rotation;
			var scale = (float)view.Scale;
			var scaleX = (float)view.ScaleX * scale;
			var scaleY = (float)view.ScaleY * scale;
			var size = view.Handler is IPageHandler ? platformView.Bounds.Size.ToSize() : view.Frame.Size;
			var width = (float)size.Width;
			var height = (float)size.Height;

			var shouldUpdate =
				width > 0 &&
				height > 0 &&
				view.Parent != null;

			transform = CATransform3D.Identity;

			if (!shouldUpdate)
				return false;

			const double epsilon = 0.001;

			// Position is relative to anchor point
			if (Math.Abs(anchorX - .5) > epsilon)
				transform = transform.Translate((anchorX - .5f) * width, 0, 0);

			if (Math.Abs(anchorY - .5) > epsilon)
				transform = transform.Translate(0, (anchorY - .5f) * height, 0);

			if (Math.Abs(translationX) > epsilon || Math.Abs(translationY) > epsilon)
				transform = transform.Translate(translationX, translationY, 0);

			// Not just an optimization, iOS will not "pixel align" a view which has M34 set
			if (Math.Abs(rotationY % 180) > epsilon || Math.Abs(rotationX % 180) > epsilon)
				transform.M34 = 1.0f / -400f;

			if (Math.Abs(rotationX % 360) > epsilon)
				transform = transform.Rotate(rotationX * MathF.PI / 180.0f, 1.0f, 0.0f, 0.0f);

			if (Math.Abs(rotationY % 360) > epsilon)
				transform = transform.Rotate(rotationY * MathF.PI / 180.0f, 0.0f, 1.0f, 0.0f);

			transform = transform.Rotate(rotation * MathF.PI / 180.0f, 0.0f, 0.0f, 1.0f);

			if (Math.Abs(scaleX - 1) > epsilon || Math.Abs(scaleY - 1) > epsilon)
				transform = transform.Scale(scaleX, scaleY, scale);

			return true;
		}

		static void ApplyTransform(CALayer? layer, float anchorX, float anchorY, CATransform3D transform)
		{
			// TODO: Use the thread var when porting the Device class.
			if (Foundation.NSThread.IsMain)
			{
				if (layer != null)
				{
					layer.AnchorPoint = new PointF(anchorX, anchorY);
					layer.Transform = transform;
				}
			}
			else
			{
				DispatchTransformationUpdate(layer, anchorX, anchorY, transform);
			}
		}

		static void DispatchTransformationUpdate(CALayer? layer, float anchorX, float anchorY, CATransform3D transform)
		{
			CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
			{
				if (layer != null)
				{
					layer.AnchorPoint = new PointF(anchorX, anchorY);
					layer.Transform = transform;
				}
			});
		}
	}
}