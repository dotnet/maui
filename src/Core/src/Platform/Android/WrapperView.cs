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

			if (ChildCount == 0 || GetChildAt(0) is not AView child)
				return;

			var widthMeasureSpec = MeasureSpecMode.Exactly.MakeMeasureSpec(right - left);
			var heightMeasureSpec = MeasureSpecMode.Exactly.MakeMeasureSpec(bottom - top);

			child.Measure(widthMeasureSpec, heightMeasureSpec);
			child.Layout(0, 0, child.MeasuredWidth, child.MeasuredHeight);
			_borderView?.Layout(0, 0, child.MeasuredWidth, child.MeasuredHeight);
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
			if (Shadow?.Paint is { } shadowPaint)
			{
				var context = Context;
				var shadowOpacity = Shadow.Opacity;
				float radius = context.ToPixels(Shadow.Radius);
				float offsetX = context.ToPixels(Shadow.Offset.X);
				float offsetY = context.ToPixels(Shadow.Offset.Y);

				switch (shadowPaint)
				{
					case SolidPaint solidPaint:
						// If the alpha is set in the color value, the shadow transparency is applied based on that alpha. 
						// If the Opacity property is set directly, the shadow transparency is applied based on the Opacity. 
						// If both values are provided, the color alpha is combined with the Opacity to apply a unified transparency effect to the shadow, ensuring consistent behavior across platforms.
						SetSolidShadow(radius, offsetX, offsetY, solidPaint.Color.WithAlpha(solidPaint.Color.Alpha * shadowOpacity)
							.ToPlatform()
							.ToArgb());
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
