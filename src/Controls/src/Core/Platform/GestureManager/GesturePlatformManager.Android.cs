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
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using static Android.Views.View;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Platform
{
	class GesturePlatformManager : IGesturePlatformManager
	{
		IViewHandler? _handler;
		ScaleGestureDetector? _scaleDetector;
		TapAndPanGestureDetector? _tapAndPanAndSwipeDetector;
		DragAndDropGestureHandler? _dragAndDropGestureHandler;
		PointerGestureHandler? _pointerGestureHandler;
		bool _disposed;
		// Removing a handler that was never added still allocates in the Android event accessors
		bool _touchHandlerAdded;
		bool _keyPressHandlerAdded;
		bool _inputTransparent;
		bool _isEnabled;
		bool _consumesTouches;
		bool _handlesLongPress;
		bool _hasTouchSubscription;
		Action<MotionEvent>? _cancelLongPress;
		List<DragGestureRecognizer>? _observedDragRecognizers;
		bool? _focusableDefaultValue;
		WeakReference<global::Android.Widget.TextView>? _wrappedTextView;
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
			_control = new WeakReference<AView>(_handler.ToPlatform());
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

		TapAndPanGestureDetector TapAndPanAndSwipeDetector => _tapAndPanAndSwipeDetector ??= InitializeTapAndPanAndSwipeDetector();

		ScaleGestureDetector ScaleDetector => _scaleDetector ??= CreateScaleDetector();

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
				eventConsumed = ScaleDetector.OnTouchEvent(e);
			}

			if (!ViewHasPinchGestures() || !ScaleDetector.IsInProgress)
				eventConsumed = TapAndPanAndSwipeDetector.OnTouchEvent(e) || eventConsumed;

			return eventConsumed;
		}

		// Gesture detectors that saw the press but didn't take the touch don't get the cancel when a context menu opens
		void CancelLongPress(MotionEvent cancel)
		{
			if (_tapAndPanAndSwipeDetector is { } detector && detector.Handle != IntPtr.Zero)
				detector.CancelLongPress(cancel);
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

			if (_scaleDetector is not null && _scaleDetector.Handle == IntPtr.Zero)
			{
				return false;
			}

			if (_tapAndPanAndSwipeDetector is not null && _tapAndPanAndSwipeDetector.Handle == IntPtr.Zero)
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

		// Installed by the PinchGestureRecognizer constructor: pinch handling is only needed once one exists.
		internal static Func<GesturePlatformManager, ScaleGestureDetector>? ScaleDetectorFactory { get; set; }

		ScaleGestureDetector CreateScaleDetector() =>
			(ScaleDetectorFactory ?? throw new InvalidOperationException("A PinchGestureRecognizer must be created before its scale detector."))(this);

		internal ScaleGestureDetector InitializeScaleDetector()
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

			int count = View.GestureRecognizersOrEmpty.Count;
			for (var i = 0; i < count; i++)
			{
				if (View.GestureRecognizersOrEmpty[i] is PinchGestureRecognizer)
					return true;
			}

			return false;
		}

		// Whether the gesture recognizers take the touch (drop targets only watch drags) and handle long presses
		static (bool ConsumesTouches, bool HandlesLongPress) GetTouchBehavior(View view)
		{
			int count = view.GestureRecognizersOrEmpty.Count;
			if (count == 0)
				return (true, false);

			var consumesTouches = false;
			var handlesLongPress = false;
			for (var i = 0; i < count; i++)
			{
				var recognizer = view.GestureRecognizersOrEmpty[i];
				consumesTouches |= recognizer is not DropGestureRecognizer;

				// A drag recognizer that can't drag does nothing on a long press
				handlesLongPress |= recognizer is LongPressGestureRecognizer or DragGestureRecognizer { CanDrag: true };
			}

			return (consumesTouches, handlesLongPress);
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
			if (View.GestureRecognizersOrEmpty.Count == 0)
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


			// Always unsubscribe first to avoid duplicates
			ClearPlatformViewHandlers(platformView);

			// Context flyouts follow how Android routes long presses, so they need to know which views
			// receive touches through gesture recognizers and which ones handle long presses themselves
			_hasTouchSubscription = shouldAddTouchEvent;
			(_consumesTouches, _handlesLongPress) = shouldAddTouchEvent ? GetTouchBehavior(View) : (false, false);
			ObserveDragRecognizers(shouldAddTouchEvent ? View : null);
			UpdateContextFlyoutGestureState();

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
					_touchHandlerAdded = true;

					// A selectable text view is clickable, so it consumes touches before the wrapper that
					// hosts the gestures (shadow, clip) gets to see them.
					if (View is Label && platformView is WrapperView wrapper && wrapper.ChildCount > 0 && wrapper.GetChildAt(0) is global::Android.Widget.TextView textView)
					{
						_wrappedTextView = new WeakReference<global::Android.Widget.TextView>(textView);
						textView.Touch += OnWrappedTextViewTouched;
					}
				}

				// If we have a TapGestureRecognizer or LongPressGestureRecognizer, we need to handle key presses
				if (View.HasAccessibleTapGesture() || View.HasAccessibleLongPressGesture())
				{
					platformView.KeyPress += OnKeyPress;
					_keyPressHandlerAdded = true;
					_focusableDefaultValue ??= platformView.Focusable;
					platformView.Focusable = true;
					if (_handler is { } handler)
						ViewHandler.RememberFocusableForFocusTracking(handler);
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

			if (RuntimeFeature.AreMobileContextFlyoutsEnabled && ContextFlyoutKeyTracker.IsEmbeddedFlyoutKeyUp(e.Event))
			{
				e.Handled = true;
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

		void ClearPlatformViewHandlers(AView platformView)
		{
			ClearRecyclerViewTouchListener(platformView);

			if (_touchHandlerAdded)
			{
				platformView.Touch -= OnPlatformViewTouched;
				_touchHandlerAdded = false;
			}

			if (_keyPressHandlerAdded)
			{
				platformView.KeyPress -= OnKeyPress;
				_keyPressHandlerAdded = false;
			}

			ClearWrappedTextViewTouchListener();
		}

		void ClearWrappedTextViewTouchListener()
		{
			if (_wrappedTextView?.TryGetTarget(out var textView) == true)
			{
				textView.Touch -= OnWrappedTextViewTouched;
			}

			_wrappedTextView = null;
		}

		void OnWrappedTextViewTouched(object? sender, AView.TouchEventArgs e)
		{
			// Only selectable text needs this, otherwise the wrapper receives the touch itself.
			if (_disposed || sender is not global::Android.Widget.TextView { IsTextSelectable: true } || e.Event is null)
			{
				e.Handled = false;
				return;
			}

			// Process the gestures but still let the text view see the touch so it can start a selection.
			OnTouchEvent(e.Event);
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
				if (platformView != null && _touchHandlerAdded)
				{
					platformView.Touch -= OnPlatformViewTouched;
					_touchHandlerAdded = false;
				}

				return;
			}

			if (e.Event != null)
			{
				var handled = OnTouchEvent(e.Event);

				// Let selectable text also see the touch so long-press selection still works next to gestures.
				e.Handled = handled && sender is not global::Android.Widget.TextView { IsTextSelectable: true };
			}
		}

		void SetupElement(VisualElement? oldElement, VisualElement? newElement)
		{
			var platformView = Control;
			if (platformView is not null)
			{
				platformView.Focusable = _focusableDefaultValue ?? platformView.Focusable;
				_focusableDefaultValue = null;
				_consumesTouches = _handlesLongPress = _hasTouchSubscription = false;
				ContextFlyoutManager.SetGestureState(platformView, false, false, null);
				platformView.ContextClickable = _contextClickableDefaultValue ?? platformView.ContextClickable;
				_contextClickableDefaultValue = null;
				ClearPlatformViewHandlers(platformView);
			}

			ObserveDragRecognizers(null);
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

		// Whether a drag recognizer can drag decides whether it takes long presses over from context flyouts
		void ObserveDragRecognizers(View? view)
		{
			if (_observedDragRecognizers is not null)
			{
				foreach (var recognizer in _observedDragRecognizers)
					recognizer.PropertyChanged -= OnDragRecognizerPropertyChanged;

				_observedDragRecognizers = null;
			}

			if (view is null)
				return;

			for (var i = 0; i < view.GestureRecognizersOrEmpty.Count; i++)
			{
				if (view.GestureRecognizersOrEmpty[i] is DragGestureRecognizer drag)
				{
					drag.PropertyChanged += OnDragRecognizerPropertyChanged;
					(_observedDragRecognizers ??= new List<DragGestureRecognizer>()).Add(drag);
				}
			}
		}

		void OnDragRecognizerPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != DragGestureRecognizer.CanDragProperty.PropertyName || View is null || !_hasTouchSubscription)
				return;

			(_consumesTouches, _handlesLongPress) = GetTouchBehavior(View);
			UpdateContextFlyoutGestureState();
		}

		void GestureCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			UpdateDragAndDrop();
			UpdatePointer();
			SetupGestures();

			_tapAndPanAndSwipeDetector?.UpdateLongPressSettings();

			View?.AddOrRemoveControlsAccessibilityDelegate();
		}

		void UpdateDragAndDrop()
		{
			if (View?.GetCompositeGestureRecognizers()?.Count > 0)
				(_dragAndDropGestureHandler ??= InitializeDragAndDropHandler()).SetupHandlerForDrop();
		}

		void UpdatePointer()
		{
			if (View?.GetCompositeGestureRecognizers()?.Count > 0)
				(_pointerGestureHandler ??= InitializePointerHandler()).SetupHandlerForPointer();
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

				_tapAndPanAndSwipeDetector?.Dispose();
				_scaleDetector?.Dispose();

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
			UpdateContextFlyoutGestureState();
		}

		void UpdateIsEnabled()
		{
			if (Element == null)
			{
				return;
			}

			_isEnabled = Element.IsEnabled;
			UpdateContextFlyoutGestureState();
			UpdateContextClickable();
		}

		// Disabled and input transparent views don't take touches through their gesture recognizers
		void UpdateContextFlyoutGestureState()
		{
			if (Control is not AView platformView)
				return;

			var active = _isEnabled && !_inputTransparent;
			var handlesLongPress = active && _handlesLongPress;
			if (handlesLongPress && _cancelLongPress is null)
			{
				// Kept by the platform view, so it must not keep this manager and its handler alive
				var weakManager = new WeakReference<GesturePlatformManager>(this);
				_cancelLongPress = cancel =>
				{
					if (weakManager.TryGetTarget(out var manager))
						manager.CancelLongPress(cancel);
				};
			}

			ContextFlyoutManager.SetGestureState(platformView, active && _consumesTouches, handlesLongPress, handlesLongPress ? _cancelLongPress : null);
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
