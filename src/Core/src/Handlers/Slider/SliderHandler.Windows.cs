#nullable enable
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Microsoft.Maui.Handlers
{
	public partial class SliderHandler : ViewHandler<ISlider, Slider>
	{
		Size? _thumbSize;
		PointerEventHandler? _pointerPressedHandler;
		PointerEventHandler? _pointerReleasedHandler;
		bool _isValueChangedSubscribed;
		bool _updatingStepValue;
		bool _wasStepped;
		double? _mappedContinuousStepFrequency;
		double? _continuousStepFrequency;

		protected override Slider CreatePlatformView()
		{
			// MauiSlider is an internal type
			var slider = new MauiSlider
			{
				IsThumbToolTipEnabled = false
			};

			return slider;
		}

		protected override void ConnectHandler(Slider platformView)
		{
			platformView.Loaded += OnPlatformViewLoaded;
			platformView.PreviewKeyDown += OnPreviewKeyDown;

			_pointerPressedHandler = new PointerEventHandler(OnPointerPressed);
			_pointerReleasedHandler = new PointerEventHandler(OnPointerReleased);

			platformView.AddHandler(UIElement.PointerPressedEvent, _pointerPressedHandler, true);
			platformView.AddHandler(UIElement.PointerReleasedEvent, _pointerReleasedHandler, true);
			platformView.AddHandler(UIElement.PointerCanceledEvent, _pointerReleasedHandler, true);
		}

		protected override void DisconnectHandler(Slider platformView)
		{
			if (platformView is MauiSlider mauiSlider)
				mauiSlider.InvalidateThumbImageSource();

			platformView.Loaded -= OnPlatformViewLoaded;
			platformView.PreviewKeyDown -= OnPreviewKeyDown;
			if (_isValueChangedSubscribed)
			{
				platformView.ValueChanged -= OnPlatformValueChanged;
				_isValueChangedSubscribed = false;
			}

			platformView.RemoveHandler(UIElement.PointerPressedEvent, _pointerPressedHandler);
			platformView.RemoveHandler(UIElement.PointerReleasedEvent, _pointerReleasedHandler);
			platformView.RemoveHandler(UIElement.PointerCanceledEvent, _pointerReleasedHandler);

			_pointerPressedHandler = null;
			_pointerReleasedHandler = null;

			_thumbSize = null;
			_wasStepped = false;
			_mappedContinuousStepFrequency = null;
			_continuousStepFrequency = null;
		}

		public static void MapMinimum(ISliderHandler handler, ISlider slider)
		{
			UpdatePlatform(handler, slider, static (platform, value) => platform.UpdateMinimum(value), refreshValue: true);
		}

		public static void MapMaximum(ISliderHandler handler, ISlider slider)
		{
			UpdatePlatform(handler, slider, static (platform, value) => platform.UpdateMaximum(value), refreshValue: true);
		}

		public static void MapValue(ISliderHandler handler, ISlider slider)
		{
			UpdatePlatform(handler, slider, static (platform, value) => platform.UpdateValue(value));
		}

		/// <inheritdoc />
		public override void SetVirtualView(IView view)
		{
			if (view is not ISteppedSlider { StepSize: not null } && !_wasStepped && !_continuousStepFrequency.HasValue)
			{
				base.SetVirtualView(view);
				return;
			}

			bool wasUpdating = _updatingStepValue;
			_updatingStepValue = true;
			try
			{
				base.SetVirtualView(view);
			}
			finally
			{
				_updatingStepValue = wasUpdating;
				if (((IElementHandler)this).VirtualView is not ISteppedSlider { StepSize: not null })
					_continuousStepFrequency = null;
			}
		}

		/// <inheritdoc />
		public override void UpdateValue(string property)
		{
			if (!GuardsValueMapping(property))
			{
				base.UpdateValue(property);
				return;
			}

			// App mappings can also write the native Value after MapValue returns.
			bool wasUpdating = _updatingStepValue;
			_updatingStepValue = true;
			try
			{
				base.UpdateValue(property);
			}
			finally
			{
				_updatingStepValue = wasUpdating;
				if (property == nameof(ISteppedSlider.StepSize) &&
					((IElementHandler)this).VirtualView is not ISteppedSlider { StepSize: not null })
					_continuousStepFrequency = null;
			}
		}

		internal bool GuardsValueMapping(string property) => property == nameof(ISteppedSlider.StepSize) ||
			(property == nameof(ISlider.Value) &&
				(_wasStepped || ((IElementHandler)this).VirtualView is ISteppedSlider { StepSize: not null }));

		static void UpdatePlatform(ISliderHandler handler, ISlider slider, System.Action<Slider, ISlider> update, bool refreshValue = false)
		{
			if (handler.PlatformView is not Slider platform)
				return;

			bool stepped = slider is ISteppedSlider { StepSize: not null };
			if (handler is SliderHandler actual && (stepped || actual._wasStepped || actual._continuousStepFrequency.HasValue))
			{
				bool wasUpdating = actual._updatingStepValue;
				actual._updatingStepValue = true;
				try
				{
					if (refreshValue && stepped && actual._mappedContinuousStepFrequency is double mappedFrequency)
					{
						if (platform.StepFrequency != mappedFrequency)
							actual._continuousStepFrequency ??= platform.StepFrequency;
						actual._mappedContinuousStepFrequency = null;
					}
					update(platform, slider);
					if (refreshValue)
					{
						if (!stepped)
						{
							actual._mappedContinuousStepFrequency = platform.StepFrequency;
							if (actual._continuousStepFrequency is double continuousFrequency)
								platform.StepFrequency = continuousFrequency;
						}
						actual.UpdateValue(nameof(ISlider.Value));
					}
				}
				finally
				{
					actual._updatingStepValue = wasUpdating;
					actual._wasStepped = stepped;
				}
			}
			else
			{
				update(platform, slider);
				if (refreshValue && handler is SliderHandler continuous)
					continuous._mappedContinuousStepFrequency = platform.StepFrequency;
			}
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

			if (handler?.PlatformView is MauiSlider mauiSlider)
			{
				mauiSlider.UpdateThumbImageSourceAsync(slider, provider, (handler as SliderHandler)?._thumbSize).FireAndForget(handler);
			}
		}

		internal static void MapBackgroundColor(ISliderHandler handler, ISlider slider)
		{
			if (handler.PlatformView is MauiSlider mauiSlider)
			{
				mauiSlider.UpdateBackgroundColor(slider);
			}
		}

		void OnPlatformViewLoaded(object sender, RoutedEventArgs e)
		{
			var platformView = sender as Slider;

			if (platformView is not null)
			{
				var thumb = platformView.GetFirstDescendant<Thumb>();

				if (thumb is not null)
					_thumbSize = new Size(thumb.Width, thumb.Height);

				// Keep the first-load subscription ahead of callbacks added by apps after loading.
				if (!_isValueChangedSubscribed)
				{
					platformView.ValueChanged += OnPlatformValueChanged;
					_isValueChangedSubscribed = true;
				}
			}
		}

		void OnPlatformValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
		{
			if (_updatingStepValue || IsSteppedValueMappingInProgress())
				return;

			if (VirtualView is ISteppedSlider stepped && SliderSteps.TryCreate(stepped, out var steps))
			{
				steps.ApplyInput(this, steps.Snap(e.NewValue));
				return;
			}

			if (VirtualView != null && VirtualView.Value != e.NewValue)
			{
				VirtualView.Value = e.NewValue;
			}
		}

		// Bulk dispatch invokes app mappings directly rather than through UpdateValue.
		bool IsSteppedValueMappingInProgress() =>
			(_wasStepped || VirtualView is ISteppedSlider { StepSize: not null }) &&
			PropertyMapperPassScope.IsMapping(this);

		void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
		{
			if (!e.Handled && sender is Slider slider && TryHandleStepKey(slider, e.Key))
				e.Handled = true;
		}

		internal bool TryHandleStepKey(Slider slider, VirtualKey key)
		{
			int horizontal = slider.FlowDirection == Microsoft.UI.Xaml.FlowDirection.RightToLeft ? -1 : 1;
			int direction = key switch
			{
				VirtualKey.Left or VirtualKey.GamepadDPadLeft => -horizontal,
				VirtualKey.Right or VirtualKey.GamepadDPadRight => horizontal,
				VirtualKey.Up or VirtualKey.GamepadDPadUp => 1,
				VirtualKey.Down or VirtualKey.GamepadDPadDown => -1,
				_ => 0
			};
			if (direction == 0 || ((IElementHandler)this).VirtualView is not ISlider view)
				return false;

			return view.IsEnabled ? SliderSteps.TryMove(view, direction) : SliderSteps.TryCreate(view, out _);
		}

		void OnPointerPressed(object? sender, PointerRoutedEventArgs e)
		{
			VirtualView?.DragStarted();
		}

		void OnPointerReleased(object? sender, PointerRoutedEventArgs e)
		{
			VirtualView?.DragCompleted();
		}

		internal override bool PreventGestureBubbling => true;
	}
}