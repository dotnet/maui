#nullable disable
using System;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using APath = Android.Graphics.Path;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	public partial class WrapperView : PlatformWrapperView
	{
		// When alpha < 1 and HasOverlappingRendering is true, Android renders into an
		// offscreen buffer bounded by the view's own dimensions, clipping overflowing
		// children. Return false only when semi-transparent so Android applies alpha
		// per-child instead, avoiding the implicit clip.
		// When fully opaque (Alpha >= 1), preserve the base class behavior so any
		// future or subclass override is respected rather than hardcoding true.
		public override bool HasOverlappingRendering => Alpha >= 1.0f && base.HasOverlappingRendering;

		APath _currentPath;
		SizeF _lastPathSize;
		bool _invalidateClip;

		AView _borderView;
		ContentViewGroup _wrappedBorder;

		public bool InputTransparent { get; set; }

		public WrapperView(Context context)
			: base(context)
		{
		}

		protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
		{
			base.OnLayout(changed, left, top, right, bottom);

			_borderView?.BringToFront();
			_shapeShadowBounds = null;

			if (ChildCount == 0 || GetChildAt(0) is not AView child)
				return;

			var childLeft = 0;
			var childTop = 0;
			var childWidth = right - left;
			var childHeight = bottom - top;
			if (child is MauiShapeView { RenderingBounds: { } renderingBounds } shapeView)
			{
				var density = Context.GetDisplayDensity();
				childLeft = (int)Math.Floor(renderingBounds.Left * density);
				childTop = (int)Math.Floor(renderingBounds.Top * density);
				childWidth = (int)Math.Ceiling(renderingBounds.Right * density) - childLeft;
				childHeight = (int)Math.Ceiling(renderingBounds.Bottom * density) - childTop;
				var mirror = shapeView.ShouldMirrorDrawing && shapeView.LayoutDirection == global::Android.Views.LayoutDirection.Rtl;
				if (mirror)
					childLeft = right - left - childLeft - childWidth;

				if (shapeView.Drawable is ShapeDrawable { ShadowBounds: { } shadowBounds })
				{
					// Match the rendering scale in PlatformGraphicsView; include a pixel for antialiasing.
					var logicalWidth = MathF.Round(childWidth / density);
					var logicalHeight = MathF.Round(childHeight / density);
					var scaleX = logicalWidth > 0 && logicalHeight > 0 ? childWidth / logicalWidth : density;
					var scaleY = logicalWidth > 0 && logicalHeight > 0 ? childHeight / logicalHeight : density;
					var x1 = Math.Max(0, (int)Math.Floor((shadowBounds.Left - renderingBounds.Left) * scaleX) - 1);
					var x2 = Math.Min(childWidth, (int)Math.Ceiling((shadowBounds.Right - renderingBounds.Left) * scaleX) + 1);
					var y1 = Math.Max(0, (int)Math.Floor((shadowBounds.Top - renderingBounds.Top) * scaleY) - 1);
					var y2 = Math.Min(childHeight, (int)Math.Ceiling((shadowBounds.Bottom - renderingBounds.Top) * scaleY) + 1);
					_shapeShadowBounds = (childLeft + (mirror ? childWidth - x2 : x1), childTop + y1,
						childLeft + (mirror ? childWidth - x1 : x2), childTop + y2);
					if (_usingShapeShadowBounds)
						SetShadowCaptureBounds(_shapeShadowBounds.Value.Left, _shapeShadowBounds.Value.Top,
							_shapeShadowBounds.Value.Right, _shapeShadowBounds.Value.Bottom);
				}
			}

			var widthMeasureSpec = MeasureSpecMode.Exactly.MakeMeasureSpec(childWidth);
			var heightMeasureSpec = MeasureSpecMode.Exactly.MakeMeasureSpec(childHeight);

			child.Measure(widthMeasureSpec, heightMeasureSpec);
			child.Layout(childLeft, childTop, childLeft + child.MeasuredWidth, childTop + child.MeasuredHeight);
			_borderView?.Layout(0, 0, right - left, bottom - top);
		}

		protected override void DrawShadow(Canvas canvas, int viewWidth, int viewHeight)
		{
			// A drawing background can change without running layout.
			if (_shapeShadowBounds is { } bounds && _borderView is null &&
				GetChildAt(0) is MauiShapeView { BackgroundColor: null, Background: null })
			{
				if (!_usingShapeShadowBounds)
					SetShadowCaptureBounds(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
				_usingShapeShadowBounds = true;
			}
			else if (_usingShapeShadowBounds)
			{
				ClearShadowCaptureBounds();
				_usingShapeShadowBounds = false;
			}
			base.DrawShadow(canvas, viewWidth, viewHeight);
		}

		public override bool DispatchTouchEvent(MotionEvent e)
		{
			if (InputTransparent)
			{
				return false;
			}

			return base.DispatchTouchEvent(e);
		}

		partial void ClipChanged()
		{
			_invalidateClip = true;
			SetHasClip(Clip is not null);
		}

		partial void ShadowChanged()
		{
			if (Shadow is { Paint: { } shadowPaint } shadow)
			{
				var context = Context;
				var shadowOpacity = shadow.Opacity;
				float radius = context.ToPixels(shadow.Radius);
				var offset = shadow.Offset;
				float offsetX = context.ToPixels(offset.X);
				float offsetY = context.ToPixels(offset.Y);

				switch (shadowPaint)
				{
					case SolidPaint { Color: null }:
						SetNoShadow();
						break;
					case SolidPaint solidPaint:
						var color = solidPaint.Color;
						SetSolidShadow(radius, offsetX, offsetY, color.ToPlatformWithAlpha(color.Alpha * shadowOpacity).ToArgb());
						break;
					case LinearGradientPaint linearGradientPaint:
						var linearGradientData = linearGradientPaint.GetGradientData(shadowOpacity);
						SetLinearGradientShadow(radius, offsetX, offsetY, linearGradientData.X1, linearGradientData.Y1, linearGradientData.X2, linearGradientData.Y2, linearGradientData.Colors, linearGradientData.Offsets);
						break;
					case RadialGradientPaint radialGradientPaint:
						var radialGradientData = radialGradientPaint.GetGradientData(shadowOpacity);
						SetRadialGradientShadow(radius, offsetX, offsetY, radialGradientData.CenterX, radialGradientData.CenterY, radialGradientData.Radius, radialGradientData.Colors, radialGradientData.Offsets);
						break;
					default:
						throw new NotSupportedException("Unsupported shadow paint type.");
				}
			}
			else
			{
				SetNoShadow();
			}
		}

		partial void BorderChanged()
		{
			if (Border == null)
			{
				if (_borderView != null)
					RemoveView(_borderView);
				_borderView = null;
				return;
			}

			if (_borderView == null)
			{
				AddView(_borderView = new AView(Context));
			}

			_borderView.UpdateBorderStroke(Border);
		}

		protected override APath GetClipPath(int width, int height)
		{
			var density = Context.GetDisplayDensity();
			var newSize = new SizeF(width, height);
			var bounds = new Graphics.RectF(Graphics.Point.Zero, newSize / density);

			if (_invalidateClip || _lastPathSize != newSize || _currentPath == null)
			{
				_invalidateClip = false;

				var path = Clip.PathForBounds(bounds);
				_currentPath = path?.AsAndroidPath(scaleX: density, scaleY: density);
				_lastPathSize = newSize;
			}

			return _currentPath;
		}

		public override ViewStates Visibility
		{
			get => base.Visibility;
			set
			{
				base.Visibility = value;

				if (value == ViewStates.Visible)
				{
					RestoreChildrenVisibility();
				}
			}
		}

		internal virtual void RestoreChildrenVisibility()
		{
			for (int n = 0; n < ChildCount; n++)
			{
				var child = GetChildAt(n);
				child.Visibility = ViewStates.Visible;
			}
		}

		internal static void SetupContainer(AView platformView, Context context, AView containerView, Action<AView> setWrapperView, Func<Context, WrapperView> createWrapperView = null)
		{
			if (context == null || platformView == null || containerView != null)
				return;

			var oldParent = (ViewGroup)platformView.Parent;

			var oldIndex = oldParent?.IndexOfChild(platformView);
			oldParent?.RemoveView(platformView);

			containerView = createWrapperView?.Invoke(context) ?? new WrapperView(context);
			setWrapperView.Invoke(containerView);

			if (containerView is WrapperView wrapper && platformView is ContentViewGroup { CrossPlatformLayout: IBorderView } border)
				wrapper._wrappedBorder = border;

			// Transfer any existing transforms from the inner view to the wrapper
			// This handles the case where transforms were set before Shadow was added
			TransferTransformsPropertyValues(platformView, containerView, resetSource: true);

			((ViewGroup)containerView).AddView(platformView);

			if (oldIndex is int idx && idx >= 0)
				oldParent?.AddView(containerView, idx);
			else
				oldParent?.AddView(containerView);
		}

		internal static void RemoveContainer(AView platformView, Context context, AView containerView, Action clearWrapperView)
		{
			if (context == null || platformView == null || containerView == null || platformView.Parent != containerView)
			{
				CleanupContainerView(containerView, clearWrapperView);
				return;
			}

			var oldParent = (ViewGroup)containerView.Parent;

			var oldIndex = oldParent?.IndexOfChild(containerView);
			oldParent?.RemoveView(containerView);

			TransferTransformsPropertyValues(containerView, platformView, resetSource: false);
			CleanupContainerView(containerView, clearWrapperView);

			if (oldIndex is int idx && idx >= 0)
				oldParent?.AddView(platformView, idx);
			else
				oldParent?.AddView(platformView);

			void CleanupContainerView(AView containerView, Action clearWrapperView)
			{
				if (containerView is WrapperView wrapper)
				{
					wrapper._wrappedBorder?.SetTranslucentWrapper(false);
					wrapper._wrappedBorder = null;
				}

				if (containerView is ViewGroup vg)
					vg.RemoveAllViews();

				clearWrapperView.Invoke();
			}
		}

		internal void UpdateBorderOpacityLayer(float opacity)
		{
			// Group the Border's fill and stroke without clipping the wrapper's overflowing shadow.
			_wrappedBorder?.SetTranslucentWrapper(opacity > 0 && opacity < 1);
		}

		internal void ScheduleInvalidate()
		{
			// Unlike Post(Action), this creates no managed Runnable peer (and its JNI global reference) per call.
			PostInvalidateOnAnimation();
		}

		static void TransferTransformsPropertyValues(AView sourceView, AView targetView, bool resetSource)
		{
			targetView.TranslationX = sourceView.TranslationX;
			targetView.TranslationY = sourceView.TranslationY;
			targetView.ScaleX = sourceView.ScaleX;
			targetView.ScaleY = sourceView.ScaleY;
			targetView.Rotation = sourceView.Rotation;
			targetView.RotationX = sourceView.RotationX;
			targetView.RotationY = sourceView.RotationY;
			targetView.PivotX = sourceView.PivotX;
			targetView.PivotY = sourceView.PivotY;

			// Reset source to defaults if requested (needed when adding container, not when removing)
			if (resetSource)
			{
				sourceView.ResetTransform();
			}
		}
	}
}
