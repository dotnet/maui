using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Input;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI.Core;

namespace Microsoft.Maui.Controls.Platform
{
	class GesturePlatformManager : IGesturePlatformManager
	{
		readonly IPlatformViewHandler _handler;
		readonly NotifyCollectionChangedEventHandler _collectionChangedHandler;
		readonly List<uint> _fingers = new List<uint>();
		// Tracks tap recognizers that currently have HandleTapGestureRecognizerPropertyChanged subscribed.
		// Using an explicit set ensures removed recognizers are unsubscribed even after they leave GestureRecognizers,
		// preventing stale PropertyChanged subscriptions from keeping this manager alive (memory leak fix).
		readonly HashSet<TapGestureRecognizer> _subscribedTapRecognizers = new();
		FrameworkElement? _container;
		FrameworkElement? _control;
		VisualElement? _element;
		TappedEventHandler? _tappedEventHandler;
		DoubleTappedEventHandler? _doubleTappedEventHandler;
		PointerEventHandler? _pgrPointerWheelChangedHandler;

		// Text input controls and selectable text mark Tapped/DoubleTapped as handled, so listen for handled events too.
		bool ReceivesHandledTapEvents => _control is TextBox || (_control is TextBlock && Element is Label { IsTextSelectable: true });
		LongPressGestureHandler? _longPressGestureHandler;

		SubscriptionFlags _subscriptionFlags = SubscriptionFlags.None;

		bool _isDisposed;
		bool _isPanning;
		bool _isSwiping;
		bool _isPinching;
		bool _wasPanGestureStartedSent;
		bool _wasPinchGestureStartedSent;
		const string _doNotUsePropertyString = "_XFPropertes_DONTUSE";

		public GesturePlatformManager(IViewHandler handler)
		{
			_handler = (IPlatformViewHandler)handler;
			_collectionChangedHandler = ModelGestureRecognizersOnCollectionChanged;

			if (_handler.VirtualView == null)
			{
				throw new ArgumentNullException(nameof(handler.VirtualView));
			}

			if (_handler.PlatformView == null)
			{
				throw new ArgumentNullException(nameof(handler.PlatformView));
			}

			Element = (VisualElement)_handler.VirtualView;
			Control = _handler.PlatformView;

			if (_handler.ContainerView != null)
			{
				Container = _handler.ContainerView;
			}
			else
			{
				Container = _handler.PlatformView;
			}
		}

		public FrameworkElement? Container
		{
			get { return _container; }
			set
			{
				if (_container == value)
				{
					return;
				}

				ClearContainerEventHandlers();
				// Recognizer refreshes keep the same container, so an in-progress recovered pan must survive them.
				ClearRecoveredPanPointers();

				_container = value;

				UpdatingGestureRecognizers();
			}
		}

		ObservableCollection<IGestureRecognizer>? ElementGestureRecognizers =>
			(_handler.VirtualView as Element)?.GetCompositeGestureRecognizers() as ObservableCollection<IGestureRecognizer>;

		// TODO MAUI
		// Do we need to provide a hook for this in the handlers?
		// For now I just built this ugly matching statement
		// to replicate our handlers where we are setting this to true
		public bool PreventGestureBubbling =>
			(Element?.Handler as ViewHandler)?.PreventGestureBubbling ?? false;

		public FrameworkElement? Control
		{
			get { return _control; }
			set
			{
				if (_control == value)
				{
					return;
				}

				if (_control is not null)
				{
					if ((_subscriptionFlags & SubscriptionFlags.ControlTapEventSubscribed) != 0)
					{
						_control.Tapped -= HandleTapped;
					}

					if ((_subscriptionFlags & SubscriptionFlags.ControlDoubleTapEventSubscribed) != 0)
					{
						_control.DoubleTapped -= HandleDoubleTapped;
					}

					// Needed for handler re-use or hot-reload: if _control is reassigned while a KeyDown
					// subscription is live, detach it from the old ContentPanel before the swap.
					// During Dispose this is a no-op because ClearContainerEventHandlers() already
					// cleared ContentPanelKeyDownSubscribed before Control is set to null.
					UpdateContentPanelIsTapStop(false);
				}

				_control = value;

				if (PreventGestureBubbling)
				{
					UpdatingGestureRecognizers();
				}
			}
		}

		void SendEventArgs<TRecognizer>(Action<TRecognizer> func)
		{
			if (_container is null && _control is null)
			{
				return;
			}

			var view = Element as View;
			var gestures = view?.GestureRecognizersOrEmpty;

			if (gestures is null)
			{
				return;
			}

			foreach (var gesture in gestures)
			{
				if (gesture is TRecognizer recognizer)
				{
					func(recognizer);
				}
			}
		}

		void HandleDragLeave(object sender, Microsoft.UI.Xaml.DragEventArgs e)
		{
			var dragEventArgs = ToDragEventArgs(e, new PlatformDragEventArgs(sender as UIElement, e));

			dragEventArgs.AcceptedOperation = (DataPackageOperation)((int)dragEventArgs.AcceptedOperation);
			SendEventArgs<DropGestureRecognizer>(rec =>
			{
				if (!rec.AllowDrop)
				{
					return;
				}

				var operationPriorToSend = dragEventArgs.AcceptedOperation;
				rec.SendDragLeave(dragEventArgs);

				// If you set the AcceptedOperation to a value it was already set to
				// it causes the related animation to remain visible when the dragging component leaves
				// for example
				// e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
				// Even if AcceptedOperation is already set to Copy it will cause the copy animation
				// to remain even after the dragged element has left
				if (!dragEventArgs.PlatformArgs?.Handled ?? true && operationPriorToSend != dragEventArgs.AcceptedOperation)
				{
					var result = (int)dragEventArgs.AcceptedOperation;
					e.AcceptedOperation = (global::Windows.ApplicationModel.DataTransfer.DataPackageOperation)result;
				}
			});
		}

		void HandleDragOver(object sender, Microsoft.UI.Xaml.DragEventArgs e)
		{
			var dragEventArgs = ToDragEventArgs(e, new PlatformDragEventArgs(sender as UIElement, e));

			SendEventArgs<DropGestureRecognizer>(rec =>
			{
				if (!rec.AllowDrop)
				{
					e.AcceptedOperation = global::Windows.ApplicationModel.DataTransfer.DataPackageOperation.None;
					return;
				}

				rec.SendDragOver(dragEventArgs);
				if (!dragEventArgs.PlatformArgs?.Handled ?? true)
				{
					var result = (int)dragEventArgs.AcceptedOperation;
					e.AcceptedOperation = (global::Windows.ApplicationModel.DataTransfer.DataPackageOperation)result;
				}
			});
		}

		void HandleDropCompleted(UIElement sender, Microsoft.UI.Xaml.DropCompletedEventArgs e)
		{
			var args = new DropCompletedEventArgs(new PlatformDropCompletedEventArgs(sender, e));
			SendEventArgs<DragGestureRecognizer>(rec => rec.SendDropCompleted(args));
		}

		void HandleDrop(object sender, Microsoft.UI.Xaml.DragEventArgs e)
		{
			var datapackage = e.DataView.Properties[_doNotUsePropertyString] as DataPackage;
			VisualElement? element = null;

			if (sender is IViewHandler handler &&
				handler.VirtualView is VisualElement ve)
			{
				element = ve;
			}

			var args = new DropEventArgs(datapackage?.View, (relativeTo) => GetPosition(relativeTo, e), new PlatformDropEventArgs(sender as UIElement, e));
			SendEventArgs<DropGestureRecognizer>(async rec =>
			{
				if (!rec.AllowDrop)
				{
					return;
				}

				try
				{
					await rec.SendDrop(args);
				}
				catch (Exception dropExc)
				{
					MauiLogger<DropGestureRecognizer>.Log(LogLevel.Warning, dropExc, "Error sending event");
				}
			});
		}

		void HandleDragStarting(UIElement sender, Microsoft.UI.Xaml.DragStartingEventArgs e)
		{
			SendEventArgs<DragGestureRecognizer>(rec =>
			{
				if (!rec.CanDrag || Element is not View view)
				{
					e.Cancel = true;
					return;
				}

				var args = rec.SendDragStarting(view, (relativeTo) => GetPosition(relativeTo, e), new PlatformDragStartingEventArgs(sender, e));

				e.Data.Properties[_doNotUsePropertyString] = args.Data;

#pragma warning disable CS0618 // Type or member is obsolete
				if ((!args.Handled || (!args.PlatformArgs?.Handled ?? true)) && sender is IViewHandler handler)
#pragma warning restore CS0618 // Type or member is obsolete
				{
					if (handler?.PlatformView is UI.Xaml.Controls.Image nativeImage &&
						nativeImage.Source is BitmapImage bi && bi.UriSource != null)
					{
						e.Data.SetBitmap(RandomAccessStreamReference.CreateFromUri(bi.UriSource));
					}
					else if (!String.IsNullOrWhiteSpace(args.Data.Text))
					{
						Uri? uri;
						if (Uri.TryCreate(args.Data.Text, UriKind.Absolute, out uri))
						{
							if (args.Data.Text.StartsWith("http", StringComparison.OrdinalIgnoreCase))
							{
								e.Data.SetWebLink(uri);
							}
							else
							{
								e.Data.SetApplicationLink(uri);
							}
						}
						else
						{
							e.Data.SetText(args.Data.Text);
						}
					}

					e.AllowedOperations = global::Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
				}

				e.Cancel = args.Cancel;
			});
		}

		public VisualElement? Element
		{
			get { return _element; }
			set
			{
				if (_element == value)
					return;

				if (_element is View && ElementGestureRecognizers is { } gestureRecognizersBefore)
				{
					gestureRecognizersBefore.CollectionChanged -= _collectionChangedHandler;
				}

				// Unsubscribe from the old element before swapping, to avoid stale callbacks.
				_element?.PropertyChanged -= HandleElementPropertyChanged;

				_element = value;

				if (_element is View && ElementGestureRecognizers is { } gestureRecognizersAfter)
				{
					gestureRecognizersAfter.CollectionChanged += _collectionChangedHandler;
				}

				// Subscribe to IsEnabled changes so Border keyboard focus state stays in sync
				// when IsEnabled is toggled at runtime (ContentPanel is a Panel, not a Control,
				// so MapIsEnabled does not propagate IsEnabled to it automatically).
				_element?.PropertyChanged += HandleElementPropertyChanged;
			}
		}

		public void Dispose()
		{
			Dispose(true);
			GC.SuppressFinalize(this);
		}

		void ClearContainerEventHandlers()
		{
			if (_container != null)
			{
				if ((_subscriptionFlags & SubscriptionFlags.ContainerDragEventsSubscribed) != 0)
				{
					_subscriptionFlags &= ~SubscriptionFlags.ContainerDragEventsSubscribed;

					_container.CanDrag = false;
					_container.DragStarting -= HandleDragStarting;
					_container.DropCompleted -= HandleDropCompleted;
				}

				if ((_subscriptionFlags & SubscriptionFlags.ContainerDropEventsSubscribed) != 0)
				{
					_subscriptionFlags &= ~SubscriptionFlags.ContainerDropEventsSubscribed;

					_container.AllowDrop = false;
					_container.DragOver -= HandleDragOver;
					_container.Drop -= HandleDrop;
					_container.DragLeave -= HandleDragLeave;
				}

				if ((_subscriptionFlags & SubscriptionFlags.ContainerTapAndRightTabEventSubscribed) != 0)
				{
					_subscriptionFlags &= ~SubscriptionFlags.ContainerTapAndRightTabEventSubscribed;

					if (_tappedEventHandler is not null)
					{
						_container.RemoveHandler(FrameworkElement.TappedEvent, _tappedEventHandler);
						_tappedEventHandler = null;
					}
					else
					{
						_container.Tapped -= OnTap;
					}

					_container.RightTapped -= OnTap;
				}

				if ((_subscriptionFlags & SubscriptionFlags.ContainerDoubleTapEventSubscribed) != 0)
				{
					_subscriptionFlags &= ~SubscriptionFlags.ContainerDoubleTapEventSubscribed;

					if (_doubleTappedEventHandler is not null)
					{
						_container.RemoveHandler(FrameworkElement.DoubleTappedEvent, _doubleTappedEventHandler);
						_doubleTappedEventHandler = null;
					}
					else
					{
						_container.DoubleTapped -= OnTap;
					}
				}

				if ((_subscriptionFlags & SubscriptionFlags.ContainerPgrPointerEventsSubscribed) != 0)
				{
					_subscriptionFlags &= ~SubscriptionFlags.ContainerPgrPointerEventsSubscribed;

					_container.PointerEntered -= OnPgrPointerEntered;
					_container.PointerExited -= OnPgrPointerExited;
					_container.PointerMoved -= OnPgrPointerMoved;
					_container.PointerPressed -= OnPgrPointerPressed;
					_container.PointerReleased -= OnPgrPointerReleased;

					if (_pgrPointerWheelChangedHandler is not null)
					{
						_container.RemoveHandler(UIElement.PointerWheelChangedEvent, _pgrPointerWheelChangedHandler);
						_pgrPointerWheelChangedHandler = null;
					}
				}

				if ((_subscriptionFlags & SubscriptionFlags.ContainerManipulationAndPointerEventsSubscribed) != 0)
				{
					_subscriptionFlags &= ~SubscriptionFlags.ContainerManipulationAndPointerEventsSubscribed;

					_container.ManipulationDelta -= OnManipulationDelta;
					_container.ManipulationStarted -= OnManipulationStarted;
					_container.ManipulationCompleted -= OnManipulationCompleted;
					_container.PointerCanceled -= OnPointerCanceled;

					if (_handledPanPointerPressedHandler is not null && _handledPanPointerReleasedHandler is not null)
					{
						_container.RemoveHandler(UIElement.PointerPressedEvent, _handledPanPointerPressedHandler);
						_container.RemoveHandler(UIElement.PointerReleasedEvent, _handledPanPointerReleasedHandler);
						_handledPanPointerPressedHandler = null;
						_handledPanPointerReleasedHandler = null;
					}

					if (_recoveredPanPointerCanceledHandler is not null && _recoveredPanPointerCaptureLostHandler is not null)
					{
						_container.RemoveHandler(UIElement.PointerCanceledEvent, _recoveredPanPointerCanceledHandler);
						_container.RemoveHandler(UIElement.PointerCaptureLostEvent, _recoveredPanPointerCaptureLostHandler);
						_recoveredPanPointerCanceledHandler = null;
						_recoveredPanPointerCaptureLostHandler = null;
					}
				}

				if (Element is View && ElementGestureRecognizers is { } gestureRecognizers)
				{
					if (gestureRecognizers.FirstGestureOrDefault<DragGestureRecognizer>() is { } dragGesture)
					{
						dragGesture.PropertyChanged -= HandleDragAndDropGesturePropertyChanged;
					}
					if (gestureRecognizers.FirstGestureOrDefault<DropGestureRecognizer>() is { } dropGesture)
					{
						dropGesture.PropertyChanged -= HandleDragAndDropGesturePropertyChanged;
					}
					foreach (var tapGesture in _subscribedTapRecognizers)
					{
						tapGesture.PropertyChanged -= HandleTapGestureRecognizerPropertyChanged;
					}
					_subscribedTapRecognizers.Clear();
				}
			}

			// Reset tab stop state when clearing gesture handlers for Border
			UpdateContentPanelIsTapStop(false);
		}

		// Sets or resets the IsTabStop property on ContentPanel (Border) when gesture recognizers are added or removed for border.
		// This allows Border to be focusable when it has TapGestureRecognizers for keyboard accessibility.
		void UpdateContentPanelIsTapStop(bool canAllowTabStop)
		{
			if (_control is ContentPanel contentPanel && contentPanel.CrossPlatformLayout is IBorderView)
			{
				// A disabled or input-transparent Border must not be keyboard-focusable even if it has a TapGestureRecognizer.
				// ContentPanel derives from Panel, so MapIsEnabled does not propagate IsEnabled to it.
				// InputTransparent on Windows only disables hit-testing (mouse), not tab navigation — guard it explicitly.
				bool shouldEnable = canAllowTabStop && (Element is not View v || (v.IsEnabled && !v.InputTransparent));
				bool isSubscribed = (_subscriptionFlags & SubscriptionFlags.ContentPanelKeyDownSubscribed) != 0;

				if (shouldEnable && !isSubscribed)
				{
					contentPanel.IsTabStop = true;
					contentPanel.UseSystemFocusVisuals = true;
					contentPanel.KeyDown += ContentPanelOnKeyDown;
					_subscriptionFlags |= SubscriptionFlags.ContentPanelKeyDownSubscribed;
				}
				else if (!shouldEnable && isSubscribed)
				{
					contentPanel.IsTabStop = false;
					contentPanel.UseSystemFocusVisuals = false;
					contentPanel.KeyDown -= ContentPanelOnKeyDown;
					_subscriptionFlags &= ~SubscriptionFlags.ContentPanelKeyDownSubscribed;
				}
			}
		}

		// Handle Enter and Space key presses to trigger TapGestureRecognizers on Border for keyboard accessibility
		// This is only applicable when the Border has TapGestureRecognizers attached
		void ContentPanelOnKeyDown(object sender, KeyRoutedEventArgs e)
		{
			// Only handle events originating directly from the ContentPanel (i.e. the Border itself is focused).
			// KeyDown is a bubbling routed event; without this guard a child element's unhandled Enter/Space
			// would bubble up and spuriously fire the Border's TapGestureRecognizer.
			if (!ReferenceEquals(e.OriginalSource, sender))
			{
				return;
			}

			// Ignore auto-repeat events fired while the key is held down.
			// KeyDown fires repeatedly for a single held key press; we only want to act once per press,
			// consistent with Android's OnKeyPress which acts on KeyEventActions.Up.
			if (e.KeyStatus.WasKeyDown)
			{
				return;
			}

			if (e.Key == VirtualKey.Enter || e.Key == VirtualKey.Space)
			{
				// Suppress modifier chords (Ctrl+Enter, Shift+Space, Alt+Space, etc.).
				// Alt+Space is the Windows system menu accelerator — consuming it would break OS behavior.
				// Standard WinUI controls (e.g. Button) do not activate on modifier+key chords.
				// Pattern follows MauiPasswordTextBox.cs which uses the same API for Ctrl detection.
				if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down) ||
					InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down) ||
					InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(CoreVirtualKeyStates.Down))
				{
					return;
				}

				if (Element is View view)
				{
					if (!view.IsEnabled || view.InputTransparent)
					{
						return;
					}

					IEnumerable<TapGestureRecognizer> tapGestures = view.GestureRecognizersOrEmpty.GetGesturesFor<TapGestureRecognizer>(recognizer =>
						recognizer.NumberOfTapsRequired == 1 &&
						(recognizer.Buttons & ButtonsMask.Primary) == ButtonsMask.Primary);

					bool handled = false;

					foreach (var recognizer in tapGestures)
					{
						recognizer.SendTapped(view, (relativeTo) =>
						{
							// Keyboard taps have no physical position, use Point.Zero
							// consistent with Android keyboard behavior.
							return Point.Zero;
						});
						handled = true;
					}

					if (handled)
					{
						e.Handled = true;
					}
				}
			}
		}

		protected virtual void Dispose(bool disposing)
		{
			if (_isDisposed)
			{
				return;
			}

			_isDisposed = true;

			if (!disposing)
			{
				return;
			}

			ClearContainerEventHandlers();

			_longPressGestureHandler?.Dispose();
			_longPressGestureHandler = null;

			if (_element is View && ElementGestureRecognizers is { } gestureRecognizers)
			{
				gestureRecognizers.CollectionChanged -= _collectionChangedHandler;
			}

			if (_control is not null)
			{
				if ((_subscriptionFlags & SubscriptionFlags.ControlTapEventSubscribed) != 0)
				{
					_control.Tapped -= HandleTapped;
				}

				if ((_subscriptionFlags & SubscriptionFlags.ControlDoubleTapEventSubscribed) != 0)
				{
					_control.DoubleTapped -= HandleDoubleTapped;
				}
			}

			Control = null;
			Element = null;
			Container = null;
		}

		void HandleSwipe(ManipulationDeltaRoutedEventArgs e, View view)
		{
			if (_fingers.Count > 1 || view == null)
			{
				return;
			}

			_isSwiping = true;

			foreach (SwipeGestureRecognizer recognizer in view.GestureRecognizersOrEmpty.GetGesturesFor<SwipeGestureRecognizer>())
			{
				((ISwipeGestureController)recognizer).SendSwipe(view, e.Cumulative.Translation.X, e.Cumulative.Translation.Y);
				e.Handled = true;
			}
		}

		void HandlePan(ManipulationDeltaRoutedEventArgs e, View view)
		{
			if (view == null)
			{
				return;
			}

			_isPanning = true;

			foreach (IPanGestureController recognizer in view.GestureRecognizersOrEmpty.GetGesturesFor<PanGestureRecognizer>().Where(g => g.TouchPoints == _fingers.Count))
			{
				if (!_wasPanGestureStartedSent)
				{
					recognizer.SendPanStarted(view, PanGestureRecognizer.CurrentId.Value);
				}
				recognizer.SendPan(view, e.Cumulative.Translation.X, e.Cumulative.Translation.Y, PanGestureRecognizer.CurrentId.Value);
				e.Handled = true;
			}
			_wasPanGestureStartedSent = true;
		}

		void HandlePinch(ManipulationDeltaRoutedEventArgs e, View view)
		{
			if (_fingers.Count < 2 || view == null)
			{
				return;
			}

			if (e.OriginalSource is UIElement container)
			{
				global::Windows.Foundation.Point translationPoint = container.TransformToVisual(Container).TransformPoint(e.Position);
				var scaleOriginPoint = new Point(translationPoint.X / view.Width, translationPoint.Y / view.Height);
				IEnumerable<PinchGestureRecognizer> pinchGestures = view.GestureRecognizersOrEmpty.GetGesturesFor<PinchGestureRecognizer>();

				foreach (IPinchGestureController recognizer in pinchGestures)
				{
					if (!_wasPinchGestureStartedSent)
					{
						recognizer.SendPinchStarted(view, scaleOriginPoint);
					}

					recognizer.SendPinch(view, e.Delta.Scale, scaleOriginPoint);
					e.Handled = true;
				}

				_wasPinchGestureStartedSent = true;
			}
		}

		void ModelGestureRecognizersOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs notifyCollectionChangedEventArgs)
		{
			UpdatingGestureRecognizers();
		}

		void OnManipulationCompleted(object sender, ManipulationCompletedRoutedEventArgs e)
		{
			SwipeComplete(true);
			PinchComplete(true);
			PanComplete(true);

			_fingers.Clear();
			_recoveredPanPointers?.Clear();
		}

		void OnManipulationDelta(object sender, ManipulationDeltaRoutedEventArgs e)
		{
			if (Element is not View view)
			{
				return;
			}

			HandleSwipe(e, view);
			HandlePinch(e, view);
			HandlePan(e, view);
		}

		void OnManipulationStarted(object sender, ManipulationStartedRoutedEventArgs e)
		{
			if (Element is not View view)
			{
				return;
			}

			_isPinching = true;
			_wasPinchGestureStartedSent = false;
			_wasPanGestureStartedSent = false;
		}

		void OnPointerCanceled(object sender, PointerRoutedEventArgs e)
		{
			SwipeComplete(false);
			PinchComplete(false);
			PanComplete(false);

			_fingers.Clear();
			_recoveredPanPointers?.Clear();
		}

		void OnPointerExited(object sender, PointerRoutedEventArgs e)
		{
			SwipeComplete(true);

			if (!_isPanning && !_isPinching && !_isSwiping)
			{
				ForgetPanPointer(e.Pointer.PointerId);
			}
		}

		void OnPointerPressed(object sender, PointerRoutedEventArgs e)
		{
			uint id = e.Pointer.PointerId;
			if (!_fingers.Contains(id))
			{
				_fingers.Add(id);
			}
		}

		void OnPointerReleased(object sender, PointerRoutedEventArgs e)
		{
			SwipeComplete(true);
			PanComplete(true);

			ForgetPanPointer(e.Pointer.PointerId);
		}

		void ForgetPanPointer(uint id)
		{
			_fingers.Remove(id);
			_recoveredPanPointers?.Remove(id);
		}

		void OnHandledPanPointerPressed(object sender, PointerRoutedEventArgs e)
		{
			uint id = e.Pointer.PointerId;
			if (e.Handled && !_fingers.Contains(id) &&
				IsInsideCollectionViewItem(_container, e.OriginalSource, out var itemHost, includeGridViewItems: true) &&
				itemHost is ListViewBase)
			{
				OnPointerPressed(sender, e);
				(_recoveredPanPointers ??= new()).Add(id);
			}
		}

		void OnHandledPanPointerReleased(object sender, PointerRoutedEventArgs e)
		{
			if (e.Handled && _recoveredPanPointers?.Contains(e.Pointer.PointerId) == true)
			{
				OnPointerReleased(sender, e);
			}
		}

		void ClearRecoveredPanPointers()
		{
			if (_recoveredPanPointers is { Count: > 0 } recoveredPointers)
			{
				foreach (uint id in recoveredPointers)
				{
					_fingers.Remove(id);
				}
				recoveredPointers.Clear();
			}
		}

		void OnRecoveredPanPointerCanceled(object sender, PointerRoutedEventArgs e)
		{
			if (_recoveredPanPointers?.Remove(e.Pointer.PointerId) == true)
			{
				PanComplete(false);
				_fingers.Remove(e.Pointer.PointerId);
			}
		}

		void OnRecoveredPanPointerCaptureLost(object sender, PointerRoutedEventArgs e)
		{
			// Capture can change owners mid-drag. Read the latest point, not the captured pointer's state.
			uint id = e.Pointer.PointerId;
			if (_recoveredPanPointers?.Contains(id) == true &&
				e.GetCurrentPoint(null) is { } point && point.PointerId == id && !point.IsInContact)
			{
				OnRecoveredPanPointerCanceled(sender, e);
			}
		}

		void OnPgrPointerEntered(object sender, PointerRoutedEventArgs e)
		{
			HandlePgrPointerEvent(e, (view, recognizer)
						=> recognizer.SendPointerEntered(view, (relativeTo)
							=> GetPosition(relativeTo, e), _control is null ? null : new PlatformPointerEventArgs(_control, e)));
		}

		void OnPgrPointerExited(object sender, PointerRoutedEventArgs e)
		{
			HandlePgrPointerEvent(e, (view, recognizer)
						=> recognizer.SendPointerExited(view, (relativeTo)
							=> GetPosition(relativeTo, e), _control is null ? null : new PlatformPointerEventArgs(_control, e)));

			if ((_subscriptionFlags & SubscriptionFlags.ContainerManipulationAndPointerEventsSubscribed) != 0)
			{
				OnPointerExited(sender, e);
			}
		}

		void OnPgrPointerMoved(object sender, PointerRoutedEventArgs e)
			=> HandlePgrPointerEvent(e, (view, recognizer)
				=> recognizer.SendPointerMoved(view, (relativeTo)
					=> GetPosition(relativeTo, e), _control is null ? null : new PlatformPointerEventArgs(_control, e)));

		void OnPgrPointerPressed(object sender, PointerRoutedEventArgs e)
			=> HandlePgrPointerButtonAction(sender, e, true);

		void OnPgrPointerReleased(object sender, PointerRoutedEventArgs e)
			=> HandlePgrPointerButtonAction(sender, e, false);

		void OnPgrPointerWheelChanged(object sender, PointerRoutedEventArgs e)
		{
			if (!ElementGestureRecognizers.HasAnyGesturesFor<PointerGestureRecognizer>(static recognizer => recognizer.HasPointerWheelChangedSubscribers))
			{
				return;
			}

			var properties = e.GetCurrentPoint(sender as UIElement ?? _container)?.Properties;
			if (properties is null || properties.MouseWheelDelta == 0)
			{
				return;
			}

			double delta = properties.MouseWheelDelta;
			double deltaX = properties.IsHorizontalMouseWheel ? delta : 0;
			double deltaY = properties.IsHorizontalMouseWheel ? 0 : delta;

			bool handled = false;
			HandlePgrPointerEvent(e, (view, recognizer)
				=> handled |= recognizer.SendPointerWheelChanged(view, (relativeTo)
					=> GetPosition(relativeTo, e), _control is null ? null : new PlatformPointerEventArgs(_control, e), deltaX, deltaY));

			if (handled)
			{
				e.Handled = true;
			}
		}

		void HandlePgrPointerButtonAction(object sender, PointerRoutedEventArgs e, bool isPressed)
		{
			if (Element is View view)
			{
				var pointerGestures = ElementGestureRecognizers.GetGesturesFor<PointerGestureRecognizer>();
				var button = GetPressedButton(sender, e);
				foreach (var recognizer in pointerGestures)
				{
					if (!CheckButtonMask(recognizer, button))
						continue;
					if (isPressed)
						recognizer.SendPointerPressed(view, (relativeTo) => GetPosition(relativeTo, e), _control is null ? null : new PlatformPointerEventArgs(_control, e), button);
					else
						recognizer.SendPointerReleased(view, (relativeTo) => GetPosition(relativeTo, e), _control is null ? null : new PlatformPointerEventArgs(_control, e), button);
				}
			}

			if ((_subscriptionFlags & SubscriptionFlags.ContainerManipulationAndPointerEventsSubscribed) != 0)
			{
				if (isPressed)
					OnPointerPressed(sender, e);
				else
					OnPointerReleased(sender, e);
			}
		}

		private void HandlePgrPointerEvent(PointerRoutedEventArgs e, Action<View, PointerGestureRecognizer> SendPointerEvent)
		{
			if (Element is not View view)
			{
				return;
			}

			var pointerGestures = ElementGestureRecognizers.GetGesturesFor<PointerGestureRecognizer>();
			foreach (var recognizer in pointerGestures)
			{
				SendPointerEvent.Invoke(view, recognizer);
			}
		}

		/// <summary>
		/// Determines if multiple windows are currently open. This is used to decide
		/// whether to apply pointer event debouncing to work around a specific bug where
		/// PointerEntered events fire unexpectedly in multi-window scenarios.
		/// </summary>
		/// <returns>True if multiple windows are open, false otherwise</returns>
		bool HasMultipleWindows() =>
			Application.Current?.Windows?.Count > 1;

		bool IsPointerEventRelevantToCurrentElement(PointerRoutedEventArgs e)
		{
			// For multi-window scenarios, we need to validate that the pointer event
			// is actually relevant to the current element's window
			try
			{
				// Check if the container has a valid XamlRoot (indicates it's in a live window)
				if (_container?.XamlRoot is null || e?.OriginalSource is null)
				{
					return false;
				}
				// Validate that the event source is from the same visual tree as our container
				if (e.OriginalSource is FrameworkElement sourceElement && sourceElement.XamlRoot != _container.XamlRoot)
				{
					return false; // Event is from a different window
				}

				return true;
			}
			catch (Exception ex)
			{
				// Log the exception for diagnostics
				MauiLogger<GesturePlatformManager>.Log(LogLevel.Error, ex, "An error occurred while validating pointer event relevance.");
				return false;
			}
		}

		ButtonsMask GetPressedButton(object? sender, PointerRoutedEventArgs e)
		{
			// Touch/Pen don't have right button semantics; treat as Primary
			if (e.Pointer?.PointerDeviceType != PointerDeviceType.Mouse)
				return ButtonsMask.Primary;

			var reference = sender as UIElement ?? _container ?? _control ?? _container?.XamlRoot?.Content as UIElement;
			if (reference is null)
				return ButtonsMask.Primary;

			var point = e.GetCurrentPoint(reference);
			var props = point?.Properties;
			if (props is null)
				return ButtonsMask.Primary;

			switch (props.PointerUpdateKind)
			{
				case PointerUpdateKind.RightButtonPressed:
				case PointerUpdateKind.RightButtonReleased:
					return ButtonsMask.Secondary;
				case PointerUpdateKind.LeftButtonPressed:
				case PointerUpdateKind.LeftButtonReleased:
					return ButtonsMask.Primary;
				// Middle/other map to Primary by convention
				case PointerUpdateKind.MiddleButtonPressed:
				case PointerUpdateKind.MiddleButtonReleased:
				case PointerUpdateKind.Other:
				default:
					break;
			}

			if (props.IsRightButtonPressed)
				return ButtonsMask.Secondary;

			return ButtonsMask.Primary;
		}

		bool CheckButtonMask(PointerGestureRecognizer recognizer, ButtonsMask currentButton)
		{
			if (currentButton == ButtonsMask.Secondary)
			{
				return (recognizer.Buttons & ButtonsMask.Secondary) == ButtonsMask.Secondary;
			}

			return (recognizer.Buttons & ButtonsMask.Primary) == ButtonsMask.Primary;
		}

		Point? GetPosition(IElement? relativeTo, RoutedEventArgs e)
		{
			var result = e.GetPositionRelativeToElement(relativeTo);

			if (result is null)
			{
				return null;
			}

			return result.Value.ToPoint();
		}

		void OnTap(object sender, RoutedEventArgs e)
		{
			if (Element is not View view)
			{
				return;
			}

			if (Element is SelectableItemsView &&
				IsInsideCollectionViewItem(_control, e.OriginalSource, out var tappedCollectionView) &&
				!ReferenceEquals(tappedCollectionView, _control))
			{
				e.SetHandled(true);
				return;
			}

			if (!view.IsEnabled)
			{
				return;
			}

			var tapPosition = e.GetPositionRelativeToPlatformElement(Control);

			if (tapPosition == null)
			{
				return;
			}

			var children =
				(view as IGestureController)?.GetChildElements(new Point(tapPosition.Value.X, tapPosition.Value.Y))?.
				GetChildGesturesFor<TapGestureRecognizer>(ValidateGesture);

			if (ProcessGestureRecognizers(children))
			{
				return;
			}

			IEnumerable<TapGestureRecognizer> tapGestures = view.GestureRecognizersOrEmpty.GetGesturesFor<TapGestureRecognizer>(ValidateGesture);
			ProcessGestureRecognizers(tapGestures);

			bool ProcessGestureRecognizers(IEnumerable<TapGestureRecognizer>? tapGestures)
			{
				bool handled = false;
				if (tapGestures == null)
				{
					return handled;
				}

				bool onlyDoubleTaps = false;

				if (e is DoubleTappedRoutedEventArgs)
				{
					// Is there a recognizer that has exactly two taps?
					foreach (var recognizer in tapGestures)
					{
						if (recognizer.NumberOfTapsRequired == 2)
						{
							onlyDoubleTaps = true;
							break;
						}
					}
				}

				foreach (var recognizer in tapGestures)
				{
					if (!onlyDoubleTaps || recognizer.NumberOfTapsRequired == 2)
					{
						recognizer.SendTapped(view, (relativeTo) => GetPosition(relativeTo, e));

						e.SetHandled(true);
						handled = true;
					}
				}

				return handled;
			}

			bool ValidateGesture(TapGestureRecognizer g)
			{
				if (e is RightTappedRoutedEventArgs)
				{
					// Currently we only support single right clicks
					if ((g.Buttons & ButtonsMask.Secondary) == ButtonsMask.Secondary)
					{
						return g.NumberOfTapsRequired == 1;
					}
					else
					{
						return false;
					}
				}

				if ((g.Buttons & ButtonsMask.Primary) != ButtonsMask.Primary)
					return false;

				if (e is DoubleTappedRoutedEventArgs)
				{
					return g.NumberOfTapsRequired == 1 || g.NumberOfTapsRequired == 2;
				}

				return g.NumberOfTapsRequired == 1;
			}
		}


		void SwipeComplete(bool success)
		{
			if (Element is not View view || !_isSwiping)
			{
				return;
			}

			if (success)
			{
				foreach (SwipeGestureRecognizer recognizer in view.GestureRecognizersOrEmpty.GetGesturesFor<SwipeGestureRecognizer>())
				{
					((ISwipeGestureController)recognizer).DetectSwipe(view, recognizer.Direction);
				}
			}

			_isSwiping = false;
		}

		void PanComplete(bool success)
		{
			if (Element is not View view || !_isPanning)
			{
				return;
			}

			foreach (IPanGestureController recognizer in view.GestureRecognizersOrEmpty.GetGesturesFor<PanGestureRecognizer>().Where(g => g.TouchPoints == _fingers.Count))
			{
				if (success)
				{
					recognizer.SendPanCompleted(view, PanGestureRecognizer.CurrentId.Value);
				}
				else
				{
					recognizer.SendPanCanceled(view, PanGestureRecognizer.CurrentId.Value);
				}
			}

			PanGestureRecognizer.CurrentId.Increment();
			_isPanning = false;
		}

		void PinchComplete(bool success)
		{
			if (Element is not View view || !_isPinching)
			{
				return;
			}

			IEnumerable<PinchGestureRecognizer> pinchGestures = view.GestureRecognizersOrEmpty.GetGesturesFor<PinchGestureRecognizer>();
			foreach (IPinchGestureController recognizer in pinchGestures)
			{
				if (success)
				{
					recognizer.SendPinchEnded(view);
				}
				else
				{
					recognizer.SendPinchCanceled(view);
				}
			}

			_isPinching = false;
		}

		void UpdateDragAndDropGestureRecognizers()
		{
			if (_container is null || Element is not View view || view.GestureRecognizersOrEmpty is not IList<IGestureRecognizer> gestures)
			{
				return;
			}

			DragGestureRecognizer? dragGesture = gestures.FirstGestureOrDefault<DragGestureRecognizer>();
			DropGestureRecognizer? dropGesture = gestures.FirstGestureOrDefault<DropGestureRecognizer>();

			if (dragGesture is not null)
			{
				dragGesture.PropertyChanged -= HandleDragAndDropGesturePropertyChanged;
				dragGesture.PropertyChanged += HandleDragAndDropGesturePropertyChanged;

				if (dragGesture.CanDrag && ((_subscriptionFlags & SubscriptionFlags.ContainerDragEventsSubscribed) == 0))
				{
					_subscriptionFlags |= SubscriptionFlags.ContainerDragEventsSubscribed;
					_container.CanDrag = true;
					_container.DragStarting += HandleDragStarting;
					_container.DropCompleted += HandleDropCompleted;
				}
			}

			if (dropGesture is not null)
			{
				dropGesture.PropertyChanged -= HandleDragAndDropGesturePropertyChanged;
				dropGesture.PropertyChanged += HandleDragAndDropGesturePropertyChanged;

				if (dropGesture.AllowDrop && ((_subscriptionFlags & SubscriptionFlags.ContainerDropEventsSubscribed) == 0))
				{
					_subscriptionFlags |= SubscriptionFlags.ContainerDropEventsSubscribed;
					_container.AllowDrop = true;
					_container.DragOver += HandleDragOver;
					_container.Drop += HandleDrop;
					_container.DragLeave += HandleDragLeave;
				}
			}
		}

		void UpdatingGestureRecognizers()
		{
			var view = Element as View;
			IList<IGestureRecognizer>? gestures = view?.GestureRecognizersOrEmpty;

			if (_container is null || gestures is null)
			{
				return;
			}

			ClearContainerEventHandlers();
			UpdateDragAndDropGestureRecognizers();

			// Handle LongPressGestureRecognizer
			bool hasLongPressGesture = gestures.HasAnyGesturesFor<LongPressGestureRecognizer>();
			if (hasLongPressGesture)
			{
				_longPressGestureHandler ??= new LongPressGestureHandler(_handler);
				_longPressGestureHandler.SubscribeEvents();
			}
			else
			{
				_longPressGestureHandler?.UnsubscribeEvents();
			}

			var children = (view as IGestureController)?.GetChildElements(Point.Zero);

			bool hasSelfSingleTap = gestures.HasAnyGesturesFor<TapGestureRecognizer>(g =>
				g.NumberOfTapsRequired == 1);

			bool hasSelfPrimarySingleTap = gestures.HasAnyGesturesFor<TapGestureRecognizer>(g =>
				g.NumberOfTapsRequired == 1 &&
				(g.Buttons & ButtonsMask.Primary) == ButtonsMask.Primary);

			// Unsubscribe all previously tracked tap recognizers before re-subscribing.
			// This ensures removed recognizers (no longer in GestureRecognizers) are detached —
			// they would be missed if we only iterated the current collection here.
			foreach (var oldTapGesture in _subscribedTapRecognizers)
			{
				oldTapGesture.PropertyChanged -= HandleTapGestureRecognizerPropertyChanged;
			}
			_subscribedTapRecognizers.Clear();

			// Subscribe to property changes on all current tap recognizers so IsTabStop stays in sync
			// when Buttons or NumberOfTapsRequired change at runtime without a collection change.
			foreach (var tapGesture in gestures.GetGesturesFor<TapGestureRecognizer>())
			{
				tapGesture.PropertyChanged += HandleTapGestureRecognizerPropertyChanged;
				_subscribedTapRecognizers.Add(tapGesture);
			}

			if (hasSelfSingleTap
				|| children?.GetChildGesturesFor<TapGestureRecognizer>(g => g.NumberOfTapsRequired == 1).Any() == true)
			{
				_subscriptionFlags |= SubscriptionFlags.ContainerTapAndRightTabEventSubscribed;

				if (ReceivesHandledTapEvents)
				{
					_tappedEventHandler = new TappedEventHandler(OnTap);
					_container.AddHandler(FrameworkElement.TappedEvent, _tappedEventHandler, true);
				}
				else
				{
					_container.Tapped += OnTap;
				}

				_container.RightTapped += OnTap;

				// Only enable tab stop when the border itself has a primary-button single-tap gesture.
				// Children should handle their own keyboard focus independently, and secondary-only
				// gestures are not activated via Enter/Space.
				UpdateContentPanelIsTapStop(hasSelfPrimarySingleTap);
			}
			else
			{
				if (_control is not null && PreventGestureBubbling)
				{
					_subscriptionFlags |= SubscriptionFlags.ControlTapEventSubscribed;
					_control.Tapped += HandleTapped;
				}
			}

			if (gestures.HasAnyGesturesFor<TapGestureRecognizer>(g => g.NumberOfTapsRequired == 1 || g.NumberOfTapsRequired == 2)
				|| children?.GetChildGesturesFor<TapGestureRecognizer>(g => g.NumberOfTapsRequired == 1 || g.NumberOfTapsRequired == 2).Any() == true)
			{
				_subscriptionFlags |= SubscriptionFlags.ContainerDoubleTapEventSubscribed;

				if (ReceivesHandledTapEvents)
				{
					_doubleTappedEventHandler = new DoubleTappedEventHandler(OnTap);
					_container.AddHandler(FrameworkElement.DoubleTappedEvent, _doubleTappedEventHandler, true);
				}
				else
				{
					_container.DoubleTapped += OnTap;
				}
			}
			else
			{
				if (_control is not null && PreventGestureBubbling)
				{
					_subscriptionFlags |= SubscriptionFlags.ControlDoubleTapEventSubscribed;
					_control.DoubleTapped += HandleDoubleTapped;
				}
			}

			bool hasPointerGesture = ElementGestureRecognizers.HasAnyGesturesFor<PointerGestureRecognizer>();

			if (hasPointerGesture)
			{
				SubscribePointerEvents(_container);
			}

			bool hasSwipeGesture = gestures.HasAnyGesturesFor<SwipeGestureRecognizer>();
			bool hasPinchGesture = gestures.HasAnyGesturesFor<PinchGestureRecognizer>();
			bool hasPanGesture = gestures.HasAnyGesturesFor<PanGestureRecognizer>();

			if (!hasPanGesture)
			{
				ClearRecoveredPanPointers();
			}

			if (!hasSwipeGesture && !hasPinchGesture && !hasPanGesture)
			{
				return;
			}

			// We can't handle ManipulationMode.Scale and System, so we don't support pinch/pan on a scroll view
			if (Element is ScrollView)
			{
				var logger = Application.Current?.FindMauiContext()?.CreateLogger<GesturePlatformManager>();
				if (hasPinchGesture)
				{
					logger?.Log(LogLevel.Warning, "PinchGestureRecognizer is not supported on a ScrollView in Windows Platforms");
				}

				if (hasPanGesture)
				{
					logger?.Log(LogLevel.Warning, "PanGestureRecognizer is not supported on a ScrollView in Windows Platforms");
				}

				if (hasSwipeGesture)
				{
					logger?.Log(LogLevel.Warning, "SwipeGestureRecognizer is not supported on a ScrollView in Windows Platforms");
				}

				return;
			}

			// Pan, pinch, and swipe gestures need pointer events if not subscribed yet.
			if (!hasPointerGesture)
			{
				SubscribePointerEvents(_container);
			}

			_subscriptionFlags |= SubscriptionFlags.ContainerManipulationAndPointerEventsSubscribed;
			_container.ManipulationMode = ManipulationModes.Scale | ManipulationModes.TranslateX | ManipulationModes.TranslateY;
			_container.ManipulationDelta += OnManipulationDelta;
			_container.ManipulationStarted += OnManipulationStarted;
			_container.ManipulationCompleted += OnManipulationCompleted;
			_container.PointerCanceled += OnPointerCanceled;

			if (hasPanGesture)
			{
				// Legacy item rows can handle pointer events before the parent sees them.
				_handledPanPointerPressedHandler = OnHandledPanPointerPressed;
				_handledPanPointerReleasedHandler = OnHandledPanPointerReleased;
				_recoveredPanPointerCanceledHandler = OnRecoveredPanPointerCanceled;
				_recoveredPanPointerCaptureLostHandler = OnRecoveredPanPointerCaptureLost;
				_container.AddHandler(UIElement.PointerPressedEvent, _handledPanPointerPressedHandler, true);
				_container.AddHandler(UIElement.PointerReleasedEvent, _handledPanPointerReleasedHandler, true);
				_container.AddHandler(UIElement.PointerCanceledEvent, _recoveredPanPointerCanceledHandler, true);
				_container.AddHandler(UIElement.PointerCaptureLostEvent, _recoveredPanPointerCaptureLostHandler, true);
			}
		}

		void SubscribePointerEvents(FrameworkElement container)
		{
			_subscriptionFlags |= SubscriptionFlags.ContainerPgrPointerEventsSubscribed;

			container.PointerEntered += OnPgrPointerEntered;
			container.PointerExited += OnPgrPointerExited;
			container.PointerMoved += OnPgrPointerMoved;
			container.PointerPressed += OnPgrPointerPressed;
			container.PointerReleased += OnPgrPointerReleased;

			// Scrollable controls can mark wheel input as handled before it reaches instance handlers.
			_pgrPointerWheelChangedHandler ??= OnPgrPointerWheelChanged;
			container.AddHandler(UIElement.PointerWheelChangedEvent, _pgrPointerWheelChangedHandler, true);
		}

		void HandleTapped(object sender, TappedRoutedEventArgs tappedRoutedEventArgs)
		{
			if (Element is not SelectableItemsView ||
				IsInsideCollectionViewItem(sender as FrameworkElement, tappedRoutedEventArgs.OriginalSource, out _))
			{
				tappedRoutedEventArgs.Handled = true;
			}
		}

		void HandleDoubleTapped(object sender, DoubleTappedRoutedEventArgs doubleTappedRoutedEventArgs)
		{
			if (Element is not SelectableItemsView ||
				IsInsideCollectionViewItem(sender as FrameworkElement, doubleTappedRoutedEventArgs.OriginalSource, out _))
			{
				doubleTappedRoutedEventArgs.Handled = true;
			}
		}

		static bool IsInsideCollectionViewItem(FrameworkElement? control, object? originalSource, out FrameworkElement? tappedCollectionView,
			bool includeGridViewItems = false)
		{
			tappedCollectionView = null;
			if (control is null || originalSource is not DependencyObject source)
			{
				return false;
			}

			bool isInsideItem = false;
			for (var current = source; current is not null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
			{
				if (ReferenceEquals(current, control))
				{
					if (isInsideItem)
					{
						tappedCollectionView = control;
					}

					return isInsideItem;
				}

				if (current is ItemContainer or ListViewItem || (includeGridViewItems && current is GridViewItem))
				{
					isInsideItem = true;
				}
				else if (current is Microsoft.UI.Xaml.Controls.ItemsView or ListViewBase)
				{
					if (isInsideItem)
					{
						tappedCollectionView = current as FrameworkElement;
						return tappedCollectionView is not null;
					}

					if (ReferenceEquals(current, control))
					{
						return false;
					}
				}
			}

			return false;
		}

		void HandleDragAndDropGesturePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName == DragGestureRecognizer.CanDragProperty.PropertyName ||
				e.PropertyName == DropGestureRecognizer.AllowDropProperty.PropertyName)
			{
				UpdateDragAndDropGestureRecognizers();
			}
		}

		void HandleElementPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName == SelectableItemsView.SelectionModeProperty.PropertyName)
			{
				UpdatingGestureRecognizers();
				return;
			}

			if (e.PropertyName == Label.IsTextSelectableProperty.PropertyName && _control is TextBlock)
			{
				// Selectable text marks Tapped/DoubleTapped as handled, so the subscriptions have to be rebuilt.
				UpdatingGestureRecognizers();
				return;
			}

			if ((e.PropertyName == VisualElement.IsEnabledProperty.PropertyName ||
				 e.PropertyName == VisualElement.InputTransparentProperty.PropertyName)
				&& _control is ContentPanel { CrossPlatformLayout: IBorderView })
			{
				// ContentPanel derives from Panel, so MapIsEnabled does not propagate to it.
				// InputTransparent on Windows only disables hit-testing, not tab navigation — recompute here.
				// Recompute keyboard focus state when IsEnabled or InputTransparent changes at runtime.
				UpdatingGestureRecognizers();
			}
		}

		void HandleTapGestureRecognizerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(TapGestureRecognizer.NumberOfTapsRequired) or nameof(TapGestureRecognizer.Buttons)
				&& _control is ContentPanel { CrossPlatformLayout: IBorderView })
			{
				// Recompute keyboard focus state when tap recognizer properties change at runtime.
				UpdatingGestureRecognizers();
			}
		}

		DragEventArgs ToDragEventArgs(UI.Xaml.DragEventArgs e, PlatformDragEventArgs platformArgs)
		{
			// The package should never be null here since the UI.Xaml.DragEventArgs have already been initialized
			var package = e.DataView.Properties[_doNotUsePropertyString] as DataPackage;

			return new DragEventArgs(package!, (relativeTo) => GetPosition(relativeTo, e), platformArgs);
		}

		[Flags]
		enum SubscriptionFlags : ushort
		{
			None = 0,
			ContainerDragEventsSubscribed = 1,
			ContainerDropEventsSubscribed = 1 << 1,
			ContainerPgrPointerEventsSubscribed = 1 << 2,
			ContainerManipulationAndPointerEventsSubscribed = 1 << 3,
			ContainerTapAndRightTabEventSubscribed = 1 << 4,
			ContainerDoubleTapEventSubscribed = 1 << 5,
			ControlTapEventSubscribed = 1 << 6,
			ControlDoubleTapEventSubscribed = 1 << 7,
			ContentPanelKeyDownSubscribed = 1 << 8
		}
	}
}
