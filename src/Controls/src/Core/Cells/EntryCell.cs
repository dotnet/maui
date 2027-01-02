#nullable disable
using System;
using System.ComponentModel;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>A <see cref="Microsoft.Maui.Controls.Cell"/> with a label and a single line text entry field.</summary>
	[Obsolete("The controls which use EntryCell (ListView and TableView) are obsolete. Please use CollectionView instead.")]
#if WINDOWS || ANDROID || IOS || MACCATALYST
#pragma warning disable CS0618 // Type or member is obsolete
	[ElementHandler(typeof(Handlers.Compatibility.EntryCellRenderer))]
#pragma warning restore CS0618 // Type or member is obsolete
#endif
#if WINDOWS
	[WinRT.GeneratedBindableCustomProperty(["AutomationId", "IsEnabled", "Text", "HorizontalTextAlignment", "Placeholder", "Keyboard", "Label", "LabelColor"], [])]
#endif
	public partial class EntryCell : Cell, ITextAlignmentElement, IEntryCellController, ITextAlignment
	{
		/// <summary>Bindable property for <see cref="Text"/>.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty TextProperty = BindableProperty<string>.CreateCompatible(nameof(Text), typeof(EntryCell), null, BindingMode.TwoWay);

		/// <summary>Bindable property for <see cref="Label"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty LabelProperty = BindableProperty<string>.CreateCompatible(nameof(Label), typeof(EntryCell), null);

		/// <summary>Bindable property for <see cref="Placeholder"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty PlaceholderProperty = BindableProperty<string>.CreateCompatible(nameof(Placeholder), typeof(EntryCell), null);

		/// <summary>Bindable property for <see cref="LabelColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty LabelColorProperty = BindableProperty<Color>.CreateCompatible(nameof(LabelColor), typeof(EntryCell), null);

		/// <summary>Bindable property for <see cref="Keyboard"/>.</summary>
		[BindableProperty<Keyboard>]
		public static readonly BindableProperty KeyboardProperty = BindableProperty<Keyboard>.CreateCompatible(nameof(Keyboard), typeof(EntryCell), Keyboard.Default);

		/// <summary>Bindable property for <see cref="HorizontalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty HorizontalTextAlignmentProperty = TextAlignmentElement.HorizontalTextAlignmentProperty;

		/// <summary>Bindable property for <see cref="VerticalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty VerticalTextAlignmentProperty = TextAlignmentElement.VerticalTextAlignmentProperty;

		/// <summary>Gets or sets the horizontal alignement of the Text property. This is a bindable property.</summary>
		public TextAlignment HorizontalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty, value); }
		}

		/// <summary>Gets or sets the vertical alignment of the Text property. This is a bindable property.</summary>
		public TextAlignment VerticalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)TextAlignmentElement.VerticalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)TextAlignmentElement.VerticalTextAlignmentProperty, value); }
		}

		/// <summary>Gets or sets the Keyboard to display while editing the EntryCell. This is a bindable property.</summary>
		[System.ComponentModel.TypeConverter(typeof(Converters.KeyboardTypeConverter))]
		public Keyboard Keyboard
		{
			get { return GetValue((BindableProperty<Keyboard>)KeyboardProperty); }
			set { SetValue((BindableProperty<Keyboard>)KeyboardProperty, value); }
		}

		/// <summary>Gets or sets the fixed text presented next to the Entry in the EntryCell. This is a bindable property.</summary>
		public string Label
		{
			get { return GetValue((BindableProperty<string>)LabelProperty); }
			set { SetValue((BindableProperty<string>)LabelProperty, value); }
		}

		/// <summary>Gets or sets the Color used for rendering the Label property. This is a bindable property.</summary>
		public Color LabelColor
		{
			get { return GetValue((BindableProperty<Color>)LabelColorProperty); }
			set { SetValue((BindableProperty<Color>)LabelColorProperty, value); }
		}

		/// <summary>Gets or sets the placeholder text displayed in the Entry when the Text is null or empty. This is a bindable property.</summary>
		public string Placeholder
		{
			get { return GetValue((BindableProperty<string>)PlaceholderProperty); }
			set { SetValue((BindableProperty<string>)PlaceholderProperty, value); }
		}

		/// <summary>Gets or sets the content of the Entry of the EntryCell. This is a bindable property.</summary>
		public string Text
		{
			get { return GetValue((BindableProperty<string>)TextProperty); }
			set { SetValue((BindableProperty<string>)TextProperty, value); }
		}

		public event EventHandler Completed;

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendCompleted()
			=> Completed?.Invoke(this, EventArgs.Empty);

		void ITextAlignmentElement.OnHorizontalTextAlignmentPropertyChanged(TextAlignment oldValue, TextAlignment newValue)
		{
		}
	}
}