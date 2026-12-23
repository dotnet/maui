using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Android.Content;
using Android.Views;
using AndroidX.AppCompat.Widget;
using AndroidX.Core.View;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using static Android.Views.View;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Platform
{
	class GesturePlatformManager : IGesturePlatformManager
	{
		IViewHandler? _handler;
		Lazy<ScaleGestureDetector> _scaleDetector;
		Lazy<TapAndPanGestureDetector> _tapAndPanAndSwipeDetector;
		Lazy<DragAndDropGestureHandler> _dragAndDropGestureHandler;
		Lazy<PointerGestureHandler> _pointerGestureHandler;
		LongPressGestureHandler? _longPressGestureHandler;
		bool _keepTouchListenerForPendingButtonClick;
		readonly bool _subscribeToElementChanges;
		bool _disposed;
		bool _inputTransparent;
		bool _isEnabled;
		bool? _focusableDefaultValue;
		bool? _contextClickableDefaultValue;
		GestureItemTouchListener? _recyclerViewTouchListener;
		readonly SwipeGestureHandler _childSwipeHandler;
		(float X, float Y)? _childSwipeStart;
		protected virtual VisualElement? Element => _handler?.VirtualView as VisualElement;

		View? View => Element as View;
		WeakReference<AView>? _control;

		public GesturePlatformManager(IViewHandler handler, bool subscribeToElementChanges = true)
		{
			_handler = handler;
			_subscribeToElementChanges = subscribeToElementChanges;
			// A GraphicsView handles touch on its native view, bypassing the wrapper's touch listener.
			var platformView = handler.PlatformView is PlatformTouchGraphicsView graphicsView ? graphicsView : handler.ToPlatform();
			_control = new WeakReference<AView>(platformView);
			_tapAndPanAndSwipeDetector = new Lazy<TapAndPanGestureDetector>(InitializeTapAndPanAndSwipeDetector);
			_scaleDetector = new Lazy<ScaleGestureDetector>(InitializeScaleDetector);
			_dragAndDropGestureHandler = new Lazy<DragAndDropGestureHandler>(InitializeDragAndDropHandler);
			_pointerGestureHandler = new Lazy<PointerGestureHandler>(InitializePointerHandler);
			_childSwipeHandler = new SwipeGestureHandler(() => View);
			SetupElement(null, Element);
		}

		protected virtual AView? Control
		{
			get
			{
				if (_control?.TryGetTarget(out var target) == true && target.IsAlive())
					return target;

				return null;
			}
			set
			{
				if (value != null)
					_control = new WeakReference<AView>(value);
				else
					_control = null;
			}
		}

		public bool OnTouchEvent(MotionEvent e)
		{
			if (Control == null)
			{
				return false;
			}

			_longPressGestureHandler?.UpdatePendingButtonClick(e);

			if (!_isEnabled || _inputTransparent)
			{
				return false;
			}

			if (!DetectorsValid())
			{
				return false;
			}

			var eventConsumed = false;
			if (ViewHasPinchGestures())
			{
				eventConsumed = _scaleDetector.Value.OnTouchEvent(e);
			}

			if (!ViewHasPinchGestures() || !_scaleDetector.Value.IsInProgress)
				eventConsumed = _tapAndPanAndSwipeDetector.Value.OnTouchEvent(e) || eventConsumed;

			return eventConsumed;
		}

		public void Dispose()
		{
			Dispose(true);
			GC.SuppressFinalize(this);
		}

		bool DetectorsValid()
		{
			// Make sure we're not testing for gestures on old motion events after our 
			// detectors have already been disposed

			if (_scaleDetector.IsValueCreated && _scaleDetector.Value.Handle == IntPtr.Zero)
			{
				return false;
			}

			if (_tapAndPanAndSwipeDetector.IsValueCreated && _tapAndPanAndSwipeDetector.Value.Handle == IntPtr.Zero)
			{
				return false;
			}

			return true;
		}

		DragAndDropGestureHandler InitializeDragAndDropHandler()
		{
			return new DragAndDropGestureHandler(() => View, () => Control);
		}

		PointerGestureHandler InitializePointerHandler()
		{
			return new PointerGestureHandler(() => View, () => Control);
		}

		TapAndPanGestureDetector InitializeTapAndPanAndSwipeDetector()
		{
			if (Control?.Context == null)
				throw new InvalidOperationException("Context cannot be null here");

			var context = Control.Context;
			var pointerHandler = InitializePointerHandler();
			_longPressGestureHandler = new LongPressGestureHandler(() => _handler, () => View);
			var listener = new InnerGestureListener(
				new TapGestureHandler(() => View, () =>
				{
					if (Element is View view)
						return view.GetChildElements(Point.Zero) ?? new List<GestureElement>();

					return new List<GestureElement>();
				}),
				new PanGestureHandler(() => View),
				new SwipeGestureHandler(() => View),
				InitializeDragAndDropHandler(),
				pointerHandler,
				_longPressGestureHandler,
				ViewConfiguration.Get(context)!.ScaledTouchSlop
			);

			var detector = new TapAndPanGestureDetector(context, listener);
			detector.SetPointerGestureHandler(pointerHandler);
			return detector;
		}

		ScaleGestureDetector InitializeScaleDetector()
		{
			if (Control?.Context == null)
				throw new InvalidOperationException("Context cannot be null here");

			var context = Control.Context;
			var listener = new InnerScaleListener(new PinchGestureHandler(() => View), context.FromPixels);
			var detector = new ScaleGestureDetector(context, listener, Control.Handler);
#pragma warning disable CS0618 // Type or member is obsolete
			ScaleGestureDetectorCompat.SetQuickScaleEnabled(detector, true);
#pragma warning restore CS0618 // Type or member is obsolete

			return detector;
		}

		bool ViewHasPinchGestures()
		{
			if (View is null)
				return false;

			int count = View.GestureRecognizers.Count;
			for (var i = 0; i < count; i++)
			{
				if (View.GestureRecognizers[i] is PinchGestureRecognizer)
					return true;
			}

			return false;
		}

		void SetupGestures()
		{
			if (View == null)
				return;

			var platformView = Control;

			if (platformView == null)
				return;

			_childSwipeStart = null;
			bool shouldAddTouchEvent = false;

			// This change is probably not 100 percent correct.
			// The main purpose right now is to maintain the behavior of this code
			// prior to this change
			// https://github.com/dotnet/maui/commit/2c301d7988a06c3b41c2992bbee557aca04c9388#diff-2d78f02242798d0f2863f679e4dfdee230944be37db5e1a1446bfa4c6c43a5c6R183
			// If the only CompositeGestureRecognizers is a PointerGestureRecognizer
			//
			// Most likely we should just not subscribe to Touch at all if the only gesture is a PGR
			// But that will be re-evaluated for preview6
			if (View.GestureRecognizers.Count == 0)
			{
				var recognizers = View.GestureController.CompositeGestureRecognizers;
				foreach (var recognizer in recognizers)
				{
					if (recognizer is not PointerGestureRecognizer)
					{
						shouldAddTouchEvent = true;
						break;
					}
				}
			}
			else
			{
				shouldAddTouchEvent = true;
			}

			_keepTouchListenerForPendingButtonClick =
				!shouldAddTouchEvent && _longPressGestureHandler?.HasPendingButtonClickCancellation == true;

			// Always unsubscribe first to avoid duplicates
			ClearRecyclerViewTouchListener(platformView);
			platformView.Touch -= OnPlatformViewTouched;
			platformView.KeyPress -= OnKeyPress;
			if (platformView is LayoutViewGroup layoutViewGroup)
			{
				layoutViewGroup.ChildTouch = null;
			}


			if (shouldAddTouchEvent)
			{
				if (platformView is LayoutViewGroup layout && HasRecognizer<SwipeGestureRecognizer>(View.GestureRecognizers))
				{
					layout.ChildTouch = OnChildTouched;
				}

				// For RecyclerView-based views (e.g., CollectionView), use AddOnItemTouchListener
				// instead of the Touch event. Child item views (made clickable by SelectableViewHolder's
				// SetOnClickListener) consume touch events, preventing them from reaching the
				// Touch event handler. OnItemTouchListener.OnInterceptTouchEvent fires BEFORE children
				// get the event, ensuring TapGestureRecognizers on the CollectionView receive
				// all touch events regardless of child handling.
				if (platformView is RecyclerView recyclerView)
				{
					_recyclerViewTouchListener = new GestureItemTouchListener(this);
					recyclerView.AddOnItemTouchListener(_recyclerViewTouchListener);
				}
				else
				{
					platformView.Touch += OnPlatformViewTouched;
				}

				// If we have a TapGestureRecognizer or LongPressGestureRecognizer, we need to handle key presses
				if (View.HasAccessibleTapGesture() || View.HasAccessibleLongPressGesture())
				{
					platformView.KeyPress += OnKeyPress;
					_focusableDefaultValue ??= platformView.Focusable;
					platformView.Focusable = true;
				}
			}
			else
			{
				_focusableDefaultValue = null;
				if (_keepTouchListenerForPendingButtonClick)
				{
					platformView.Touch += OnPlatformViewTouched;
				}
			}

			UpdateContextClickable();
		}

		// A View.Touch subscriber that runs after ours can overwrite e.Handled with false. Android then falls back to
		// View.onTouchEvent, which only keeps the touch sequence on clickable views, so the gesture detector never gets
		// the rest of the gesture. ContextClickable counts as clickable there without changing isClickable(),
		// which would make TalkBack send ACTION_CLICK instead of a tap (#31483).
		void UpdateContextClickable()
		{
			if (Control is not AView platformView)
				return;

			// Native clickability can consume touches that should pass through to the parent.
			if (_isEnabled && !_inputTransparent && platformView is not RecyclerView && ViewConsumesTouchSequence())
			{
				_contextClickableDefaultValue ??= platformView.ContextClickable;
				platformView.ContextClickable = true;
			}
			else if (_contextClickableDefaultValue is bool contextClickable)
			{
				platformView.ContextClickable = contextClickable;
				_contextClickableDefaultValue = null;
			}
		}

		// The recognizers OnTouchEvent always consumes ACTION_DOWN for: InnerGestureListener.OnDown (tap, including Span
		// taps, pan, swipe, drag) and the pinch detector. Pointer gestures only consume it while nothing in the hierarchy
		// is clickable and long press doesn't at all, so views with only those keep passing the touch on.
		bool ViewConsumesTouchSequence()
		{
			var gestures = View?.GetCompositeGestureRecognizers();
			if (gestures is null)
				return false;

			foreach (var gesture in gestures)
			{
				if (gesture is TapGestureRecognizer or PanGestureRecognizer or SwipeGestureRecognizer or PinchGestureRecognizer or DragGestureRecognizer
					or ChildGestureRecognizer { GestureRecognizer: TapGestureRecognizer })
					return true;
			}

			return false;
		}

		void OnKeyPress(object? sender, KeyEventArgs e)
		{
			if (e.Event?.Action != KeyEventActions.Up)
			{
				e.Handled = false;
				return;
			}

			if (View is null || sender is not AView platformView)
			{
				e.Handled = false;
				return;
			}

			if (e.KeyCode.IsConfirmKey() && e.Event.HasNoModifiers)
			{
				if (!platformView.Enabled)
				{
					e.Handled = true;
					return;
				}

				if (!e.Event.IsCanceled)
				{
					// Prefer Tap over LongPress for accessibility key activation.
					// A confirm key press is a discrete action that maps to Tap semantics.
					// LongPress only fires if no Tap recognizer exists.
					if (View.HasAccessibleTapGesture(out var tapGestureRecognizer))
						tapGestureRecognizer.SendTapped(View, (v) => Point.Zero);
					else if (View.HasAccessibleLongPressGesture(out var longPressGestureRecognizer))
						longPressGestureRecognizer.SendLongPressed(View, (v) => Point.Zero);
				}
			}

			e.Handled = false;
		}

		void OnPlatformViewTouched(object? sender, AView.TouchEventArgs e)
		{
			if (sender is LayoutViewGroup layout)
			{
				layout.TouchReceived = true;
			}

			if (e.Event?.ActionMasked is MotionEventActions.Down or MotionEventActions.Up or MotionEventActions.PointerDown or MotionEventActions.PointerUp or MotionEventActions.Cancel)
			{
				_childSwipeStart = null;
			}

			if (_disposed)
			{
				var platformView = Control;
				if (platformView != null)
					platformView.Touch -= OnPlatformViewTouched;

				return;
			}

			if (e.Event != null)
			{
				if (sender is PlatformTouchGraphicsView graphicsView)
				{
					var wasProcessingGestureTouch = graphicsView.IsProcessingGestureTouch;
					var wasEnabledDuringRelease = graphicsView.IsEnabledDuringRelease;
					graphicsView.IsProcessingGestureTouch = true;
					try
					{
						if (OnTouchEvent(e.Event))
							graphicsView.MarkGestureHandled();
						graphicsView.RecordGestureEnabledChange(wasEnabledDuringRelease);
					}
					finally
					{
						graphicsView.IsProcessingGestureTouch = wasProcessingGestureTouch;
					}
					e.Handled = false;
				}
				else
				{
					bool handled = OnTouchEvent(e.Event);
					e.Handled = Element is not (Entry or Editor) && handled;
				}
			}

			if (_keepTouchListenerForPendingButtonClick && _longPressGestureHandler?.HasPendingButtonClickCancellation != true)
			{
				_keepTouchListenerForPendingButtonClick = false;
				if (sender is AView platformView)
				{
					platformView.Touch -= OnPlatformViewTouched;
				}
			}
		}

		void OnChildTouched(MotionEvent e)
		{
			if (_disposed || !_isEnabled || _inputTransparent)
			{
				return;
			}

			switch (e.ActionMasked)
			{
				case MotionEventActions.Down:
					_childSwipeStart = (e.RawX, e.RawY);
					break;
				case MotionEventActions.Up when _childSwipeStart is { } endStart:
					_childSwipeStart = null;
					if (!LayoutViewGroup.SwipeRecognized &&
						_childSwipeHandler.CompleteSwipe(e.RawX - endStart.X, e.RawY - endStart.Y))
					{
						LayoutViewGroup.NotifySwipeRecognized(e);
					}
					break;
				case MotionEventActions.PointerDown or MotionEventActions.PointerUp or MotionEventActions.Cancel:
					_childSwipeStart = null;
					break;
			}
		}

		void SetupElement(VisualElement? oldElement, VisualElement? newElement)
		{
			var platformView = Control;
			if (platformView is not null)
			{
				platformView.Focusable = _focusableDefaultValue ?? platformView.Focusable;
				_focusableDefaultValue = null;
				platformView.ContextClickable = _contextClickableDefaultValue ?? platformView.ContextClickable;
				_contextClickableDefaultValue = null;
				ClearRecyclerViewTouchListener(platformView);
				platformView.Touch -= OnPlatformViewTouched;
				platformView.KeyPress -= OnKeyPress;
				if (platformView is LayoutViewGroup layout)
				{
					layout.ChildTouch = null;
				}
			}

			_childSwipeStart = null;
			_handler = null;
			if (_subscribeToElementChanges && oldElement != null)
			{
				if (oldElement is View ov &&
					ov.GetCompositeGestureRecognizers() is INotifyCollectionChanged incc)
				{
					incc.CollectionChanged -= GestureCollectionChanged;
				}

				oldElement.PropertyChanged -= OnElementPropertyChanged;
			}

			if (newElement != null)
			{
				_handler = newElement.Handler;
				if (_subscribeToElementChanges)
				{
					if (newElement is View ov &&
						ov.GetCompositeGestureRecognizers() is INotifyCollectionChanged incc)
					{
						incc.CollectionChanged += GestureCollectionChanged;
					}

					newElement.PropertyChanged += OnElementPropertyChanged;
				}
			}

			UpdateInputTransparent();
			UpdateIsEnabled();
			UpdateDragAndDrop();
			UpdatePointer();
			SetupGestures();
		}

		void GestureCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
			UpdateGestureRecognizers();

		internal void UpdateGestureRecognizers()
		{
			UpdateDragAndDrop();
			UpdatePointer();
			SetupGestures();

			if (_tapAndPanAndSwipeDetector.IsValueCreated)
				_tapAndPanAndSwipeDetector.Value.UpdateLongPressSettings();

			View?.AddOrRemoveControlsAccessibilityDelegate();
		}

		void UpdateDragAndDrop()
		{
			if (_dragAndDropGestureHandler.IsValueCreated || HasRecognizer<DropGestureRecognizer>(View?.GestureRecognizers))
				_dragAndDropGestureHandler.Value.SetupHandlerForDrop();
		}

		void UpdatePointer()
		{
			if (_pointerGestureHandler.IsValueCreated || HasRecognizer<PointerGestureRecognizer>(View?.GetCompositeGestureRecognizers()))
				_pointerGestureHandler.Value.SetupHandlerForPointer();
		}

		static bool HasRecognizer<T>(IList<IGestureRecognizer>? recognizers)
			where T : IGestureRecognizer
		{
			if (recognizers is null)
				return false;

			for (var i = 0; i < recognizers.Count; i++)
			{
				if (recognizers[i] is T)
					return true;
			}

			return false;
		}

		void OnElementPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
			UpdateProperty(e.PropertyName);

		internal void UpdateProperty(string? propertyName)
		{
			if (propertyName == VisualElement.InputTransparentProperty.PropertyName)
			{
				UpdateInputTransparent();
				UpdateContextClickable();
			}
			else if (propertyName == VisualElement.IsEnabledProperty.PropertyName)
				UpdateIsEnabled();
		}

		protected void Dispose(bool disposing)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;

			if (disposing)
			{
				SetupElement(Element, null);

				if (_tapAndPanAndSwipeDetector.IsValueCreated)
				{
					_tapAndPanAndSwipeDetector.Value.Dispose();
				}

				if (_scaleDetector.IsValueCreated)
				{
					_scaleDetector.Value.Dispose();
				}

				_control = null;
				_handler = null;
			}
		}

		void UpdateInputTransparent()
		{
			if (Element == null)
			{
				return;
			}

			_inputTransparent = Element.InputTransparent;
		}

		void UpdateIsEnabled()
		{
			if (Element == null)
			{
				return;
			}

			_isEnabled = Element.IsEnabled;
			UpdateContextClickable();
		}

		void ClearRecyclerViewTouchListener(AView platformView)
		{
			if (_recyclerViewTouchListener is not null && platformView is RecyclerView recyclerView)
			{
				recyclerView.RemoveOnItemTouchListener(_recyclerViewTouchListener);
				_recyclerViewTouchListener.Dispose();
				_recyclerViewTouchListener = null;
			}
		}

		// Forwards touch events from RecyclerView to the gesture system before children get them.
		// OnInterceptTouchEvent is called by RecyclerView BEFORE dispatching to child views,
		// so we receive all touch events even when clickable child item views would otherwise
		// consume them (due to SelectableViewHolder's SetOnClickListener).
		sealed class GestureItemTouchListener : Java.Lang.Object, RecyclerView.IOnItemTouchListener
		{
			readonly GesturePlatformManager _manager;

			public GestureItemTouchListener(GesturePlatformManager manager)
			{
				_manager = manager;
			}

			public bool OnInterceptTouchEvent(RecyclerView rv, MotionEvent e)
			{
				if (!_manager._disposed)
				{
					_manager.OnTouchEvent(e);
				}

				// Return false: don't intercept the event - let children handle it normally
				// (item selection via OnClickListener continues to work)
				return false;
			}

			public void OnTouchEvent(RecyclerView rv, MotionEvent e)
			{
				// Only called if OnInterceptTouchEvent previously returned true; no-op here.
			}

			public void OnRequestDisallowInterceptTouchEvent(bool disallowIntercept)
			{
				// No-op: we never intercept, so this callback has no effect.
			}
		}
	}
}
