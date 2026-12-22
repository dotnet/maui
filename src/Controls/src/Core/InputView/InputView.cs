#nullable disable
using System;
using System.Diagnostics;
using Microsoft.Maui.Controls.Internals;

using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A base class for views that obtain text input from the user.
	/// </summary>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	public partial class InputView : View, IPlaceholderElement, ITextElement, ITextInput, IFontElement
	{
		/// <summary>Bindable property for <see cref="Text"/>.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty TextProperty = BindableProperty<string>.CreateCompatible(nameof(Text), typeof(InputView), defaultBindingMode: BindingMode.TwoWay,
			propertyChanged: (bindable, oldValue, newValue) => ((InputView)bindable).OnTextChanged(oldValue, newValue));

		/// <summary>Bindable property for <see cref="Keyboard"/>.</summary>
		[BindableProperty<Keyboard>]
		public static readonly BindableProperty KeyboardProperty = BindableProperty<Keyboard>.CreateCompatible(nameof(Keyboard), typeof(InputView), Keyboard.Default,
			coerceValue: (o, v) => v ?? Keyboard.Default);

		/// <summary>Bindable property for <see cref="IsSpellCheckEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsSpellCheckEnabledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsSpellCheckEnabled), typeof(InputView), true);

		/// <summary>Bindable property for <see cref="IsTextPredictionEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsTextPredictionEnabledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsTextPredictionEnabled), typeof(InputView), true);

		/// <summary>Bindable property for <see cref="MaxLength"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty MaxLengthProperty = BindableProperty<int>.CreateCompatible(nameof(MaxLength), typeof(InputView), int.MaxValue);

		/// <summary>Bindable property for <see cref="IsReadOnly"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsReadOnlyProperty = BindableProperty<bool>.CreateCompatible(nameof(IsReadOnly), typeof(InputView), false);

		/// <summary>Bindable property for <see cref="Placeholder"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty PlaceholderProperty = PlaceholderElement.PlaceholderProperty;

		/// <summary>Bindable property for <see cref="PlaceholderColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty PlaceholderColorProperty = PlaceholderElement.PlaceholderColorProperty;

		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TextColorProperty = TextElement.TextColorProperty;

		/// <summary>Bindable property for <see cref="CharacterSpacing"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CharacterSpacingProperty = TextElement.CharacterSpacingProperty;

		/// <summary>Bindable property for <see cref="TextTransform"/>.</summary>
		[BindableProperty<TextTransform>]
		public static readonly BindableProperty TextTransformProperty = TextElement.TextTransformProperty;

		/// <summary>Bindable property for <see cref="CursorPosition"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty CursorPositionProperty = BindableProperty<int>.CreateCompatible(nameof(CursorPosition), typeof(InputView), 0, validateValue: (b, v) => v >= 0);

		/// <summary>Bindable property for <see cref="SelectionLength"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty SelectionLengthProperty = BindableProperty<int>.CreateCompatible(nameof(SelectionLength), typeof(InputView), 0, validateValue: (b, v) => v >= 0);

		[BindableProperty<string>]
		public static readonly BindableProperty FontFamilyProperty = FontElement.FontFamilyProperty;

		[BindableProperty<double>]
		public static readonly BindableProperty FontSizeProperty = FontElement.FontSizeProperty;

		[BindableProperty<FontAttributes>]
		public static readonly BindableProperty FontAttributesProperty = FontElement.FontAttributesProperty;

		[BindableProperty<bool>]
		public static readonly BindableProperty FontAutoScalingEnabledProperty = FontElement.FontAutoScalingEnabledProperty;

		/// <summary>Gets or sets the maximum number of characters the user can enter. This is a bindable property.</summary>
		/// <value>The maximum number of characters. The default is <see cref="int.MaxValue"/>.</value>
		public int MaxLength
		{
			get => GetValue((BindableProperty<int>)MaxLengthProperty);
			set => SetValue((BindableProperty<int>)MaxLengthProperty, value);
		}

		internal InputView()
		{
		}

		private protected override void OnHandlerChangingCore(HandlerChangingEventArgs args)
		{
			base.OnHandlerChangingCore(args);

			if (Application.Current is null)
			{
				return;
			}

			if (args.NewHandler is null || args.OldHandler is not null)
				Application.Current.RequestedThemeChanged -= OnRequestedThemeChanged;

			if (args.NewHandler is not null && args.OldHandler is null)
			{
				Application.Current.RequestedThemeChanged += OnRequestedThemeChanged;
			}
		}

		void OnRequestedThemeChanged(object sender, AppThemeChangedEventArgs e)
		{
			OnPropertyChanged(nameof(PlaceholderColor));
			OnPropertyChanged(nameof(TextColor));
		}

		/// <summary>Gets or sets the text content of this input view. This is a bindable property.</summary>
		/// <value>The text displayed in the input view.</value>
		public string Text
		{
			get => GetValue((BindableProperty<string>)TextProperty);
			set => SetValue((BindableProperty<string>)TextProperty, value);
		}

		/// <summary>Gets or sets the keyboard type for the input view. This is a bindable property.</summary>
		/// <value>The <see cref="Keyboard"/> to use. The default is <see cref="Keyboard.Default"/>.</value>
		[System.ComponentModel.TypeConverter(typeof(Converters.KeyboardTypeConverter))]
		public Keyboard Keyboard
		{
			get => GetValue((BindableProperty<Keyboard>)KeyboardProperty);
			set => SetValue((BindableProperty<Keyboard>)KeyboardProperty, value);
		}

		/// <summary>Gets or sets a value that controls whether spell checking is enabled.</summary>
		/// <value><see langword = "true" /> if spell checking is enabled. Otherwise <see langword="false" />.</value>
		/// <remarks>On Windows, spellchecking also turns on auto correction</remarks>
		public bool IsSpellCheckEnabled
		{
			get => GetValue((BindableProperty<bool>)IsSpellCheckEnabledProperty);
			set => SetValue((BindableProperty<bool>)IsSpellCheckEnabledProperty, value);
		}

		/// <summary>Gets or sets a value that controls whether text prediction and automatic text correction are enabled.</summary>
		/// <value><see langword="true" /> if text prediction (auto correction) is enabled. Otherwise <see langword="false" />.</value>
		/// <remarks>On Windows, text prediction only affects touch keyboards and only affects keyboard word suggestions.</remarks>
		public bool IsTextPredictionEnabled
		{
			get => GetValue((BindableProperty<bool>)IsTextPredictionEnabledProperty);
			set => SetValue((BindableProperty<bool>)IsTextPredictionEnabledProperty, value);
		}

		/// <summary>Gets or sets a value indicating whether the user can edit text in this input view. This is a bindable property.</summary>
		/// <value><see langword="true"/> if the text is read-only; otherwise, <see langword="false"/>.</value>
		public bool IsReadOnly
		{
			get => GetValue((BindableProperty<bool>)IsReadOnlyProperty);
			set => SetValue((BindableProperty<bool>)IsReadOnlyProperty, value);
		}

		/// <summary>Gets or sets the placeholder text shown when the input view is empty. This is a bindable property.</summary>
		/// <value>The placeholder text.</value>
		public string Placeholder
		{
			get => GetValue((BindableProperty<string>)PlaceholderProperty);
			set => SetValue((BindableProperty<string>)PlaceholderProperty, value);
		}

		/// <summary>Gets or sets the color of the placeholder text. This is a bindable property.</summary>
		/// <value>The <see cref="Color"/> of the placeholder text.</value>
		public Color PlaceholderColor
		{
			get => GetValue((BindableProperty<Color>)PlaceholderColorProperty);
			set => SetValue((BindableProperty<Color>)PlaceholderColorProperty, value);
		}

		/// <summary>Gets or sets the color of the input text. This is a bindable property.</summary>
		/// <value>The <see cref="Color"/> of the text.</value>
		public Color TextColor
		{
			get => GetValue((BindableProperty<Color>)TextColorProperty);
			set => SetValue((BindableProperty<Color>)TextColorProperty, value);
		}

		/// <summary>Gets or sets the spacing between characters in the input text. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the character spacing.</value>
		public double CharacterSpacing
		{
			get => GetValue((BindableProperty<double>)CharacterSpacingProperty);
			set => SetValue((BindableProperty<double>)CharacterSpacingProperty, value);
		}

		/// <summary>Gets or sets the text transformation applied to the input text. This is a bindable property.</summary>
		/// <value>A <see cref="TextTransform"/> value.</value>
		public TextTransform TextTransform
		{
			get => GetValue((BindableProperty<TextTransform>)TextTransformProperty);
			set => SetValue((BindableProperty<TextTransform>)TextTransformProperty, value);
		}

		public event EventHandler<TextChangedEventArgs> TextChanged;

		protected virtual void OnTextChanged(string oldValue, string newValue)
		{
			TextChanged?.Invoke(this, new TextChangedEventArgs(oldValue, newValue));
		}

		void ITextElement.OnTextColorPropertyChanged(Color oldValue, Color newValue)
		{
		}

		void ITextElement.OnCharacterSpacingPropertyChanged(double oldValue, double newValue)
		{
			InvalidateMeasure();
		}

		/// <summary>Called when the <see cref="TextTransform"/> property changes.</summary>
		/// <param name="oldValue">The old value.</param>
		/// <param name="newValue">The new value.</param>
		public void OnTextTransformChanged(TextTransform oldValue, TextTransform newValue)
		{
			InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
		}

		/// <summary>Applies the specified text transformation to the input string.</summary>
		/// <param name="original">The original text.</param>
		/// <param name="transform">The text transformation to apply.</param>
		/// <returns>The transformed text.</returns>
		public string UpdateFormsText(string original, TextTransform transform)
		{
			return TextTransformUtilities.GetTransformedText(original, transform);
		}

		/// <summary>
		/// Gets or sets the position of the cursor. The value must be more than or equal to 0 and less or equal to the length of <see cref="InputView.Text"/>.
		/// This is a bindable property.
		/// </summary>
		public int CursorPosition
		{
			get { return GetValue((BindableProperty<int>)CursorPositionProperty); }
			set { SetValue((BindableProperty<int>)CursorPositionProperty, value); }
		}

		/// <summary>
		/// Gets or sets the length of the selection. The selection will start at <see cref="CursorPosition"/>.
		/// This is a bindable property.
		/// </summary>
		public int SelectionLength
		{
			get { return GetValue((BindableProperty<int>)SelectionLengthProperty); }
			set { SetValue((BindableProperty<int>)SelectionLengthProperty, value); }
		}

		/// <summary>
		/// Gets or sets a value that indicates whether the font for the text of this entry is bold, italic, or neither.
		/// This is a bindable property.
		/// </summary>
		public FontAttributes FontAttributes
		{
			get { return GetValue((BindableProperty<FontAttributes>)FontAttributesProperty); }
			set { SetValue((BindableProperty<FontAttributes>)FontAttributesProperty, value); }
		}

		/// <summary>
		/// Gets or sets the font family for the text of this entry. This is a bindable property.
		/// </summary>
		public string FontFamily
		{
			get { return GetValue((BindableProperty<string>)FontFamilyProperty); }
			set { SetValue((BindableProperty<string>)FontFamilyProperty, value); }
		}

		/// <summary>
		/// Gets or sets the size of the font for the text of this entry. This is a bindable property.
		/// </summary>
		[System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
		public double FontSize
		{
			get { return GetValue((BindableProperty<double>)FontSizeProperty); }
			set { SetValue((BindableProperty<double>)FontSizeProperty, value); }
		}

		/// <summary>
		/// Determines whether or not the font of this entry should scale automatically according to the operating system settings. Default value is <see langword="true"/>.
		/// This is a bindable property.
		/// </summary>
		/// <remarks>Typically this should always be enabled for accessibility reasons.</remarks>
		public bool FontAutoScalingEnabled
		{
			get => GetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty);
			set => SetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty, value);
		}

		double IFontElement.FontSizeDefaultValueCreator() =>
				this.GetDefaultFontSize();

		void IFontElement.OnFontFamilyChanged(string oldValue, string newValue) =>
			HandleFontChanged();

		void IFontElement.OnFontSizeChanged(double oldValue, double newValue) =>
			HandleFontChanged();

		void IFontElement.OnFontAutoScalingEnabledChanged(bool oldValue, bool newValue) =>
			HandleFontChanged();

		void IFontElement.OnFontAttributesChanged(FontAttributes oldValue, FontAttributes newValue) =>
			HandleFontChanged();

		void HandleFontChanged()
		{
			Handler?.UpdateValue(nameof(ITextStyle.Font));
			InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
		}

		Font ITextStyle.Font => this.ToFont();

		int ITextInput.SelectionLength
		{
			get => SelectionLength;
			set => SetValue(SelectionLengthProperty, value, SetterSpecificity.FromHandler);
		}

		int ITextInput.CursorPosition
		{
			get => CursorPosition;
			set => SetValue(CursorPositionProperty, value, SetterSpecificity.FromHandler);
		}

		string ITextInput.Text
		{
			get => Text;
			set => SetValue(TextProperty, value, SetterSpecificity.FromHandler);
		}

		private protected override void OnBindablePropertySetCompleted(BindableProperty property, bool changed)
		{
			base.OnBindablePropertySetCompleted(property, changed);

			// When the same CursorPosition or SelectionLength value is re-set, the bindable property
			// system detects no change (changed=false) and does not fire PropertyChanged, so the
			// handler mapper is never invoked. We force a handler update here so the native control
			// always receives the selection state. This is required on WinUI where the native TextBox
			// resets the caret position on each focus event.
			if (!changed)
			{
				switch (property.PropertyName)
				{
					case nameof(CursorPosition):
						Handler?.UpdateValue(nameof(CursorPosition));
						break;
					case nameof(SelectionLength):
						Handler?.UpdateValue(nameof(SelectionLength));
						break;
				}
			}
		}

		private protected override string GetDebuggerDisplay()
		{
			var debugText = DebuggerDisplayHelpers.GetDebugText(nameof(Text), Text);
			return $"{base.GetDebuggerDisplay()}, Text = {debugText}";
		}
	}
}