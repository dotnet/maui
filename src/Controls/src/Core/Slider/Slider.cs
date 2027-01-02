#nullable disable
using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a horizontal bar that lets users select a value from a continuous range or a set of discrete stops.
	/// </summary>
	/// <remarks>
	/// The <see cref="Slider"/> control allows users to select a numeric value by moving a thumb along a track.
	/// Use the <see cref="Minimum"/> and <see cref="Maximum"/> properties to define the range,
	/// and the <see cref="Value"/> property to get or set the current selection.
	/// </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
#if ANDROID
	[SliderHandler]
#else
	[ElementHandler<SliderHandler>]
#endif
	public partial class Slider : View, ISliderController, IElementConfiguration<Slider>, ISlider, ISteppedSlider
	{
#if ANDROID
		internal sealed class SliderHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType()
			{
				if (RuntimeFeature.IsMaterial3Enabled)
					return typeof(SliderHandler2);

				return typeof(SliderHandler);
			}
		}
#endif

		// Stores the value that was requested by the user, before clamping
		double _requestedValue = 0d;
		// Tracks if the user explicitly set Value (vs it being set by recoercion)
		bool _userSetValue = false;
		// Continuous range changes can use the last frame request without overwriting the underlying setter.
		double? _continuousAnimationRequest;
		bool _isRecoercingContinuous;
		bool _skipNextValueRequest;
		bool _hasStepped;
		bool _stepSizeResetPending;
		bool _skipNextStepSnap;
		bool _canReuseNativeStop;

		/// <summary>Bindable property for <see cref="Minimum"/>. This is a bindable property.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MinimumProperty = BindableProperty<double>.CreateCompatible(
			nameof(Minimum), typeof(Slider), 0d,
			propertyChanged: (bindable, oldValue, newValue) =>
			{
				var slider = (Slider)bindable;
				slider.RecoerceValue();
			});

		/// <summary>Bindable property for <see cref="Maximum"/>. This is a bindable property.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MaximumProperty = BindableProperty<double>.CreateCompatible(
			nameof(Maximum), typeof(Slider), 1d,
			propertyChanged: (bindable, oldValue, newValue) =>
			{
				var slider = (Slider)bindable;
				slider.RecoerceValue();
			});

		/// <summary>Bindable property for <see cref="StepSize"/>.</summary>
		[BindableProperty<double?>]
		public static readonly BindableProperty StepSizeProperty = BindableProperty<double?>.CreateCompatible(
			nameof(StepSize), typeof(Slider),
			validateValue: static (_, value) => value is null || value is double width && width > 0 && SliderSteps.IsFinite(width),
			propertyChanged: static (bindable, _, _) => ((Slider)bindable).RecoerceValue(stepChanged: true));

		/// <summary>Bindable property for <see cref="Value"/>. This is a bindable property.</summary>
		[BindableProperty<double>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty ValueProperty = BindableProperty<double>.CreateCompatible(nameof(Value), typeof(Slider), 0d, BindingMode.TwoWay,
			coerceValue: static (bindable, value) => ((Slider)bindable).CoerceSliderValue(value, null),
			propertyChanged: static (bindable, oldValue, newValue) =>
			{
				var slider = (Slider)bindable;
				slider.ValueChanged?.Invoke(slider, new ValueChangedEventArgs(oldValue, newValue));
			}).WithCoercionForSet(
				static (bindable, value, specificity) => ((Slider)bindable).CoerceSliderValue(value, specificity),
				static bindable => ((Slider)bindable).PreservesStepProjection);

		// Resetting StepSize can leave a restored value over a previously snapped setter.
		bool PreservesStepProjection => _hasStepped || StepSize.HasValue;

		private protected override void UpdateHandlerValue(string property, bool valueChanged)
		{
			if (valueChanged && property == nameof(StepSize) && _hasStepped && StepSize is null)
			{
				// Only the property notification carries a reset; a custom bulk mapper can enumerate StepSize at any time.
				_stepSizeResetPending = true;
				try
				{
					base.UpdateHandlerValue(property, valueChanged);
				}
				finally
				{
					_stepSizeResetPending = false;
				}
			}
			else
				base.UpdateHandlerValue(property, valueChanged);
		}

		bool ISteppedSlider.ConsumeStepSizeReset()
		{
			bool pending = _stepSizeResetPending;
			_stepSizeResetPending = false;
			return pending;
		}

		double CoerceSliderValue(double value, SetterSpecificity? specificity)
		{
			bool alreadySnapped = _skipNextStepSnap;
			_skipNextStepSnap = false;
			bool handlerBindingWrite = IsApplyingBinding && specificity is { IsHandler: true };
			bool equalBindingEcho = handlerBindingWrite && PreservesStepProjection && value == Value;
			// An equal echo can reuse the native stop unless an intervening write or grid change invalidated it.
			alreadySnapped |= _canReuseNativeStop && equalBindingEcho;
			_canReuseNativeStop = alreadySnapped;

			bool shadowed = IsShadowedValueWrite(specificity, out bool canDeferProjection);
			// A clear projects the newly revealed setter. Animation release can bypass a clear.
			if (shadowed && canDeferProjection)
				return value;

			// Consume the marker before any notification can make a new Value request.
			if (_skipNextValueRequest)
				_skipNextValueRequest = false;
			// Continuous range updates retain their request throughout reentrant notifications.
			else if (!shadowed && !equalBindingEcho && (!_isRecoercingContinuous || StepSize.HasValue))
			{
				if (specificity?.IsAnimation != true)
				{
					_requestedValue = value;
					_userSetValue = true;
					_continuousAnimationRequest = null;
				}
				else if (!PreservesStepProjection)
					_continuousAnimationRequest = value;
			}
			var coerced = value.Clamp(Minimum, Maximum);
			if (!alreadySnapped && SliderSteps.TryCreate(this, out var steps))
				coerced = steps.Snap(coerced);
			return coerced == value ? value : coerced;
		}

		bool IsShadowedValueWrite(SetterSpecificity? specificity, out bool canDeferProjection)
		{
			canDeferProjection = false;
			if (!specificity.HasValue || !PreservesStepProjection || GetContext(ValueProperty) is not { } context)
				return false;

			var current = context.Values.GetSpecificity();
			if (current.IsHandler)
				current = context.Values.GetClearedSpecificity();
			canDeferProjection = !current.IsAnimation;
			return specificity.Value < current && !ReplacesManualValueWithDynamicResource(context, specificity.Value, current);
		}

		void RecoerceValue(bool stepChanged = false)
		{
			_canReuseNativeStop = false;
			bool stepped = StepSize.HasValue;
			_hasStepped |= stepped;
			if (stepped)
				_continuousAnimationRequest = null;
			var context = GetContext(ValueProperty);
			if (context is not null &&
				(context.Attributes & BindableContextAttributes.IsNotifyingProjectedClear) != 0)
				return;

			bool continuousRangeUpdate = !stepped && !stepChanged;
			_isRecoercingContinuous |= continuousRangeUpdate;
			_skipNextValueRequest = true;
			try
			{
				double requested = _userSetValue ? _requestedValue : Value.Clamp(Minimum, Maximum);
				if (continuousRangeUpdate)
					Value = _continuousAnimationRequest ?? requested;
				else if (context?.AnimationOwner is { } owner && context.Values.GetSpecificity().IsAnimation &&
					context.AnimationRequest is double animatedRequest)
					ReprojectAnimationValue(ValueProperty, animatedRequest, owner);
				else
					SetValueTyped((BindableProperty<double>)ValueProperty, requested, SetValueFlags.None,
						SetterSpecificity.FromHandler, isValueProjection: true);
			}
			finally
			{
				_skipNextValueRequest = false;
				if (continuousRangeUpdate)
					_isRecoercingContinuous = false;
			}
		}

		/// <summary>Bindable property for <see cref="MinimumTrackColor"/>. This is a bindable property.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty MinimumTrackColorProperty = BindableProperty<Color>.CreateCompatible(nameof(MinimumTrackColor), typeof(Slider), null);

		/// <summary>Bindable property for <see cref="MaximumTrackColor"/>. This is a bindable property.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty MaximumTrackColorProperty = BindableProperty<Color>.CreateCompatible(nameof(MaximumTrackColor), typeof(Slider), null);

		/// <summary>Bindable property for <see cref="ThumbColor"/>. This is a bindable property.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty ThumbColorProperty = BindableProperty<Color>.CreateCompatible(nameof(ThumbColor), typeof(Slider), null);

		/// <summary>Bindable property for <see cref="ThumbImageSource"/>. This is a bindable property.</summary>
		[BindableProperty<ImageSource>]
		public static readonly BindableProperty ThumbImageSourceProperty = BindableProperty<ImageSource>.CreateCompatible(nameof(ThumbImageSource), typeof(Slider), default(ImageSource));

		/// <summary>Bindable property for <see cref="DragStartedCommand"/>. This is a bindable property.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty DragStartedCommandProperty = BindableProperty<ICommand>.CreateCompatible(nameof(DragStartedCommand), typeof(Slider), default(ICommand));

		/// <summary>Bindable property for <see cref="DragCompletedCommand"/>. This is a bindable property.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty DragCompletedCommandProperty = BindableProperty<ICommand>.CreateCompatible(nameof(DragCompletedCommand), typeof(Slider), default(ICommand));

		PlatformConfigurationRegistry<Slider> _platformConfigurationRegistry;

		/// <summary>
		/// Initializes a new instance of the <see cref="Slider"/> class with default minimum (0) and maximum (1) values.
		/// </summary>
		public Slider()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Slider"/> class with specified minimum, maximum, and initial values.
		/// </summary>
		/// <param name="min">The minimum value of the slider.</param>
		/// <param name="max">The maximum value of the slider.</param>
		/// <param name="val">The initial value of the slider, clamped between <paramref name="min"/> and <paramref name="max"/>.</param>
		/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="min"/> is greater than or equal to <paramref name="max"/>.</exception>
		public Slider(double min, double max, double val) : this()
		{
			if (min >= max)
				throw new ArgumentOutOfRangeException(nameof(min));

			if (max > Minimum)
			{
				Maximum = max;
				Minimum = min;
			}
			else
			{
				Minimum = min;
				Maximum = max;
			}
			Value = val.Clamp(min, max);
		}

		/// <summary>
		/// Gets or sets the color of the filled portion of the slider track (from minimum to current value).
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="Color"/> of the minimum track. The default is <see langword="null"/>, which uses the platform default.</value>
		public Color MinimumTrackColor
		{
			get { return GetValue((BindableProperty<Color>)MinimumTrackColorProperty); }
			set { SetValue((BindableProperty<Color>)MinimumTrackColorProperty, value); }
		}

		/// <summary>
		/// Gets or sets the color of the unfilled portion of the slider track (from current value to maximum).
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="Color"/> of the maximum track. The default is <see langword="null"/>, which uses the platform default.</value>
		public Color MaximumTrackColor
		{
			get { return GetValue((BindableProperty<Color>)MaximumTrackColorProperty); }
			set { SetValue((BindableProperty<Color>)MaximumTrackColorProperty, value); }
		}

		/// <summary>
		/// Gets or sets the color of the slider thumb (the draggable element).
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="Color"/> of the thumb. The default is <see langword="null"/>, which uses the platform default.</value>
		public Color ThumbColor
		{
			get { return GetValue((BindableProperty<Color>)ThumbColorProperty); }
			set { SetValue((BindableProperty<Color>)ThumbColorProperty, value); }
		}

		/// <summary>
		/// Gets or sets an <see cref="ImageSource"/> to use as the slider thumb instead of the platform default.
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="ImageSource"/> for the thumb. The default is <see langword="null"/>.</value>
		public ImageSource ThumbImageSource
		{
			get { return GetValue((BindableProperty<ImageSource>)ThumbImageSourceProperty); }
			set { SetValue((BindableProperty<ImageSource>)ThumbImageSourceProperty, value); }
		}

		/// <summary>
		/// Gets or sets the command to execute when the user starts dragging the slider thumb.
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="ICommand"/> to execute. The default is <see langword="null"/>.</value>
		public ICommand DragStartedCommand
		{
			get { return GetValue((BindableProperty<ICommand>)DragStartedCommandProperty); }
			set { SetValue((BindableProperty<ICommand>)DragStartedCommandProperty, value); }
		}

		/// <summary>
		/// Gets or sets the command to execute when the user completes dragging the slider thumb.
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="ICommand"/> to execute. The default is <see langword="null"/>.</value>
		public ICommand DragCompletedCommand
		{
			get { return GetValue((BindableProperty<ICommand>)DragCompletedCommandProperty); }
			set { SetValue((BindableProperty<ICommand>)DragCompletedCommandProperty, value); }
		}

		/// <summary>
		/// Gets or sets the maximum value of the slider.
		/// This is a bindable property.
		/// </summary>
		/// <value>The maximum value. The default is 1.</value>
		/// <remarks>Changing this value will automatically clamp the <see cref="Value"/> to be within the new range.</remarks>
		public double Maximum
		{
			get { return GetValue((BindableProperty<double>)MaximumProperty); }
			set { SetValue((BindableProperty<double>)MaximumProperty, value); }
		}

		/// <summary>
		/// Gets or sets the minimum value of the slider.
		/// This is a bindable property.
		/// </summary>
		/// <value>The minimum value. The default is 0.</value>
		/// <remarks>Changing this value will automatically clamp the <see cref="Value"/> to be within the new range.</remarks>
		public double Minimum
		{
			get { return GetValue((BindableProperty<double>)MinimumProperty); }
			set { SetValue((BindableProperty<double>)MinimumProperty, value); }
		}

		/// <summary>Gets or sets the interval between selectable values, in slider units.</summary>
		/// <remarks>
		/// A positive, finite interval snaps <see cref="Value"/> to the nearest stop starting at
		/// <see cref="Minimum"/>, with ties going to the higher stop. <see cref="Maximum"/> is
		/// always selectable. The default, <see langword="null"/>, leaves stepping disabled.
		/// </remarks>
		public double? StepSize
		{
			get => GetValue((BindableProperty<double?>)StepSizeProperty);
			set => SetValue((BindableProperty<double?>)StepSizeProperty, value);
		}

		/// <summary>
		/// Gets or sets the current value of the slider.
		/// This is a bindable property.
		/// </summary>
		/// <value>The current value, clamped between <see cref="Minimum"/> and <see cref="Maximum"/>. The default is 0.</value>
		/// <remarks>When <see cref="StepSize"/> is set, the value snaps to the nearest selectable stop.</remarks>
		public double Value
		{
			get { return GetValue((BindableProperty<double>)ValueProperty); }
			set { SetValue((BindableProperty<double>)ValueProperty, value); }
		}

		double IRange.Value
		{
			get => Value;
			set
			{
				var context = GetContext(ValueProperty);
				var specificity = context?.Values.GetSpecificity();
				var binding = context?.Bindings.GetValue();
				// Keep TwoWay write-back and unbound resource selections above ordinary style writes.
				var useLocalValue = (specificity is { IsHandler: false } current && current >= SetterSpecificity.ManualValueSetter)
					|| binding?.GetRealizedMode(ValueProperty) == BindingMode.TwoWay
					|| (binding == null && HasDynamicResourceRegistration(ValueProperty));
				SetValue(ValueProperty, value, useLocalValue ? SetterSpecificity.ManualValueSetter : SetterSpecificity.FromHandler);
			}
		}

		/// <summary>
		/// Occurs when the <see cref="Value"/> property changes.
		/// </summary>
		public event EventHandler<ValueChangedEventArgs> ValueChanged;
		
		/// <summary>
		/// Occurs when the user starts dragging the slider thumb.
		/// </summary>
		public event EventHandler DragStarted;
		
		/// <summary>
		/// Occurs when the user completes dragging the slider thumb.
		/// </summary>
		public event EventHandler DragCompleted;

		void ISliderController.SendDragStarted()
		{
			if (IsEnabled)
			{
				DragStartedCommand?.Execute(null);
				DragStarted?.Invoke(this, null);
			}
		}

		void ISliderController.SendDragCompleted()
		{
			if (IsEnabled)
			{
				DragCompletedCommand?.Execute(null);
				DragCompleted?.Invoke(this, null);
			}
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, Slider> On<T>() where T : IConfigPlatform
		{
			return (_platformConfigurationRegistry ??= new PlatformConfigurationRegistry<Slider>(this)).On<T>();
		}

		IImageSource ISlider.ThumbImageSource => ThumbImageSource;

		void ISteppedSlider.SetStepValue(double value, SliderSteps steps)
		{
			if (Value == value)
				return;

			_skipNextStepSnap = steps.MatchesExactGrid(this);
			try
			{
				SetValue(ValueProperty, value, SetterSpecificity.FromHandler);
			}
			finally
			{
				_skipNextStepSnap = false;
				_canReuseNativeStop = false;
			}
		}

		void ISlider.DragCompleted()
		{
			(this as ISliderController).SendDragCompleted();
		}

		void ISlider.DragStarted()
		{
			(this as ISliderController).SendDragStarted();
		}

		private protected override string GetDebuggerDisplay()
		{
			return $"{base.GetDebuggerDisplay()}, Value = {Value}, Min-Max = {Minimum} - {Maximum}";
		}
	}
}
