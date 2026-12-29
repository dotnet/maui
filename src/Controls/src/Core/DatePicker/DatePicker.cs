#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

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
	public partial class DatePicker : View, IFontElement, ITextElement, IElementConfiguration<DatePicker>, IDatePicker
	{
		/// <summary>Bindable property for <see cref="Format"/>.</summary>
		public static readonly BindableProperty FormatProperty = BindableProperty.Create(nameof(Format), typeof(string), typeof(DatePicker), "d");

		/// <summary>Bindable property for <see cref="Date"/>.</summary>
		public static readonly BindableProperty DateProperty = BindableProperty.Create(nameof(Date), typeof(DateTime?), typeof(DatePicker), null, BindingMode.TwoWay,
			coerceValue: CoerceDate,
			propertyChanged: DatePropertyChanged,
			defaultValueCreator: (bindable) => DateTime.Today);

		/// <summary>Bindable property for <see cref="MinimumDate"/>.</summary>
		public static readonly BindableProperty MinimumDateProperty = BindableProperty.Create(nameof(MinimumDate), typeof(DateTime?), typeof(DatePicker), new DateTime(1900, 1, 1),
			validateValue: ValidateMinimumDate, coerceValue: CoerceMinimumDate);

		/// <summary>Bindable property for <see cref="MaximumDate"/>.</summary>
		public static readonly BindableProperty MaximumDateProperty = BindableProperty.Create(nameof(MaximumDate), typeof(DateTime?), typeof(DatePicker), new DateTime(2100, 12, 31),
			validateValue: ValidateMaximumDate, coerceValue: CoerceMaximumDate);

		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		public static readonly BindableProperty TextColorProperty = TextElement.TextColorProperty;

		/// <summary>Bindable property for <see cref="CharacterSpacing"/>.</summary>
		public static readonly BindableProperty CharacterSpacingProperty = TextElement.CharacterSpacingProperty;

		/// <summary>Bindable property for <see cref="FontFamily"/>.</summary>
		public static readonly BindableProperty FontFamilyProperty = FontElement.FontFamilyProperty;

		/// <summary>Bindable property for <see cref="FontSize"/>.</summary>
		public static readonly BindableProperty FontSizeProperty = FontElement.FontSizeProperty;

		/// <summary>Bindable property for <see cref="FontAttributes"/>.</summary>
		public static readonly BindableProperty FontAttributesProperty = FontElement.FontAttributesProperty;

		/// <summary>Bindable property for <see cref="FontAutoScalingEnabled"/>.</summary>
		public static readonly BindableProperty FontAutoScalingEnabledProperty = FontElement.FontAutoScalingEnabledProperty;

		/// <summary>Bindable property for <see cref="IsOpen"/>.</summary>
		public static readonly BindableProperty IsOpenProperty =
			BindableProperty.Create(nameof(IDatePicker.IsOpen), typeof(bool), typeof(DatePicker), default, BindingMode.TwoWay,
				propertyChanged: OnIsOpenPropertyChanged);

		readonly Lazy<PlatformConfigurationRegistry<DatePicker>> _platformConfigurationRegistry;

		/// <summary>Initializes a new instance of the DatePicker class.</summary>
		public DatePicker()
		{
			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<DatePicker>>(() => new PlatformConfigurationRegistry<DatePicker>(this));
		}

		/// <summary>Gets or sets the displayed date. This is a bindable property.</summary>
		public DateTime? Date
		{
			get { return (DateTime?)GetValue(DateProperty); }
			set { SetValue(DateProperty, value); }
		}

		/// <summary>The format of the date to display to the user. This is a dependency property.</summary>
		/// <remarks>Format string is the same is passed to DateTime.ToString (string format).</remarks>
		public string Format
		{
			get { return (string)GetValue(FormatProperty); }
			set { SetValue(FormatProperty, value); }
		}

		TextTransform ITextElement.TextTransform
		{
			get => TextTransform.Default;
			set { }
		}

		/// <summary>The highest date selectable for this DatePicker. This is a bindable property.</summary>
		public DateTime? MaximumDate
		{
			get { return (DateTime?)GetValue(MaximumDateProperty); }
			set { SetValue(MaximumDateProperty, value); }
		}

		/// <summary>The lowest date selectable for this DatePicker. This is a bindable property.</summary>
		public DateTime? MinimumDate
		{
			get { return (DateTime?)GetValue(MinimumDateProperty); }
			set { SetValue(MinimumDateProperty, value); }
		}

		/// <summary>Gets or sets the text color for the date picker. This is a bindable property.</summary>
		public Color TextColor
		{
			get { return (Color)GetValue(TextElement.TextColorProperty); }
			set { SetValue(TextElement.TextColorProperty, value); }
		}

		/// <summary>Gets or sets the character spacing for the date picker text. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the spacing between characters.</value>
		public double CharacterSpacing
		{
			get { return (double)GetValue(TextElement.CharacterSpacingProperty); }
			set { SetValue(TextElement.CharacterSpacingProperty, value); }
		}

		/// <summary>Gets a value that indicates whether the font for the date picker text is bold, italic, or neither. This is a bindable property.</summary>
		public FontAttributes FontAttributes
		{
			get { return (FontAttributes)GetValue(FontAttributesProperty); }
			set { SetValue(FontAttributesProperty, value); }
		}

		/// <summary>Gets or sets the font family for the picker text. This is a bindable property.</summary>
		public string FontFamily
		{
			get { return (string)GetValue(FontFamilyProperty); }
			set { SetValue(FontFamilyProperty, value); }
		}

		/// <summary>Gets or sets the size of the font for the text in the picker. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the font size.</value>
		[System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
		public double FontSize
		{
			get { return (double)GetValue(FontSizeProperty); }
			set { SetValue(FontSizeProperty, value); }
		}

		/// <summary>
		/// Gets or sets whether the font size is automatically scaled based on the operating system's accessibility settings.
		/// This is a bindable property.
		/// </summary>
		public bool FontAutoScalingEnabled
		{
			get => (bool)GetValue(FontAutoScalingEnabledProperty);
			set => SetValue(FontAutoScalingEnabledProperty, value);
		}

		/// <summary>Gets or sets a value indicating whether the date picker is open. This is a bindable property.</summary>
		/// <value><see langword="true"/> if the date picker is open; otherwise, <see langword="false"/>.</value>
		public bool IsOpen
		{
			get => (bool)GetValue(IsOpenProperty);
			set => SetValue(IsOpenProperty, value);
		}

		static void OnIsOpenPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			((DatePicker)bindable).OnIsOpenPropertyChanged((bool)oldValue, (bool)newValue);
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

		ConditionalWeakTable<INotifyPropertyChanged, BindingExpression.WeakPropertyChangedProxy.DateRangeBindingGroup> _dateRangeBindingGroups;
		ConditionalWeakTable<Element, AncestorBindingGroup> _ancestorBindingGroups;
		List<DateRangeBindingUpdate> _pendingDateRangeBindings;
		List<DateRangeBindingUpdate> _dateRangeBindingsToApply;
		bool _applyingDateRange;

		internal static bool IsDateRangeBindingProperty(BindableProperty property) =>
			property == DateProperty || property == MinimumDateProperty || property == MaximumDateProperty || property == IsOpenProperty;

		internal bool IsCollectingDateRangeBinding(BindableProperty property) =>
			_pendingDateRangeBindings != null && IsDateRangeBindingProperty(property);

		internal BindingExpression.WeakPropertyChangedProxy.DateRangeBindingGroup GetDateRangeBindingGroup(INotifyPropertyChanged source) =>
			(_dateRangeBindingGroups ??= new()).GetValue(source, _ => new(this));

		internal void AddAncestorBinding(Element ancestor, EventHandler contextRefresh, EventHandler parentRefresh)
		{
			var group = (_ancestorBindingGroups ??= new()).GetValue(ancestor, static _ => new());
			group.Context.Add(ancestor, this, contextRefresh);
			if (parentRefresh != null)
				(group.Parent ??= new(parentSet: true)).Add(ancestor, this, parentRefresh);
		}

		internal void RemoveAncestorBinding(Element ancestor, EventHandler contextRefresh, EventHandler parentRefresh)
		{
			if (_ancestorBindingGroups?.TryGetValue(ancestor, out var group) == true)
			{
				group.Context.Remove(contextRefresh);
				group.Parent?.Remove(parentRefresh);
			}
		}

		private protected override void ApplyBindings(bool fromBindingContextChanged)
		{
			if (fromBindingContextChanged && (GetIsBound(MinimumDateProperty) || GetIsBound(MaximumDateProperty)))
				ApplyDateRangeBindings(() => base.ApplyBindings(fromBindingContextChanged));
			else
				base.ApplyBindings(fromBindingContextChanged);
		}

		internal override void SetValueFromBinding(BindableProperty property, object value, SetterSpecificity specificity, BindingWriteBack writeBack, bool sourceChanged, BindingBase queuedBinding)
		{
			if (IsCollectingDateRangeBinding(property))
				_pendingDateRangeBindings.Add(new(property, value, specificity, writeBack, sourceChanged, queuedBinding));
			else
				base.SetValueFromBinding(property, value, specificity, writeBack, sourceChanged, queuedBinding);
		}

		private protected override bool HasPendingBindingUpdate(BindableProperty property, SetterSpecificity specificity)
		{
			if (_dateRangeBindingsToApply is { } updates)
			{
				foreach (var update in updates)
				{
					if (update.Property == property && update.Specificity == specificity && IsCurrentDateRangeBinding(update))
						return true;
				}
			}

			return false;
		}

		// A MultiBinding's child-triggered writes use manual value precedence, not its registration specificity.
		bool IsCurrentDateRangeBinding(DateRangeBindingUpdate update) =>
			update.QueuedBinding == null || ReferenceEquals(update.QueuedBinding, GetContext(update.Property)?.Bindings.GetValue(
				update.QueuedBinding is MultiBinding multiBinding ? multiBinding.BindingSpecificity : update.Specificity));

		internal void CancelPendingDateRangeBinding(BindableProperty property, BindingBase binding)
		{
			if (!IsCollectingDateRangeBinding(property))
				return;

			RemovePendingDateRangeBinding(_pendingDateRangeBindings, property, binding);
			RemovePendingDateRangeBinding(_dateRangeBindingsToApply, property, binding);
		}

		static void RemovePendingDateRangeBinding(List<DateRangeBindingUpdate> updates, BindableProperty property, BindingBase binding)
		{
			if (updates == null)
				return;

			for (var i = updates.Count - 1; i >= 0; i--)
			{
				if (updates[i].Property == property && ReferenceEquals(updates[i].QueuedBinding, binding))
					updates.RemoveAt(i);
			}
		}

		internal void ApplyDateRangeBindings(Action apply)
		{
			if (_pendingDateRangeBindings != null)
			{
				apply();
				return;
			}

			var updates = new List<DateRangeBindingUpdate>(3);
			_pendingDateRangeBindings = updates;
			try
			{
				apply();
			}
			finally
			{
				_pendingDateRangeBindings = null;
			}

			if (updates.Count == 0)
				return;

			if (_dateRangeBindingsToApply is { } pending)
			{
				// A property notification can select another item. Replace superseded values, but let
				// the active setter finish before applying its replacement and checking the new date.
				foreach (var update in updates)
					pending.RemoveAll(older => older.Property == update.Property);
				pending.AddRange(updates);
				return;
			}

			_dateRangeBindingsToApply = updates;
			try
			{
				while (true)
				{
					for (var i = updates.Count - 1; i >= 0; i--)
					{
						if (!IsCurrentDateRangeBinding(updates[i]))
							updates.RemoveAt(i);
					}

					var index = GetNextDateRangeBindingIndex(updates);
					if (index >= 0 && updates[index].Property != IsOpenProperty)
					{
						_applyingDateRange = _applyingDateRange || updates.FindIndex(static update => update.Property != IsOpenProperty) !=
							updates.FindLastIndex(static update => update.Property != IsOpenProperty);
					}
					else if (_applyingDateRange)
					{
						// Bounds can return to their starting values while the selected date changes.
						var date = Date;
						var coerced = (DateTime?)CoerceDate(this, date);
						if (coerced != date)
						{
							Date = coerced;
							_applyingDateRange = false;
							continue;
						}

						_applyingDateRange = false;
					}

					if (index < 0)
						break;

					var next = updates[index];
					updates.RemoveAt(index);
					base.SetValueFromBinding(next.Property, next.Value, next.Specificity, next.WriteBack, next.SourceChanged, next.QueuedBinding);
				}
			}
			finally
			{
				_applyingDateRange = false;
				_dateRangeBindingsToApply = null;
			}
		}

		int GetNextDateRangeBindingIndex(List<DateRangeBindingUpdate> updates)
		{
			if (updates.Count <= 1)
				return updates.Count - 1;

			var minimum = updates.FindIndex(static update => update.Property == MinimumDateProperty);
			var maximum = updates.FindIndex(static update => update.Property == MaximumDateProperty);

			// For disjoint ranges, expand the side that would otherwise reject the opposite bound.
			if (minimum >= 0 && maximum >= 0 && ((DateTime?)updates[minimum].Value)?.Date > MaximumDate)
				return maximum;

			if (minimum >= 0)
				return minimum;

			if (maximum >= 0)
				return maximum;

			var date = updates.FindIndex(static update => update.Property == DateProperty);
			return date >= 0 ? date : 0;
		}

		readonly record struct DateRangeBindingUpdate(BindableProperty Property, object Value, SetterSpecificity Specificity, BindingWriteBack WriteBack, bool SourceChanged, BindingBase QueuedBinding);

		sealed class AncestorBindingGroup
		{
			internal readonly AncestorBindingEvent Context = new(parentSet: false);
			internal AncestorBindingEvent Parent;
		}

		sealed class AncestorBindingEvent(bool parentSet)
		{
			readonly AncestorSubscription _subscription = new(parentSet);
			EventHandler _onChanged;
			EventHandler _refresh;

			internal void Add(Element ancestor, DatePicker picker, EventHandler refresh)
			{
				if (_refresh == null)
				{
					_onChanged ??= (sender, args) =>
					{
						var listeners = _refresh;
						if (listeners != null)
							picker.ApplyDateRangeBindings(() => listeners(sender, args));
					};
					_subscription.Proxy.Subscribe(ancestor, _onChanged);
				}

				_refresh += refresh;
			}

			internal void Remove(EventHandler refresh)
			{
				_refresh -= refresh;
				if (_refresh == null)
					_subscription.Proxy.Unsubscribe();
			}

			sealed class AncestorSubscription(bool parentSet)
			{
				internal readonly WeakAncestorChangedProxy Proxy = new(parentSet);

				~AncestorSubscription() => Proxy.Unsubscribe();
			}

			sealed class WeakAncestorChangedProxy : WeakEventProxy<Element, EventHandler>
			{
				readonly bool _parentSet;
				readonly EventHandler _handler;

				internal WeakAncestorChangedProxy(bool parentSet)
				{
					_parentSet = parentSet;
					_handler = OnChanged;
				}

				public override void Subscribe(Element source, EventHandler handler)
				{
					base.Subscribe(source, handler);
					if (_parentSet)
						source.ParentSet += _handler;
					else
						source.BindingContextChanged += _handler;
				}

				public override void Unsubscribe()
				{
					if (TryGetSource(out var source))
					{
						if (_parentSet)
							source.ParentSet -= _handler;
						else
							source.BindingContextChanged -= _handler;
					}
					base.Unsubscribe();
				}

				void OnChanged(object sender, EventArgs args)
				{
					if (TryGetHandler(out var handler))
						handler(sender, args);
					else
						Unsubscribe();
				}
			}
		}

		static object CoerceDate(BindableObject bindable, object value)
		{
			var picker = (DatePicker)bindable;
			DateTime? dateValue = ((DateTime?)value)?.Date;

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

		static object CoerceMaximumDate(BindableObject bindable, object value)
		{
			DateTime? dateValue = ((DateTime?)value)?.Date;
			var picker = (DatePicker)bindable;

			if (!picker._applyingDateRange && picker.Date > dateValue)
			{
				picker.Date = dateValue;
			}

			return dateValue;
		}

		static object CoerceMinimumDate(BindableObject bindable, object value)
		{
			DateTime? dateValue = ((DateTime?)value)?.Date;
			var picker = (DatePicker)bindable;

			if (!picker._applyingDateRange && picker.Date < dateValue)
			{
				picker.Date = dateValue;
			}

			return dateValue;
		}

		static void DatePropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var datePicker = (DatePicker)bindable;
			EventHandler<DateChangedEventArgs> selected = datePicker.DateSelected;

			if (selected is not null)
			{
				selected(datePicker, new DateChangedEventArgs((DateTime?)oldValue, (DateTime?)newValue));
			}
		}

		static bool ValidateMaximumDate(BindableObject bindable, object value)
		{
			var newDate = (DateTime?)value;
			var minimumDate = ((DatePicker)bindable).MinimumDate?.Date;

			if (newDate is null || minimumDate is null)
			{
				return true;
			}

			return newDate.Value.Date >= minimumDate;
		}

		static bool ValidateMinimumDate(BindableObject bindable, object value)
		{
			var newDate = (DateTime?)value;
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
			return _platformConfigurationRegistry.Value.On<T>();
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
	}
}
