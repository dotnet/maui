using System;
using CoreGraphics;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class StepperHandler : ViewHandler<IStepper, UIStepper>
	{
		// Trailing glass pill overflow (pts) added to UIStepper width in landscape on iOS 26+.
		// No UIKit API exposes this value; measured empirically on iOS 26.4 with a small safety margin.
		// If it changes in a future iOS release, update and re-verify. See: https://github.com/dotnet/maui/issues/34273
		const double iOSLiquidGlassStepperOverflow = 36;

		readonly StepperProxy _proxy = new();

		// Guards against a second DisconnectHandler call touching an already-disposed
		// native UIStepper (e.g. a caller re-invoking DisconnectHandler directly on the
		// same platform view instance). This handler instance can be reused across
		// multiple ConnectHandler/DisconnectHandler cycles with a fresh UIStepper each
		// time, so the flag is reset in ConnectHandler to scope it to the current
		// platform view rather than leaking across reconnects.
		bool _platformViewDisposed;

		protected override UIStepper CreatePlatformView()
		{
			var platformStepper = new UIStepper(System.Drawing.RectangleF.Empty);

			// UIStepper throws when it moves to a window in the Mac idiom; UIStepper has no PreferredBehavioralStyle.
			platformStepper.UsePadIdiomInMacIdiom();

			return platformStepper;
		}

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		{
			var result = base.GetDesiredSize(widthConstraint, heightConstraint);

			// Mac idiom (UIDeviceFamily 6): UIStepper reports the iOS metrics (94×32) from
			// IntrinsicContentSize/SizeThatFits but draws a much smaller NSStepper-style control
			// centered in that box. Measure the drawn control instead so layouts don't reserve
			// empty space around it. See MapMacIdiomFrame for the matching arrange adjustment.
			if (VirtualView is IStepper virtualView && TryGetMacIdiomDrawnSize(PlatformView, out _, out var drawnSize))
			{
				result = new Size(
					ViewHandlerExtensions.ResolveConstraints(drawnSize.Width, virtualView.Width, virtualView.MinimumWidth, virtualView.MaximumWidth),
					ViewHandlerExtensions.ResolveConstraints(drawnSize.Height, virtualView.Height, virtualView.MinimumHeight, virtualView.MaximumHeight));
			}

			// iOS 26 Liquid Glass workaround: UIStepper renders its glass pill visually beyond
			// its logical frame (Layer.MasksToBounds = false). All UIKit size APIs —
			// IntrinsicContentSize, SizeThatFits, and AlignmentRectInsets — still report the
			// pre-glass logical size (94×32 pts). Apple does not expose the glass overflow extent
			// as a measurable value; this compensation was determined empirically.
			//
			// In landscape orientation the trailing glass overflow can extend past the logical size, causing controls
			// adjacent in a HorizontalStackLayout to appear inside the visible glass pill.
			// Portrait orientation has negligible overflow and needs no compensation.
			// The compensation includes a small safety margin and was re-verified on iOS 26.4.
			//
			// If this value changes in a future iOS release, update iOSLiquidGlassStepperOverflow
			// and re-verify on the new OS version. See: https://github.com/dotnet/maui/issues/34273
			// This workaround targets iOS 26+ only; UIStepper on MacCatalyst has not shown the
			// same glass pill overflow behavior in testing. !IsMacCatalyst() is checked first
			// to short-circuit on Mac, since IsIOSVersionAtLeast(26) returns true on both
			// iOS 26+ and Mac Catalyst (macOS 26) — it alone does not distinguish the two.
			if (!OperatingSystem.IsMacCatalyst() && OperatingSystem.IsIOSVersionAtLeast(26))
			{
				var window = PlatformView.Window;
				var screen = window?.WindowScene?.Screen ?? window?.Screen ?? UIScreen.MainScreen;
				var bounds = window?.Bounds ?? screen.Bounds;
				bool isLandscape = bounds.Width > bounds.Height;

				if (isLandscape)
				{
					result = new Size(result.Width + iOSLiquidGlassStepperOverflow, result.Height);
				}
			}

			return result;
		}

		static void MapMacIdiomFrame(IStepperHandler handler, IStepper stepper, object? args)
		{
			ViewHandler.MapFrame(handler, stepper, args);

			// On the Mac idiom, UIStepper draws its control centered in a fixed-size (94×32) visual
			// element anchored at the bounds origin, regardless of the bounds size MAUI arranges it to.
			// Shift the bounds origin so that visual element is centered in the arranged bounds;
			// otherwise a stepper arranged to its drawn size renders outside of its slot.
			// Touches are tracked in bounds coordinates, so hit-testing follows the drawn control.
			if (handler.PlatformView is UIStepper platformView && TryGetMacIdiomDrawnSize(platformView, out var visualFrame, out _))
			{
				var bounds = platformView.Bounds;
				var x = visualFrame.GetMidX() - bounds.Width / 2;
				var y = visualFrame.GetMidY() - bounds.Height / 2;

				if (bounds.X != x || bounds.Y != y)
				{
					platformView.Bounds = new CGRect(x, y, bounds.Width, bounds.Height);
				}
			}
		}

		// Returns the frame of the Mac idiom UIStepper's visual element and the size of the control it
		// actually draws. The visual element hosts a single view whose SizeThatFits reports the drawn
		// size. Returns false on other idioms, or if the private hierarchy isn't the expected shape.
		static bool TryGetMacIdiomDrawnSize(UIStepper? platformView, out CGRect visualFrame, out CGSize drawnSize)
		{
			visualFrame = CGRect.Empty;
			drawnSize = CGSize.Empty;

			if (!OperatingSystem.IsMacCatalyst() || platformView is null
				|| UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Mac)
			{
				return false;
			}

			var subviews = platformView.Subviews;
			if (subviews.Length != 1)
			{
				return false;
			}

			var visualElement = subviews[0];
			var hostedViews = visualElement.Subviews;
			if (hostedViews.Length != 1)
			{
				return false;
			}

			var visualSize = visualElement.Bounds.Size;
			var fits = hostedViews[0].SizeThatFits(visualSize);

			if (fits.Width <= 0 || fits.Height <= 0 || fits.Width > visualSize.Width || fits.Height > visualSize.Height)
			{
				return false;
			}

			visualFrame = visualElement.Frame;
			drawnSize = fits;
			return true;
		}

		protected override void ConnectHandler(UIStepper platformView)
		{
			base.ConnectHandler(platformView);

			// Reset the disposed guard for this new platform view instance. Without this,
			// a handler that previously disconnected (and disposed its UIStepper on iOS/Mac 26+)
			// would incorrectly skip cleanup the next time it disconnects a newly connected,
			// non-disposed UIStepper if the handler instance is reused.
			_platformViewDisposed = false;

			_proxy.Connect(VirtualView, platformView);
		}

		protected override void DisconnectHandler(UIStepper platformView)
		{
			base.DisconnectHandler(platformView);

			// Guard runs before touching platformView again, addressing the concern that a
			// second DisconnectHandler call on an already-disposed platform view would throw
			// ObjectDisposedException when _proxy.Disconnect unsubscribes ValueChanged.
			if (_platformViewDisposed)
			{
				return;
			}

			_proxy.Disconnect(platformView);

			// iOS/Mac 26+ Liquid Glass rendering holds an internal native retain cycle on
			// UIStepper (diagnostics showed RetainCount stayed constant even after
			// RemoveFromSuperview() and clearing all CALayer animations, ruling out both the
			// view hierarchy and CoreAnimation as the source - see
			// https://github.com/dotnet/maui/issues/35985). Since this retain appears to
			// originate from UIStepper's own private Liquid Glass implementation rather than
			// anything MAUI creates, application code cannot release it by manipulating the
			// view hierarchy or animations. Explicitly disposing the native object forces the
			// .NET runtime to immediately release its own strong native handle reference
			// instead of waiting for finalization, which - combined with the OS eventually
			// tearing down its own internal references once the object is no longer reachable
			// through NSObject's handle table - allows the object to be collected.
			if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
			{
				platformView.RemoveFromSuperview();
				platformView.Layer.RemoveAllAnimations();
				foreach (var subview in platformView.Subviews)
				{
					subview.Layer.RemoveAllAnimations();
				}

				_platformViewDisposed = true;
				platformView.Dispose();
			}
		}

		public static void MapMinimum(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateMinimum(stepper);

			// iOS 26+ fix: Adjust stepValue for boundary handling when minimum changes
			if (OperatingSystem.IsIOSVersionAtLeast(26) && handler.PlatformView is UIStepper platformView
				&& NeedsStepValueAdjustment(stepper, platformView))
			{
				AdjustStepValueForBoundaries(stepper, platformView);
			}
		}

		public static void MapMaximum(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateMaximum(stepper);

			// iOS 26+ fix: Adjust stepValue for boundary handling when maximum changes
			if (OperatingSystem.IsIOSVersionAtLeast(26) && handler.PlatformView is UIStepper platformView
				&& NeedsStepValueAdjustment(stepper, platformView))
			{
				AdjustStepValueForBoundaries(stepper, platformView);
			}
		}

		public static void MapIncrement(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateIncrement(stepper);

			// iOS 26+ fix: Adjust stepValue for boundary handling when increment changes
			if (OperatingSystem.IsIOSVersionAtLeast(26) && handler.PlatformView is UIStepper platformView
				&& NeedsStepValueAdjustment(stepper, platformView))
			{
				AdjustStepValueForBoundaries(stepper, platformView);
			}
		}

		public static void MapValue(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateValue(stepper);

			// iOS 26+ fix: Adjust stepValue for boundary handling
			if (OperatingSystem.IsIOSVersionAtLeast(26) && handler.PlatformView is UIStepper platformView
				&& NeedsStepValueAdjustment(stepper, platformView))
			{
				AdjustStepValueForBoundaries(stepper, platformView);
			}
		}

		// Checks whether the step value needs adjustment due to boundary proximity or a previously modified step value.
		static bool NeedsStepValueAdjustment(IStepper stepper, UIStepper platformView)
		{
			const double epsilon = 1e-10;
			return stepper.Value + stepper.Interval > stepper.Maximum
				|| stepper.Value - stepper.Interval < stepper.Minimum
				|| Math.Abs(platformView.StepValue - stepper.Interval) > epsilon;
		}

		// iOS 26+ Workaround: UIStepper behavior changed to prevent button clicks when increment would exceed boundaries
		// instead of clamping to boundary values like previous iOS versions. This method dynamically adjusts
		// the stepValue to match available space to boundaries, allowing users to reach exact min/max values.
		// Reference: https://developer.apple.com/forums/thread/802452
		static void AdjustStepValueForBoundaries(IStepper virtualView, UIStepper platformView)
		{
			var originalIncrement = virtualView.Interval;

			// Only proceed if we have a valid positive increment
			if (originalIncrement <= 0)
			{
				return;
			}

			var currentValue = virtualView.Value;
			var minimum = virtualView.Minimum;
			var maximum = virtualView.Maximum;

			// Validate range configuration - if invalid, fallback to original increment
			if (maximum <= minimum)
			{
				platformView.StepValue = originalIncrement;
				return;
			}

			// Clamp current value to valid range if needed
			currentValue = Math.Max(minimum, Math.Min(maximum, currentValue));

			var spaceToMax = maximum - currentValue;
			var spaceToMin = currentValue - minimum;

			// Use small epsilon for floating-point comparison precision
			const double epsilon = 1e-10;

			// Store current stepValue to minimize property access
			var currentStepValue = platformView.StepValue;

			// If we're close to boundaries and increment would exceed them,
			// temporarily reduce stepValue to allow reaching exact boundary
			if (spaceToMax > epsilon && spaceToMax < originalIncrement && Math.Abs(currentStepValue - spaceToMax) > epsilon)
			{
				platformView.StepValue = spaceToMax;
			}
			else if (spaceToMin > epsilon && spaceToMin < originalIncrement && Math.Abs(currentStepValue - spaceToMin) > epsilon)
			{
				platformView.StepValue = spaceToMin;
			}
			else if (Math.Abs(currentStepValue - originalIncrement) > epsilon)
			{
				// Restore original increment when not near boundaries
				platformView.StepValue = originalIncrement;
			}
		}

		public static void MapFlowDirection(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateFlowDirection(stepper);
		}

		class StepperProxy
		{
			WeakReference<IStepper>? _virtualView;

			IStepper? VirtualView => _virtualView is not null && _virtualView.TryGetTarget(out var v) ? v : null;

			public void Connect(IStepper virtualView, UIStepper platformView)
			{
				_virtualView = new(virtualView);
				platformView.ValueChanged += OnValueChanged;
			}

			public void Disconnect(UIStepper platformView)
			{
				platformView.ValueChanged -= OnValueChanged;
			}

			void OnValueChanged(object? sender, EventArgs e)
			{
				if (VirtualView is IStepper virtualView && sender is UIStepper platformView)
				{
					var oldValue = virtualView.Value;
					var newValue = platformView.Value;

					// iOS 26+ fix: Adjust stepValue for boundary handling
					if (OperatingSystem.IsIOSVersionAtLeast(26)
						&& NeedsStepValueAdjustment(virtualView, platformView))
					{
						AdjustStepValueForBoundaries(virtualView, platformView);
					}

					// iOS 26+ fix: Correct partial steps caused by boundary adjustment.
					// If the step was partial (stepValue was reduced for a boundary) but the
					// full step still fits within [min, max], it was NOT an intentional
					// boundary reach — correct to the full increment.
					if (OperatingSystem.IsIOSVersionAtLeast(26))
					{
						const double epsilon = 1e-10;
						var actualStep = newValue - oldValue;
						var interval = virtualView.Interval;

						if (Math.Abs(actualStep) > epsilon
							&& Math.Abs(Math.Abs(actualStep) - interval) > epsilon)
						{
							var fullStep = oldValue + (actualStep > 0 ? interval : -interval);
							if (fullStep >= virtualView.Minimum && fullStep <= virtualView.Maximum)
							{
								platformView.Value = fullStep;
								platformView.StepValue = interval;
								newValue = fullStep;
							}
						}
					}

					virtualView.Value = newValue;
				}
			}
		}
	}
}
