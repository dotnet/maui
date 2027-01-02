using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using WinPoint = Windows.Foundation.Point;
using MauiPoint = Microsoft.Maui.Graphics.Point;

namespace Microsoft.Maui.Controls.Platform
{
	class LongPressGestureHandler : IDisposable
	{
		readonly IPlatformViewHandler _handler;
		readonly Dictionary<LongPressGestureRecognizer, DispatcherTimer> _timers = new();
		WinPoint _startPosition;
		readonly HashSet<LongPressGestureRecognizer> _firedRecognizers = new();

		readonly PointerEventHandler _pointerPressedHandler;
		readonly PointerEventHandler _pointerReleasedHandler;
		readonly PointerEventHandler _pointerCanceledHandler;
		readonly PointerEventHandler _pointerMovedHandler;
		FrameworkElement? _subscribedContainer;

		public LongPressGestureHandler(IPlatformViewHandler handler)
		{
			_handler = handler;
			_pointerPressedHandler = OnPointerPressed;
			_pointerReleasedHandler = OnPointerReleased;
			_pointerCanceledHandler = OnPointerCanceled;
			_pointerMovedHandler = OnPointerMoved;
		}

		public void SubscribeEvents()
		{
			var container = GetContainer();
			if (container == null)
				return;

			if (_subscribedContainer == container)
				return;

			UnsubscribeEvents();

			// Controls such as Button mark pointer events as handled internally,
			// so handledEventsToo is required for the long press to be detected.
			container.AddHandler(UIElement.PointerPressedEvent, _pointerPressedHandler, true);
			container.AddHandler(UIElement.PointerReleasedEvent, _pointerReleasedHandler, true);
			container.AddHandler(UIElement.PointerCanceledEvent, _pointerCanceledHandler, true);
			container.AddHandler(UIElement.PointerMovedEvent, _pointerMovedHandler, true);
			_subscribedContainer = container;
		}

		public void UnsubscribeEvents()
		{
			var container = _subscribedContainer;
			if (container != null)
			{
				container.RemoveHandler(UIElement.PointerPressedEvent, _pointerPressedHandler);
				container.RemoveHandler(UIElement.PointerReleasedEvent, _pointerReleasedHandler);
				container.RemoveHandler(UIElement.PointerCanceledEvent, _pointerCanceledHandler);
				container.RemoveHandler(UIElement.PointerMovedEvent, _pointerMovedHandler);
				_subscribedContainer = null;
			}
			CancelTimers();
		}

		FrameworkElement? GetContainer() => 
			(_handler.ContainerView ?? _handler.PlatformView) as FrameworkElement;

		View? GetView() => _handler.VirtualView as View;

		void OnPointerPressed(object sender, PointerRoutedEventArgs e)
		{
			var view = GetView();
			if (view == null)
				return;

			var container = GetContainer();
			if (container == null)
				return;

			// Cancel any existing timers from a previous press before starting new ones
			CancelTimers();

			var pointerPoint = e.GetCurrentPoint(container);
			_startPosition = pointerPoint.Position;
			_firedRecognizers.Clear();

			Func<IElement?, MauiPoint?>? getPosition = null;
			if (container.XamlRoot is { Content: UIElement rootContent } xamlRoot)
			{
				var windowPoint = container.TransformToVisual(rootContent).TransformPoint(_startPosition);
				WinPoint? sourcePoint = null;
				if (_handler.PlatformView is UIElement sourcePlatformView &&
					ReferenceEquals(sourcePlatformView.XamlRoot, xamlRoot))
				{
					sourcePoint = container.TransformToVisual(sourcePlatformView).TransformPoint(_startPosition);
				}

				getPosition = CreatePositionLookup(_handler, windowPoint, sourcePoint, xamlRoot, rootContent);
			}

			StartTimers(view, getPosition);

			// Don't set e.Handled - allow other gesture handlers to process
		}

		void OnPointerMoved(object sender, PointerRoutedEventArgs e)
		{
			var view = GetView();
			if (view == null)
				return;

			var recognizers = view.GestureRecognizers;
			if (recognizers == null)
				return;

			var container = GetContainer();
			if (container == null)
				return;

			var pointerPoint = e.GetCurrentPoint(container);
			var currentPos = pointerPoint.Position;
			var deltaX = Math.Abs(currentPos.X - _startPosition.X);
			var deltaY = Math.Abs(currentPos.Y - _startPosition.Y);

			foreach (var recognizer in recognizers.ToList())
			{
				if (recognizer is LongPressGestureRecognizer longPress)
				{
					if (deltaX > longPress.AllowableMovement || deltaY > longPress.AllowableMovement)
					{
						CancelTimer(longPress);
					}
				}
			}

			// Don't set e.Handled - allow scrolling/panning to work
		}

		void OnPointerReleased(object sender, PointerRoutedEventArgs e)
		{
			CancelTimers();
		}

		void OnPointerCanceled(object sender, PointerRoutedEventArgs e)
		{
			CancelTimers();
		}

		void StartTimers(View view, Func<IElement?, MauiPoint?>? getPosition)
		{
			// Snapshot recognizers to avoid collection-modified issues in timer callbacks
			var longPressRecognizers = view.GestureRecognizers.OfType<LongPressGestureRecognizer>().ToList();
			if (longPressRecognizers.Count == 0)
				return;

			// Create a separate timer for each recognizer so each fires at its own MinimumPressDuration
			foreach (var longPress in longPressRecognizers)
			{
				var duration = TimeSpan.FromMilliseconds(longPress.MinimumPressDuration);
				var recognizer = longPress;

				var timer = new DispatcherTimer();
				timer.Interval = duration;
				timer.Tick += (s, e) =>
				{
					// Stop this individual timer immediately
					((DispatcherTimer)s!).Stop();

					if (!_firedRecognizers.Add(recognizer))
						return;

					recognizer.SendLongPressed(view, getPosition);
					recognizer.SendLongPressing(view, GestureStatus.Completed, getPosition);
				};
				timer.Start();
				_timers[longPress] = timer;
			}
		}

		static Func<IElement?, MauiPoint?> CreatePositionLookup(
			IPlatformViewHandler handler,
			WinPoint windowPoint,
			WinPoint? sourcePoint,
			XamlRoot xamlRoot,
			UIElement rootContent)
		{
			var handlerReference = new WeakReference<IPlatformViewHandler>(handler);
			var rootReference = new WeakReference<XamlRoot>(xamlRoot);
			var contentReference = new WeakReference<UIElement>(rootContent);

			return relativeTo =>
			{
				if (!handlerReference.TryGetTarget(out var currentHandler) ||
					currentHandler.VirtualView is not View ||
					(currentHandler.ContainerView ?? currentHandler.PlatformView) is not FrameworkElement container ||
					container.XamlRoot is not { Content: UIElement currentContent } currentRoot ||
					!rootReference.TryGetTarget(out var originalRoot) ||
					!ReferenceEquals(currentRoot, originalRoot) ||
					!contentReference.TryGetTarget(out var originalContent) ||
					!ReferenceEquals(currentContent, originalContent))
				{
					return null;
				}

				if (relativeTo is null)
				{
					return new MauiPoint(windowPoint.X, windowPoint.Y);
				}

				if (ReferenceEquals(relativeTo, currentHandler.VirtualView))
				{
					return sourcePoint is { } sourcePosition
						? new MauiPoint(sourcePosition.X, sourcePosition.Y)
						: null;
				}

				if (relativeTo.Handler?.PlatformView is not UIElement element ||
					!ReferenceEquals(element.XamlRoot, currentRoot))
				{
					return null;
				}

				var point = currentContent.TransformToVisual(element).TransformPoint(windowPoint);
				return new MauiPoint(point.X, point.Y);
			};
		}

		void CancelTimer(LongPressGestureRecognizer recognizer)
		{
			if (_timers.TryGetValue(recognizer, out var timer))
			{
				timer.Stop();
				_timers.Remove(recognizer);
			}
			_firedRecognizers.Remove(recognizer);
		}

		void CancelTimers()
		{
			foreach (var timer in _timers.Values)
			{
				timer.Stop();
			}
			_timers.Clear();
			_firedRecognizers.Clear();
		}

		public void Dispose()
		{
			UnsubscribeEvents();
			CancelTimers();
		}
	}
}
