using System;
using System.Threading.Tasks;
using CoreFoundation;
using Foundation;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;
using RectangleF = CoreGraphics.CGRect;

namespace Microsoft.Maui.Handlers
{
	public partial class SwitchHandler : ViewHandler<ISwitch, UISwitch>
	{
		readonly SwitchProxy _proxy = new();

		// the UISwitch control becomes inaccessible if it grows to a width > 101
		// An issue has been logged with Apple
		// This ensures that the UISwitch remains the natural size that iOS expects
		// But the container can be used for setting BGColors and other features.
		public override bool NeedsContainer => true;

		internal bool IsObservingWindowNotifications => _proxy.IsObservingWindowNotifications;

		protected override void SetupContainer()
		{
			var previousContainer = ContainerView;
			base.SetupContainer();
			if (ContainerView is { } container && container != previousContainer)
				_proxy.ObserveWindowChanges(container);
		}

		protected override void RemoveContainer()
		{
			if (ContainerView is { } container)
				_proxy.StopObservingWindowChanges(container);
			base.RemoveContainer();
		}

		protected override UISwitch CreatePlatformView()
		{
			return new UISwitch(RectangleF.Empty);
		}

		protected override void ConnectHandler(UISwitch platformView)
		{
			base.ConnectHandler(platformView);
			_proxy.Connect(VirtualView, platformView);
		}

		protected override void DisconnectHandler(UISwitch platformView)
		{
			base.DisconnectHandler(platformView);
			_proxy.Disconnect(platformView);
		}

		public static void MapIsOn(ISwitchHandler handler, ISwitch view)
		{
			UpdateIsOn(handler);
			handler.PlatformView?.UpdateIsOn(view);
		}

		public static void MapTrackColor(ISwitchHandler handler, ISwitch view)
		{
			handler.PlatformView?.UpdateTrackColor(view);
		}

		public static void MapThumbColor(ISwitchHandler handler, ISwitch view)
		{
			handler.PlatformView?.UpdateThumbColor(view);
		}

		static void UpdateIsOn(ISwitchHandler handler)
		{
			handler.UpdateValue(nameof(ISwitch.TrackColor));
		}

		class SwitchProxy
		{
			WeakReference<ISwitch>? _virtualView;

			ISwitch? VirtualView => _virtualView is not null && _virtualView.TryGetTarget(out var v) ? v : null;

			WeakReference<UISwitch>? _platformView;

			UISwitch? PlatformView => _platformView is not null && _platformView.TryGetTarget(out var p) ? p : null;

			EventHandler? _notificationHostMoved;
			Action<NSNotification>? _onWindowNotification;
			NSObject? _windowObserver;
			IUITraitChangeRegistration? _traitChangeRegistration;

			public bool IsObservingWindowNotifications => _windowObserver is not null;

			public void Connect(ISwitch virtualView, UISwitch platformView)
			{
				_virtualView = new(virtualView);
				_platformView = new(platformView);
				platformView.ValueChanged += OnControlValueChanged;

				// iOS/MacCatalyst 26+ resets ThumbTintColor when theme changes (light/dark mode).
				// Register for trait changes to re-apply ThumbColor after UIKit completes its styling.
				if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
				{
					if (_traitChangeRegistration is not null)
					{
						platformView.UnregisterForTraitChanges(_traitChangeRegistration);
					}

					_traitChangeRegistration = platformView.RegisterForTraitChanges<UITraitUserInterfaceStyle>(
						(IUITraitEnvironment view, UITraitCollection _) =>
						{
							if (view is UISwitch uiSwitch)
							{
								UpdateThumbAndTrackColor(uiSwitch);
							}
						});

					// iOS 26+ resets ThumbTintColor after initial layout, so re-apply the custom ThumbColor here.
					UpdateThumbAndTrackColor(platformView);
				}
			}

			public void ObserveWindowChanges(WrapperView host)
			{
				((IUIViewLifeCycleEvents)host).MovedToWindow += _notificationHostMoved ??= OnNotificationHostMovedToWindow;
				UpdateWindowObserver(host.Window is not null);
			}

			public void StopObservingWindowChanges(WrapperView host)
			{
				if (_notificationHostMoved is { } moved)
					((IUIViewLifeCycleEvents)host).MovedToWindow -= moved;
				UpdateWindowObserver(false);
			}

			void OnNotificationHostMovedToWindow(object? sender, EventArgs e) =>
				UpdateWindowObserver(sender is UIView { Window: not null });

			void UpdateWindowObserver(bool attached)
			{
				if (!attached)
				{
					if (_windowObserver is { } observer)
					{
						_windowObserver = null;
						NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
						observer.Dispose();
					}

					return;
				}

				if (_windowObserver is not null)
					return;

#if MACCATALYST
				using var notification = new NSString("NSWindowDidBecomeKeyNotification");
#else
				var notification = UIApplication.WillEnterForegroundNotification;
#endif
				_windowObserver = NSNotificationCenter.DefaultCenter.AddObserver(notification, _onWindowNotification ??= OnWindowNotification);
			}

			void OnWindowNotification(NSNotification notification)
			{
				if (PlatformView is { Window: not null } platformView)
				{
					UpdateTrackOffColor(platformView);
#if MACCATALYST
					if (OperatingSystem.IsMacCatalystVersionAtLeast(26))
						UpdateThumbAndTrackColor(platformView);
#endif
				}
			}

			// Ensures the Switch track "OFF" color is updated correctly after system-level UI resets.
			// This is necessary because UIKit may re-apply default styles to internal views during certain lifecycle events,
			// especially when the app enters the background and returns to the foreground.
			void UpdateTrackOffColor(UISwitch platformView)
			{
				DispatchQueue.MainQueue.DispatchAsync(async () =>
				{
					if (!platformView.On)
					{
						await Task.Delay(10); // Small delay, necessary to allow UIKit to complete its internal layout and styling processes before re-applying the custom color

						if (VirtualView is ISwitch view && view.TrackColor is not null)
						{
							platformView.UpdateTrackColor(view);
						}
					}
				});
			}

			void UpdateThumbAndTrackColor(UISwitch platformView)
			{
				DispatchQueue.MainQueue.DispatchAsync(async () =>
				{
					if (VirtualView is null || PlatformView is null)
						return;

					await Task.Delay(10); // Small delay, necessary to allow UIKit to complete its internal layout and styling processes before re-applying the custom color

					if (VirtualView is ISwitch view)
					{
						// iOS 26+ "Liquid Glass" resets TrackColor during post-connect layout. Re-apply both.
						if (view.TrackColor is not null)
						{
							platformView.UpdateTrackColor(view);
						}

						if (view.ThumbColor is not null)
						{
							platformView.UpdateThumbColor(view);
						}
					}
				});
			}

			public void Disconnect(UISwitch platformView)
			{
				platformView.ValueChanged -= OnControlValueChanged;

				UpdateWindowObserver(false);
				if (_traitChangeRegistration is not null)
				{
					if (OperatingSystem.IsIOSVersionAtLeast(17) || OperatingSystem.IsMacCatalystVersionAtLeast(17))
						platformView.UnregisterForTraitChanges(_traitChangeRegistration);
					_traitChangeRegistration = null;
				}
			}

			void OnControlValueChanged(object? sender, EventArgs e)
			{
				if (VirtualView is ISwitch virtualView && sender is UISwitch platformView && virtualView.IsOn != platformView.On)
				{
					virtualView.IsOn = platformView.On;
				}
			}
		}
	}
}