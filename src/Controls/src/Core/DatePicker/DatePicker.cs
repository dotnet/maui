#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A view control that allows date selection.
	/// </summary>
	/// <remarks>
	/// The DatePicker displays a date selection interface. Users can select a date within the range 
	/// specified by <see cref="MinimumDate"/> and <see cref="MaximumDate"/>. The selected date is stored in the <see cref="Date"/> property.
	/// When the bounds and date are updated together by a binding, the date is checked against the new range.
	/// </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
#if ANDROID
	[DatePickerHandler]
#else
	[ElementHandler<DatePickerHandler>]
#endif
	public partial class DatePicker : View, IFontElement, ITextElement, IElementConfiguration<DatePicker>, IDatePicker
	{
#if ANDROID
		internal sealed class DatePickerHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType()
			{
				if (RuntimeFeature.IsMaterial3Enabled)
					return typeof(DatePickerHandler2);

				return typeof(DatePickerHandler);
			}
		}
#endif

		/// <summary>Bindable property for <see cref="Format"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty FormatProperty = BindableProperty<string>.CreateCompatible(nameof(Format), typeof(DatePicker), "d");

		/// <summary>Bindable property for <see cref="Date"/>.</summary>
		[BindableProperty<DateTime?>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty DateProperty = BindableProperty<DateTime?>.CreateCompatible(nameof(Date), typeof(DatePicker), default, BindingMode.TwoWay,
			coerceValue: CoerceDate,
			propertyChanged: DatePropertyChanged,
			defaultValueCreator: (bindable) => DateTime.Today);

		/// <summary>Bindable property for <see cref="MinimumDate"/>.</summary>
		[BindableProperty<DateTime?>]
		public static readonly BindableProperty MinimumDateProperty = BindableProperty<DateTime?>.CreateCompatible(nameof(MinimumDate), typeof(DatePicker), new DateTime(1900, 1, 1),
			validateValue: ValidateMinimumDate, coerceValue: CoerceMinimumDate);

		/// <summary>Bindable property for <see cref="MaximumDate"/>.</summary>
		[BindableProperty<DateTime?>]
		public static readonly BindableProperty MaximumDateProperty = BindableProperty<DateTime?>.CreateCompatible(nameof(MaximumDate), typeof(DatePicker), new DateTime(2100, 12, 31),
			validateValue: ValidateMaximumDate, coerceValue: CoerceMaximumDate);

		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TextColorProperty = TextElement.TextColorProperty;

		/// <summary>Bindable property for <see cref="CharacterSpacing"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CharacterSpacingProperty = TextElement.CharacterSpacingProperty;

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
			BindableProperty<bool>.CreateCompatible(nameof(IDatePicker.IsOpen), typeof(DatePicker), default, BindingMode.TwoWay,
				propertyChanged: OnIsOpenPropertyChanged);

		PlatformConfigurationRegistry<DatePicker> _platformConfigurationRegistry;

		/// <summary>Initializes a new instance of the DatePicker class.</summary>
		public DatePicker()
		{
		}

		/// <summary>Gets or sets the displayed date. This is a bindable property.</summary>
		public DateTime? Date
		{
			get { return GetValue((BindableProperty<DateTime?>)DateProperty); }
			set { SetValue((BindableProperty<DateTime?>)DateProperty, value); }
		}

		/// <summary>The format of the date to display to the user. This is a dependency property.</summary>
		/// <remarks>Format string is the same is passed to DateTime.ToString (string format).</remarks>
		public string Format
		{
			get { return GetValue((BindableProperty<string>)FormatProperty); }
			set { SetValue((BindableProperty<string>)FormatProperty, value); }
		}

		TextTransform ITextElement.TextTransform
		{
			get => TextTransform.Default;
			set { }
		}

		/// <summary>The highest date selectable for this DatePicker. This is a bindable property.</summary>
		public DateTime? MaximumDate
		{
			get { return GetValue((BindableProperty<DateTime?>)MaximumDateProperty); }
			set { SetValue((BindableProperty<DateTime?>)MaximumDateProperty, value); }
		}

		/// <summary>The lowest date selectable for this DatePicker. This is a bindable property.</summary>
		public DateTime? MinimumDate
		{
			get { return GetValue((BindableProperty<DateTime?>)MinimumDateProperty); }
			set { SetValue((BindableProperty<DateTime?>)MinimumDateProperty, value); }
		}

		/// <summary>Gets or sets the text color for the date picker. This is a bindable property.</summary>
		public Color TextColor
		{
			get { return GetValue((BindableProperty<Color>)TextElement.TextColorProperty); }
			set { SetValue((BindableProperty<Color>)TextElement.TextColorProperty, value); }
		}

		/// <summary>Gets or sets the character spacing for the date picker text. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the spacing between characters.</value>
		public double CharacterSpacing
		{
			get { return GetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty); }
			set { SetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty, value); }
		}

		/// <summary>Gets a value that indicates whether the font for the date picker text is bold, italic, or neither. This is a bindable property.</summary>
		public FontAttributes FontAttributes
		{
			get { return GetValue((BindableProperty<FontAttributes>)FontAttributesProperty); }
			set { SetValue((BindableProperty<FontAttributes>)FontAttributesProperty, value); }
		}

		/// <summary>Gets or sets the font family for the picker text. This is a bindable property.</summary>
		public string FontFamily
		{
			get { return GetValue((BindableProperty<string>)FontFamilyProperty); }
			set { SetValue((BindableProperty<string>)FontFamilyProperty, value); }
		}

		/// <summary>Gets or sets the size of the font for the text in the picker. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the font size.</value>
		[System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
		public double FontSize
		{
			get { return GetValue((BindableProperty<double>)FontSizeProperty); }
			set { SetValue((BindableProperty<double>)FontSizeProperty, value); }
		}

		/// <summary>
		/// Gets or sets whether the font size is automatically scaled based on the operating system's accessibility settings.
		/// This is a bindable property.
		/// </summary>
		public bool FontAutoScalingEnabled
		{
			get => GetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty);
			set => SetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty, value);
		}

		/// <summary>Gets or sets a value indicating whether the date picker is open. This is a bindable property.</summary>
		/// <value><see langword="true"/> if the date picker is open; otherwise, <see langword="false"/>.</value>
		public bool IsOpen
		{
			get => GetValue((BindableProperty<bool>)IsOpenProperty);
			set => SetValue((BindableProperty<bool>)IsOpenProperty, value);
		}

		static void OnIsOpenPropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			((DatePicker)bindable).OnIsOpenPropertyChanged(oldValue, newValue);
		}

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

		void ITextElement.OnTextTransformChanged(TextTransform oldValue, TextTransform newValue)
		{
		}

		readonly Queue<Action> _pendingIsOpenActions = new Queue<Action>();

		void OnIsOpenPropertyChanged(bool oldValue, bool newValue)
		{
			if (Handler?.VirtualView is DatePicker)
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
			if (Handler?.VirtualView is not DatePicker datePicker)
				return;

			if (datePicker.IsOpen)
				datePicker.Opened?.Invoke(datePicker, DatePickerOpenedEventArgs.Empty);
			else
				datePicker.Closed?.Invoke(datePicker, DatePickerClosedEventArgs.Empty);
		}

		/// <param name="source">The source parameter.</param>
		/// <param name="textTransform">The textTransform parameter.</param>
		public virtual string UpdateFormsText(string source, TextTransform textTransform)
			=> TextTransformUtilities.GetTransformedText(source, textTransform);

		public event EventHandler<DateChangedEventArgs> DateSelected;
		public event EventHandler<DatePickerOpenedEventArgs> Opened;
		public event EventHandler<DatePickerClosedEventArgs> Closed;

		static DateTime? CoerceDate(BindableObject bindable, DateTime? value)
		{
			var picker = (DatePicker)bindable;
			DateTime? dateValue = value?.Date;

			if (dateValue > picker.MaximumDate)
			{
				dateValue = picker.MaximumDate;
			}

			if (dateValue < picker.MinimumDate)
			{
				dateValue = picker.MinimumDate;
			}

			return dateValue;
		}

		static DateTime? CoerceMaximumDate(BindableObject bindable, DateTime? value)
		{
			DateTime? dateValue = value?.Date;
			var picker = (DatePicker)bindable;

			if (!picker._applyingDateRange && picker.Date > dateValue)
			{
				picker.Date = dateValue;
			}

			return dateValue;
		}

		static DateTime? CoerceMinimumDate(BindableObject bindable, DateTime? value)
		{
			DateTime? dateValue = value?.Date;
			var picker = (DatePicker)bindable;

			if (!picker._applyingDateRange && picker.Date < dateValue)
			{
				picker.Date = dateValue;
			}

			return dateValue;
		}

		static void DatePropertyChanged(BindableObject bindable, DateTime? oldValue, DateTime? newValue)
		{
			var datePicker = (DatePicker)bindable;
			EventHandler<DateChangedEventArgs> selected = datePicker.DateSelected;

			if (selected is not null)
			{
				selected(datePicker, new DateChangedEventArgs(oldValue, newValue));
			}
		}

		static bool ValidateMaximumDate(BindableObject bindable, DateTime? value)
		{
			var newDate = value;
			var minimumDate = ((DatePicker)bindable).MinimumDate?.Date;

			if (newDate is null || minimumDate is null)
			{
				return true;
			}

			return newDate.Value.Date >= minimumDate;
		}

		static bool ValidateMinimumDate(BindableObject bindable, DateTime? value)
		{
			var newDate = value;
			var maximumDate = ((DatePicker)bindable).MaximumDate?.Date;

			if (newDate is null || maximumDate is null)
			{
				return true;
			}

			return newDate.Value.Date <= maximumDate;
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, DatePicker> On<T>() where T : IConfigPlatform
		{
			return (_platformConfigurationRegistry ??= new PlatformConfigurationRegistry<DatePicker>(this)).On<T>();
		}

		void ITextElement.OnTextColorPropertyChanged(Color oldValue, Color newValue)
		{
		}

		void ITextElement.OnCharacterSpacingPropertyChanged(double oldValue, double newValue)
		{
			InvalidateMeasure();
		}

		Font ITextStyle.Font => this.ToFont();

		DateTime? IDatePicker.Date
		{
			get => Date;
			set
			{
				// Native pickers can change their selection while the new limits are being applied.
				if (!_applyingDateRange)
					SetValue(DateProperty, value, SetterSpecificity.FromHandler);
			}
		}

		string IDatePicker.Format
		{
			get => Format;
			set => SetValue(FormatProperty, value, SetterSpecificity.FromHandler);
		}

		private protected override string GetDebuggerDisplay()
		{
			return $"{base.GetDebuggerDisplay()}, Date = {Date}";
		}

		internal override bool TrySetValue(string text)
		{
			if (DateTime.TryParse(text, out DateTime dpResult))
			{
				Date = dpResult;
				return true;
			}

			return false;
		}
	}
}
