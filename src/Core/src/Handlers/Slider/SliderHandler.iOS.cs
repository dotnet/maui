using System;
using System.Globalization;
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
			var platformSlider = new SteppedNativeSlider(_proxy) { Continuous = true };

			if (OperatingSystem.IsMacCatalystVersionAtLeast(15) && platformSlider.TraitCollection.UserInterfaceIdiom == UIUserInterfaceIdiom.Mac)
				platformSlider.PreferredBehavioralStyle = UIBehavioralStyle.Pad;

			return platformSlider;
		}

		protected override void ConnectHandler(UISlider platformView)
		{
			base.ConnectHandler(platformView);
			_proxy.Connect(VirtualView, platformView);
		}

		protected override void DisconnectHandler(UISlider platformView)
		{
			base.DisconnectHandler(platformView);
			_proxy.Disconnect(platformView);
			if (_sliderTapRecognizer is not null)
			{
				_sliderTapRecognizer.ShouldReceiveTouch = null;
				platformView.RemoveGestureRecognizer(_sliderTapRecognizer);
				_sliderTapRecognizer.Dispose();
				_sliderTapRecognizer = null;
			}
		}

		internal void MapUpdateOnTap(bool isMapUpdateOnTapEnabled)
		{
			if (isMapUpdateOnTapEnabled)
			{
				if (_sliderTapRecognizer is null)
				{
					var weakPlatformSlider = new WeakReference<UISlider>(PlatformView);
					var weakVirtualSlider = new WeakReference<ISlider>(VirtualView);
					_sliderTapRecognizer = new UITapGestureRecognizer((recognizer) =>
					{
						if (weakPlatformSlider.TryGetTarget(out var platformSlider) && weakVirtualSlider.TryGetTarget(out var slider))
						{
							var tappedLocation = recognizer.LocationInView(platformSlider);
							if (tappedLocation != default)
							{
								if (slider is ISteppedSlider stepped && SliderSteps.TryCreate(stepped, out var steps))
								{
									var track = platformSlider.TrackRectForBounds(platformSlider.Bounds);
									if (track.Width > 0)
									{
										double position = (tappedLocation.X - track.X) / track.Width;
										if (platformSlider.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft)
											position = 1 - position;
										stepped.SetStepValue(steps.AtPosition(position));
										platformSlider.UpdateValue(stepped);
									}
								}
								else
								{
									slider.Value = tappedLocation.X * platformSlider.MaxValue / platformSlider.Frame.Size.Width;
								}
							}
						}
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

		public static void MapMinimum(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMinimum(slider);
		}

		public static void MapMaximum(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMaximum(slider);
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

		sealed class SteppedNativeSlider(SliderProxy proxy) : UISlider
		{
			public override string? AccessibilityValue
			{
				get => proxy.VirtualView is ISlider slider && SliderSteps.TryCreate(slider, out _)
					? slider.Value.ToString("G", CultureInfo.CurrentCulture)
					: base.AccessibilityValue;
				set => base.AccessibilityValue = value;
			}

			public override void AccessibilityIncrement()
			{
				if (!SliderSteps.TryMove(proxy.VirtualView, 1))
					base.AccessibilityIncrement();
			}

			public override void AccessibilityDecrement()
			{
				if (!SliderSteps.TryMove(proxy.VirtualView, -1))
					base.AccessibilityDecrement();
			}

			public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
			{
				if (presses.Count == 1 && presses.AnyObject?.Key is UIKey key && key.ModifierFlags == 0)
				{
					int horizontal = EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft ? -1 : 1;
					int direction = key.KeyCode switch
					{
						UIKeyboardHidUsage.KeyboardLeftArrow => -horizontal,
						UIKeyboardHidUsage.KeyboardRightArrow => horizontal,
						UIKeyboardHidUsage.KeyboardUpArrow => 1,
						UIKeyboardHidUsage.KeyboardDownArrow => -1,
						_ => 0
					};
					if (direction != 0 && SliderSteps.TryMove(proxy.VirtualView, direction))
						return;
				}

				base.PressesBegan(presses, evt);
			}
		}

		class SliderProxy
		{
			WeakReference<ISlider>? _virtualView;

			internal ISlider? VirtualView => _virtualView is not null && _virtualView.TryGetTarget(out var v) ? v : null;

			public void Connect(ISlider virtualView, UISlider platformView)
			{
				_virtualView = new(virtualView);
				platformView.ValueChanged += OnControlValueChanged;
				platformView.AddTarget(OnTouchDownControlEvent, UIControlEvent.TouchDown);
				platformView.AddTarget(OnTouchUpControlEvent, UIControlEvent.TouchUpInside | UIControlEvent.TouchUpOutside);
			}

			public void Disconnect(UISlider platformView)
			{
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
					stepped.SetStepValue(steps.AtPosition(platformView.Value));
					platformView.UpdateValue(stepped);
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