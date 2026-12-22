#nullable disable
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	static class TextElement
	{
		/// <summary>
		/// The backing store for the <see cref="ITextElement.TextColor" /> bindable property.
		/// </summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TextColorProperty =
			BindableProperty<Color>.CreateCompatible(nameof(ITextElement.TextColor), typeof(ITextElement), null,
									propertyChanged: OnTextColorPropertyChanged);

		/// <summary>
		/// The backing store for the <see cref="ITextElement.CharacterSpacing" /> bindable property.
		/// </summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CharacterSpacingProperty =
			BindableProperty<double>.CreateCompatible(nameof(ITextElement.CharacterSpacing), typeof(ITextElement), 0.0d,
				propertyChanged: OnCharacterSpacingPropertyChanged);

		static void OnTextColorPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			((ITextElement)bindable).OnTextColorPropertyChanged((Color)oldValue, (Color)newValue);
		}

		static void OnCharacterSpacingPropertyChanged(BindableObject bindable, double oldValue, double newValue)
		{
			((ITextElement)bindable).OnCharacterSpacingPropertyChanged(oldValue, newValue);
		}

		/// <summary>
		/// The backing store for the <see cref="ITextElement.TextTransform" /> bindable property.
		/// </summary>
		[BindableProperty<TextTransform>]
		public static readonly BindableProperty TextTransformProperty =
			BindableProperty<TextTransform>.CreateCompatible(nameof(ITextElement.TextTransform), typeof(ITextElement), TextTransform.Default,
							propertyChanged: OnTextTransformPropertyChanged);

		static void OnTextTransformPropertyChanged(BindableObject bindable, TextTransform oldValue, TextTransform newValue)
		{
			((ITextElement)bindable).OnTextTransformChanged(oldValue, newValue);
		}
	}
}