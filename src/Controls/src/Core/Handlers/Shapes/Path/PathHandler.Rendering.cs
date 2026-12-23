#if ANDROID || IOS || MACCATALYST
using System;
using System.Numerics;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;

namespace Microsoft.Maui.Controls.Handlers
{
	public partial class PathHandler
	{
		internal const string RenderTransformOverflowSwitch = "Microsoft.Maui.Controls.Path.EnableRenderTransformOverflow";

		(Size Size, Matrix3x2 Transform, Stretch Aspect, double StrokeInset, double StrokeExtent)? _renderingInputs;
		bool _usesRenderingSurface;

		static bool UsesRenderingSurface(Path path) =>
			path.RenderTransform is { } transform && !transform.Value.ToMatrix3X2().IsIdentity &&
			AppContext.TryGetSwitch(RenderTransformOverflowSwitch, out var enabled) && enabled;

		/// <inheritdoc/>
		public override bool NeedsContainer =>
			(VirtualView is Path path && UsesRenderingSurface(path)) || base.NeedsContainer;

		static void UpdatePathDrawable(IShapeViewHandler handler, Path path)
		{
			if (handler.PlatformView is not { } platformView)
				return;

			if (platformView.Drawable is ShapeDrawable drawable && ReferenceEquals(drawable.ShapeView, path))
			{
				drawable.UpdateWindingMode(drawable.GetPathWindingMode(path));
				platformView.InvalidateShape(path);
			}
			else
			{
				platformView.UpdatePath(path);
				if (platformView.Drawable is ShapeDrawable newDrawable)
					newDrawable.UpdateRenderTransform(path.RenderTransform?.Value.ToMatrix3X2());
				if (handler is PathHandler pathHandler)
					pathHandler.RefreshRenderingBounds(dataChanged: true);
			}
		}

		static void UpdateRenderTransform(IShapeViewHandler handler, Path path)
		{
			if (handler.PlatformView is not { } platformView)
				return;

			if (platformView.Drawable is ShapeDrawable drawable)
				drawable.UpdateRenderTransform(path.RenderTransform?.Value.ToMatrix3X2());
			if (handler is PathHandler pathHandler)
			{
				var usesRenderingSurface = UsesRenderingSurface(path);
				if (usesRenderingSurface != pathHandler._usesRenderingSurface)
				{
					pathHandler._usesRenderingSurface = usesRenderingSurface;
					var hadContainer = handler.HasContainer;
					handler.UpdateValue(nameof(IViewHandler.ContainerView));
					if (handler.HasContainer != hadContainer)
						handler.UpdateValue(nameof(IView.Opacity));

					// When unwrapping, restore the original frame on the platform view itself.
					if (((IView)path).Frame is { Width: > 0, Height: > 0 } frame)
						pathHandler.PlatformArrange(frame);
				}
				else
				{
					pathHandler.RefreshRenderingBounds();
				}
			}
			platformView.InvalidateShape(path);
		}

		internal void RefreshRenderingBounds(bool dataChanged = false)
		{
			if (dataChanged)
				_renderingInputs = null;
			if (_usesRenderingSurface && UpdateRenderingBounds(VirtualView.Frame.Size))
				RequestSurfaceLayout();
		}

		internal void UpdateRenderingFlowDirection()
		{
			if (_usesRenderingSurface)
				RequestSurfaceLayout();
		}

		void RequestSurfaceLayout()
		{
#if ANDROID
			ContainerView?.RequestLayout();
#else
			ContainerView?.SetNeedsLayout();
#endif
		}

		/// <inheritdoc/>
		public override void PlatformArrange(Rect frame)
		{
			if (UpdateRenderingBounds(frame.Size))
				RequestSurfaceLayout();

			base.PlatformArrange(frame);
		}

		bool UpdateRenderingBounds(Size size)
		{
			if (PlatformView?.Drawable is not ShapeDrawable drawable)
				return false;

			var previousBounds = drawable.RenderingBounds;
#if ANDROID
			var previousShadowBounds = drawable.ShadowBounds;
#endif
			if (_usesRenderingSurface && VirtualView is Path path &&
				size.Width > 0 && size.Height > 0 && drawable.RenderTransform is { } transform)
			{
				var inset = path.GetPathStrokeInset();
				var extent = inset * Math.Max(1, path.StrokeMiterLimit);
				var inputs = (size, transform, path.Aspect, inset, extent);
				if (_renderingInputs == inputs && drawable.DrawingBounds.HasValue)
					return false;

				_renderingInputs = inputs;
				var drawingBounds = new Rect(0, 0, size.Width, size.Height);
				var geometry = ((IShape)path).PathForBounds(drawingBounds);
				geometry.Transform(transform);
				var bounds = geometry.Bounds;
#if ANDROID
				var shadowBounds = new RectF((float)(bounds.Left - extent), (float)(bounds.Top - extent),
					(float)(bounds.Width + extent * 2), (float)(bounds.Height + extent * 2));
#endif
				var left = (float)Math.Min(0, bounds.Left - extent);
				var top = (float)Math.Min(0, bounds.Top - extent);
				var width = (float)(Math.Max(size.Width, bounds.Right + extent) - left);
				var height = (float)(Math.Max(size.Height, bounds.Bottom + extent) - top);
				if (float.IsFinite(left) && float.IsFinite(top) && float.IsFinite(width) && float.IsFinite(height))
				{
					drawable.DrawingBounds = new RectF(0, 0, (float)size.Width, (float)size.Height);
					drawable.RenderingBounds = new RectF(left, top, width, height);
#if ANDROID
					drawable.ShadowBounds = shadowBounds;
					return previousBounds != drawable.RenderingBounds || previousShadowBounds != shadowBounds;
#else
					return previousBounds != drawable.RenderingBounds;
#endif
				}
			}

			if (previousBounds.HasValue)
			{
				drawable.DrawingBounds = null;
				drawable.RenderingBounds = null;
#if ANDROID
				drawable.ShadowBounds = null;
#endif
			}
			return previousBounds.HasValue;
		}
	}
}
#endif
