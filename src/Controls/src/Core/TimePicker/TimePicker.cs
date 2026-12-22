#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A view control that provides time selection.
	/// </summary>
	/// <remarks>
	/// The TimePicker displays a time selection interface. Users can select a time of day, 
	/// which is stored in the <see cref="Time"/> property as a <see cref="TimeSpan"/> value.
	/// The visual representation is similar to an <see cref="Entry"/>, but displays a time picker interface instead of a keyboard.
	/// </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
#if ANDROID
	[TimePickerHandler]
#else
	[ElementHandler(typeof(TimePickerHandler))]
#endif
	public partial class TimePicker : View, IFontElement, ITextElement, IElementConfiguration<TimePicker>, ITimePicker
	{
#if ANDROID
		internal sealed class TimePickerHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType()
			{
				if (RuntimeFeature.IsMaterial3Enabled)
					return typeof(TimePickerHandler2);

				return typeof(TimePickerHandler);
			}
		}
#endif

		/// <summary>Bindable property for <see cref="Format"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty FormatProperty = BindableProperty<string>.CreateCompatible(nameof(Format), typeof(TimePicker), "t");

		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TextColorProperty = TextElement.TextColorProperty;

		/// <summary>Bindable property for <see cref="CharacterSpacing"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CharacterSpacingProperty = TextElement.CharacterSpacingProperty;

		/// <summary>Bindable property for <see cref="Time"/>.</summary>
		[BindableProperty<TimeSpan?>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty TimeProperty = BindableProperty<TimeSpan?>.CreateCompatible(nameof(Time), typeof(TimePicker), new TimeSpan(0), BindingMode.TwoWay,
			validateValue: (bindable, value) =>
			{
				var time = value;
				return time is null || (time?.TotalHours < 24 && time?.TotalMilliseconds >= 0);
			},
			propertyChanged: TimePropertyChanged);

		/// <summary>Bindable property for <see cref="FontFamily"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty FontFamilyProperty = FontElement.FontFamilyProperty;

		/// <summary>Bindable property for <see cref="FontSize"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty FontSizeProperty = FontElement.FontSizeProperty;

		/// <summary>Bindable property for <see cref="FontAttributes"/>.</summary>
		[BindableProperty<FontAttributes>]
		public static readonly BindableProperty FontAttributesProperty = FontElement.FontAttributesProperty;

		/// <summary>Bindable property for <see cref="FontAutoScalingEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty FontAutoScalingEnabledProperty = FontElement.FontAutoScalingEnabledProperty;

		/// <summary>Bindable property for <see cref="IsOpen"/>.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty IsOpenProperty =
			BindableProperty<bool>.CreateCompatible(nameof(ITimePicker.IsOpen), typeof(TimePicker), default, BindingMode.TwoWay,
				propertyChanged: OnIsOpenPropertyChanged);

		readonly Lazy<PlatformConfigurationRegistry<TimePicker>> _platformConfigurationRegistry;

		/// <summary>Initializes a new instance of the TimePicker class.</summary>
		public TimePicker()
		{
			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<TimePicker>>(() => new PlatformConfigurationRegistry<TimePicker>(this));
		}

		/// <summary>Gets or sets the format string for displaying the time. This is a bindable property.</summary>
		/// <value>A format string compatible with <see cref="TimeSpan.ToString(string)"/>. The default is "t" (short time pattern).</value>
		public string Format
		{
			get { return GetValue((BindableProperty<string>)FormatProperty); }
			set { SetValue((BindableProperty<string>)FormatProperty, value); }
		}

		/// <summary>Gets or sets the text color for the time picker. This is a bindable property.</summary>
		/// <value>The <see cref="Color"/> of the text.</value>
		public Color TextColor
		{
			get { return GetValue((BindableProperty<Color>)TextElement.TextColorProperty); }
			set { SetValue((BindableProperty<Color>)TextElement.TextColorProperty, value); }
		}

		/// <summary>Gets or sets the character spacing for the time picker text. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the spacing between characters.</value>
		public double CharacterSpacing
		{
			get { return GetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty); }
			set { SetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty, value); }
		}

		/// <summary>Gets or sets the selected time. This is a bindable property.</summary>
		/// <value>A <see cref="Nullable{TimeSpan}"/> representing the selected time. Valid values are between 0 and 24 hours.</value>
		public TimeSpan? Time
		{
			get { return GetValue((BindableProperty<TimeSpan?>)TimeProperty); }
			set { SetValue((BindableProperty<TimeSpan?>)TimeProperty, value); }
		}

		/// <summary>Gets or sets a value that indicates whether the font for the time picker text is bold, italic, or neither. This is a bindable property.</summary>
		/// <value>A <see cref="Microsoft.Maui.Controls.FontAttributes"/> value.</value>
		public FontAttributes FontAttributes
		{
			get { return GetValue((BindableProperty<FontAttributes>)FontAttributesProperty); }
			set { SetValue((BindableProperty<FontAttributes>)FontAttributesProperty, value); }
		}

		/// <summary>Gets or sets the font family for the time picker text. This is a bindable property.</summary>
		/// <value>The name of the font family.</value>
		public string FontFamily
		{
			get { return GetValue((BindableProperty<string>)FontFamilyProperty); }
			set { SetValue((BindableProperty<string>)FontFamilyProperty, value); }
		}

		/// <summary>Gets or sets the size of the font for the text in the time picker. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the font size.</value>
		[System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
		public double FontSize
		{
			get { return GetValue((BindableProperty<double>)FontSizeProperty); }
			set { SetValue((BindableProperty<double>)FontSizeProperty, value); }
		}

		/// <summary>Gets or sets a value indicating whether font auto-scaling is enabled. This is a bindable property.</summary>
		/// <value><see langword="true"/> if font auto-scaling is enabled; otherwise, <see langword="false"/>.</value>
		public bool FontAutoScalingEnabled
		{
			get => GetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty);
			set => SetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty, value);
		}

		/// <summary>Gets or sets a value indicating whether the time picker is open. This is a bindable property.</summary>
		/// <value><see langword="true"/> if the time picker is open; otherwise, <see langword="false"/>.</value>
		public bool IsOpen
		{
			get => GetValue((BindableProperty<bool>)IsOpenProperty);
			set => SetValue((BindableProperty<bool>)IsOpenProperty, value);
		}

		static void OnIsOpenPropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			((TimePicker)bindable).OnIsOpenPropertyChanged(oldValue, newValue);
		}

		TextTransform ITextElement.TextTransform
		{
			get => TextTransform.Default;
			set { }
		}

		public event EventHandler<TimeChangedEventArgs> TimeSelected;
		public event EventHandler<TimePickerOpenedEventArgs> Opened;
		public event EventHandler<TimePickerClosedEventArgs> Closed;

		/// <summary>Applies the specified text transformation to the input string.</summary>
		/// <param name="source">The source text.</param>
		/// <param name="textTransform">The text transformation to apply.</param>
		/// <returns>The transformed text.</returns>
		public virtual string UpdateFormsText(string source, TextTransform textTransform)
			=> TextTransformUtilities.GetTransformedText(source, textTransform);

		void IFontElement.OnFontFamilyChanged(string oldValue, string newValue) =>
			HandleFontChanged();

		void IFontElement.OnFontSizeChanged(double oldValue, double newValue) =>
			HandleFontChanged();

		double IFontElement.FontSizeDefaultValueCreator() =>
			this.GetDefaultFontSize();

		void IFontElement.OnFontAttributesChanged(FontAttributes oldValue, FontAttributes newValue) =>
			HandleFontChanged();

		void IFontElement.OnFontAutoScalingEnabledChanged(bool oldValue, bool newValue) =>
			HandleFontChanged();

		void HandleFontChanged()
		{
			Handler?.UpdateValue(nameof(ITextStyle.Font));
			InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
		}

		readonly Queue<Action> _pendingIsOpenActions = new Queue<Action>();

		void OnIsOpenPropertyChanged(bool oldValue, bool newValue)
		{
			if (Handler?.VirtualView is TimePicker)
			{
				HandleIsOpenChanged();
			}
			else
			{
				_pendingIsOpenActions.Enqueue(HandleIsOpenChanged);
			}
		}

		protected override void OnHandlerChanged()
		{
			base.OnHandlerChanged();

			// Process any pending actions when handler becomes available
			while (_pendingIsOpenActions.Count > 0 && Handler != null)
			{
				var action = _pendingIsOpenActions.Dequeue();
				action.Invoke();
			}
		}

		void HandleIsOpenChanged()
		{
			if (Handler?.VirtualView is not TimePicker timePicker)
				return;

			if (timePicker.IsOpen)
				timePicker.Opened?.Invoke(timePicker, TimePickerOpenedEventArgs.Empty);
			else
				timePicker.Closed?.Invoke(timePicker, TimePickerClosedEventArgs.Empty);
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, TimePicker> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

		void ITextElement.OnTextColorPropertyChanged(Color oldValue, Color newValue)
		{
		}

		void ITextElement.OnCharacterSpacingPropertyChanged(double oldValue, double newValue)
		{
			InvalidateMeasure();
		}

		void ITextElement.OnTextTransformChanged(TextTransform oldValue, TextTransform newValue)
			=> InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);

		Font ITextStyle.Font => this.ToFont();

		TimeSpan? ITimePicker.Time
		{
			get => Time;
			set => SetValue(TimeProperty, value, SetterSpecificity.FromHandler);
		}

		static void TimePropertyChanged(BindableObject bindable, TimeSpan? oldValue, TimeSpan? newValue)
		{
			if (bindable is TimePicker timePicker)
				timePicker.TimeSelected?.Invoke(timePicker, new TimeChangedEventArgs(oldValue, newValue));
		}

		private protected override string GetDebuggerDisplay()
		{
			return $"{base.GetDebuggerDisplay()}, Time = {Time}";
		}

		internal override bool TrySetValue(string text)
		{
			if (TimeSpan.TryParse(text, out TimeSpan tpResult))
			{
				Time = tpResult;
				return true;
			}

			return false;
		}
	}
}
