#nullable disable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.StyleSheets;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>Represents a portion of formatted text for use in a FormattedString.</summary>
	[ContentProperty("Text")]
	public class Span : GestureElement, IFontElement, IStyleElement, ITextElement, ILineHeightElement, IDecorableTextElement, IStyleSelectable
	{
		// Each label shares one weak reference across its spans. Only shared spans need a list.
		object _gestureListeners;

		// Created on first use: most spans never get an explicit, implicit or class style.
		internal MergedStyle _mergedStyle;

		internal MergedStyle MergedStyle => _mergedStyle ??= new MergedStyle(this);

		/// <summary>Creates a new Span instance.</summary>
		public Span()
		{
			MergedStyle.RegisterImplicitStyles(this);
		}

		/// <summary>
		/// Forces unapply and reapply of the current merged style.
		/// This method is intended for infrastructure use (e.g., Hot Reload) and should not be used in application code.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void InvalidateStyle() => _mergedStyle?.Reapply();

		/// <summary>Bindable property for <see cref="Style"/>.</summary>
		[BindableProperty<Style>]
		public static readonly BindableProperty StyleProperty = BindableProperty<Style>.CreateCompatible(nameof(Style), typeof(Span), default(Style),
			propertyChanged: (bindable, oldvalue, newvalue) => ((Span)bindable).MergedStyle.Style = newvalue, defaultBindingMode: BindingMode.OneWay);

		/// <summary>Bindable property for <see cref="TextDecorations"/>.</summary>
		[BindableProperty<TextDecorations>]
		public static readonly BindableProperty TextDecorationsProperty = DecorableTextElement.TextDecorationsProperty;

		/// <summary>Bindable property for <see cref="TextTransform"/>.</summary>
		[BindableProperty<TextTransform>]
		public static readonly BindableProperty TextTransformProperty = TextElement.TextTransformProperty;

		/// <summary>Gets or sets the style for the span. This is a bindable property.</summary>
		public Style Style
		{
			get { return GetValue((BindableProperty<Style>)StyleProperty); }
			set { SetValue((BindableProperty<Style>)StyleProperty, value); }
		}

		/// <summary>Gets or sets the style classes applied to this span.</summary>
		/// <remarks>Equivalent to <see cref="@class"/>. Multiple classes compose without requiring style inheritance.</remarks>
		[TypeConverter(typeof(ListStringTypeConverter))]
		public IList<string> StyleClass
		{
			get => @class;
			set => @class = value;
		}

		/// <summary>Gets or sets the style classes applied to this span.</summary>
		/// <remarks>Equivalent to <see cref="StyleClass"/>.</remarks>
		[TypeConverter(typeof(ListStringTypeConverter))]
		public IList<string> @class
		{
			get => _mergedStyle?.StyleClass;
			set
			{
				if (value is not null || _mergedStyle is not null)
					MergedStyle.StyleClass = value;
			}
		}

		IList<string> IStyleSelectable.Classes => StyleClass;

		/// <summary>Bindable property for <see cref="BackgroundColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BackgroundColorProperty
			= BindableProperty<Color>.CreateCompatible(nameof(BackgroundColor), typeof(Span), default(Color), defaultBindingMode: BindingMode.OneWay);

		/// <summary>Gets or sets the background color for the span. This is a bindable property.</summary>
		public Color BackgroundColor
		{
			get { return GetValue((BindableProperty<Color>)BackgroundColorProperty); }
			set { SetValue((BindableProperty<Color>)BackgroundColorProperty, value); }
		}

		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TextColorProperty = TextElement.TextColorProperty;

		/// <summary>Gets or sets the text color for the span. This is a bindable property.</summary>
		public Color TextColor
		{
			get { return GetValue((BindableProperty<Color>)TextElement.TextColorProperty); }
			set { SetValue((BindableProperty<Color>)TextElement.TextColorProperty, value); }
		}

		/// <summary>Bindable property for <see cref="CharacterSpacing"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CharacterSpacingProperty = TextElement.CharacterSpacingProperty;

		/// <summary>Gets or sets the character spacing for the span. This is a bindable property.</summary>
		public double CharacterSpacing
		{
			get { return GetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty); }
			set { SetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty, value); }
		}

		/// <summary>Gets or sets the text transform for the span. This is a bindable property.</summary>
		public TextTransform TextTransform
		{
			get => GetValue((BindableProperty<TextTransform>)TextTransformProperty);
			set => SetValue((BindableProperty<TextTransform>)TextTransformProperty, value);
		}

		/// <summary>Transforms the source text using the specified text transform.</summary>
		/// <param name="source">The source text to transform.</param>
		/// <param name="textTransform">The text transformation to apply.</param>
		/// <returns>The transformed text.</returns>
		public virtual string UpdateFormsText(string source, TextTransform textTransform)
			=> TextTransformUtilities.GetTransformedText(source, textTransform);

		/// <summary>Bindable property for <see cref="Text"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TextProperty
			= BindableProperty<string>.CreateCompatible(nameof(Text), typeof(Span), "", defaultBindingMode: BindingMode.OneWay);

		/// <summary>Gets or sets the text content of the span. This is a bindable property.</summary>
		public string Text
		{
			get { return GetValue((BindableProperty<string>)TextProperty); }
			set { SetValue((BindableProperty<string>)TextProperty, value); }
		}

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

		/// <summary>Bindable property for <see cref="LineHeight"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty LineHeightProperty = LineHeightElement.LineHeightProperty;

		/// <summary>Gets or sets the font attributes for the span. This is a bindable property.</summary>
		public FontAttributes FontAttributes
		{
			get { return GetValue((BindableProperty<FontAttributes>)FontElement.FontAttributesProperty); }
			set { SetValue((BindableProperty<FontAttributes>)FontElement.FontAttributesProperty, value); }
		}

		/// <summary>Gets or sets the font family for the span. This is a bindable property.</summary>
		public string FontFamily
		{
			get { return GetValue((BindableProperty<string>)FontElement.FontFamilyProperty); }
			set { SetValue((BindableProperty<string>)FontElement.FontFamilyProperty, value); }
		}

		/// <summary>Gets or sets the font size for the span. This is a bindable property.</summary>
		[System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
		public double FontSize
		{
			get { return GetValue((BindableProperty<double>)FontElement.FontSizeProperty); }
			set { SetValue((BindableProperty<double>)FontElement.FontSizeProperty, value); }
		}

		public bool FontAutoScalingEnabled
		{
			get => GetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty);
			set => SetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty, value);
		}

		/// <summary>Gets or sets the text decorations for the span. This is a bindable property.</summary>
		public TextDecorations TextDecorations
		{
			get { return GetValue((BindableProperty<TextDecorations>)TextDecorationsProperty); }
			set { SetValue((BindableProperty<TextDecorations>)TextDecorationsProperty, value); }
		}

		/// <summary>Bindable property for <see cref="TextDecorationColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TextDecorationColorProperty
			= BindableProperty<Color>.CreateCompatible(nameof(TextDecorationColor), typeof(Span), default(Color), defaultBindingMode: BindingMode.OneWay);

		/// <summary>
		/// Gets or sets the color of the span's <see cref="TextDecorations"/> (underline and strikethrough).
		/// When <see langword="null"/> (the default), decorations are drawn in the text color. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// Supported on iOS and Mac Catalyst (underline and strikethrough) and on Android API 29+ (underline only).
		/// On Windows, on earlier Android versions, and for strikethrough on Android, decorations keep the text color.
		/// </remarks>
		public Color TextDecorationColor
		{
			get { return GetValue((BindableProperty<Color>)TextDecorationColorProperty); }
			set { SetValue((BindableProperty<Color>)TextDecorationColorProperty, value); }
		}

		/// <summary>Bindable property for <see cref="TextDecorationThickness"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty TextDecorationThicknessProperty
			= BindableProperty<double>.CreateCompatible(nameof(TextDecorationThickness), typeof(Span), -1d, defaultBindingMode: BindingMode.OneWay);

		/// <summary>
		/// Gets or sets the thickness, in device-independent units, of the span's <see cref="TextDecorations"/>.
		/// Zero or less (the default is -1) uses the font's own thickness. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// On Android API 29+ the underline is drawn at exactly this thickness (strikethrough keeps the font's).
		/// iOS and Mac Catalyst have no exact thickness, so underline and strikethrough use the nearer of the
		/// <c>Single</c> (about 1) and <c>Thick</c> (about 2) styles. Windows and earlier Android versions keep the font's thickness.
		/// </remarks>
		public double TextDecorationThickness
		{
			get { return GetValue((BindableProperty<double>)TextDecorationThicknessProperty); }
			set { SetValue((BindableProperty<double>)TextDecorationThicknessProperty, value); }
		}

		private protected override void OnBindablePropertySet(BindableProperty property, object original, object value, bool changed, bool willFirePropertyChanged)
		{
			var overrideChanged = false;
			if (property == TextDecorationsProperty)
			{
				var isSet = IsSet(property);
				overrideChanged = _hasTextDecorationsOverride != isSet;
				_hasTextDecorationsOverride = isSet;
			}

			base.OnBindablePropertySet(property, original, value, changed, willFirePropertyChanged);

			// Explicit None overrides inherited decorations although it equals the bindable default.
			if (overrideChanged && !willFirePropertyChanged)
				OnPropertyChanged(nameof(TextDecorations));
		}

		/// <summary>Gets or sets the line height multiplier for the span. This is a bindable property.</summary>
		public double LineHeight
		{
			get { return GetValue((BindableProperty<double>)LineHeightElement.LineHeightProperty); }
			set { SetValue((BindableProperty<double>)LineHeightElement.LineHeightProperty, value); }
		}

		protected override void OnBindingContextChanged()
		{
			if (GestureRecognizersOrNull is { Count: > 0 } gestureRecognizers)
			{
				this.PropagateBindingContext(gestureRecognizers);
			}

			base.OnBindingContextChanged();
		}

		internal void AddGestureListener(WeakReference<Label> listener)
		{
			switch (_gestureListeners)
			{
				case GestureListenerList listeners:
					listeners.AddListener(listener);
					break;
				case WeakReference<Label> existing when existing.TryGetTarget(out _):
					_gestureListeners = new GestureListenerList { existing, listener };
					break;
				default:
					_gestureListeners = listener;
					break;
			}
		}

		internal void RemoveGestureListener(WeakReference<Label> listener)
		{
			if (ReferenceEquals(_gestureListeners, listener))
				_gestureListeners = null;
			else if (_gestureListeners is GestureListenerList listeners)
			{
				for (int i = listeners.Count - 1; i >= 0; i--)
				{
					var entry = listeners[i];
					if (ReferenceEquals(entry, listener))
					{
						listeners.RemoveAt(i);
						break;
					}
					if (!entry.TryGetTarget(out _))
						listeners.RemoveAt(i);
				}
				OnGestureListenersRemoved(listeners);
			}
		}

		void OnGestureListenersRemoved(GestureListenerList listeners)
		{
			if (listeners.Count < 2)
				_gestureListeners = listeners.Count == 0 ? null : listeners[0];
			else
				listeners.ResetCleanupBudget();
		}

		internal override void OnGestureRecognizersChanged(NotifyCollectionChangedEventArgs args)
		{
			if (_gestureListeners is WeakReference<Label> listener)
			{
				if (listener.TryGetTarget(out var label))
					label.OnSpanGestureRecognizersCollectionChanged(args);
				else
					_gestureListeners = null;
			}
			else if (_gestureListeners is GestureListenerList listeners)
			{
				// A callback can detach or attach labels while notifications are in flight.
				var snapshot = ArrayPool<Label>.Shared.Rent(listeners.Count);
				int count = 0;
				try
				{
					for (int i = 0; i < listeners.Count; i++)
					{
						var weakLabel = listeners[i];
						if (weakLabel.TryGetTarget(out var target))
						{
							if (count != i)
								listeners[count] = weakLabel;
							snapshot[count++] = target;
						}
					}

					if (count < listeners.Count)
					{
						listeners.RemoveRange(count, listeners.Count - count);
						OnGestureListenersRemoved(listeners);
					}

					for (int i = 0; i < count; i++)
						snapshot[i].OnSpanGestureRecognizersCollectionChanged(args);
				}
				finally
				{
					Array.Clear(snapshot, 0, count);
					ArrayPool<Label>.Shared.Return(snapshot);
				}
			}
		}

		sealed class GestureListenerList : List<WeakReference<Label>>
		{
			int _untilPrune = 8;

			public void ResetCleanupBudget() => _untilPrune = Math.Min(_untilPrune, Math.Max(8, Count));

			public void AddListener(WeakReference<Label> listener)
			{
				if (--_untilPrune == 0)
				{
					RemoveAll(static entry => !entry.TryGetTarget(out _));
					_untilPrune = Math.Max(8, Count);
				}
				Add(listener);
			}
		}

		void IFontElement.OnFontFamilyChanged(string oldValue, string newValue)
		{
		}

		void IFontElement.OnFontSizeChanged(double oldValue, double newValue)
		{
		}

		double IFontElement.FontSizeDefaultValueCreator() =>
			double.NaN;

		void IFontElement.OnFontAttributesChanged(FontAttributes oldValue, FontAttributes newValue)
		{
		}

		void ITextElement.OnTextColorPropertyChanged(Color oldValue, Color newValue)
		{
		}

		void ITextElement.OnCharacterSpacingPropertyChanged(double oldValue, double newValue)
		{
		}

		void ITextElement.OnTextTransformChanged(TextTransform oldValue, TextTransform newValue)
		{
		}

		void IFontElement.OnFontAutoScalingEnabledChanged(bool oldValue, bool newValue) { }

		internal override void ValidateGesture(IGestureRecognizer gesture)
		{
			switch (gesture)
			{
				case TapGestureRecognizer tap:
				case null:
					break;
				default:
					throw new InvalidOperationException($"{gesture.GetType().Name} is not supported on a {nameof(Span)}");

			}
		}

		void ILineHeightElement.OnLineHeightChanged(double oldValue, double newValue)
		{
		}
	}
}
