using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using System.Reflection;
using System.Runtime.Versioning;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform.iOS;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;
using PlatformView = UIKit.UIView;

namespace Microsoft.Maui.Controls.Platform
{
	class GesturePlatformManager : IGesturePlatformManager
	{
		static readonly UIGesturesProbe _alwaysRecognizeSimultaneously = (g, o) => true;
		static readonly List<UIGestureRecognizer?> _noNativeRecognizers = new();

		readonly NotifyCollectionChangedEventHandler _collectionChangedHandler;

		readonly Dictionary<IGestureRecognizer, List<UIGestureRecognizer?>> _gestureRecognizers = new Dictionary<IGestureRecognizer, List<UIGestureRecognizer?>>();
		Dictionary<UIGestureRecognizer, (bool CancelsTouches, bool DelaysTouchesEnded)>? _itemTapTouchDefaults;
		readonly List<INativeObject> _interactions = new List<INativeObject>();

		readonly List<FakeRightClickContextMenuInteraction> _fakeRightClickInteractions = new();
		UIDragInteraction? _dragInteraction;
		UIDropInteraction? _dropInteraction;
		readonly IPlatformViewHandler _handler;
		readonly View _view;

		bool _disposed;
		WeakReference<PlatformView>? _platformView;
		UIAccessibilityTrait _addedFlags;
		bool? _defaultAccessibilityRespondsToUserInteraction;
		bool? _defaultShouldGroupAccessibilityChildren;
		bool _setShouldGroupAccessibilityChildren;
		bool _setAccessibilityActivateCallback;

		double _previousScale = 1.0;
		ShouldReceiveTouchProxy? _proxy;
		DragAndDropDelegate? _dragAndDropDelegate;

		public GesturePlatformManager(IViewHandler handler)
		{
			if (handler == null)
				throw new ArgumentNullException(nameof(handler));

			_handler = (IPlatformViewHandler)handler;

			if (_handler?.ToPlatform() is not PlatformView target)
				throw new ArgumentNullException(nameof(handler.PlatformView));

			_platformView = new WeakReference<PlatformView>(target);

			_collectionChangedHandler = GestureRecognizersOnCollectionChanged;

			if (_handler.VirtualView is not View view)
				throw new ArgumentNullException(nameof(handler.VirtualView));

			_view = view;
			ElementGestureRecognizers = view.GetCompositeGestureRecognizers() as ObservableCollection<IGestureRecognizer>;
			if (ElementGestureRecognizers is not null)
			{
				ElementGestureRecognizers.CollectionChanged += _collectionChangedHandler;
				LoadRecognizers();
				UpdateReadOnlyEntryInteraction();
			}
		}

		protected virtual PlatformView? PlatformView
		{
			get
			{
				if (_platformView?.TryGetTarget(out var target) == true)
					return target;
				return null;
			}
		}

		ObservableCollection<IGestureRecognizer>? ElementGestureRecognizers { get; }

		internal void Disconnect()
		{
			if (ElementGestureRecognizers != null)
				ElementGestureRecognizers.CollectionChanged -= _collectionChangedHandler;
		}

		public void Dispose()
		{
			if (_disposed)
				return;

			_disposed = true;

			foreach (var kvp in _gestureRecognizers)
			{
				if (TryGetTapGestureRecognizer(kvp.Key, out TapGestureRecognizer? tapGestureRecognizer) &&
					tapGestureRecognizer != null)
				{
					tapGestureRecognizer.PropertyChanged -= OnTapGestureRecognizerPropertyChanged;
				}

				if (TryGetSwipeGestureRecognizer(kvp.Key, out SwipeGestureRecognizer? swipeGestureRecognizer) &&
					swipeGestureRecognizer != null)
				{
					swipeGestureRecognizer.PropertyChanged -= OnSwipeGestureRecognizerPropertyChanged;
				}

				if (TryGetLongPressGestureRecognizer(kvp.Key, out LongPressGestureRecognizer? longPressGestureRecognizer) &&
					longPressGestureRecognizer != null)
				{
					longPressGestureRecognizer.PropertyChanged -= OnLongPressGestureRecognizerPropertyChanged;
				}

				foreach (var uiGestureRecognizer in kvp.Value)
				{
					if (uiGestureRecognizer is null)
						continue;

					PlatformView?.RemoveGestureRecognizer(uiGestureRecognizer);
					uiGestureRecognizer.ShouldReceiveTouch = null;
					uiGestureRecognizer.Dispose();
				}
			}

			if (PlatformView != null && OperatingSystem.IsIOSVersionAtLeast(11))
			{
				foreach (IUIInteraction interaction in _interactions)
				{
					PlatformView.RemoveInteraction(interaction);
				}
			}

			_interactions.Clear();
			_fakeRightClickInteractions.Clear();
			_dragInteraction = null;
			_dropInteraction = null;
			_gestureRecognizers.Clear();
			_itemTapTouchDefaults?.Clear();

			if (_view is IEntry entry &&
				_handler.PlatformView is Microsoft.Maui.Platform.MauiTextField textField &&
				ReferenceEquals(textField.MauiGestureEntry, entry))
			{
				textField.MauiGestureEntry = null;
				if (ReferenceEquals(_handler.VirtualView, entry))
					_handler.UpdateValue(nameof(IView.InputTransparent));
			}

			if (PlatformView is not null)
			{
				ResetAccessibilityPromotionFlags();
			}

			_dragAndDropDelegate?.Disconnect();
			_dragAndDropDelegate = null;

			Disconnect();

			_platformView = null;
		}

		static IList<GestureElement>? GetChildGestures(
			CGPoint originPoint,
			WeakReference weakEventTracker, WeakReference weakRecognizer, GesturePlatformManager? eventTracker, View? view)
		{
			if (!weakRecognizer.IsAlive)
				return null;

			if (eventTracker == null || eventTracker._disposed || view == null)
				return null;

			var childGestures = view.GetChildElements(new Point(originPoint.X, originPoint.Y));
			return childGestures;
		}

		static void ProcessRecognizerHandlerTap(
			WeakReference weakEventTracker,
			WeakReference weakRecognizer,
			CGPoint originPoint,
			int uiTapGestureRecognizerNumberOfTapsRequired,
			UITapGestureRecognizer? uITapGestureRecognizer = null)
		{
			var recognizer = weakRecognizer.Target as IGestureRecognizer;
			var eventTracker = weakEventTracker.Target as GesturePlatformManager;
			var view = eventTracker?._handler?.VirtualView as View;

			WeakReference? weakPlatformRecognizer = null;
			if (uITapGestureRecognizer != null)
				weakPlatformRecognizer = new WeakReference(uITapGestureRecognizer);

			if (recognizer is TapGestureRecognizer tapGestureRecognizer)
			{
				var childGestures = GetChildGestures(originPoint, weakEventTracker, weakRecognizer, eventTracker, view);

				if (childGestures?.HasChildGesturesFor<TapGestureRecognizer>(x => x.NumberOfTapsRequired == uiTapGestureRecognizerNumberOfTapsRequired) == true)
					return;

				if (view != null)
					tapGestureRecognizer.SendTapped(view, (relativeTo) => CalculatePosition(relativeTo, originPoint, weakPlatformRecognizer, weakEventTracker));
			}
			else if (recognizer is ChildGestureRecognizer childGestureRecognizer)
			{
				var childGestures = GetChildGestures(originPoint, weakEventTracker, weakRecognizer, eventTracker, view);

				var recognizers = childGestures?.GetChildGesturesFor<TapGestureRecognizer>(x => x.NumberOfTapsRequired == uiTapGestureRecognizerNumberOfTapsRequired);

				if (recognizers == null || weakRecognizer.Target == null)
					return;

				var childTapGestureRecognizer = childGestureRecognizer.GestureRecognizer as TapGestureRecognizer;
				foreach (var item in recognizers)
					if (item == childTapGestureRecognizer && view != null)
						childTapGestureRecognizer.SendTapped(view, (relativeTo) => CalculatePosition(relativeTo, originPoint, weakPlatformRecognizer, weakEventTracker));
			}
		}


		static Point? CalculatePosition(IElement? element, CGPoint originPoint, WeakReference? weakPlatformRecognizer, WeakReference weakEventTracker)
		{
			var eventTracker = weakEventTracker.Target as GesturePlatformManager;
			var virtualView = eventTracker?._handler?.VirtualView as View;
			var platformRecognizer = weakPlatformRecognizer?.Target as UIGestureRecognizer;
			var platformView = element?.ToPlatform();

			if (virtualView == null)
				return null;

			if (platformRecognizer == null)
			{
				if (virtualView == element)
					return new Point(originPoint.X, originPoint.Y);

				var targetViewScreenLocation = virtualView.GetLocationOnScreen();

				if (!targetViewScreenLocation.HasValue)
					return null;

				var windowX = targetViewScreenLocation.Value.X + originPoint.X;
				var windowY = targetViewScreenLocation.Value.Y + originPoint.Y;

				if (element == null)
					return new Point(windowX, windowY);

				if (platformView is PlatformView uiView)
				{
					var location = uiView.GetLocationOnScreen();

					var x = windowX - location.X;
					var y = windowY - location.Y;

					return new Point(x, y);
				}

				return null;
			}

			CGPoint? result = null;
			if (element == null)
				result = platformRecognizer.LocationInView(null);
			else if (platformView is PlatformView view)
				result = platformRecognizer.LocationInView(view);

			if (result == null)
				return null;

			return new Point(result.Value.X, result.Value.Y);
		}

		protected virtual List<UIGestureRecognizer?>? GetPlatformRecognizer(IGestureRecognizer recognizer)
		{
			if (recognizer == null)
				return null;

			var weakRecognizer = new WeakReference(recognizer);
			var weakEventTracker = new WeakReference(this);

			var tapGestureRecognizer = CreateTapRecognizer(weakEventTracker, weakRecognizer);

			if (tapGestureRecognizer != null)
			{
				return new List<UIGestureRecognizer?> { tapGestureRecognizer };
			}

			var pointerGestureRecognizer = recognizer as PointerGestureRecognizer;

			if (pointerGestureRecognizer != null && OperatingSystem.IsIOSVersionAtLeast(13))
			{
				var uiRecognizers = CreatePointerRecognizer(weakRecognizer, weakEventTracker);
				return uiRecognizers;
			}

			var swipeRecognizer = recognizer as SwipeGestureRecognizer;
			if (swipeRecognizer != null)
			{
				var distanceRecognizer = new SwipeDistanceRecognizer();
				var returnAction = new Action<SwipeDirection>((direction) =>
				{
					var swipeGestureRecognizer = weakRecognizer.Target as SwipeGestureRecognizer;
					var eventTracker = weakEventTracker.Target as GesturePlatformManager;
					var view = eventTracker?._handler.VirtualView as View;

					if (swipeGestureRecognizer != null && view != null)
					{
						var transformedDirection = SwipeGestureExtensions.TransformSwipeDirectionForRotation(direction, view.Rotation);

						// Without an explicit Threshold the native recognition is enough.
						if (swipeGestureRecognizer.IsSet(SwipeGestureRecognizer.ThresholdProperty))
						{
							distanceRecognizer.InvokeWhenDistanceExceeds(swipeGestureRecognizer.Direction, swipeGestureRecognizer.Threshold, () =>
							{
								if (weakRecognizer.Target is SwipeGestureRecognizer target &&
									(weakEventTracker.Target as GesturePlatformManager)?._handler.VirtualView is View targetView)
								{
									target.SendSwiped(targetView, transformedDirection);
								}
							});
						}
						else
						{
							swipeGestureRecognizer.SendSwiped(view, transformedDirection);
						}
					}
				});
				var uiRecognizer = CreateSwipeRecognizer(swipeRecognizer.Direction, returnAction, 1);
				return new List<UIGestureRecognizer?> { uiRecognizer, distanceRecognizer };
			}

			var pinchRecognizer = recognizer as IPinchGestureController;
			if (pinchRecognizer != null)
			{
				double startingScale = 1;
				var uiRecognizer = CreatePinchRecognizer(r =>
				{
					if (weakRecognizer.Target is IPinchGestureController pinchGestureRecognizer &&
						weakEventTracker.Target is GesturePlatformManager eventTracker &&
						eventTracker._handler?.VirtualView is View view &&
						eventTracker.PlatformView is { } platformView &&
						platformView.Window is UIWindow window)
					{
						var oldScale = eventTracker._previousScale;
						var originPoint = r.LocationInView(null);
						originPoint = window.ConvertPointToView(originPoint, platformView);

						var scaledPoint = new Point(originPoint.X / view.Width, originPoint.Y / view.Height);

						switch (r.State)
						{
							case UIGestureRecognizerState.Began:
								if (r.NumberOfTouches < 2)
									return;

								pinchGestureRecognizer.SendPinchStarted(view, scaledPoint);
								startingScale = view.Scale;
								break;
							case UIGestureRecognizerState.Changed:
								if (r.NumberOfTouches < 2 && pinchGestureRecognizer.IsPinching)
								{
									r.State = UIGestureRecognizerState.Ended;
									pinchGestureRecognizer.SendPinchEnded(view);
									return;
								}
								var scale = r.Scale;
								var delta = 1.0;
								var dif = Math.Abs(scale - oldScale) * startingScale;
								if (oldScale < scale)
									delta = 1 + dif;
								if (oldScale > scale)
									delta = 1 - dif;

								pinchGestureRecognizer.SendPinch(view, delta, scaledPoint);
								eventTracker._previousScale = scale;
								break;
							case UIGestureRecognizerState.Cancelled:
							case UIGestureRecognizerState.Failed:
								if (pinchGestureRecognizer.IsPinching)
									pinchGestureRecognizer.SendPinchCanceled(view);
								break;
							case UIGestureRecognizerState.Ended:
								if (pinchGestureRecognizer.IsPinching)
									pinchGestureRecognizer.SendPinchEnded(view);
								eventTracker._previousScale = 1;
								break;
						}
					}
				});
				return new List<UIGestureRecognizer?> { uiRecognizer };
			}

			var panRecognizer = recognizer as PanGestureRecognizer;
			if (panRecognizer != null)
			{
				var uiRecognizer = CreatePanRecognizer(panRecognizer.TouchPoints, r =>
				{
					var eventTracker = weakEventTracker.Target as GesturePlatformManager;
					var view = eventTracker?._handler?.VirtualView as View;

					var panGestureRecognizer = weakRecognizer.Target as IPanGestureController;
					if (panGestureRecognizer != null && view != null)
					{
						switch (r.State)
						{
							case UIGestureRecognizerState.Began:
								if (r.NumberOfTouches != ((PanGestureRecognizer)panGestureRecognizer).TouchPoints)
									return;
								panGestureRecognizer.SendPanStarted(view, PanGestureRecognizer.CurrentId.Value);
								break;
							case UIGestureRecognizerState.Changed:
								if (r.NumberOfTouches != ((PanGestureRecognizer)panGestureRecognizer).TouchPoints)
								{
									r.State = UIGestureRecognizerState.Ended;
									panGestureRecognizer.SendPanCompleted(view, PanGestureRecognizer.CurrentId.Value);
									PanGestureRecognizer.CurrentId.Increment();
									return;
								}
								var translationInView = r.TranslationInView(eventTracker?.PlatformView);
								panGestureRecognizer.SendPan(view, translationInView.X, translationInView.Y, PanGestureRecognizer.CurrentId.Value);
								break;
							case UIGestureRecognizerState.Cancelled:
							case UIGestureRecognizerState.Failed:
								panGestureRecognizer.SendPanCanceled(view, PanGestureRecognizer.CurrentId.Value);
								PanGestureRecognizer.CurrentId.Increment();
								break;
							case UIGestureRecognizerState.Ended:
								if (r.NumberOfTouches != ((PanGestureRecognizer)panGestureRecognizer).TouchPoints)
								{
									panGestureRecognizer.SendPanCompleted(view, PanGestureRecognizer.CurrentId.Value);
									PanGestureRecognizer.CurrentId.Increment();
								}
								break;
						}
					}
				});
				return new List<UIGestureRecognizer?> { uiRecognizer };
			}

			if (recognizer is not LongPressGestureRecognizer longPressRecognizer)
				return null;

			WeakReference? weakPlatformRecognizer = null;
			var longPressUiRecognizer = CreateLongPressRecognizer(r =>
			{
				var eventTracker = weakEventTracker.Target as GesturePlatformManager;
				var view = eventTracker?._handler?.VirtualView as View;
				var lpRecognizer = weakRecognizer.Target as LongPressGestureRecognizer;

				if (lpRecognizer == null || view == null)
					return;

				var originPoint = r.LocationInView(eventTracker?.PlatformView);
				Func<IElement?, Point?> getPosition = (relativeTo) => CalculatePosition(relativeTo, originPoint, weakPlatformRecognizer, weakEventTracker);

				switch (r.State)
				{
					case UIGestureRecognizerState.Began:
						lpRecognizer.SendLongPressing(view, GestureStatus.Started, getPosition);
						lpRecognizer.SendLongPressed(view, getPosition);
						break;
					case UIGestureRecognizerState.Changed:
						lpRecognizer.SendLongPressing(view, GestureStatus.Running, getPosition);
						break;
					case UIGestureRecognizerState.Ended:
						lpRecognizer.SendLongPressing(view, GestureStatus.Completed, getPosition);
						break;
					case UIGestureRecognizerState.Cancelled:
					case UIGestureRecognizerState.Failed:
						lpRecognizer.SendLongPressing(view, GestureStatus.Canceled, getPosition);
						break;
				}
			});
			weakPlatformRecognizer = new WeakReference(longPressUiRecognizer);
			return new List<UIGestureRecognizer?> { longPressUiRecognizer };
		}

		UIPanGestureRecognizer CreatePanRecognizer(int numTouches, Action<UIPanGestureRecognizer> action)
		{
			var result = new UIPanGestureRecognizer(action);
			result.MinimumNumberOfTouches = result.MaximumNumberOfTouches = (uint)numTouches;

			// enable touches to pass through so that underlying scrolling views will still receive the pan
			result.ShouldRecognizeSimultaneously = (g, o) => Application.Current?.OnThisPlatform().GetPanGestureRecognizerShouldRecognizeSimultaneously() ?? false;
			return result;
		}

		UIPinchGestureRecognizer CreatePinchRecognizer(Action<UIPinchGestureRecognizer> action)
		{
			var result = new UIPinchGestureRecognizer(action);
			return result;
		}

		UISwipeGestureRecognizer CreateSwipeRecognizer(SwipeDirection direction, Action<SwipeDirection> action, int numFingers = 1)
		{
			var result = new UISwipeGestureRecognizer();
			result.NumberOfTouchesRequired = (uint)numFingers;
			result.Direction = (UISwipeGestureRecognizerDirection)direction;
			result.ShouldRecognizeSimultaneously = (g, o) =>
			{
				if (o.View is UIScrollView)
				{
					return false;
				}

				return true;
			};
			result.AddTarget(() => action(direction));
			return result;
		}

		UILongPressGestureRecognizer CreateLongPressRecognizer(Action<UILongPressGestureRecognizer> action)
		{
			var result = new UILongPressGestureRecognizer(action);

			// Get the recognizer from the handler's VirtualView
			if (_handler?.VirtualView is View view)
			{
				var recognizers = view.GestureRecognizersOrEmpty;
				foreach (var gestureRecognizer in recognizers)
				{
					if (gestureRecognizer is LongPressGestureRecognizer longPress)
					{
						// Configure native properties
						result.MinimumPressDuration = longPress.MinimumPressDuration / 1000.0; // Convert ms to seconds
						result.AllowableMovement = (nfloat)longPress.AllowableMovement;
						result.NumberOfTouchesRequired = (nuint)longPress.NumberOfTouchesRequired;
						break;
					}
				}
			}

			// Enable simultaneous recognition with other gestures (like Swipe, Tap)
			// This allows LongPress to coexist with other gestures
			result.ShouldRecognizeSimultaneously = _alwaysRecognizeSimultaneously;

			return result;
		}

		void ConfigureTapLongPressFailureRequirements()
		{
			var nativeLongPressRecognizers = new List<UILongPressGestureRecognizer>();
			var nativeTapRecognizers = new List<UITapGestureRecognizer>();

			foreach (var kvp in _gestureRecognizers)
			{
				foreach (var native in kvp.Value)
				{
					if (native is UILongPressGestureRecognizer lp)
						nativeLongPressRecognizers.Add(lp);
					else if (native is UITapGestureRecognizer tap)
						nativeTapRecognizers.Add(tap);
				}
			}

			// Each tap recognizer must wait for all long press recognizers to fail
			// before it can succeed. This prevents taps from firing during long presses.
			foreach (var tap in nativeTapRecognizers)
			{
				foreach (var lp in nativeLongPressRecognizers)
				{
					tap.RequireGestureRecognizerToFail(lp);
				}
			}
		}

		void UpdateSwipeGestureDirection(UISwipeGestureRecognizer recognizer, SwipeDirection direction)
		{
			recognizer.Direction = (UISwipeGestureRecognizerDirection)direction;
		}

		[SupportedOSPlatform("ios13.0")]
		[SupportedOSPlatform("maccatalyst13.0")]
		List<UIGestureRecognizer?> CreatePointerRecognizer(WeakReference weakRecognizer, WeakReference weakEventTracker)
		{
			bool exited = false;

			Action<UIGestureRecognizer> action = (pointerGesture) =>
			{
				if (weakRecognizer.Target is PointerGestureRecognizer pointerGestureRecognizer &&
					weakEventTracker.Target is GesturePlatformManager eventTracker &&
					eventTracker._handler?.VirtualView is View view)
				{
					ButtonsMask button = ButtonsMask.Primary;

					// Try to get actual button information from the CustomPressGestureRecognizer
					if (pointerGesture is CustomPressGestureRecognizer customPress)
					{
						button = customPress.DetectedButton;
					}
					else if (OperatingSystem.IsMacCatalyst() &&
						(pointerGestureRecognizer.Buttons & ButtonsMask.Secondary) == ButtonsMask.Secondary &&
						(pointerGestureRecognizer.Buttons & ButtonsMask.Primary) != ButtonsMask.Primary)
					{
						// Fallback for Mac Catalyst when not using CustomPressGestureRecognizer
						button = ButtonsMask.Secondary;
					}

					// If the gesture is for a press (not a pure hover) ensure the current button matches the recognizer mask.
					// This prevents a recognizer configured for Secondary from firing on Primary presses.
					if (pointerGesture is not UIHoverGestureRecognizer)
					{
						// Only proceed if the recognizer mask contains the current button.
						if ((pointerGestureRecognizer.Buttons & button) != button)
							return;
					}

					var originPoint = pointerGesture.LocationInView(eventTracker?.PlatformView);
					var platformPointerArgs = new PlatformPointerEventArgs(pointerGesture.View, pointerGesture);

					switch (pointerGesture.State)
					{
						case UIGestureRecognizerState.Began:
							exited = false;
							if (pointerGesture is UIHoverGestureRecognizer)
								pointerGestureRecognizer.SendPointerEntered(view, (relativeTo) => CalculatePosition(relativeTo, originPoint, weakRecognizer, weakEventTracker), platformPointerArgs, button);
							else
								pointerGestureRecognizer.SendPointerPressed(view, (relativeTo) => CalculatePosition(relativeTo, originPoint, weakRecognizer, weakEventTracker), platformPointerArgs, button);
							break;
						case UIGestureRecognizerState.Changed:
							if (exited)
								break;

							if (pointerGesture is UIHoverGestureRecognizer)
								pointerGestureRecognizer.SendPointerMoved(view, (relativeTo) => CalculatePosition(relativeTo, originPoint, weakRecognizer, weakEventTracker), platformPointerArgs, button);
							else
							{
								var bounds = eventTracker?.PlatformView?.Bounds;
								if (bounds is not null && bounds.Value.Contains(originPoint))
									pointerGestureRecognizer.SendPointerMoved(view, (relativeTo) => CalculatePosition(relativeTo, originPoint, weakRecognizer, weakEventTracker), platformPointerArgs, button);
								else
								{
									pointerGestureRecognizer.SendPointerExited(view, (relativeTo) => CalculatePosition(relativeTo, originPoint, weakRecognizer, weakEventTracker), platformPointerArgs, button);
									exited = true;
									pointerGesture.State = UIGestureRecognizerState.Ended;
									break;
								}
							}
							break;
						case UIGestureRecognizerState.Cancelled:
						case UIGestureRecognizerState.Failed:
						case UIGestureRecognizerState.Ended:
							if (exited)
								break;

							if (pointerGesture is UIHoverGestureRecognizer)
								pointerGestureRecognizer.SendPointerExited(view, (relativeTo) => CalculatePosition(relativeTo, originPoint, weakRecognizer, weakEventTracker), platformPointerArgs, button);
							else
								pointerGestureRecognizer.SendPointerReleased(view, (relativeTo) => CalculatePosition(relativeTo, originPoint, weakRecognizer, weakEventTracker), platformPointerArgs, button);
							break;
					}
				}
			};

			var result = new List<UIGestureRecognizer?>()
			{
				new UIHoverGestureRecognizer((gesture) => action.Invoke(gesture)) { ShouldRecognizeSimultaneously = (g, o) => true },
				new CustomPressGestureRecognizer((gesture) => action.Invoke(gesture)) { ShouldRecognizeSimultaneously = (g, o) => true }

			};

			if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15))
			{
				result.Add(CreatePointerWheelRecognizer(weakRecognizer, weakEventTracker));
			}

			// For Mac Catalyst, add context menu interaction to detect right-clicks for PointerGestureRecognizer
			// since right-click events don't come through the normal Presses* events
			if (OperatingSystem.IsMacCatalyst() &&
				weakRecognizer.Target is PointerGestureRecognizer pgr &&
				(pgr.Buttons & ButtonsMask.Secondary) == ButtonsMask.Secondary)
			{
				var fakeInteraction = new FakeRightClickPointerInteraction(pgr, this);
				_interactions.Add(fakeInteraction);
				PlatformView?.AddInteraction(fakeInteraction);
			}

			return result;
		}

		// UIKit delivers wheel and trackpad scroll input as a pan with zero touches.
		[SupportedOSPlatform("ios15.0")]
		[SupportedOSPlatform("maccatalyst15.0")]
		static UIPanGestureRecognizer CreatePointerWheelRecognizer(WeakReference weakRecognizer, WeakReference weakEventTracker)
		{
			CGPoint lastTranslation = CGPoint.Empty;

			return new UIPanGestureRecognizer((UIPanGestureRecognizer pan) =>
			{
				if (pan.State == UIGestureRecognizerState.Began)
				{
					lastTranslation = CGPoint.Empty;
				}
				else if (pan.State != UIGestureRecognizerState.Changed)
				{
					return;
				}

				if (weakRecognizer.Target is not PointerGestureRecognizer pointerGestureRecognizer ||
					weakEventTracker.Target is not GesturePlatformManager eventTracker ||
					eventTracker._handler?.VirtualView is not View view ||
					pan.View is not UIView nativeView)
				{
					return;
				}

				var translation = pan.TranslationInView(eventTracker.PlatformView);
				var deltaX = translation.X - lastTranslation.X;
				var deltaY = translation.Y - lastTranslation.Y;
				lastTranslation = translation;

				if (deltaX == 0 && deltaY == 0)
				{
					return;
				}

				var originPoint = pan.LocationInView(nativeView);

				// Negate UIKit's horizontal content movement to match Windows: positive DeltaX means scrolling right.
				pointerGestureRecognizer.SendPointerWheelChanged(view,
					(relativeTo) => GetPointerWheelPosition(nativeView, originPoint, relativeTo),
					new PlatformPointerEventArgs(nativeView, pan),
					-deltaX,
					deltaY);
			})
			{
				AllowedScrollTypesMask = UIScrollTypeMask.All,
				MaximumNumberOfTouches = 0,
				ShouldBegin = (g) => weakRecognizer.Target is PointerGestureRecognizer pgr && pgr.HasPointerWheelChangedSubscribers,
				ShouldRecognizeSimultaneously = _alwaysRecognizeSimultaneously
			};
		}

		internal static Point? GetPointerWheelPosition(UIView nativeView, CGPoint originPoint, IElement? relativeTo)
		{
			if (relativeTo is not null && relativeTo.Handler is null)
				return null;

			var position = nativeView.ConvertPointToView(originPoint, relativeTo?.ToPlatform());
			return new Point(position.X, position.Y);
		}

		UITapGestureRecognizer? CreateTapRecognizer(
			WeakReference weakEventTracker,
			WeakReference weakRecognizer)
		{
			if (!TryGetTapGestureRecognizer(weakRecognizer.Target as IGestureRecognizer, out TapGestureRecognizer? tapGesture))
				return null;

			if (tapGesture == null)
				return null;

			Action<UITapGestureRecognizer> action = new Action<UITapGestureRecognizer>((sender) =>
			{
				var eventTracker = weakEventTracker.Target as GesturePlatformManager;
				var originPoint = sender.LocationInView(eventTracker?.PlatformView);
				ProcessRecognizerHandlerTap(weakEventTracker, weakRecognizer, originPoint, (int)sender.NumberOfTapsRequired, sender);
			});

			var result = new UITapGestureRecognizer(action)
			{
				NumberOfTapsRequired = (uint)tapGesture.NumberOfTapsRequired,
				ShouldRecognizeSimultaneously = ShouldRecognizeTapsTogether
			};

			// For whatever reason the secondary mask doesn't work on catalyst
			// it only works when you have a mouse connected to an iPad
			// so we just ignore setting the mask if the user is running catalyst
			// right click is handled by adding a UIContextMenu interaction
			if (OperatingSystem.IsIOSVersionAtLeast(13, 4) && !OperatingSystem.IsMacCatalyst())
			{
				UIEventButtonMask uIEventButtonMask = (UIEventButtonMask)0;

				if ((tapGesture.Buttons & ButtonsMask.Primary) == ButtonsMask.Primary)
					uIEventButtonMask |= UIEventButtonMask.Primary;

				if ((tapGesture.Buttons & ButtonsMask.Secondary) == ButtonsMask.Secondary)
					uIEventButtonMask |= UIEventButtonMask.Secondary;

				result.ButtonMaskRequired = uIEventButtonMask;
			}

			return result;
		}

		// The tap recognizer lives on the label or, when the label has a wrapper (shadow, clip), on that wrapper.
		static bool IsSelectableLabelText(UIView? tapView, UIView? otherView)
		{
			for (var view = otherView; view is not null; view = view.Superview)
			{
				if (view is MauiLabel label && label.IsSelectionView(otherView))
				{
					// Only the label itself or the wrapper that hosts its gestures, never an unrelated ancestor.
					return tapView == label || (tapView is WrapperView && label.Superview == tapView);
				}
			}

			return false;
		}

		static bool ShouldRecognizeTapsTogether(UIGestureRecognizer gesture, UIGestureRecognizer other)
		{
			// If multiple tap gestures are potentially firing (because multiple tap gesture recognizers have been
			// added to the MAUI Element), we want to allow them to fire simultaneously if they have the same number
			// of taps and touches

			var tap = gesture as UITapGestureRecognizer;
			if (tap == null)
			{
				return false;
			}

			// The text view of a selectable label has its own recognizers that would otherwise win over the label's taps.
			if (IsSelectableLabelText(tap.View, other.View))
			{
				return true;
			}

			var otherTap = other as UITapGestureRecognizer;
			if (otherTap == null)
			{
				return false;
			}

			if (!Equals(tap.View, otherTap.View))
			{
				return false;
			}

			if (tap.NumberOfTapsRequired != otherTap.NumberOfTapsRequired)
			{
				return false;
			}

			if (tap.NumberOfTouchesRequired != otherTap.NumberOfTouchesRequired)
			{
				return false;
			}

			return true;
		}

		bool TryGetTapGestureRecognizer(IGestureRecognizer? recognizer, out TapGestureRecognizer? tapGestureRecognizer)
		{
			tapGestureRecognizer =
					recognizer as TapGestureRecognizer ??
					(recognizer as ChildGestureRecognizer)?.GestureRecognizer as TapGestureRecognizer;

			return tapGestureRecognizer != null;
		}

		bool TryGetSwipeGestureRecognizer(IGestureRecognizer? recognizer, out SwipeGestureRecognizer? swipeGestureRecognizer)
		{
			swipeGestureRecognizer =
					recognizer as SwipeGestureRecognizer ??
					(recognizer as ChildGestureRecognizer)?.GestureRecognizer as SwipeGestureRecognizer;

			return swipeGestureRecognizer != null;
		}

		bool TryGetLongPressGestureRecognizer(IGestureRecognizer? recognizer, out LongPressGestureRecognizer? longPressGestureRecognizer)
		{
			longPressGestureRecognizer =
					recognizer as LongPressGestureRecognizer ??
					(recognizer as ChildGestureRecognizer)?.GestureRecognizer as LongPressGestureRecognizer;

			return longPressGestureRecognizer != null;
		}

		void LoadRecognizers()
		{
			if (ElementGestureRecognizers == null)
				return;

			UIDragInteraction? uIDragInteraction = null;
			UIDropInteraction? uIDropInteraction = null;

			if (_dragAndDropDelegate != null && PlatformView != null)
			{
				if (OperatingSystem.IsIOSVersionAtLeast(11))
				{
					if (_dragInteraction is not null && _dragInteraction.View != PlatformView)
					{
						_interactions.Remove(_dragInteraction);
						_dragInteraction = null;
					}

					if (_dropInteraction is not null && _dropInteraction.View != PlatformView)
					{
						_interactions.Remove(_dropInteraction);
						_dropInteraction = null;
					}

					uIDragInteraction = _dragInteraction;
					uIDropInteraction = _dropInteraction;
				}
			}

			bool dragFound = false;
			bool dropFound = false;

			if (PlatformView != null &&
				_handler.VirtualView is View v &&
				(v.HasAccessibleTapGesture() || v.HasAccessibleLongPressGesture()) &&
				(PlatformView.AccessibilityTraits & UIAccessibilityTrait.Button) != UIAccessibilityTrait.Button)
			{
				PlatformView.AccessibilityTraits |= UIAccessibilityTrait.Button;
				_addedFlags |= UIAccessibilityTrait.Button;

				// Ensure container views are marked as accessibility elements so VoiceOver
				// can announce the Button trait and make the container focusable for VoiceOver.
				// Skip if IsAccessibilityElement is already true (e.g. set by SemanticExtensions for a
				// Hint/Description on this layout) — when the container is already a leaf accessibility
				// element, ShouldGroupAccessibilityChildren is ignored by UIKit and would be redundant.
				//
				// LIMITATION (Path A — gesture-only, no Hint/Description): Setting
				// ShouldGroupAccessibilityChildren = true alone does NOT make the layout focusable to
				// VoiceOver; UIKit only focuses views whose IsAccessibilityElement is true. So for a
				// tappable layout without any Semantics set, VoiceOver still navigates directly to the
				// individual children, the Button trait above is silenced, and the
				// AccessibilityActivateCallback registered below is never reached via VoiceOver.
				// This is a pre-existing UIKit constraint, intentionally not addressed by this fix
				// (which targets the Hint scenario from issue #34380).
				if (!PlatformView.ShouldGroupAccessibilityChildren
					&& !PlatformView.IsAccessibilityElement
					&& _handler.VirtualView is global::Microsoft.Maui.ILayout)
				{
					// Capture the pre-existing value so cleanup can restore it (mirrors the
					// _defaultAccessibilityRespondsToUserInteraction pattern below).
					_defaultShouldGroupAccessibilityChildren = PlatformView.ShouldGroupAccessibilityChildren;
					PlatformView.ShouldGroupAccessibilityChildren = true;
					_setShouldGroupAccessibilityChildren = true;
				}

				// UIKit's default accessibilityActivate() simulates touch events which are intermittently
				// unreliable for UITapGestureRecognizer (especially on macOS Catalyst Ctrl+Option+Space).
				// Bypass that path by directly invoking SendTapped on the MAUI TapGestureRecognizer for
				// both iOS and Catalyst. VoiceOver activation is a single semantic event — UIKit's
				// simulated-touch path also does not honor NumberOfTapsRequired > 1 from a VoiceOver
				// activation, so the direct path does not regress that scenario and makes activation
				// reliable across both platforms.
				// This block is decoupled from the grouping block above so it also registers when
				// SemanticExtensions already promoted the container (layout with Hint + gesture).
				// Note: Only Microsoft.Maui.Platform.MauiView exposes AccessibilityActivateCallback,
				// so layouts whose platform view is not a MauiView (e.g. Border, ScrollView, custom
				// container handlers) fall back to UIKit's default simulated-touch activation path.
				if (PlatformView is Microsoft.Maui.Platform.MauiView mauiView &&
					_handler.VirtualView is global::Microsoft.Maui.ILayout)
				{
					var weakThis = new WeakReference<GesturePlatformManager>(this);

					mauiView.AccessibilityActivateCallback = () =>
					{
						if (!weakThis.TryGetTarget(out var manager))
						{
							return false;
						}

						var view = manager._handler?.VirtualView as View;

						if (view is null)
						{
							return false;
						}

						// Honor the same gates UIKit's touch dispatch would have applied. VoiceOver
						// activation bypasses UIKit's hit-testing/touch path, so without these
						// guards a disabled or input-transparent layout would still fire its tap.
						if (!view.IsEnabled || view.InputTransparent)
						{
							return false;
						}

						if (view.HasAccessibleTapGesture(out var tap))
						{
							tap.SendTapped(view);
							return true;
						}

						return false;
					};

					_setAccessibilityActivateCallback = true;
				}

				if (OperatingSystem.IsIOSVersionAtLeast(13) || OperatingSystem.IsMacCatalystVersionAtLeast(13)
#if TVOS
				|| OperatingSystem.IsTvOSVersionAtLeast(11)
#endif
					)
				{
					_defaultAccessibilityRespondsToUserInteraction = PlatformView.AccessibilityRespondsToUserInteraction;
					PlatformView.AccessibilityRespondsToUserInteraction = true;
				}
			}

			_interactions.Clear();

			for (int i = 0; i < ElementGestureRecognizers.Count; i++)
			{
				IGestureRecognizer recognizer = ElementGestureRecognizers[i];

				if (_gestureRecognizers.TryGetValue(recognizer, out var registered) &&
					!ReferenceEquals(registered, _noNativeRecognizers))
					continue;

				if (registered is null &&
					TryGetTapGestureRecognizer(recognizer, out TapGestureRecognizer? tapGestureRecognizer) &&
					tapGestureRecognizer != null)
				{
					tapGestureRecognizer.PropertyChanged += OnTapGestureRecognizerPropertyChanged;
				}

				if (TryGetSwipeGestureRecognizer(recognizer, out SwipeGestureRecognizer? swipeGestureRecognizer) && swipeGestureRecognizer != null)
				{
					swipeGestureRecognizer.PropertyChanged += OnSwipeGestureRecognizerPropertyChanged;
				}

				if (TryGetLongPressGestureRecognizer(recognizer, out LongPressGestureRecognizer? longPressGestureRecognizer) && longPressGestureRecognizer != null)
				{
					longPressGestureRecognizer.PropertyChanged += OnLongPressGestureRecognizerPropertyChanged;
				}

				// AddFakeRightClickForMacCatalyst returns the button mask for the processed tap gesture
				// If a fake gesture wasn't added then it just returns 0
				// If a fake gesture was added then we return the button mask fromm the tap gesture
				// If the user only cares about right click then we'll just exit now
				// so that an additional tap gesture doesn't get added
				if (AddFakeRightClickForMacCatalyst(recognizer) == ButtonsMask.Secondary)
				{
					// Track the property subscription even though there is no native gesture recognizer.
					_gestureRecognizers[recognizer] = _noNativeRecognizers;
					continue;
				}

				if (OperatingSystem.IsIOSVersionAtLeast(11) && recognizer is DragGestureRecognizer)
				{
					dragFound = true;
					_dragAndDropDelegate = _dragAndDropDelegate ?? new DragAndDropDelegate(_handler);
					if (uIDragInteraction == null && PlatformView != null)
					{
						var interaction = new UIDragInteraction(_dragAndDropDelegate);
						interaction.Enabled = true;
						_interactions.Add(interaction);
						_dragInteraction = interaction;
						PlatformView.AddInteraction(interaction);
					}
				}

				if (OperatingSystem.IsIOSVersionAtLeast(11) && recognizer is DropGestureRecognizer)
				{
					dropFound = true;
					_dragAndDropDelegate = _dragAndDropDelegate ?? new DragAndDropDelegate(_handler);
					if (uIDropInteraction == null && PlatformView != null)
					{
						var interaction = new UIDropInteraction(_dragAndDropDelegate);
						_interactions.Add(interaction);
						_dropInteraction = interaction;
						PlatformView.AddInteraction(interaction);
					}
				}

				var nativeRecognizers = GetPlatformRecognizer(recognizer);

				if (nativeRecognizers is null)
					continue;

				_gestureRecognizers[recognizer] = nativeRecognizers;
				foreach (UIGestureRecognizer? nativeRecognizer in nativeRecognizers)
				{
					if (nativeRecognizer != null && PlatformView != null)
					{
						_proxy ??= new ShouldReceiveTouchProxy(this);
						nativeRecognizer.ShouldReceiveTouch = _proxy.ShouldReceiveTouch;

						PlatformView.AddGestureRecognizer(nativeRecognizer);

					}
				}
			}

			// Make tap recognizers require long press recognizers to fail first.
			// This prevents taps from firing when the user performs a long press.
			ConfigureTapLongPressFailureRequirements();

			if (OperatingSystem.IsIOSVersionAtLeast(11))
			{
				if (!dragFound && uIDragInteraction != null && PlatformView != null)
				{
					PlatformView.RemoveInteraction(uIDragInteraction);
					_dragInteraction = null;
				}

				if (!dropFound && uIDropInteraction != null && PlatformView != null)
				{
					PlatformView.RemoveInteraction(uIDropInteraction);
					_dropInteraction = null;
				}
			}

			var toRemove = new List<IGestureRecognizer>();

			foreach (var key in _gestureRecognizers.Keys)
			{
				if (!ElementGestureRecognizers.Contains(key))
					toRemove.Add(key);
			}

			for (int i = 0; i < toRemove.Count; i++)
			{
				IGestureRecognizer gestureRecognizer = toRemove[i];
				var uiRecognizers = _gestureRecognizers[gestureRecognizer];
				_gestureRecognizers.Remove(gestureRecognizer);

				if (TryGetTapGestureRecognizer(gestureRecognizer, out TapGestureRecognizer? tapGestureRecognizer) &&
					tapGestureRecognizer != null)
				{
					tapGestureRecognizer.PropertyChanged -= OnTapGestureRecognizerPropertyChanged;
				}

				foreach (var uiRecognizer in uiRecognizers)
				{
					if (uiRecognizer is null)
						continue;

					PlatformView?.RemoveGestureRecognizer(uiRecognizer);
					_itemTapTouchDefaults?.Remove(uiRecognizer);

					if (TryGetSwipeGestureRecognizer(gestureRecognizer, out SwipeGestureRecognizer? swipeGestureRecognizer) &&
						swipeGestureRecognizer != null)
					{
						swipeGestureRecognizer.PropertyChanged -= OnSwipeGestureRecognizerPropertyChanged;
					}

					if (TryGetLongPressGestureRecognizer(gestureRecognizer, out LongPressGestureRecognizer? longPressGestureRecognizer) &&
						longPressGestureRecognizer != null)
					{
						longPressGestureRecognizer.PropertyChanged -= OnLongPressGestureRecognizerPropertyChanged;
					}

					uiRecognizer.Dispose();
				}
			}

			if (PlatformView != null && OperatingSystem.IsIOSVersionAtLeast(11))
			{
				for (int i = _fakeRightClickInteractions.Count - 1; i >= 0; i--)
				{
					var interaction = _fakeRightClickInteractions[i];
					if (!_interactions.Contains(interaction))
					{
						PlatformView.RemoveInteraction(interaction);
						_fakeRightClickInteractions.RemoveAt(i);
					}
				}
			}
		}

		void OnTapGestureRecognizerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.Is(TapGestureRecognizer.ButtonsProperty))
			{
				LoadRecognizers();
			}
			else if (e.Is(TapGestureRecognizer.NumberOfTapsRequiredProperty) && sender is TapGestureRecognizer tapGesture)
			{
				UpdateNumberOfTapsRequired(tapGesture);
			}
		}

		void UpdateNumberOfTapsRequired(TapGestureRecognizer tapGesture)
		{
			foreach (var kvp in _gestureRecognizers)
			{
				var key = kvp.Key;

				// Direct case: key IS the TapGestureRecognizer
				// Span case: key is a ChildGestureRecognizer wrapping it
				var resolvedGesture = key as TapGestureRecognizer
					?? (key as ChildGestureRecognizer)?.GestureRecognizer as TapGestureRecognizer;

				if (resolvedGesture != tapGesture)
					continue;

				foreach (var uiRecognizer in kvp.Value)
				{
					if (uiRecognizer is UITapGestureRecognizer uiTapGestureRecognizer)
					{
						uiTapGestureRecognizer.NumberOfTapsRequired = (uint)tapGesture.NumberOfTapsRequired;
					}
				}
			}
		}

		void OnSwipeGestureRecognizerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.Is(SwipeGestureRecognizer.DirectionProperty) &&
				sender is SwipeGestureRecognizer swipeGesture &&
				_gestureRecognizers.TryGetValue(swipeGesture, out var uiRecognizers))
			{
				foreach (var uiRecognizer in uiRecognizers)
				{
					if (uiRecognizer is UISwipeGestureRecognizer uiSwipe)
					{
						UpdateSwipeGestureDirection(uiSwipe, swipeGesture.Direction);
						break;
					}
				}
			}
		}

		void OnLongPressGestureRecognizerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if ((e.Is(LongPressGestureRecognizer.MinimumPressDurationProperty) ||
				e.Is(LongPressGestureRecognizer.AllowableMovementProperty) ||
				e.Is(LongPressGestureRecognizer.NumberOfTouchesRequiredProperty)) &&
				sender is LongPressGestureRecognizer longPressGesture &&
				_gestureRecognizers.TryGetValue(longPressGesture, out var uiRecognizers))
			{
				foreach (var uiRecognizer in uiRecognizers)
				{
					if (uiRecognizer is UILongPressGestureRecognizer uiLongPress)
					{
						uiLongPress.MinimumPressDuration = longPressGesture.MinimumPressDuration / 1000.0;
						uiLongPress.AllowableMovement = (nfloat)longPressGesture.AllowableMovement;
						uiLongPress.NumberOfTouchesRequired = (nuint)longPressGesture.NumberOfTouchesRequired;
						break;
					}
				}
			}
		}

		class ShouldReceiveTouchProxy
		{
			readonly WeakReference<GesturePlatformManager> _manager;

			public ShouldReceiveTouchProxy(GesturePlatformManager manager) => _manager = new(manager);

			public bool ShouldReceiveTouch(UIGestureRecognizer recognizer, UITouch touch)
			{
				if (!_manager.TryGetTarget(out var manager))
					return false;

				var platformView = manager.PlatformView;
				var virtualView = manager._handler?.VirtualView;

				if (virtualView == null || platformView == null)
				{
					return false;
				}

				if (virtualView.InputTransparent)
				{
					return false;
				}

				if (!virtualView.IsEnabled)
				{
					return false;
				}

				if (recognizer is UITapGestureRecognizer)
				{
					// Keep native item selection alive when the template root also recognizes taps.
					if (virtualView is View { Parent: SelectableItemsView { SelectionMode: not SelectionMode.None } } &&
						platformView.GetParentOfType<UICollectionViewCell>() is { } cell &&
						cell.GetParentOfType<UICollectionView>()?.IndexPathForCell(cell) is not null)
					{
						manager._itemTapTouchDefaults ??= new();
						manager._itemTapTouchDefaults.TryAdd(recognizer, (recognizer.CancelsTouchesInView, recognizer.DelaysTouchesEnded));
						recognizer.CancelsTouchesInView = false;
						// Deliver the first release while a double-tap recognizer is still waiting.
						recognizer.DelaysTouchesEnded = false;
					}
					else if (manager._itemTapTouchDefaults?.Remove(recognizer, out var defaults) == true)
					{
						recognizer.CancelsTouchesInView = defaults.CancelsTouches;
						recognizer.DelaysTouchesEnded = defaults.DelaysTouchesEnded;
					}
				}

				if (recognizer is UITapGestureRecognizer &&
					IsTouchOnSelectableCollectionViewItem(touch, platformView, out var touchedCollectionView) &&
					(virtualView is not SelectableItemsView || !ReferenceEquals(touchedCollectionView, platformView)))
				{
					return false;
				}

				if (touch.View == platformView)
				{
					return true;
				}

				// If the touch is coming from the UIView our handler is wrapping (e.g., if it's  
				// wrapping a UIView which already has a gesture recognizer), then we should let it through
				// (This goes for children of that control as well)

				if (touch.View.IsDescendantOfView(platformView) &&
					(touch.View.GestureRecognizers?.Length > 0 || platformView.GestureRecognizers?.Length > 0))
				{
					return true;
				}

				return false;
			}

			// Checks whether the touch occurred on an actual item within a selectable CollectionView.
			static bool IsTouchOnSelectableCollectionViewItem(UITouch touch, UIView platformView, out MauiCollectionView? touchedCollectionView)
			{
				touchedCollectionView = null;
				for (var view = touch.View; view is not null; view = view.Superview)
				{
					if (view is MauiCollectionView { AllowsSelection: true } collectionView &&
						(ReferenceEquals(collectionView, platformView) || collectionView.IsDescendantOfView(platformView)))
					{
						var location = touch.LocationInView(collectionView);
						if (collectionView.IndexPathForItemAtPoint(location) is not null)
						{
							touchedCollectionView = collectionView;
							return true;
						}
					}

					if (ReferenceEquals(view, platformView))
					{
						break;
					}
				}

				return false;
			}
		}

		void GestureRecognizersOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs notifyCollectionChangedEventArgs)
		{
			if (_disposed || !ReferenceEquals(_handler.VirtualView, _view))
				return;

			if (PlatformView != null)
			{
				PlatformView.AccessibilityTraits &= ~_addedFlags;

				ResetAccessibilityPromotionFlags();

				if (OperatingSystem.IsIOSVersionAtLeast(13) || OperatingSystem.IsMacCatalystVersionAtLeast(13))
				{
					if (_defaultAccessibilityRespondsToUserInteraction != null)
						PlatformView.AccessibilityRespondsToUserInteraction = _defaultAccessibilityRespondsToUserInteraction.Value;
				}
			}

			_addedFlags = UIAccessibilityTrait.None;
			_defaultAccessibilityRespondsToUserInteraction = null;
			LoadRecognizers();
			UpdateReadOnlyEntryInteraction();
		}

		void UpdateReadOnlyEntryInteraction()
		{
			if (_view is IEntry entry && ReferenceEquals(_handler.VirtualView, entry) &&
				_handler.PlatformView is Microsoft.Maui.Platform.MauiTextField { ReadOnlyEntryGesturesEnabled: true } textField)
			{
				bool hasGestures = _view.GestureRecognizers.Count > 0;
				if (hasGestures != ReferenceEquals(textField.MauiGestureEntry, entry))
				{
					textField.MauiGestureEntry = hasGestures ? entry : null;
					_handler.UpdateValue(nameof(IView.InputTransparent));
				}
			}
		}

		// Reverts any accessibility-related state this manager set on the platform view when a
		// tap gesture was wired up. Called from both Disconnect() and the gesture-collection-changed
		// path so the two stay in sync.
		void ResetAccessibilityPromotionFlags()
		{
			if (PlatformView is null)
			{
				return;
			}

			if (_setShouldGroupAccessibilityChildren)
			{
				PlatformView.ShouldGroupAccessibilityChildren = _defaultShouldGroupAccessibilityChildren ?? false;
			}

			if (_setAccessibilityActivateCallback && PlatformView is Microsoft.Maui.Platform.MauiView mv)
			{
				mv.AccessibilityActivateCallback = null;
			}

			_setShouldGroupAccessibilityChildren = false;
			_setAccessibilityActivateCallback = false;
			_defaultShouldGroupAccessibilityChildren = null;
		}

		void OnElementChanged(object sender, VisualElementChangedEventArgs e)
		{
			if (e.OldElement != null)
			{
				// unhook
				var oldView = e.OldElement as View;
				if (oldView?.GestureRecognizersOrEmpty is ObservableCollection<IGestureRecognizer> oldRecognizers)
				{
					oldRecognizers.CollectionChanged -= _collectionChangedHandler;
				}
			}

			if (e.NewElement != null)
			{
				// hook
				if (ElementGestureRecognizers != null)
				{
					ElementGestureRecognizers.CollectionChanged += _collectionChangedHandler;
					LoadRecognizers();
				}
			}
		}

		ButtonsMask AddFakeRightClickForMacCatalyst(IGestureRecognizer recognizer)
		{
			if (OperatingSystem.IsIOSVersionAtLeast(13, 4) && OperatingSystem.IsMacCatalyst())
			{
				TryGetTapGestureRecognizer(recognizer, out TapGestureRecognizer? tapRecognizer);

				if (tapRecognizer == null || (tapRecognizer.Buttons & ButtonsMask.Secondary) != ButtonsMask.Secondary)
				{
					return (ButtonsMask)0;
				}

				for (int i = _fakeRightClickInteractions.Count - 1; i >= 0; i--)
				{
					var faker = _fakeRightClickInteractions[i];

					// check if this gesture was already added
					if (faker.TapGestureRecognizer != tapRecognizer)
						continue;

					if (faker.View == PlatformView)
					{
						_interactions.Add(faker);
						return tapRecognizer.Buttons;
					}

					_fakeRightClickInteractions.RemoveAt(i);
					_interactions.Remove(faker);
				}

				var fakeInteraction = new FakeRightClickContextMenuInteraction(tapRecognizer, this);
				_interactions.Add(fakeInteraction);
				_fakeRightClickInteractions.Add(fakeInteraction);

				PlatformView?.AddInteraction(fakeInteraction);

				return tapRecognizer.Buttons;
			}

			return (ButtonsMask)0;
		}

		[SupportedOSPlatform("ios13.0")]
		[SupportedOSPlatform("maccatalyst13.0.0")]
		[UnsupportedOSPlatform("tvos")]
		internal class FakeRightClickContextMenuInteraction : UIContextMenuInteraction
		{
			// Store a reference to the platform delegate so that it is not garbage collected
			[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The strong reference is required to keep the UIContextMenuInteractionDelegate alive for the interaction lifetime.")]
			FakeRightClickDelegate? _dontCollectMePlease;

			public FakeRightClickContextMenuInteraction(TapGestureRecognizer tapGestureRecognizer, GesturePlatformManager gestureManager)
				: base(new FakeRightClickDelegate(tapGestureRecognizer, gestureManager))
			{
				_dontCollectMePlease = Delegate as FakeRightClickDelegate;
			}

			public TapGestureRecognizer? TapGestureRecognizer => _dontCollectMePlease?.TapGestureRecognizer;

			class FakeRightClickDelegate : UIContextMenuInteractionDelegate
			{
				WeakReference _recognizer;
				WeakReference _gestureManager;

				public TapGestureRecognizer? TapGestureRecognizer => _recognizer.Target as TapGestureRecognizer;
				public FakeRightClickDelegate(TapGestureRecognizer tapGestureRecognizer, GesturePlatformManager gestureManager)
				{
					_recognizer = new WeakReference(tapGestureRecognizer);
					_gestureManager = new WeakReference(gestureManager);
				}

				public override UIContextMenuConfiguration? GetConfigurationForMenu(UIContextMenuInteraction interaction, CGPoint location)
				{
					if (TapGestureRecognizer?.NumberOfTapsRequired == 1)
						ProcessRecognizerHandlerTap(_gestureManager, _recognizer, location, 1);

					return null;
				}
			}
		}

		[SupportedOSPlatform("ios13.0")]
		[SupportedOSPlatform("maccatalyst13.0.0")]
		[UnsupportedOSPlatform("tvos")]
		internal class FakeRightClickPointerInteraction : UIContextMenuInteraction
		{
			// Store a reference to the platform delegate so that it is not garbage collected
			[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The strong reference is required to keep the UIContextMenuInteractionDelegate alive for the interaction lifetime.")]
			FakeRightClickPointerDelegate? _dontCollectMePlease;
			bool _disposed;

			public FakeRightClickPointerInteraction(PointerGestureRecognizer pointerGestureRecognizer, GesturePlatformManager gestureManager)
				: base(new FakeRightClickPointerDelegate(pointerGestureRecognizer, gestureManager))
			{
				_dontCollectMePlease = Delegate as FakeRightClickPointerDelegate;
			}

			public PointerGestureRecognizer? PointerGestureRecognizer => _dontCollectMePlease?.PointerGestureRecognizer;

			protected override void Dispose(bool disposing)
			{
				if (_disposed)
					return;
				if (disposing)
				{
					_dontCollectMePlease = null; // release strong reference
				}
				_disposed = true;
				base.Dispose(disposing);
			}

			class FakeRightClickPointerDelegate : UIContextMenuInteractionDelegate
			{
				WeakReference _recognizer;
				WeakReference _gestureManager;

				public PointerGestureRecognizer? PointerGestureRecognizer => _recognizer.Target as PointerGestureRecognizer;
				public FakeRightClickPointerDelegate(PointerGestureRecognizer pointerGestureRecognizer, GesturePlatformManager gestureManager)
				{
					_recognizer = new WeakReference(pointerGestureRecognizer);
					_gestureManager = new WeakReference(gestureManager);
				}

				public override UIContextMenuConfiguration? GetConfigurationForMenu(UIContextMenuInteraction interaction, CGPoint location)
				{
					// This method is called when a right-click occurs on Mac Catalyst
					// We simulate a right-click pointer press event
					if (_gestureManager.Target is GesturePlatformManager eventTracker &&
						_recognizer.Target is PointerGestureRecognizer pointerGestureRecognizer &&
						eventTracker._handler?.VirtualView is View view)
					{
						// Check if this recognizer should respond to secondary button
						if ((pointerGestureRecognizer.Buttons & ButtonsMask.Secondary) == ButtonsMask.Secondary)
						{
							pointerGestureRecognizer.SendPointerPressed(view,
								(relativeTo) => CalculatePosition(relativeTo, location, null, new WeakReference(eventTracker)),
								null,
								ButtonsMask.Secondary);

							// Immediately send pointer released event
							if (_gestureManager.Target is GesturePlatformManager gt
								&& _recognizer.Target is PointerGestureRecognizer pgr2
								&& gt._handler?.VirtualView is View view2)
							{
								view2.Dispatcher?.Dispatch(() => pgr2.SendPointerReleased(view2,
									(relativeTo) => CalculatePosition(relativeTo, location, null, new WeakReference(gt)),
									null,
									ButtonsMask.Secondary));
							}
						}
					}

					// Return null to prevent actual context menu from appearing
					// We only want to detect the right-click, not show a menu
					return null;
				}
			}
		}
	}
}