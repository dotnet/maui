#nullable disable
using System;
using System.Diagnostics;
using Microsoft.Maui.Controls.Internals;

using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
#if IOS || MACCATALYST || WINDOWS
using Microsoft.Maui.Platform;
#endif
#if IOS || MACCATALYST
using UIKit;
#endif

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A base class for views that obtain text input from the user.
	/// </summary>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	public partial class InputView : View, IPlaceholderElement, ITextElement, ITextInput, IFontElement, ITextInputWithNativeEcho
	{
		/// <summary>Bindable property for <see cref="Text"/>.</summary>
		public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), typeof(InputView), defaultBindingMode: BindingMode.TwoWay,
			propertyChanged: (bindable, oldValue, newValue) => ((InputView)bindable).OnTextChanged((string)oldValue, (string)newValue));

		/// <summary>Bindable property for <see cref="Keyboard"/>.</summary>
		public static readonly BindableProperty KeyboardProperty = BindableProperty.Create(nameof(Keyboard), typeof(Keyboard), typeof(InputView), Keyboard.Default,
			coerceValue: (o, v) => (Keyboard)v ?? Keyboard.Default);

		/// <summary>Bindable property for <see cref="IsSpellCheckEnabled"/>.</summary>
		public static readonly BindableProperty IsSpellCheckEnabledProperty = BindableProperty.Create(nameof(IsSpellCheckEnabled), typeof(bool), typeof(InputView), BooleanBoxes.TrueBox);

		/// <summary>Bindable property for <see cref="IsTextPredictionEnabled"/>.</summary>
		public static readonly BindableProperty IsTextPredictionEnabledProperty = BindableProperty.Create(nameof(IsTextPredictionEnabled), typeof(bool), typeof(InputView), BooleanBoxes.TrueBox);

		/// <summary>Bindable property for <see cref="MaxLength"/>.</summary>
		public static readonly BindableProperty MaxLengthProperty = BindableProperty.Create(nameof(MaxLength), typeof(int), typeof(InputView), int.MaxValue);

		/// <summary>Bindable property for <see cref="IsReadOnly"/>.</summary>
		public static readonly BindableProperty IsReadOnlyProperty = BindableProperty.Create(nameof(IsReadOnly), typeof(bool), typeof(InputView), BooleanBoxes.FalseBox);

		/// <summary>Bindable property for <see cref="Placeholder"/>.</summary>
		public static readonly BindableProperty PlaceholderProperty = PlaceholderElement.PlaceholderProperty;

		/// <summary>Bindable property for <see cref="PlaceholderColor"/>.</summary>
		public static readonly BindableProperty PlaceholderColorProperty = PlaceholderElement.PlaceholderColorProperty;

		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		public static readonly BindableProperty TextColorProperty = TextElement.TextColorProperty;

		/// <summary>Bindable property for <see cref="CharacterSpacing"/>.</summary>
		public static readonly BindableProperty CharacterSpacingProperty = TextElement.CharacterSpacingProperty;

		/// <summary>Bindable property for <see cref="TextTransform"/>.</summary>
		public static readonly BindableProperty TextTransformProperty = TextElement.TextTransformProperty;

		/// <summary>Bindable property for <see cref="CursorPosition"/>.</summary>
		public static readonly BindableProperty CursorPositionProperty = BindableProperty.Create(nameof(CursorPosition), typeof(int), typeof(InputView), 0, validateValue: (b, v) => (int)v >= 0);

		/// <summary>Bindable property for <see cref="SelectionLength"/>.</summary>
		public static readonly BindableProperty SelectionLengthProperty = BindableProperty.Create(nameof(SelectionLength), typeof(int), typeof(InputView), 0, validateValue: (b, v) => (int)v >= 0);

		public static readonly BindableProperty FontFamilyProperty = FontElement.FontFamilyProperty;

		public static readonly BindableProperty FontSizeProperty = FontElement.FontSizeProperty;

		public static readonly BindableProperty FontAttributesProperty = FontElement.FontAttributesProperty;

		public static readonly BindableProperty FontAutoScalingEnabledProperty = FontElement.FontAutoScalingEnabledProperty;

		/// <summary>Gets or sets the maximum number of characters the user can enter. This is a bindable property.</summary>
		/// <value>The maximum number of characters. The default is <see cref="int.MaxValue"/>.</value>
		public int MaxLength
		{
			get => (int)GetValue(MaxLengthProperty);
			set => SetValue(MaxLengthProperty, value);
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
			get => (string)GetValue(TextProperty);
			set => SetValue(TextProperty, value);
		}

		/// <summary>Gets or sets the keyboard type for the input view. This is a bindable property.</summary>
		/// <value>The <see cref="Keyboard"/> to use. The default is <see cref="Keyboard.Default"/>.</value>
		[System.ComponentModel.TypeConverter(typeof(Converters.KeyboardTypeConverter))]
		public Keyboard Keyboard
		{
			get => (Keyboard)GetValue(KeyboardProperty);
			set => SetValue(KeyboardProperty, value);
		}

		/// <summary>Gets or sets a value that controls whether spell checking is enabled.</summary>
		/// <value><see langword = "true" /> if spell checking is enabled. Otherwise <see langword="false" />.</value>
		/// <remarks>On Windows, spellchecking also turns on auto correction</remarks>
		public bool IsSpellCheckEnabled
		{
			get => (bool)GetValue(IsSpellCheckEnabledProperty);
			set => SetValue(IsSpellCheckEnabledProperty, BooleanBoxes.Box(value));
		}

		/// <summary>Gets or sets a value that controls whether text prediction and automatic text correction are enabled.</summary>
		/// <value><see langword="true" /> if text prediction (auto correction) is enabled. Otherwise <see langword="false" />.</value>
		/// <remarks>On Windows, text prediction only affects touch keyboards and only affects keyboard word suggestions.</remarks>
		public bool IsTextPredictionEnabled
		{
			get => (bool)GetValue(IsTextPredictionEnabledProperty);
			set => SetValue(IsTextPredictionEnabledProperty, BooleanBoxes.Box(value));
		}

		/// <summary>Gets or sets a value indicating whether the user can edit text in this input view. This is a bindable property.</summary>
		/// <value><see langword="true"/> if the text is read-only; otherwise, <see langword="false"/>.</value>
		public bool IsReadOnly
		{
			get => (bool)GetValue(IsReadOnlyProperty);
			set => SetValue(IsReadOnlyProperty, BooleanBoxes.Box(value));
		}

		/// <summary>Gets or sets the placeholder text shown when the input view is empty. This is a bindable property.</summary>
		/// <value>The placeholder text.</value>
		public string Placeholder
		{
			get => (string)GetValue(PlaceholderProperty);
			set => SetValue(PlaceholderProperty, value);
		}

		/// <summary>Gets or sets the color of the placeholder text. This is a bindable property.</summary>
		/// <value>The <see cref="Color"/> of the placeholder text.</value>
		public Color PlaceholderColor
		{
			get => (Color)GetValue(PlaceholderColorProperty);
			set => SetValue(PlaceholderColorProperty, value);
		}

		/// <summary>Gets or sets the color of the input text. This is a bindable property.</summary>
		/// <value>The <see cref="Color"/> of the text.</value>
		public Color TextColor
		{
			get => (Color)GetValue(TextColorProperty);
			set => SetValue(TextColorProperty, value);
		}

		/// <summary>Gets or sets the spacing between characters in the input text. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the character spacing.</value>
		public double CharacterSpacing
		{
			get => (double)GetValue(CharacterSpacingProperty);
			set => SetValue(CharacterSpacingProperty, value);
		}

		/// <summary>Gets or sets the text transformation applied to the input text. This is a bindable property.</summary>
		/// <value>A <see cref="TextTransform"/> value.</value>
		public TextTransform TextTransform
		{
			get => (TextTransform)GetValue(TextTransformProperty);
			set => SetValue(TextTransformProperty, value);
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
			get { return (int)GetValue(CursorPositionProperty); }
			set { SetValue(CursorPositionProperty, value); }
		}

		/// <summary>
		/// Gets or sets the length of the selection. The selection will start at <see cref="CursorPosition"/>.
		/// This is a bindable property.
		/// </summary>
		public int SelectionLength
		{
			get { return (int)GetValue(SelectionLengthProperty); }
			set { SetValue(SelectionLengthProperty, value); }
		}

		/// <summary>
		/// Gets or sets a value that indicates whether the font for the text of this entry is bold, italic, or neither.
		/// This is a bindable property.
		/// </summary>
		public FontAttributes FontAttributes
		{
			get { return (FontAttributes)GetValue(FontAttributesProperty); }
			set { SetValue(FontAttributesProperty, value); }
		}

		/// <summary>
		/// Gets or sets the font family for the text of this entry. This is a bindable property.
		/// </summary>
		public string FontFamily
		{
			get { return (string)GetValue(FontFamilyProperty); }
			set { SetValue(FontFamilyProperty, value); }
		}

		/// <summary>
		/// Gets or sets the size of the font for the text of this entry. This is a bindable property.
		/// </summary>
		[System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
		public double FontSize
		{
			get { return (double)GetValue(FontSizeProperty); }
			set { SetValue(FontSizeProperty, value); }
		}

		/// <summary>
		/// Determines whether or not the font of this entry should scale automatically according to the operating system settings. Default value is <see langword="true"/>.
		/// This is a bindable property.
		/// </summary>
		/// <remarks>Typically this should always be enabled for accessibility reasons.</remarks>
		public bool FontAutoScalingEnabled
		{
			get => (bool)GetValue(FontAutoScalingEnabledProperty);
			set => SetValue(FontAutoScalingEnabledProperty, BooleanBoxes.Box(value));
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

		(IElementHandler Handler, bool RejectedNativeEdit) _pendingNativeText;
		bool _correctingNativeText;
#if IOS || MACCATALYST
		internal string BoundedNativeText { get; private set; }
#endif

		string ITextInput.Text
		{
			get => Text;
			set
			{
				var (handler, rejectedNativeEdit) = _pendingNativeText;
				_pendingNativeText = default;
				SetHandlerText(value, normalize: handler is not null && ReferenceEquals(Handler, handler), rejectedNativeEdit: rejectedNativeEdit);
			}
		}

		void ITextInputWithNativeEcho.SetTextFromEchoingHandler(IElementHandler handler, string text, bool rejectedNativeEdit)
		{
			// Keep interface dispatch for derived controls, but consume provenance before notifying bindings and events.
			var previous = _pendingNativeText;
			_pendingNativeText = (handler, rejectedNativeEdit);
			try
			{
				((ITextInput)this).Text = text;
			}
			finally
			{
				_pendingNativeText = previous;
			}
		}

		void SetHandlerText(string value, bool normalize, bool rejectedNativeEdit)
		{
			// Normalize only when the stock listener and mapper can echo the native edit.
			var transformedText = value;
#if IOS || MACCATALYST
			bool useBoundedNativeText = false;
			bool wasTruncated = false;
#endif
			if (normalize && value is not null && UsesEchoingTextMapping() && !IsPasswordInput)
			{
				var textElement = GetHandlerTextElement();
				var transform = textElement?.TextTransform ?? TextTransform;
				if (transform is TextTransform.Lowercase or TextTransform.Uppercase)
				{
					transformedText = textElement is not null
						? textElement.UpdateFormsText(value, transform)
						: TextTransformUtilities.GetTransformedText(value, transform);

					var maxLength = ((ITextInput)this).MaxLength;
					if (maxLength >= 0 && transformedText is not null)
					{
#if IOS || MACCATALYST
						useBoundedNativeText = true;
						wasTruncated = transformedText.Length > maxLength;
#endif
						if (transformedText.Length > maxLength)
							transformedText = transformedText.Substring(0, maxLength);
					}
				}
			}

#if IOS || MACCATALYST
			// UIKit has not applied a rejected edit. If the mapper will leave the display alone,
			// keep the raw truncated paste as the only managed update.
			if (rejectedNativeEdit && !wasTruncated && value != transformedText && Handler?.PlatformView is IUITextInput textInput)
			{
				var range = textInput.GetTextRange(textInput.BeginningOfDocument, textInput.EndOfDocument);
				if ((textInput.TextInRange(range) ?? string.Empty) == transformedText)
				{
					transformedText = value;
					useBoundedNativeText = false;
				}
			}

			// Don't let the Apple mapper expand a result that's already been checked against MaxLength.
			var previous = BoundedNativeText;
			BoundedNativeText = useBoundedNativeText ? transformedText : null;
			try
			{
				ApplyHandlerText(value, transformedText);
			}
			finally
			{
				BoundedNativeText = previous;
			}
#else
			ApplyHandlerText(value, transformedText);
#endif
		}

		void ApplyHandlerText(string value, string transformedText)
		{
			if (value != transformedText && Text == transformedText)
			{
				// A mapper may synchronously echo text that was filtered by the native view.
				if (!_correctingNativeText)
				{
					_correctingNativeText = true;
					try
					{
						Handler?.UpdateValue(nameof(ITextInput.Text));
					}
					finally
					{
						_correctingNativeText = false;
					}
				}
				return;
			}

			SetValue(TextProperty, transformedText, SetterSpecificity.FromHandler);
		}

		bool UsesEchoingTextMapping()
		{
			if (Handler is not ElementHandler handler)
				return false;

			var mapping = PropertyMapper.GetPropertyDirect(handler._mapper, nameof(Text));
			if (mapping is null)
				return false;

#if ANDROID
			// Keep Handler2 mapper references unreachable when the linker disables Material3.
			if (RuntimeFeature.IsMaterial3Enabled && ((this, handler) switch
			{
				(Entry, EntryHandler2) => Entry.HasMaterial3TextMapping && mapping == EntryHandler2.BuiltInTextMapping,
				(Editor, EditorHandler2) => Editor.HasMaterial3TextMapping && mapping == EditorHandler2.BuiltInTextMapping,
				(SearchBar, SearchBarHandler2) => SearchBar.HasMaterial3TextMapping && mapping == SearchBarHandler2.BuiltInTextMapping,
				_ => false
			}))
				return true;
#endif

			// The sealed Text delegate stays the same when Controls remaps it.
			// App customizations register a different delegate.
			return (this, handler) switch
			{
#if ANDROID
				(SearchBar, SearchBarHandler) => SearchBar.HasLegacyTextMapping && mapping == SearchBarHandler.BuiltInTextMapping,
#elif !WINDOWS
				(SearchBar, SearchBarHandler) => mapping == SearchBarHandler.BuiltInTextMapping,
#endif
				(Entry, EntryHandler) => mapping == EntryHandler.BuiltInTextMapping,
				(Editor, EditorHandler) => mapping == EditorHandler.BuiltInTextMapping,
				_ => false
			};
		}

		ITextElement GetHandlerTextElement()
		{
			// Match the native mappers that dispatch through ITextElement.
#if ANDROID
			if (this is Entry or Editor || (this is SearchBar && RuntimeFeature.IsMaterial3Enabled && Handler is SearchBarHandler2))
				return this;
#elif IOS || MACCATALYST
			if (this is Entry or Editor)
				return this;
#endif
			return null;
		}

		bool IsPasswordInput
		{
			get
			{
#if ANDROID
				if (this is SearchBar && RuntimeFeature.IsMaterial3Enabled && Handler is SearchBarHandler2 searchBarHandler)
					return Platform.EditTextExtensions.IsPasswordInput(searchBarHandler.QueryEditor, this);

				if (this is Entry or Editor)
				{
					var editText = RuntimeFeature.IsMaterial3Enabled && Handler is EntryHandler2 entryHandler
						? entryHandler.PlatformView?.EditText
						: Handler?.PlatformView as global::Android.Widget.EditText;
					return Platform.EditTextExtensions.IsPasswordInput(editText, this);
				}
#elif IOS || MACCATALYST
				if ((this is Entry or Editor) && Handler?.PlatformView is IUITextInput textInput && textInput.GetSecureTextEntry())
					return true;
#elif WINDOWS
				if (this is Entry && Handler?.PlatformView is MauiPasswordTextBox { IsPassword: true })
					return true;
#endif
				return this is Entry entry && entry.IsPassword;
			}
		}

		private protected override void OnBindablePropertySet(BindableProperty property, object original, object value, bool changed, bool willFirePropertyChanged)
		{
			base.OnBindablePropertySet(property, original, value, changed, willFirePropertyChanged);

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