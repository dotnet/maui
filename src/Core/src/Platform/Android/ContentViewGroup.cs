using System;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Runtime;
using Android.Util;
using Android.Views;
using AndroidX.Core.View;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using AView = Android.Views.View;
using Rectangle = Microsoft.Maui.Graphics.Rect;

namespace Microsoft.Maui.Platform
{
	public class ContentViewGroup : PlatformContentViewGroup, ICrossPlatformLayoutBacking, IVisualTreeElementProvidable, IHandleWindowInsets
	{
		// When alpha < 1 and HasOverlappingRendering is true, Android renders into an
		// offscreen buffer bounded by the view's own dimensions, clipping overflowing
		// children. For ordinary content views, avoid this implicit clip by allowing Android
		// to apply alpha per draw. Borders already clip their content and need group opacity
		// so overlapping fill and stroke don't blend separately.
		public override bool HasOverlappingRendering =>
			(CrossPlatformLayout is IBorderView || Alpha >= 1.0f) && base.HasOverlappingRendering;

		IBorderStroke? _clip;
		IShape? _clipShape;
		int _clipShapeVersion;
		double _clipStrokeThickness;
		bool _hasManagedClip;
		bool _hasTranslucentWrapper;
		bool _hasHardwareLayer;
		bool _isUpdatingHardwareLayer;
		bool _isLayerTypeSetByApp;
		readonly Context _context;
		bool _didSafeAreaEdgeConfigurationChange = true;
		bool _isInsetListenerSet;

		public ContentViewGroup(Context context) : base(context)
		{
			_context = context;
		}

		public ContentViewGroup(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
		{
			var context = Context;
			ArgumentNullException.ThrowIfNull(context);
			_context = context;
		}

		public ContentViewGroup(Context context, IAttributeSet attrs) : base(context, attrs)
		{
			_context = context;
		}

		public ContentViewGroup(Context context, IAttributeSet attrs, int defStyleAttr) : base(context, attrs, defStyleAttr)
		{
			_context = context;
		}

		public ContentViewGroup(Context context, IAttributeSet attrs, int defStyleAttr, int defStyleRes) : base(context, attrs, defStyleAttr, defStyleRes)
		{
			_context = context;
		}

		protected override void OnAttachedToWindow()
		{
			base.OnAttachedToWindow();
			PlatformFocusTracker.OnAttachedToWindow(this);

			// If we're inside a ScrollView, we don't need to set the global listener
			// ScrollViews handle their own insets
			if (Parent is not MauiScrollView)
			{
				_isInsetListenerSet = MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(this, _context);
			}
		}

		protected override void OnFocusChanged(bool gainFocus, FocusSearchDirection direction, global::Android.Graphics.Rect? previouslyFocusedRect)
		{
			var notifyBeforeNative = PlatformFocusTracker.NotifyBeforeNativeFocusCallback(gainFocus);
			if (notifyBeforeNative)
				PlatformFocusTracker.OnFocusChanged(this, gainFocus);

			base.OnFocusChanged(gainFocus, direction, previouslyFocusedRect);

			if (!notifyBeforeNative && !PlatformFocusTracker.HasWindowFocusObserver(this))
				PlatformFocusTracker.OnFocusChanged(this, gainFocus);
		}

		protected override void OnDetachedFromWindow()
		{
			base.OnDetachedFromWindow();
			if (_isInsetListenerSet)
				MauiWindowInsetListenerExtensions.RemoveMauiWindowInsetListener(this, _context);
			_didSafeAreaEdgeConfigurationChange = true;
			_isInsetListenerSet = false;
		}

		public ICrossPlatformLayout? CrossPlatformLayout
		{
			get; set;
		}

		Graphics.Size CrossPlatformMeasure(double widthConstraint, double heightConstraint)
		{
			return CrossPlatformLayout?.CrossPlatformMeasure(widthConstraint, heightConstraint) ?? Graphics.Size.Zero;
		}

		Graphics.Size CrossPlatformArrange(Graphics.Rect bounds)
		{
			return CrossPlatformLayout?.CrossPlatformArrange(bounds) ?? Graphics.Size.Zero;
		}

		protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
		{
			if (CrossPlatformLayout is null)
			{
				base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
				return;
			}

			var deviceIndependentWidth = widthMeasureSpec.ToDouble(_context);
			var deviceIndependentHeight = heightMeasureSpec.ToDouble(_context);

			// Account for padding in available space
			var paddingLeft = _context.FromPixels(PaddingLeft);
			var paddingTop = _context.FromPixels(PaddingTop);
			var paddingRight = _context.FromPixels(PaddingRight);
			var paddingBottom = _context.FromPixels(PaddingBottom);

			var availableWidth = Math.Max(0, deviceIndependentWidth - paddingLeft - paddingRight);
			var availableHeight = Math.Max(0, deviceIndependentHeight - paddingTop - paddingBottom);

			var widthMode = MeasureSpecExtensions.GetMode(widthMeasureSpec);
			var heightMode = MeasureSpecExtensions.GetMode(heightMeasureSpec);
			var measure = CrossPlatformMeasure(availableWidth, availableHeight);

			// If the measure spec was exact, we should return the explicit size value, even if the content
			// measure came out to a different size
			var width = widthMode == MeasureSpecMode.Exactly ? deviceIndependentWidth : measure.Width + paddingLeft + paddingRight;
			var height = heightMode == MeasureSpecMode.Exactly ? deviceIndependentHeight : measure.Height + paddingTop + paddingBottom;

			var platformWidth = _context.ToPixels(width);
			var platformHeight = _context.ToPixels(height);

			// Minimum values win over everything
			platformWidth = Math.Max(MinimumWidth, platformWidth);
			platformHeight = Math.Max(MinimumHeight, platformHeight);

			SetMeasuredDimension((int)platformWidth, (int)platformHeight);
		}

		protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
		{
			var layout = CrossPlatformLayout;
			if (layout is null)
			{
				return;
			}

			if (layout is IView { Handler: IPageHandler handler } page)
			{
				var transformView = handler.ContainerView as AView ?? this;
				transformView.UpdateAnchorX(page);
				transformView.UpdateAnchorY(page);
			}

			var destination = _context.ToCrossPlatformRectInReferenceFrame(left, top, right, bottom);

			// Account for padding in layout bounds
			var paddingLeft = _context.FromPixels(PaddingLeft);
			var paddingTop = _context.FromPixels(PaddingTop);
			var paddingRight = _context.FromPixels(PaddingRight);
			var paddingBottom = _context.FromPixels(PaddingBottom);

			destination = new Rectangle(
				destination.X + paddingLeft,
				destination.Y + paddingTop,
				Math.Max(0, destination.Width - paddingLeft - paddingRight),
				Math.Max(0, destination.Height - paddingTop - paddingBottom));

			CrossPlatformArrange(destination);

			// Overlap-based padding otherwise stays stale after a safe-area view resizes. See #36269.
			if (_isInsetListenerSet &&
				(_didSafeAreaEdgeConfigurationChange ||
					(changed && SafeAreaExtensions.ShouldReapplyInsetsForResize(CrossPlatformLayout, this))))
			{
				ViewCompat.RequestApplyInsets(this);
				_didSafeAreaEdgeConfigurationChange = false;
			}
		}

		protected override void OnConfigurationChanged(Configuration? newConfig)
		{
			base.OnConfigurationChanged(newConfig);

			MauiWindowInsetListener.FindListenerForView(this)?.ResetView(this);
			_didSafeAreaEdgeConfigurationChange = true;
		}

		/// <summary>
		/// Marks that the SafeAreaEdges configuration for this view (or its associated virtual view)
		/// has changed and that window insets should be re-applied on the next layout pass.
		/// </summary>
		internal void MarkSafeAreaEdgeConfigurationChanged()
		{
			_isInsetListenerSet = MauiWindowInsetListenerExtensions.RefreshMauiWindowInsetListener(this, _context);
			_didSafeAreaEdgeConfigurationChange = true;
			// Ensure a layout pass so that OnLayout will trigger InvalidateWindowInsets
			RequestLayout();
		}

		internal IBorderStroke? Clip
		{
			get => _clip;
			set
			{
				var shape = value?.Shape;
				var strokeThickness = value?.StrokeThickness ?? 0;
				var versionedShape = shape as IVersionedShape;

				// Avoid rebuilding the clip when a recycled view is bound to an unchanged border
				if (value == _clip && shape == _clipShape && strokeThickness == _clipStrokeThickness &&
					(value is null || (versionedShape is not null && versionedShape.Version == _clipShapeVersion)))
				{
					return;
				}

				_clip = value;
				_clipShape = shape;
				_clipShapeVersion = versionedShape?.Version ?? 0;
				_clipStrokeThickness = strokeThickness;

				float density = _context.GetDisplayDensity();
				var kind = shape.GetNativeShape(density, out var cornerRadius, out var shapeStrokeThickness);

				// NOTE: calls Invalidate()
				SetClipShape(value is not null, (int)kind, (float)(strokeThickness * density), cornerRadius, shapeStrokeThickness, versionedShape is not null);

				_hasManagedClip = shape is not null && kind == NativeShapeKind.None;
				UpdateHardwareLayer();
			}
		}

		/// <summary>
		/// Gets or sets whether a hardware layer is used while the clip path is built in .NET,
		/// so the path isn't rebuilt each time the view is invalidated.
		/// </summary>
		internal bool UseHardwareLayerForManagedClip { get; set; }

		internal void SetTranslucentWrapper(bool value)
		{
			if (value == _hasTranslucentWrapper)
				return;

			_hasTranslucentWrapper = value;
			UpdateHardwareLayer();
		}

		public override void SetLayerType(LayerType layerType, global::Android.Graphics.Paint? paint)
		{
			if (!_isUpdatingHardwareLayer)
				_isLayerTypeSetByApp = true;

			base.SetLayerType(layerType, paint);
		}

		void UpdateHardwareLayer()
		{
			// A layer type set by the app takes precedence over the layer MAUI would use for the clip or opacity
			if (_isLayerTypeSetByApp)
				return;

			var useHardwareLayer = _hasTranslucentWrapper || (UseHardwareLayerForManagedClip && _hasManagedClip);
			if (useHardwareLayer == _hasHardwareLayer)
			{
				return;
			}

			_hasHardwareLayer = useHardwareLayer;
			_isUpdatingHardwareLayer = true;
			try
			{
				SetLayerType(useHardwareLayer ? LayerType.Hardware : LayerType.None, null);
			}
			finally
			{
				_isUpdatingHardwareLayer = false;
			}
		}

		protected override Path? GetClipPath(int width, int height)
		{
			if (Clip is null || Clip?.Shape is null)
				return null;

			float density = _context.GetDisplayDensity();
			float strokeThickness = (float)Clip.StrokeThickness;

			// We need to inset the content clipping by the width of the stroke on both sides
			// (top and bottom, left and right), so we remove it twice from the total width/height 
			var strokeInset = 2 * strokeThickness;
			float w = (width / density) - strokeInset;
			float h = (height / density) - strokeInset;
			float x = strokeThickness;
			float y = strokeThickness;
			IShape clipShape = Clip.Shape;

			var bounds = new Graphics.RectF(x, y, w, h);

			Path? platformPath = clipShape.ToPlatform(bounds, strokeThickness, density, innerPath: true, includeShapeStroke: true);
			return platformPath;
		}

		IVisualTreeElement? IVisualTreeElementProvidable.GetElement()
		{
			if (CrossPlatformLayout is IVisualTreeElement layoutElement &&
				layoutElement.IsThisMyPlatformView(this))
			{
				return layoutElement;
			}

			return null;
		}

		#region IHandleWindowInsets Implementation

		(int left, int top, int right, int bottom) _originalPadding;
		bool _hasStoredOriginalPadding;

		WindowInsetsCompat? IHandleWindowInsets.HandleWindowInsets(View view, WindowInsetsCompat insets)
		{
			if (CrossPlatformLayout is null || insets is null)
			{
				return insets;
			}

			if (!_hasStoredOriginalPadding)
			{
				_originalPadding = (PaddingLeft, PaddingTop, PaddingRight, PaddingBottom);
				_hasStoredOriginalPadding = true;
			}

			return SafeAreaExtensions.ApplyAdjustedSafeAreaInsetsPx(insets, CrossPlatformLayout, _context, view);
		}

		void IHandleWindowInsets.ResetWindowInsets(View view)
		{
			if (_hasStoredOriginalPadding)
			{
				SetPadding(_originalPadding.left, _originalPadding.top, _originalPadding.right, _originalPadding.bottom);
			}
		}

		#endregion
	}
}