#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using Android.Views;
using Microsoft.Maui.Graphics;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Platform
{
	internal class LongPressGestureHandler
	{
		readonly Func<IViewHandler> _handlerGetter;
		readonly Func<View> _viewGetter;
		bool _cancelButtonClickOnRelease;

		public LongPressGestureHandler(Func<IViewHandler> handlerGetter, Func<View> viewGetter)
		{
			_handlerGetter = handlerGetter ?? throw new ArgumentNullException(nameof(handlerGetter));
			_viewGetter = viewGetter ?? throw new ArgumentNullException(nameof(viewGetter));
		}

		internal bool IsPlatformViewClickable =>
			(_handlerGetter()?.PlatformView as global::Android.Views.View)?.Clickable ?? false;

		public bool HasAnyGestures()
		{
			var view = _viewGetter();
			return view?.GestureRecognizersOrEmpty.OfType<LongPressGestureRecognizer>().Any() ?? false;
		}

		public IEnumerable<LongPressGestureRecognizer> LongPressGestureRecognizers()
		{
			var view = _viewGetter();
			return view?.GestureRecognizersOrEmpty.OfType<LongPressGestureRecognizer>() ?? Enumerable.Empty<LongPressGestureRecognizer>();
		}

		internal bool HasPendingButtonClickCancellation => _cancelButtonClickOnRelease;

		internal void UpdatePendingButtonClick(MotionEvent e)
		{
			if (!_cancelButtonClickOnRelease ||
				e.ActionMasked is not (MotionEventActions.Down or MotionEventActions.Up or MotionEventActions.Cancel))
			{
				return;
			}

			_cancelButtonClickOnRelease = false;
			if (e.ActionMasked == MotionEventActions.Up && _handlerGetter()?.PlatformView is AView platformView)
			{
				// Cancel the native click at release so pressed feedback stays visible during the hold.
				using var cancelEvent = MotionEvent.Obtain(e);
				if (cancelEvent is not null)
				{
					cancelEvent.Action = MotionEventActions.Cancel;
					platformView.OnTouchEvent(cancelEvent);
				}
			}
		}

		public void OnLongPress(MotionEvent e)
		{
			var view = _viewGetter();
			if (view == null)
				return;

			_cancelButtonClickOnRelease = view is IButton && HasAnyGestures();

			var context = view.Handler?.MauiContext?.Context;
			var localPosition = new Point(e.GetX(), e.GetY());
			var rawPosition = new Point(e.RawX, e.RawY);
			Func<IElement, Point?> getPosition = (relativeTo) =>
				MotionEventExtensions.CalculatePositionFromSnapshot(context, view, relativeTo, localPosition, rawPosition);

			foreach (var recognizer in LongPressGestureRecognizers())
			{
				// Android's native GestureDetector uses system default long press timeout
				// (typically 400ms from ViewConfiguration.getLongPressTimeout()).
				// The MinimumPressDuration property is ignored on Android due to platform limitations.
				recognizer.SendLongPressed(view, getPosition);
				recognizer.SendLongPressing(view, GestureStatus.Completed, getPosition);
			}
		}
	}
}
