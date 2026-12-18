using System;
using System.Collections.Generic;
using System.Text;
using Android.Content;
using Android.Views;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;

namespace Microsoft.Maui.Platform
{
	public class PlatformTouchGraphicsView : PlatformGraphicsView
	{
		const string UseLegacyRtlMirroringSwitch = "Microsoft.Maui.Platform.Android.GraphicsView.UseLegacyRtlMirroring";

		readonly bool _useLegacyRtlMirroring;
		IGraphicsView? _graphicsView;
		RectF _bounds;
		bool _gestureHandled;
		MotionEventActions? _enabledInteractionDispatchAction;
		bool _disabledByGesture;
		bool _touchSequenceStarted;
		bool _dragStarted;
		PointF[] _lastMovedViewPoints = Array.Empty<PointF>();
		float _scale = 1;
		bool _pressedContained;

		public PlatformTouchGraphicsView(Context context) : base(context)
		{
			_useLegacyRtlMirroring = AppContext.TryGetSwitch(UseLegacyRtlMirroringSwitch, out var enabled) && enabled;
		}

		// Override to use MAUI's cached density (Context.GetDisplayDensity) so that
		// dirtyRect, touch coords and _bounds stay consistent with GraphicsView.Width/Height.
		internal override float GetDisplayDensity() => Context!.GetDisplayDensity();

		// By default drawing and interaction points use the same physical coordinate system.
		internal override bool ShouldMirrorDrawing => _useLegacyRtlMirroring;

		protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
		{
			base.OnLayout(changed, left, top, right, bottom);
			if (changed)
			{
				// Cache density once per layout; reused by touch/hover events until next layout.
				_scale = GetDisplayDensity();
				var width = right - left;
				var height = bottom - top;
				_bounds = new RectF(0, 0, width / _scale, height / _scale);
			}
		}

		internal void MarkGestureHandled() => _gestureHandled = true;

		internal bool IsProcessingGestureTouch { get; set; }

		internal bool IsEnabledDuringRelease => _enabledInteractionDispatchAction == MotionEventActions.Up && _graphicsView?.IsEnabled == true;

		internal void RecordGestureEnabledChange(bool wasEnabled)
		{
			_disabledByGesture |= wasEnabled && _graphicsView?.IsEnabled == false;
		}

		public override bool DispatchTouchEvent(MotionEvent? e)
		{
			var previousGestureHandled = _gestureHandled;
			var previousEnabledInteractionDispatchAction = _enabledInteractionDispatchAction;
			var previousDisabledByGesture = _disabledByGesture;
			var previousIsProcessingGestureTouch = IsProcessingGestureTouch;
			_gestureHandled = false;
			_disabledByGesture = false;
			IsProcessingGestureTouch = false;
			try
			{
				var action = _touchSequenceStarted ? e?.ActionMasked : null;
				_enabledInteractionDispatchAction = (action is MotionEventActions.Move or MotionEventActions.Up) && _graphicsView?.IsEnabled == true
					? action
					: null;
				// Let Android dispatch native touch once, then honor MAUI's gesture claim separately.
				return base.DispatchTouchEvent(e) || _gestureHandled;
			}
			finally
			{
				_gestureHandled = previousGestureHandled;
				_enabledInteractionDispatchAction = previousEnabledInteractionDispatchAction;
				_disabledByGesture = previousDisabledByGesture;
				IsProcessingGestureTouch = previousIsProcessingGestureTouch;
			}
		}

		public override bool OnTouchEvent(MotionEvent? e)
		{
			if (e == null)
			{
				throw new ArgumentNullException(nameof(e));
			}

			var actionMasked = e.ActionMasked;
			var completesEnabledDispatch = actionMasked == MotionEventActions.Up && _touchSequenceStarted && _disabledByGesture;
			if (actionMasked is MotionEventActions.Up or MotionEventActions.Cancel)
				_touchSequenceStarted = false;

			if (_graphicsView is null || (!_graphicsView.IsEnabled && !completesEnabledDispatch))
			{
				return false;
			}

			if (actionMasked == MotionEventActions.Down)
				_touchSequenceStarted = true;

			int touchCount = e.PointerCount;
			var touchPoints = new PointF[touchCount];
			for (int i = 0; i < touchCount; i++)
			{
				touchPoints[i] = new PointF(e.GetX(i) / _scale, e.GetY(i) / _scale);
			}

			switch (actionMasked)
			{
				case MotionEventActions.Move:
					TouchesMoved(touchPoints);
					break;
				case MotionEventActions.Down:
				case MotionEventActions.PointerDown:
					TouchesBegan(touchPoints);
					break;
				case MotionEventActions.Up:
				case MotionEventActions.PointerUp:
					TouchesEnded(touchPoints);
					break;
				case MotionEventActions.Cancel:
					TouchesCanceled();
					break;
			}

			return true;

		}
		public void TouchesBegan(PointF[] points)
		{
			_dragStarted = false;
			_lastMovedViewPoints = points;
			_pressedContained = true;
			_graphicsView?.StartInteraction(points);
		}

		public void TouchesMoved(PointF[] points)
		{
			if (!_dragStarted)
			{
				if (points.Length == 1 && _lastMovedViewPoints.Length > 0)
				{
					float deltaX = _lastMovedViewPoints[0].X - points[0].X;
					float deltaY = _lastMovedViewPoints[0].Y - points[0].Y;

					if (MathF.Abs(deltaX) <= 3 && MathF.Abs(deltaY) <= 3)
						return;
				}
			}

			_lastMovedViewPoints = points;
			_dragStarted = true;
			_pressedContained = _bounds.ContainsAny(points);
			_graphicsView?.DragInteraction(points);
		}

		public void TouchesEnded(PointF[] points)
		{
			_graphicsView?.EndInteraction(points, _pressedContained);
		}

		public void TouchesCanceled()
		{
			_pressedContained = false;
			_graphicsView?.CancelInteraction();
		}

		public override bool OnHoverEvent(MotionEvent? e)
		{
			if (e == null)
			{
				throw new ArgumentNullException(nameof(e));
			}

			if (_graphicsView is null || !_graphicsView.IsEnabled)
			{
				return false;
			}

			int touchCount = e.PointerCount;
			var touchPoints = new PointF[touchCount];
			for (int i = 0; i < touchCount; i++)
			{
				touchPoints[i] = new PointF(e.GetX(i) / _scale, e.GetY(i) / _scale);
			}

			var actionMasked = e.Action & MotionEventActions.Mask;

			switch (actionMasked)
			{
				case MotionEventActions.HoverMove:
					_graphicsView?.MoveHoverInteraction(touchPoints);
					break;
				case MotionEventActions.HoverEnter:
					_graphicsView?.StartHoverInteraction(touchPoints);
					break;
				case MotionEventActions.HoverExit:
					_graphicsView?.EndHoverInteraction();
					break;
			}

			return true;
		}

		public void Connect(IGraphicsView graphicsView) => _graphicsView = graphicsView;

		public void Disconnect()
		{
			var graphicsView = _graphicsView;
			var cancelInteraction = _touchSequenceStarted && _enabledInteractionDispatchAction.HasValue && IsProcessingGestureTouch;
			_graphicsView = null;
			_touchSequenceStarted = false;
			_pressedContained = false;
			if (cancelInteraction)
				graphicsView?.CancelInteraction();
		}
	}
}
