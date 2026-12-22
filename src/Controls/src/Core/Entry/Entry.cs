#nullable disable
using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Entry is a single line text entry. It is best used for collecting small discrete pieces of information, like usernames and passwords.
	/// </summary>
#if ANDROID
	[EntryHandler]
#else
	[ElementHandler(typeof(EntryHandler))]
#endif
	public partial class Entry : InputView, ITextAlignmentElement, IEntryController, IElementConfiguration<Entry>, IEntry
	{
#if ANDROID
		internal sealed class EntryHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType()
			{
				if (RuntimeFeature.IsMaterial3Enabled)
					return typeof(EntryHandler2);

				return typeof(EntryHandler);
			}
		}
#endif

		/// <summary>
		/// Backing store for the <see cref="ReturnType"/> property.
		/// </summary>
		[BindableProperty<ReturnType>]
		public static readonly BindableProperty ReturnTypeProperty = BindableProperty<ReturnType>.CreateCompatible(nameof(ReturnType), typeof(Entry), ReturnType.Default);

		/// <summary>
		/// Backing store for the <see cref="ReturnCommand"/> property.
		/// </summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty ReturnCommandProperty = BindableProperty<ICommand>.CreateCompatible(nameof(ReturnCommand), typeof(Entry), default(ICommand));

		/// <summary>
		/// Backing store for the <see cref="ReturnCommandParameter"/> property.
		/// </summary>
		[BindableProperty<object>]
		public static readonly BindableProperty ReturnCommandParameterProperty = BindableProperty<object>.CreateCompatible(nameof(ReturnCommandParameter), typeof(Entry), default(object));

		/// <inheritdoc cref="InputView.PlaceholderProperty"/>
		[BindableProperty<string>]
		public new static readonly BindableProperty PlaceholderProperty = InputView.PlaceholderProperty;

		/// <inheritdoc cref="InputView.PlaceholderColorProperty"/>
		[BindableProperty<Microsoft.Maui.Graphics.Color>]
		public new static readonly BindableProperty PlaceholderColorProperty = InputView.PlaceholderColorProperty;

		/// <summary>
		/// Backing store for the <see cref="IsPassword"/> property.
		/// </summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsPasswordProperty = BindableProperty<bool>.CreateCompatible(nameof(IsPassword), typeof(Entry), false);

		/// <inheritdoc cref="InputView.TextProperty"/>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.TwoWay)]
		public new static readonly BindableProperty TextProperty = InputView.TextProperty;

		/// <inheritdoc cref="InputView.TextColorProperty"/>
		[BindableProperty<Microsoft.Maui.Graphics.Color>]
		public new static readonly BindableProperty TextColorProperty = InputView.TextColorProperty;

		/// <inheritdoc cref="InputView.KeyboardProperty"/>
		[BindableProperty<Keyboard>]
		public new static readonly BindableProperty KeyboardProperty = InputView.KeyboardProperty;

		/// <inheritdoc cref="InputView.CharacterSpacingProperty"/>
		[BindableProperty<double>]
		public new static readonly BindableProperty CharacterSpacingProperty = InputView.CharacterSpacingProperty;

		/// <summary>
		/// Backing store for the <see cref="HorizontalTextAlignment"/> property.
		/// </summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty HorizontalTextAlignmentProperty = TextAlignmentElement.HorizontalTextAlignmentProperty;

		/// <summary>
		/// Backing store for the <see cref="ReturnType"/> property.
		/// </summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty VerticalTextAlignmentProperty = TextAlignmentElement.VerticalTextAlignmentProperty;

		/// <inheritdoc cref="InputView.FontFamilyProperty"/>
		[BindableProperty<string>]
		public static new readonly BindableProperty FontFamilyProperty = InputView.FontFamilyProperty;

		/// <inheritdoc cref="InputView.FontSizeProperty"/>
		[BindableProperty<double>]
		public static new readonly BindableProperty FontSizeProperty = InputView.FontSizeProperty;

		/// <inheritdoc cref="InputView.FontAttributesProperty"/>
		[BindableProperty<FontAttributes>]
		public static new readonly BindableProperty FontAttributesProperty = InputView.FontAttributesProperty;

		/// <inheritdoc cref="InputView.FontAutoScalingEnabledProperty"/>
		[BindableProperty<bool>]
		public static new readonly BindableProperty FontAutoScalingEnabledProperty = InputView.FontAutoScalingEnabledProperty;

		/// <inheritdoc cref="InputView.IsTextPredictionEnabledProperty"/>
		[BindableProperty<bool>]
		public static new readonly BindableProperty IsTextPredictionEnabledProperty = InputView.IsTextPredictionEnabledProperty;

		/// <inheritdoc cref="InputView.CursorPositionProperty"/>
		[BindableProperty<int>]
		public new static readonly BindableProperty CursorPositionProperty = InputView.CursorPositionProperty;

		/// <inheritdoc cref="InputView.SelectionLengthProperty"/>
		[BindableProperty<int>]
		public new static readonly BindableProperty SelectionLengthProperty = InputView.SelectionLengthProperty;

		/// <summary>
		/// Backing store for the <see cref="ClearButtonVisibility"/> property.
		/// </summary>
		[BindableProperty<ClearButtonVisibility>]
		public static readonly BindableProperty ClearButtonVisibilityProperty = BindableProperty<ClearButtonVisibility>.CreateCompatible(nameof(ClearButtonVisibility), typeof(Entry), ClearButtonVisibility.Never);

		readonly Lazy<PlatformConfigurationRegistry<Entry>> _platformConfigurationRegistry;

		/// <summary>
		/// Creates a new <see cref="Entry"/> object with default values.
		/// </summary>
		public Entry()
		{
			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<Entry>>(() => new PlatformConfigurationRegistry<Entry>(this));
		}

		/// <summary>
		/// Gets or sets the horizontal text alignment. This is a bindable property.
		/// </summary>
		public TextAlignment HorizontalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty, value); }
		}

		/// <summary>
		/// Gets or sets the vertical text alignment. This is a bindable property.
		/// </summary>
		public TextAlignment VerticalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)TextAlignmentElement.VerticalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)TextAlignmentElement.VerticalTextAlignmentProperty, value); }
		}

		/// <summary>
		/// Gets or sets a value that indicates if the entry should visually obscure typed text.
		/// Value is <see langword="true" /> if the element is a password box; otherwise, <see langword="false" />. Default value is <see langword="false" />.
		/// This is a bindable property.
		/// </summary>
		/// <remarks>Toggling this value does not reset the contents of the entry, therefore it is advisable to be careful about setting <see cref="IsPassword"/> to false, as it may contain sensitive information.</remarks>
		public bool IsPassword
		{
			get { return GetValue((BindableProperty<bool>)IsPasswordProperty); }
			set { SetValue((BindableProperty<bool>)IsPasswordProperty, value); }
		}

		/// <summary>
		/// Determines what the return key on the on-screen keyboard should look like. This is a bindable property.
		/// </summary>
		public ReturnType ReturnType
		{
			get => GetValue((BindableProperty<ReturnType>)ReturnTypeProperty);
			set => SetValue((BindableProperty<ReturnType>)ReturnTypeProperty, value);
		}

		/// <summary>
		/// Gets or sets the command to run when the user presses the return key, either physically or on the on-screen keyboard.
		/// This is a bindable property.
		/// </summary>
		public ICommand ReturnCommand
		{
			get => GetValue((BindableProperty<ICommand>)ReturnCommandProperty);
			set => SetValue((BindableProperty<ICommand>)ReturnCommandProperty, value);
		}

		/// <summary>
		/// Gets or sets the parameter object for the <see cref="ReturnCommand" /> that can be used to provide extra information.
		/// This is a bindable property.
		/// </summary>
		public object ReturnCommandParameter
		{
			get => GetValue(ReturnCommandParameterProperty);
			set => SetValue(ReturnCommandParameterProperty, value);
		}

		/// <summary>
		/// Determines the behavior of the clear text button on this entry. This is a bindable property.
		/// </summary>
		public ClearButtonVisibility ClearButtonVisibility
		{
			get => GetValue((BindableProperty<ClearButtonVisibility>)ClearButtonVisibilityProperty);
			set => SetValue((BindableProperty<ClearButtonVisibility>)ClearButtonVisibilityProperty, value);
		}

		/// <summary>
		/// Occurs when the user finalizes the text in an entry with the return key.
		/// </summary>
		public event EventHandler Completed;

		/// <summary>
		/// Internal method to trigger <see cref="Completed"/> and <see cref="ReturnCommand"/>.
		/// Should not be called manually outside of .NET MAUI.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendCompleted()
		{
			if (IsEnabled)
			{
				Completed?.Invoke(this, EventArgs.Empty);

				if (ReturnCommand != null && ReturnCommand.CanExecute(ReturnCommandParameter))
				{
					ReturnCommand.Execute(ReturnCommandParameter);
				}
			}
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, Entry> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

		void ITextAlignmentElement.OnHorizontalTextAlignmentPropertyChanged(TextAlignment oldValue, TextAlignment newValue)
		{
		}

		void IEntry.Completed()
		{
			(this as IEntryController).SendCompleted();
		}

		internal override bool TrySetValue(string text)
		{
			Text = text;
			return true;
		}
	}
}
