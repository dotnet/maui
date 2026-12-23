#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Microsoft.Maui.Controls.Internals;

using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>A <see cref="Microsoft.Maui.Controls.View"/> that displays text.</summary>
	[ContentProperty(nameof(Text))]
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
#if ANDROID
	[LabelHandler]
#else
	[ElementHandler(typeof(LabelHandler))]
#endif
	public partial class Label : View, IFontElement, ITextElement, ITextAlignmentElement, ILineHeightElement, IElementConfiguration<Label>, IDecorableTextElement, IPaddingElement, ILabel
	{
#if ANDROID
		internal sealed class LabelHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType()
			{
				if (RuntimeFeature.IsMaterial3Enabled)
					return typeof(LabelHandler2);

				return typeof(LabelHandler);
			}
		}
#endif

		/// <summary>Bindable property for <see cref="HorizontalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty HorizontalTextAlignmentProperty = TextAlignmentElement.HorizontalTextAlignmentProperty;

		/// <summary>Bindable property for <see cref="VerticalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty VerticalTextAlignmentProperty = BindableProperty<TextAlignment>.CreateCompatible(nameof(VerticalTextAlignment), typeof(Label), TextAlignment.Start);

		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TextColorProperty = TextElement.TextColorProperty;

		/// <summary>Bindable property for <see cref="CharacterSpacing"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CharacterSpacingProperty = TextElement.CharacterSpacingProperty;

		/// <summary>Bindable property for <see cref="Text"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TextProperty = BindableProperty<string>.CreateCompatible(nameof(Text), typeof(Label), default(string), propertyChanged: OnTextPropertyChanged);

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

		/// <summary>Bindable property for <see cref="TextTransform"/>.</summary>
		[BindableProperty<TextTransform>]
		public static readonly BindableProperty TextTransformProperty = TextElement.TextTransformProperty;

		/// <summary>Bindable property for <see cref="TextDecorations"/>.</summary>
		[BindableProperty<TextDecorations>]
		public static readonly BindableProperty TextDecorationsProperty = DecorableTextElement.TextDecorationsProperty;

		/// <summary>Bindable property for <see cref="FormattedText"/>.</summary>
		[BindableProperty<FormattedString>]
		public static readonly BindableProperty FormattedTextProperty = BindableProperty<FormattedString>.CreateCompatible(nameof(FormattedText), typeof(Label), default(FormattedString),
			propertyChanging: (bindable, oldvalue, newvalue) =>
			{
				if (oldvalue != null)
				{
					var formattedString = oldvalue;
					var label = ((Label)bindable);

					formattedString.SpansCollectionChanged -= label.Span_CollectionChanged;
					label.UnsubscribeFormattedStringPropertyEvents(formattedString);
					formattedString.Parent = null;
					label.RemoveSpans(formattedString.Spans);
				}
			},
			propertyChanged: (bindable, oldvalue, newvalue) =>
			{
				var label = ((Label)bindable);

				if (newvalue != null)
				{
					var formattedString = newvalue;
					formattedString.Parent = label;
					label.SubscribeFormattedStringPropertyEvents(formattedString);
					formattedString.SpansCollectionChanged += label.Span_CollectionChanged;
					label.SetupSpans(formattedString.Spans);
				}

				label.InvalidateMeasureIfLabelSizeable();

				if (newvalue != null)
					label.Text = null;
			});

		/// <summary>Gets or sets the text transformation applied to the label text. This is a bindable property.</summary>
		/// <value>A <see cref="Microsoft.Maui.TextTransform"/> value that specifies how the text should be transformed.</value>
		public TextTransform TextTransform
		{
			get { return GetValue((BindableProperty<TextTransform>)TextTransformProperty); }
			set { SetValue((BindableProperty<TextTransform>)TextTransformProperty, value); }
		}

		/// <param name="source">The source parameter.</param>
		/// <param name="textTransform">The textTransform parameter.</param>
		public virtual string UpdateFormsText(string source, TextTransform textTransform)
			=> TextTransformUtilities.GetTransformedText(source, textTransform);

		/// <summary>Bindable property for <see cref="LineBreakMode"/>.</summary>
		[BindableProperty<LineBreakMode>]
		public static readonly BindableProperty LineBreakModeProperty = BindableProperty<LineBreakMode>.CreateCompatible(nameof(LineBreakMode), typeof(Label), LineBreakMode.WordWrap,
			propertyChanged: (bindable, oldvalue, newvalue) => ((Label)bindable).InvalidateMeasureIfLabelSizeable());

		/// <summary>Bindable property for <see cref="LineHeight"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty LineHeightProperty = LineHeightElement.LineHeightProperty;

		/// <summary>Bindable property for <see cref="IsTextSelectable"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsTextSelectableProperty = BindableProperty<bool>.CreateCompatible(nameof(IsTextSelectable), typeof(Label), false);

		/// <summary>Bindable property for <see cref="MaxLines"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty MaxLinesProperty = BindableProperty<int>.CreateCompatible(nameof(MaxLines), typeof(Label), -1,
			propertyChanged: (bindable, oldvalue, newvalue) => ((Label)bindable).InvalidateMeasureIfLabelSizeable());

		/// <summary>Bindable property for <see cref="Padding"/>.</summary>
		[BindableProperty<Thickness>]
		public static readonly BindableProperty PaddingProperty = PaddingElement.PaddingProperty;

		/// <summary>Bindable property for <see cref="TextType"/>.</summary>
		[BindableProperty<TextType>]
		public static readonly BindableProperty TextTypeProperty = BindableProperty<TextType>.CreateCompatible(nameof(TextType), typeof(Label), TextType.Text,
			propertyChanged: (bindable, oldvalue, newvalue) => ((Label)bindable).InvalidateMeasureIfLabelSizeable());

		readonly Lazy<PlatformConfigurationRegistry<Label>> _platformConfigurationRegistry;

		// Proxy-based weak subscriptions for FormattedString PropertyChanging/PropertyChanged.
		// Proxies hold WeakReferences to the handler delegates (which are stored as fields below),
		// so when the Label is GC'd the handler fields become unreachable and the proxies
		// auto-unsubscribe on the next event — preventing zombie delegate accumulation.
		PropertyChangingEventHandler _onFormattedTextChanging;
		PropertyChangedEventHandler _onFormattedTextChanged;
		WeakNotifyPropertyChangingProxy _formattedStringPropertyChangingProxy;
		FormattedStringPropertyChangedProxy _formattedStringPropertyChangedProxy;

		sealed class FormattedStringPropertyChangedProxy : WeakNotifyPropertyChangedProxy
		{
			public WeakReference<Label> SpanGestureListener;
		}

		void SubscribeFormattedStringPropertyEvents(FormattedString formattedString)
		{
			_onFormattedTextChanging ??= OnFormattedTextChanging;
			_onFormattedTextChanged ??= OnFormattedTextChanged;

			_formattedStringPropertyChangingProxy ??= new();
			TrackWeakEventProxy(_formattedStringPropertyChangingProxy);
			_formattedStringPropertyChangingProxy.Subscribe(formattedString, _onFormattedTextChanging);

			_formattedStringPropertyChangedProxy ??= new();
			TrackWeakEventProxy(_formattedStringPropertyChangedProxy);
			_formattedStringPropertyChangedProxy.Subscribe(formattedString, _onFormattedTextChanged);
		}

		void UnsubscribeFormattedStringPropertyEvents(FormattedString formattedString)
		{
			_formattedStringPropertyChangingProxy?.Unsubscribe();
			_formattedStringPropertyChangedProxy?.Unsubscribe();
		}

		/// <summary>Initializes a new instance of the Label class.</summary>
		public Label()
		{
			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<Label>>(() => new PlatformConfigurationRegistry<Label>(this));
		}

		[Flags]
		enum FormattedTextBatchState : byte
		{
			None = 0,
			Batching = 1,
			Changing = 2,
			Changed = 4,
		}

		FormattedTextBatchState _formattedTextBatchState;

		protected override void OnBindingContextChanged()
		{
			base.OnBindingContextChanged();
			var formattedText = FormattedText;
			if (formattedText is null)
				return;

			// Every span binding that changes would rebuild the platform text. Report the spans
			// changed by the new binding context as one FormattedText change instead.
			if ((_formattedTextBatchState & FormattedTextBatchState.Batching) != 0)
			{
				SetInheritedBindingContext(formattedText, BindingContext);
				return;
			}

			_formattedTextBatchState = FormattedTextBatchState.Batching;
			try
			{
				SetInheritedBindingContext(formattedText, BindingContext);
			}
			catch
			{
				_formattedTextBatchState = FormattedTextBatchState.None;
				throw;
			}

			var changed = (_formattedTextBatchState & FormattedTextBatchState.Changed) != 0;
			_formattedTextBatchState = FormattedTextBatchState.None;
			if (changed)
				OnFormattedTextChanged(formattedText, null);
		}

		/// <summary>Gets or sets the formatted text for the Label. This is a bindable property.</summary>
		/// <remarks>Setting FormattedText to a non-null value will set the Text property to null.</remarks>
		public FormattedString FormattedText
		{
			get { return GetValue((BindableProperty<FormattedString>)FormattedTextProperty); }
			set { SetValue((BindableProperty<FormattedString>)FormattedTextProperty, value); }
		}

		/// <summary>Gets or sets the horizontal alignment of the Text property. This is a bindable property.</summary>
		public TextAlignment HorizontalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty, value); }
		}

		/// <summary>
		/// Gets or sets the LineBreakMode for the Label.
		/// The default value is <see cref="LineBreakMode.WordWrap"/>. This is a bindable property.
		/// </summary>
		public LineBreakMode LineBreakMode
		{
			get { return GetValue((BindableProperty<LineBreakMode>)LineBreakModeProperty); }
			set { SetValue((BindableProperty<LineBreakMode>)LineBreakModeProperty, value); }
		}

		/// <summary>Gets or sets the text for the Label. This is a bindable property.</summary>
		/// <remarks>Setting Text to a non-null value will set the FormattedText property to null.</remarks>
		public string Text
		{
			get { return GetValue((BindableProperty<string>)TextProperty); }
			set { SetValue((BindableProperty<string>)TextProperty, value); }
		}

		/// <summary>Gets or sets the <see cref="Microsoft.Maui.Graphics.Color"/> for the text of this Label. This is a bindable property.</summary>
		public Color TextColor
		{
			get { return GetValue((BindableProperty<Color>)TextElement.TextColorProperty); }
			set { SetValue((BindableProperty<Color>)TextElement.TextColorProperty, value); }
		}

		/// <summary>Gets or sets the character spacing for the label text. This is a bindable property.</summary>
		/// <value>A <see cref="double"/> representing the spacing between characters.</value>
		public double CharacterSpacing
		{
			get { return GetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty); }
			set { SetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty, value); }
		}

		/// <summary>Gets or sets the vertical alignement of the Text property. This is a bindable property.</summary>
		public TextAlignment VerticalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)VerticalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)VerticalTextAlignmentProperty, value); }
		}

		/// <summary>Gets a value that indicates whether the font for the label is bold, italic, or neither. This is a bindable property.</summary>
		public FontAttributes FontAttributes
		{
			get { return GetValue((BindableProperty<FontAttributes>)FontElement.FontAttributesProperty); }
			set { SetValue((BindableProperty<FontAttributes>)FontElement.FontAttributesProperty, value); }
		}

		/// <summary>Gets or sets the <see cref="Microsoft.Maui.TextDecorations"/> applied to <see cref="Microsoft.Maui.Controls.Label.Text"/>.</summary>
		public TextDecorations TextDecorations
		{
			get { return GetValue((BindableProperty<TextDecorations>)TextDecorationsProperty); }
			set { SetValue((BindableProperty<TextDecorations>)TextDecorationsProperty, value); }
		}

		/// <summary>Gets or sets the font family to which the font for the label belongs.</summary>
		/// <remarks>The font family can refer to a system font or a custom font.</remarks>
		public string FontFamily
		{
			get { return GetValue((BindableProperty<string>)FontFamilyProperty); }
			set { SetValue((BindableProperty<string>)FontFamilyProperty, value); }
		}

		/// <summary>Gets the size of the font for the label.</summary>
		[System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
		public double FontSize
		{
			get { return GetValue((BindableProperty<double>)FontElement.FontSizeProperty); }
			set { SetValue((BindableProperty<double>)FontElement.FontSizeProperty, value); }
		}

		public bool FontAutoScalingEnabled
		{
			get => GetValue((BindableProperty<bool>)FontElement.FontAutoScalingEnabledProperty);
			set => SetValue((BindableProperty<bool>)FontElement.FontAutoScalingEnabledProperty, value);
		}

		/// <summary>Gets or sets the multiplier to apply to the default line height when displaying text. This is a bindable property.</summary>
		public double LineHeight
		{
			get { return GetValue((BindableProperty<double>)LineHeightProperty); }
			set { SetValue((BindableProperty<double>)LineHeightProperty, value); }
		}

		/// <summary>Gets or sets a value that indicates whether the user can select the text of the <see cref="Microsoft.Maui.Controls.Label"/>, for example to copy it. The default value is <see langword="false"/>. This is a bindable property.</summary>
		/// <remarks>
		/// On Android, the native text view does not apply <see cref="Microsoft.Maui.LineBreakMode"/> truncation (an ellipsis) to selectable text.
		/// </remarks>
		public bool IsTextSelectable
		{
			get => GetValue((BindableProperty<bool>)IsTextSelectableProperty);
			set => SetValue((BindableProperty<bool>)IsTextSelectableProperty, value);
		}

		/// <summary>Gets or sets the maximum number of lines allowed in the <see cref="Microsoft.Maui.Controls.Label"/>.</summary>
		public int MaxLines
		{
			get => GetValue((BindableProperty<int>)MaxLinesProperty);
			set => SetValue((BindableProperty<int>)MaxLinesProperty, value);
		}

		/// <summary>Gets or sets the padding for the label. This is a bindable property.</summary>
		/// <value>A <see cref="Thickness"/> structure that represents the padding around the label content.</value>
		public Thickness Padding
		{
			get { return GetValue((BindableProperty<Thickness>)PaddingElement.PaddingProperty); }
			set { SetValue((BindableProperty<Thickness>)PaddingElement.PaddingProperty, value); }
		}

		/// <summary>Determines whether the Label should display plain text or HTML text. This is a bindable property.</summary>
		public TextType TextType
		{
			get => GetValue((BindableProperty<TextType>)TextTypeProperty);
			set => SetValue((BindableProperty<TextType>)TextTypeProperty, value);
		}

		double IFontElement.FontSizeDefaultValueCreator() =>
			this.GetDefaultFontSize();

		void IFontElement.OnFontAttributesChanged(FontAttributes oldValue, FontAttributes newValue) =>
			HandleFontChanged();

		void IFontElement.OnFontFamilyChanged(string oldValue, string newValue) =>
			HandleFontChanged();

		void IFontElement.OnFontSizeChanged(double oldValue, double newValue) =>
			HandleFontChanged();

		void IFontElement.OnFontAutoScalingEnabledChanged(bool oldValue, bool newValue) =>
			HandleFontChanged();

		void HandleFontChanged()
		{
			Handler?.UpdateValue(nameof(ITextStyle.Font));

			if (!PlatformViewGuardsTextSize)
			{
				InvalidateMeasureIfLabelSizeable();
			}
		}

		void ILineHeightElement.OnLineHeightChanged(double oldValue, double newValue) =>
			InvalidateMeasureIfLabelSizeable();

		void ITextElement.OnTextTransformChanged(TextTransform oldValue, TextTransform newValue) =>
			InvalidateMeasureIfLabelSizeable();

		void OnFormattedTextChanging(object sender, PropertyChangingEventArgs e)
		{
			if ((_formattedTextBatchState & FormattedTextBatchState.Batching) != 0)
			{
				if ((_formattedTextBatchState & FormattedTextBatchState.Changing) != 0)
					return;

				_formattedTextBatchState |= FormattedTextBatchState.Changing;
			}

			OnPropertyChanging(nameof(FormattedText));
		}

		void OnFormattedTextChanged(object sender, PropertyChangedEventArgs e)
		{
			if ((_formattedTextBatchState & FormattedTextBatchState.Batching) != 0)
			{
				_formattedTextBatchState |= FormattedTextBatchState.Changed;
				return;
			}

			OnPropertyChanged(nameof(FormattedText));

			if (!PlatformViewGuardsTextSize)
			{
				InvalidateMeasureIfLabelSizeable();
			}
		}

		void SetupSpans(IEnumerable spans)
		{
			foreach (Span span in spans)
			{
				span.AddGestureListener(_formattedStringPropertyChangedProxy.SpanGestureListener ??= new WeakReference<Label>(this));
				if (span.GestureRecognizersOrNull is { Count: > 0 } recognizers)
					SetupSpanGestureRecognizers(recognizers);
			}
		}

		void SetupSpanGestureRecognizers(IEnumerable gestureRecognizers)
		{
			foreach (GestureRecognizer gestureRecognizer in gestureRecognizers)
				GestureController.CompositeGestureRecognizers.Add(new ChildGestureRecognizer() { GestureRecognizer = gestureRecognizer });
		}

		void RemoveSpans(IEnumerable spans)
		{
			var listener = _formattedStringPropertyChangedProxy?.SpanGestureListener;
			foreach (Span span in spans)
			{
				if (span.GestureRecognizersOrNull is { Count: > 0 } recognizers)
					RemoveSpanGestureRecognizers(recognizers);
				if (listener is not null)
					span.RemoveGestureListener(listener);
			}
		}

		void RemoveSpanGestureRecognizers(IEnumerable gestureRecognizers)
		{
			foreach (GestureRecognizer gestureRecognizer in gestureRecognizers)
				foreach (var spanRecognizer in GestureController.CompositeGestureRecognizers.ToList())
					if (spanRecognizer is ChildGestureRecognizer childGestureRecognizer && childGestureRecognizer.GestureRecognizer == gestureRecognizer)
						GestureController.CompositeGestureRecognizers.Remove(spanRecognizer);
		}

		void Span_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			switch (e.Action)
			{

				case NotifyCollectionChangedAction.Add:
					SetupSpans(e.NewItems);
					break;
				case NotifyCollectionChangedAction.Remove:
					RemoveSpans(e.OldItems);
					break;
				case NotifyCollectionChangedAction.Replace:
					RemoveSpans(e.OldItems);
					SetupSpans(e.NewItems);
					break;
				case NotifyCollectionChangedAction.Reset:
					// Is never called, because the clear command is overridden.
					break;
			}
		}

		internal void OnSpanGestureRecognizersCollectionChanged(NotifyCollectionChangedEventArgs e)
		{

			switch (e.Action)
			{
				case NotifyCollectionChangedAction.Add:
					SetupSpanGestureRecognizers(e.NewItems);
					break;
				case NotifyCollectionChangedAction.Remove:
					RemoveSpanGestureRecognizers(e.OldItems);
					break;
				case NotifyCollectionChangedAction.Replace:
					RemoveSpanGestureRecognizers(e.OldItems);
					SetupSpanGestureRecognizers(e.NewItems);
					break;
				case NotifyCollectionChangedAction.Reset:
					// is never called, because the clear command is overridden.
					break;
			}

			OnSpanGestureRecognizersChanged();
		}

		partial void OnSpanGestureRecognizersChanged();

		/// <summary>
		/// Gets whether any span has gesture recognizers, which are the only consumers of the span regions.
		/// </summary>
		internal bool HasSpanGestureRecognizers()
		{
			var spans = FormattedText?.Spans;
			if (spans is null)
			{
				return false;
			}

			for (int i = 0; i < spans.Count; i++)
			{
				if (spans[i].GestureRecognizersOrNull is { Count: > 0 })
				{
					return true;
				}
			}

			return false;
		}

		void ITextAlignmentElement.OnHorizontalTextAlignmentPropertyChanged(TextAlignment oldValue, TextAlignment newValue)
		{
			// This is a no-op since the horizontal text alignment does not affect bounds or
			// any other property that would require a measure invalidation.
		}

		static void OnTextPropertyChanged(BindableObject bindable, string oldvalue, string newvalue)
		{
			var label = (Label)bindable;

			var wasEmpty = string.IsNullOrEmpty(oldvalue);
			var isEmpty = string.IsNullOrEmpty(newvalue);

			// Always invalidate when text transitions between empty and non-empty
			// for labels that can grow in at least one direction (IsLabelSizeable),
			// even for single-line horizontally-fixed labels (e.g. TailTruncation in
			// a VerticalStackLayout), because the label height changes from 0 to line height.
			if ((TextChangedShouldInvalidateMeasure(label) && !label.PlatformViewGuardsTextSize) || (wasEmpty != isEmpty && IsLabelSizeable(label)))
			{
				label.InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
			}

			if (newvalue != null)
			{
				label.FormattedText = null;
			}
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, Label> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

		void ITextElement.OnTextColorPropertyChanged(Color oldValue, Color newValue)
		{
			// This is a no-op since the text color does not affect bounds or
			// any other property that would require a measure invalidation.
		}

		void ITextElement.OnCharacterSpacingPropertyChanged(double oldValue, double newValue) =>
			InvalidateMeasureIfLabelSizeable();

		internal bool HasFormattedTextSpans
			=> (FormattedText?.Spans?.Count ?? 0) > 0;

		/// <summary>Returns the child elements that are under the specified point.</summary>
		/// <param name="point">The point under which to look for child elements.</param>
		/// <returns>The child elements that are under the specified point.</returns>
		public override IList<GestureElement> GetChildElements(Point point)
		{
			if (FormattedText?.Spans == null || FormattedText?.Spans.Count == 0)
				return null;

			var spans = new List<GestureElement>();
			for (int i = 0; i < FormattedText.Spans.Count; i++)
			{
				Span span = FormattedText.Spans[i];
				if (span.GestureRecognizersOrNull is { Count: > 0 } && (((ISpatialElement)span).Region.Contains(point) || point.IsEmpty))
					spans.Add(span);
			}

			if (!point.IsEmpty && spans.Count > 1) // More than 2 elements overlapping, deflate to see which one is actually hit.
				for (var i = spans.Count - 1; i >= 0; i--)
					if (!((ISpatialElement)spans[i]).Region.Deflate().Contains(point))
						spans.RemoveAt(i);

			return spans;
		}

		Thickness IPaddingElement.PaddingDefaultValueCreator() => default;

		void IPaddingElement.OnPaddingPropertyChanged(Thickness oldValue, Thickness newValue) =>
			InvalidateMeasureIfLabelSizeable();

		Font ITextStyle.Font => this.ToFont();

		/// <summary>
		/// This method prevents unnecessary measure invalidations when the label is not
		/// sizeable. If the label has a fixed width and height, then no matter what the
		/// text is, the label will never change size.
		/// </summary>
		void InvalidateMeasureIfLabelSizeable()
		{
			if (!IsLabelSizeable(this))
				return;

			InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
		}

		/// <summary>
		/// Determines if the label can grow in any direction based on the constraints. If the
		/// label cannot grow in any direction, then we usually don't need to do anything.
		/// </summary>
		internal static bool IsLabelSizeable(Label label)
		{
			// Determine in which direction the label can grow/shrink.
			var constraint = label.Constraint;
			var isVerticallySizeable = (constraint & LayoutConstraint.VerticallyFixed) == 0;
			var isHorizontallySizeable = (constraint & LayoutConstraint.HorizontallyFixed) == 0;
			var isSizeable = isVerticallySizeable || isHorizontallySizeable;

			// If the label cannot grow in any direction, then we usually don't need to do anything.
			if (!isSizeable)
				return false;

			// The label may grow/shrink based on the constraints, so we may need to invalidate.
			return true;
		}

		/// <summary>
		/// Determines if the text has changed in a way that would require a measure invalidation.
		/// Unlike FormattedText changes, Text changes may not always require invalidation because
		/// the text size and spacing is all uniform. Formatted text may have a case where even
		/// though the label is a single line, the font size of a span may cause the label to grow
		/// vertically.
		/// </summary>
		internal static bool TextChangedShouldInvalidateMeasure(Label label)
		{
			// If the label cannot grow in any direction, then we don't need to invalidate.
			var isSizeable = IsLabelSizeable(label);
			if (!isSizeable)
				return false;

			// Determine if the label can grow vertically (wrapping means it may grow vertically).
			var constraint = label.Constraint;
			var breakMode = label.LineBreakMode;
			var isHorizontallySizeable = (constraint & LayoutConstraint.HorizontallyFixed) == 0;
			var isMultiline = breakMode == LineBreakMode.CharacterWrap || breakMode == LineBreakMode.WordWrap || label.MaxLines > 1;
			var isSingleLine = !isMultiline;

			// If the label cannot grow horizontally and is only single line,
			// then we don't need to invalidate since the only direction it can grow in
			// is vertically but it never will.
			if (!isHorizontallySizeable && isSingleLine)
				return false;

			// The label may grow/shrink based on the constraints, so we need to invalidate.
			return true;
		}

#if !ANDROID
		/// <summary>
		/// Whether the platform view requests a new layout itself when a text or font change alters its size.
		/// </summary>
		bool PlatformViewGuardsTextSize => false;
#endif

		private protected override string GetDebuggerDisplay()
		{
			var debugText = DebuggerDisplayHelpers.GetDebugText(nameof(Text), Text);
			return $"{base.GetDebuggerDisplay()}, {debugText}";
		}

		internal override bool TrySetValue(string text)
		{
			Text = text;
			return true;
		}
	}
}
