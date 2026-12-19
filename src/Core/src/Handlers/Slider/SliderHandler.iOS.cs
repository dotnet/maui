using System;
using System.Globalization;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class SliderHandler : ViewHandler<ISlider, UISlider>
	{
		readonly SliderProxy _proxy = new();
		UITapGestureRecognizer? _sliderTapRecognizer;

		protected override UISlider CreatePlatformView()
		{
			var platformSlider = new SteppedNativeSlider { Continuous = true };

			if (OperatingSystem.IsMacCatalystVersionAtLeast(15) && platformSlider.TraitCollection.UserInterfaceIdiom == UIUserInterfaceIdiom.Mac)
				platformSlider.PreferredBehavioralStyle = UIBehavioralStyle.Pad;

			return platformSlider;
		}

		protected override void ConnectHandler(UISlider platformView)
		{
			base.ConnectHandler(platformView);
			_proxy.Connect(this, platformView);
			if (platformView is SteppedNativeSlider stepped)
				stepped.Proxy = _proxy;
		}

		protected override void DisconnectHandler(UISlider platformView)
		{
			if (platformView is SteppedNativeSlider stepped)
				stepped.Proxy = null;

			_proxy.Disconnect(platformView);
			if (_sliderTapRecognizer is not null)
			{
				_sliderTapRecognizer.ShouldReceiveTouch = null;
				platformView.RemoveGestureRecognizer(_sliderTapRecognizer);
				_sliderTapRecognizer.Dispose();
				_sliderTapRecognizer = null;
			}
			base.DisconnectHandler(platformView);
		}

		internal void MapUpdateOnTap(bool isMapUpdateOnTapEnabled)
		{
			if (isMapUpdateOnTapEnabled)
			{
				if (_sliderTapRecognizer is null)
				{
					var weakPlatformSlider = new WeakReference<UISlider>(PlatformView);
					var proxy = _proxy;
					_sliderTapRecognizer = new UITapGestureRecognizer((recognizer) =>
					{
						if (weakPlatformSlider.TryGetTarget(out var platformSlider) && proxy.Handler is SliderHandler handler &&
							((IElementHandler)handler).PlatformView == platformSlider)
							handler.OnTrackTapped(platformSlider, recognizer.LocationInView(platformSlider));
					})
                    {
      					CancelsTouchesInView = false,
      					ShouldRecognizeSimultaneously = (gesture, otherGesture) => true
                    };
					
					PlatformView.AddGestureRecognizer(_sliderTapRecognizer);
				}
			}
			else
			{
				if (_sliderTapRecognizer != null)
				{
					PlatformView.RemoveGestureRecognizer(_sliderTapRecognizer);
					_sliderTapRecognizer = null;
				}
			}
		}

		internal void OnTrackTapped(UISlider platformSlider, CGPoint tappedLocation)
		{
			if (tappedLocation == default || ((IElementHandler)this).PlatformView != platformSlider ||
				_proxy.VirtualView is not ISlider slider)
				return;

			if (slider is ISteppedSlider stepped && SliderSteps.TryCreate(stepped, out var steps))
			{
				if (!slider.IsEnabled)
					return;

				var track = platformSlider.TrackRectForBounds(platformSlider.Bounds);
				if (track.Width > 0)
				{
					double position = (tappedLocation.X - track.X) / track.Width;
					if (platformSlider.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft)
						position = 1 - position;
					steps.ApplyInput(this, steps.AtPosition(position));
				}
			}
			else
			{
				slider.Value = tappedLocation.X * platformSlider.MaxValue / platformSlider.Frame.Size.Width;
			}
		}

		public static void MapMinimum(ISliderHandler handler, ISlider slider)
		{
			if (!TryMapSteppedRange(handler, slider))
				handler.PlatformView?.UpdateMinimum(slider);
		}

		public static void MapMaximum(ISliderHandler handler, ISlider slider)
		{
			if (!TryMapSteppedRange(handler, slider))
				handler.PlatformView?.UpdateMaximum(slider);
		}

		static bool TryMapSteppedRange(ISliderHandler handler, ISlider slider)
		{
			if (handler.PlatformView is not { } platformView || !SliderSteps.TryCreate(slider, out _))
				return false;

			// An invalid grid can leave either native bound in logical coordinates.
			platformView.UpdateMinimum(slider);
			platformView.UpdateMaximum(slider);
			handler.UpdateValue(nameof(ISlider.Value));
			return true;
		}

		public static void MapValue(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateValue(slider);
		}

		public static void MapMinimumTrackColor(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMinimumTrackColor(slider);
		}

		public static void MapMaximumTrackColor(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMaximumTrackColor(slider);
		}

		public static void MapThumbColor(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateThumbColor(slider);
		}

		public static void MapThumbImageSource(ISliderHandler handler, ISlider slider)
		{
			var provider = handler.GetRequiredService<IImageSourceServiceProvider>();

			handler.PlatformView?.UpdateThumbImageSourceAsync(slider, provider)
				.FireAndForget(handler);
		}

		internal class SteppedNativeSlider : UISlider
		{
			internal SliderProxy? Proxy { get; set; }

			public override string? AccessibilityValue
			{
				get => Proxy?.VirtualView is ISlider slider && SliderSteps.TryCreate(slider, out _)
					? slider.Value.ToString("G", CultureInfo.CurrentCulture)
					: base.AccessibilityValue;
				set => base.AccessibilityValue = value;
			}

			public override void AccessibilityIncrement()
			{
				if (!HandleAdjustment(1))
					base.AccessibilityIncrement();
			}

			public override void AccessibilityDecrement()
			{
				if (!HandleAdjustment(-1))
					base.AccessibilityDecrement();
			}

			public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
			{
				if (ReadKeyboardPress(presses) is { Modifiers: 0 } key)
				{
					int horizontal = EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft ? -1 : 1;
					int direction = key.Code switch
					{
						UIKeyboardHidUsage.KeyboardLeftArrow => -horizontal,
						UIKeyboardHidUsage.KeyboardRightArrow => horizontal,
						UIKeyboardHidUsage.KeyboardUpArrow => 1,
						UIKeyboardHidUsage.KeyboardDownArrow => -1,
						_ => 0
					};
					if (direction != 0 && HandleAdjustment(direction))
						return;
				}

				ForwardPressesBegan(presses, evt);
			}

			bool HandleAdjustment(int direction)
			{
				var slider = Proxy?.VirtualView;
				return slider is { IsEnabled: false }
					? SliderSteps.TryCreate(slider, out _)
					: SliderSteps.TryMove(slider, direction);
			}

			internal virtual (UIKeyboardHidUsage Code, UIKeyModifierFlags Modifiers)? ReadKeyboardPress(NSSet<UIPress> presses)
				=> presses.Count == 1 && presses.AnyObject?.Key is UIKey key ? (key.KeyCode, key.ModifierFlags) : null;

			internal virtual void ForwardPressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
				=> base.PressesBegan(presses, evt);
		}

		internal class SliderProxy
		{
			WeakReference<SliderHandler>? _handler;

			internal SliderHandler? Handler => _handler is not null && _handler.TryGetTarget(out var handler) ? handler : null;
			internal ISlider? VirtualView => ((IElementHandler?)Handler)?.VirtualView as ISlider;

			public void Connect(SliderHandler handler, UISlider platformView)
			{
				_handler = new(handler);
				platformView.ValueChanged += OnControlValueChanged;
				platformView.AddTarget(OnTouchDownControlEvent, UIControlEvent.TouchDown);
				platformView.AddTarget(OnTouchUpControlEvent, UIControlEvent.TouchUpInside | UIControlEvent.TouchUpOutside);
			}

			public void Disconnect(UISlider platformView)
			{
				_handler = null;
				platformView.ValueChanged -= OnControlValueChanged;
				platformView.RemoveTarget(OnTouchDownControlEvent, UIControlEvent.TouchDown);
				platformView.RemoveTarget(OnTouchUpControlEvent, UIControlEvent.TouchUpInside | UIControlEvent.TouchUpOutside);
			}

			void OnControlValueChanged(object? sender, EventArgs eventArgs)
			{
				if (VirtualView is not ISlider virtualView || sender is not UISlider platformView)
					return;

				if (virtualView is ISteppedSlider stepped && SliderSteps.TryCreate(stepped, out var steps))
				{
					steps.ApplyInput(Handler, steps.AtPosition(platformView.Value));
				}
				else
				{
					virtualView.Value = platformView.Value;
				}
			}

			void OnTouchDownControlEvent(object? sender, EventArgs e)
			{
				VirtualView?.DragStarted();
			}

			void OnTouchUpControlEvent(object? sender, EventArgs e)
			{
				VirtualView?.DragCompleted();
			}
		}
	}
}