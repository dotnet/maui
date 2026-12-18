using System;
using System.Diagnostics.CodeAnalysis;
using CoreAnimation;
using CoreGraphics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using ObjCRuntime;
using UIKit;
using static Microsoft.Maui.Primitives.Dimension;

namespace Microsoft.Maui.Platform
{
	public partial class WrapperView : UIView, IDisposable, IUIViewLifeCycleEvents, ICrossPlatformLayoutBacking, IPlatformMeasureInvalidationController
	{
		bool _invalidateParentWhenMovedToWindow;
		WeakReference<ICrossPlatformLayout>? _crossPlatformLayoutReference;

		ICrossPlatformLayout? ICrossPlatformLayoutBacking.CrossPlatformLayout
		{
			get => _crossPlatformLayoutReference != null && _crossPlatformLayoutReference.TryGetTarget(out var v) ? v : null;
			set => _crossPlatformLayoutReference = value == null ? null : new WeakReference<ICrossPlatformLayout>(value);
		}

		internal ICrossPlatformLayout? CrossPlatformLayout
		{
			get => ((ICrossPlatformLayoutBacking)this).CrossPlatformLayout;
			set => ((ICrossPlatformLayoutBacking)this).CrossPlatformLayout = value;
		}

		double _lastMeasureHeight = double.NaN;
		double _lastMeasureWidth = double.NaN;

		CAShapeLayer? _maskLayer;
		CAShapeLayer? _backgroundMaskLayer;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "_borderView is a SubView")]
		UIView? _borderView;

		// Measure and layout run for every wrapped view on every pass; reading Subviews marshals
		// a new NSArray each time, so the first subview is cached until the subview list changes.
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "_firstSubview is a SubView")]
		UIView? _firstSubview;
		bool _isFirstSubviewValid;

		public WrapperView()
		{
		}

		private protected WrapperView(NativeHandle handle)
			: base(handle)
		{
		}

		public WrapperView(CGRect frame)
			: base(frame)
		{
		}

		internal bool IsMeasureValid(double widthConstraint, double heightConstraint)
		{
			// Check the last constraints this View was measured with; if they're the same,
			// then the current measure info is already correct and we don't need to repeat it
			return heightConstraint == _lastMeasureHeight && widthConstraint == _lastMeasureWidth;
		}

		internal void CacheMeasureConstraints(double widthConstraint, double heightConstraint)
		{
			_lastMeasureWidth = widthConstraint;
			_lastMeasureHeight = heightConstraint;
		}

		CAShapeLayer? MaskLayer
		{
			get => _maskLayer;
			set
			{
				var layer = GetContentLayer();

				if (layer is not null && _maskLayer is not null)
					layer.Mask = null;

				_maskLayer = value;

				if (layer is not null)
					layer.Mask = value;
			}
		}

		CAShapeLayer? BackgroundMaskLayer
		{
			get => _backgroundMaskLayer;
			set
			{
				var backgroundLayer = GetBackgroundLayer();

				if (backgroundLayer is not null && _backgroundMaskLayer is not null)
					backgroundLayer.Mask = null;

				_backgroundMaskLayer = value;

				if (backgroundLayer is not null)
					backgroundLayer.Mask = value;
			}
		}

		UIView? FirstSubview
		{
			get
			{
				// WillRemoveSubview runs before the child is detached, so a read during that removal
				// could cache the outgoing view; checking its superview catches that cheaply.
				if (!_isFirstSubviewValid || (_firstSubview is not null && _firstSubview.Superview != this))
				{
					var subviews = Subviews;
					_firstSubview = subviews.Length == 0 ? null : subviews[0];
					_isFirstSubviewValid = true;
				}

				return _firstSubview;
			}
		}

		void InvalidateFirstSubview()
		{
			_firstSubview = null;
			_isFirstSubviewValid = false;
		}

		public override void SubviewAdded(UIView uiview)
		{
			InvalidateFirstSubview();
			base.SubviewAdded(uiview);
		}

		public override void WillRemoveSubview(UIView uiview)
		{
			InvalidateFirstSubview();
			base.WillRemoveSubview(uiview);
		}

		/// <inheritdoc/>
		/// <remarks>A passive clip wrapper or retained stock wrapper preserves its content view's pass-through behavior.</remarks>
		public override UIView? HitTest(CGPoint point, UIEvent? uievent)
		{
			var hitView = base.HitTest(point, uievent);
			if (hitView is not null && Equals(hitView) &&
				Shadow is null && Border is null &&
				FirstSubview is ContentView { ShouldPassThroughSelfHit: true } &&
				(Clip is not null || GetType() == typeof(WrapperView)) &&
				BackgroundColor is null &&
				GestureRecognizers is not { Length: > 0 } &&
				Interactions is not { Length: > 0 })
			{
				return null;
			}

			return hitView;
		}

		public override void LayoutSubviews()
		{
			base.LayoutSubviews();

			var child = FirstSubview;
			if (child is null)
				return;

			if (_borderView is not null)
			{
				BringSubviewToFront(_borderView);
				// Reordering doesn't notify SubviewAdded/WillRemoveSubview.
				InvalidateFirstSubview();
			}

			if (child is MauiShapeView { RenderingBounds: { } renderingBounds })
			{
				var x = child.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft
					? Bounds.Width - renderingBounds.Right
					: renderingBounds.Left;
				child.Frame = new CGRect(x, renderingBounds.Top, renderingBounds.Width, renderingBounds.Height);
			}
			else
			{
				child.Frame = Bounds;
			}

			if (BackgroundMaskLayer is not null)
				BackgroundMaskLayer.Frame = Bounds;

			if (_borderView is not null)
				_borderView.Frame = Bounds;

			SetClip();
			SetBorder();

			var boundWidth = Bounds.Width;
			var boundHeight = Bounds.Height;

			if (!IsMeasureValid(boundWidth, boundHeight))
			{
				CrossPlatformLayout?.CrossPlatformMeasure(boundWidth, boundHeight);
				CacheMeasureConstraints(boundWidth, boundHeight);
			}

			CrossPlatformLayout?.CrossPlatformArrange(Bounds.ToRectangle());
		}

		internal void Disconnect()
		{
			MaskLayer = null;
			BackgroundMaskLayer = null;
			_borderView?.RemoveFromSuperview();
		}


		// TODO obsolete or delete this for NET9
		public new void Dispose()
		{
			Disconnect();
			base.Dispose();
		}

		public override CGSize SizeThatFits(CGSize size)
		{
			var child = FirstSubview;
			CGSize returnSize;

			if (child is null)
			{
				returnSize = base.SizeThatFits(size);
			}

			else
			{

				// Calling SizeThatFits on an ImageView always returns the image's dimensions, so we need to call the extension method
				// This also affects ImageButtons
				if (child is UIImageView imageView)
				{
					returnSize = imageView.SizeThatFitsImage(size);
				}
				else if (CrossPlatformLayout is not null)
				{
					returnSize = CrossPlatformLayout.CrossPlatformMeasure(size.Width, size.Height).ToCGSize();
				}
				else if (child is UIButton imageButton && imageButton.ImageView?.Image is not null && imageButton.CurrentTitle is null)
				{
					returnSize = imageButton.ImageView.SizeThatFitsImage(size);
				}
				else
				{
					returnSize = child.SizeThatFits(size);
				}
			}

			CacheMeasureConstraints(size.Width, size.Height);
			return returnSize;
		}

		internal CGSize SizeThatFitsWrapper(CGSize originalSpec, double virtualViewWidth, double virtualViewHeight, IView view)
		{
			var child = FirstSubview;
			CGSize returnSize;
			var widthConstraint = IsExplicitSet(virtualViewWidth) ? virtualViewWidth : originalSpec.Width;
			var heightConstraint = IsExplicitSet(virtualViewHeight) ? virtualViewHeight : originalSpec.Height;
			var button = view.Handler is IButtonHandler && CrossPlatformLayout is not null ? child as UIButton : null;
			var imageBeforeMeasure = button?.CurrentImage;

			if (imageBeforeMeasure is not null)
			{
				// Fit the image to the resolved desired-size constraints. LayoutSubviews still uses actual bounds.
				widthConstraint = ViewHandlerExtensions.ResolveConstraints(widthConstraint, virtualViewWidth, view.MinimumWidth, view.MaximumWidth);
				heightConstraint = ViewHandlerExtensions.ResolveConstraints(heightConstraint, virtualViewHeight, view.MinimumHeight, view.MaximumHeight);
			}

			if (child is null)
			{
				returnSize = base.SizeThatFits(originalSpec);
			}

			else
			{

				if (child is UIImageView || (child is UIButton imageButton && imageButton.ImageView?.Image is not null && imageButton.CurrentTitle is null))
				{
					if (CrossPlatformLayout is not null)
					{
						returnSize = CrossPlatformLayout.CrossPlatformMeasure(widthConstraint, heightConstraint);
					}
					else
					{
						returnSize = SizeThatFits(new CGSize(widthConstraint, heightConstraint));
					}
				}

				else if (CrossPlatformLayout is not null)
				{
					returnSize = CrossPlatformLayout.CrossPlatformMeasure(widthConstraint, heightConstraint);
				}
				else
				{
					returnSize = SizeThatFits(originalSpec);
				}
			}

			CacheMeasureConstraints(widthConstraint, heightConstraint);

			// Measuring can resize the live image even when arranging won't change our bounds.
			if (imageBeforeMeasure is not null && imageBeforeMeasure != button?.CurrentImage)
				SetNeedsLayout();

			return returnSize;
		}

		partial void ClipChanged()
		{
			SetClip();
		}

		partial void BorderChanged() => SetBorder();

		void InvalidateConstraintsCache()
		{
			_lastMeasureWidth = double.NaN;
			_lastMeasureHeight = double.NaN;
		}

		void SetClip()
		{
			var clip = Clip;
			var mask = MaskLayer;
			var backgroundMask = BackgroundMaskLayer;

			if (mask is null && clip is null)
			{
				return;
			}

			if (clip is null)
			{
				MaskLayer = null;
				BackgroundMaskLayer = null;
				return;
			}

			var frame = Frame;
			var bounds = new RectF(0, 0, (float)frame.Width, (float)frame.Height);
			var path = clip.PathForBounds(bounds);
			var nativePath = path.AsCGPath();

			mask ??= MaskLayer = new StaticCAShapeLayer();
			mask.Path = nativePath;
			if (FirstSubview is MauiShapeView { RenderingBounds: not null } shapeView)
			{
				// The clip stays in wrapper coordinates even though the mask is on the drawing child.
				var childFrame = shapeView.Frame;
				mask.Frame = new CGRect(Bounds.X - childFrame.X, Bounds.Y - childFrame.Y, Bounds.Width, Bounds.Height);
			}
			else
			{
				mask.Frame = Bounds;
			}

			var backgroundLayer = GetBackgroundLayer();

			// We wrap some controls for certain visual effects like applying background gradient etc.
			// For this reason, we have to clip the background layer as well if it exists.
			if (backgroundLayer is null)
			{
				return;
			}

			backgroundMask ??= BackgroundMaskLayer = new StaticCAShapeLayer();
			backgroundMask.Path = nativePath;
		}

		void SetBorder()
		{
			if (Border == null)
			{
				_borderView?.RemoveFromSuperview();
				return;
			}

			if (_borderView is null)
			{
				AddSubview(_borderView = new UIView(Bounds) { UserInteractionEnabled = false });
			}

			_borderView.UpdateMauiCALayer(Border);
		}

		CALayer? GetContentLayer() => FirstSubview?.Layer;

		CALayer? GetBackgroundLayer()
		{
			var sublayers = Layer?.Sublayers;
			if (sublayers is null)
				return null;

			foreach (var subLayer in sublayers)
				if (subLayer.Name == ViewExtensions.BackgroundLayerName)
					return subLayer;

			return null;
		}

		void IPlatformMeasureInvalidationController.InvalidateAncestorsMeasuresWhenMovedToWindow()
		{
			_invalidateParentWhenMovedToWindow = true;
		}

		bool IPlatformMeasureInvalidationController.InvalidateMeasure(bool isPropagating)
		{
			InvalidateConstraintsCache();
			SetNeedsLayout();
			return true;
		}

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = IUIViewLifeCycleEvents.UnconditionalSuppressMessage)]
		EventHandler? _movedToWindow;
		event EventHandler? IUIViewLifeCycleEvents.MovedToWindow
		{
			remove => _movedToWindow -= value;
			add => _movedToWindow += value;
		}

		public override void MovedToWindow()
		{
			base.MovedToWindow();
			_movedToWindow?.Invoke(this, EventArgs.Empty);
			if (_invalidateParentWhenMovedToWindow)
			{
				_invalidateParentWhenMovedToWindow = false;
				this.InvalidateAncestorsMeasures();
			}
		}
	}
}