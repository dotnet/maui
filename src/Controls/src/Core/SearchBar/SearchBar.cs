#nullable disable
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Internals;

using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a specialized input control for entering search text with a built-in search button and cancel button.
	/// </summary>
	/// <remarks>
	/// The <see cref="SearchBar"/> provides a user interface optimized for text searches, including a search icon, 
	/// placeholder text, and optionally a cancel button. Use the <see cref="SearchCommand"/> to respond to search requests.
	/// </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
#if ANDROID
	[SearchBarHandler]
#else
	[ElementHandler(typeof(SearchBarHandler))]
#endif
	public partial class SearchBar : InputView, ITextAlignmentElement, ISearchBarController, IElementConfiguration<SearchBar>, ICommandElement, ISearchBar, ISearchBarClearButtonVisibility
	{
#if ANDROID
		internal sealed class SearchBarHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType()
			{
				if (RuntimeFeature.IsMaterial3Enabled)
					return typeof(SearchBarHandler2);

				return typeof(SearchBarHandler);
			}
		}
#endif

		/// <summary>Bindable property for <see cref="ReturnType"/>. This is a bindable property.</summary>
		[BindableProperty<ReturnType>]
		public static readonly BindableProperty ReturnTypeProperty = BindableProperty<ReturnType>.CreateCompatible(nameof(ReturnType), typeof(SearchBar), ReturnType.Search);

		/// <summary>Bindable property for <see cref="SearchCommand"/>. This is a bindable property.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty SearchCommandProperty = BindableProperty<ICommand>.CreateCompatible(
			nameof(SearchCommand), typeof(SearchBar), null,
			propertyChanging: CommandElement.OnCommandChanging, propertyChanged: CommandElement.OnCommandChanged);

		/// <summary>Bindable property for <see cref="SearchCommandParameter"/>. This is a bindable property.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty SearchCommandParameterProperty = BindableProperty<object>.CreateCompatible(
			nameof(SearchCommandParameter), typeof(SearchBar), null,
			propertyChanged: CommandElement.OnCommandParameterChanged);

		/// <summary>
		/// Bindable property for the text displayed in the search bar.
		/// This is a bindable property.
		/// </summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.TwoWay)]
		public new static readonly BindableProperty TextProperty = InputView.TextProperty;

		/// <summary>Bindable property for <see cref="CancelButtonColor"/>. This is a bindable property.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty CancelButtonColorProperty = BindableProperty<Color>.CreateCompatible(nameof(CancelButtonColor), typeof(SearchBar), default(Color));

		/// <summary>Bindable property for <see cref="ClearButtonVisibility"/>.</summary>
		[BindableProperty<ClearButtonVisibility>]
		public static readonly BindableProperty ClearButtonVisibilityProperty = BindableProperty<ClearButtonVisibility>.CreateCompatible(nameof(ClearButtonVisibility), typeof(SearchBar), ClearButtonVisibility.WhileEditing);

		/// <summary>Bindable property for <see cref="SearchIconColor"/>. This is a bindable property.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty SearchIconColorProperty = BindableProperty<Color>.CreateCompatible(nameof(SearchIconColor), typeof(SearchBar), default(Color));

		/// <summary>
		/// Bindable property for the placeholder text displayed when the search bar is empty.
		/// This is a bindable property.
		/// </summary>
		[BindableProperty<string>]
		public new static readonly BindableProperty PlaceholderProperty = InputView.PlaceholderProperty;

		/// <summary>
		/// Bindable property for the color of the placeholder text.
		/// This is a bindable property.
		/// </summary>
		[BindableProperty<Color>]
		public new static readonly BindableProperty PlaceholderColorProperty = InputView.PlaceholderColorProperty;

		/// <inheritdoc cref="InputView.FontFamilyProperty"/>
		[BindableProperty<string>]
		public new static readonly BindableProperty FontFamilyProperty = InputView.FontFamilyProperty;

		/// <inheritdoc cref="InputView.FontSizeProperty"/>
		[BindableProperty<double>]
		public new static readonly BindableProperty FontSizeProperty = InputView.FontSizeProperty;

		/// <inheritdoc cref="InputView.FontAttributesProperty"/>
		[BindableProperty<FontAttributes>]
		public new static readonly BindableProperty FontAttributesProperty = InputView.FontAttributesProperty;

		/// <inheritdoc cref="InputView.FontAutoScalingEnabledProperty"/>
		[BindableProperty<bool>]
		public new static readonly BindableProperty FontAutoScalingEnabledProperty = InputView.FontAutoScalingEnabledProperty;

		/// <summary>
		/// Backing store for the <see cref="InputView.IsTextPredictionEnabled"/> property.
		/// </summary>
		[BindableProperty<bool>]
		public static new readonly BindableProperty IsTextPredictionEnabledProperty = InputView.IsTextPredictionEnabledProperty;

		/// <inheritdoc cref="InputView.CursorPositionProperty"/>
		[BindableProperty<int>]
		public new static readonly BindableProperty CursorPositionProperty = InputView.CursorPositionProperty;

		/// <inheritdoc cref="InputView.SelectionLengthProperty"/>
		[BindableProperty<int>]
		public new static readonly BindableProperty SelectionLengthProperty = InputView.SelectionLengthProperty;

		/// <summary>Bindable property for <see cref="HorizontalTextAlignment"/>. This is a bindable property.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty HorizontalTextAlignmentProperty = TextAlignmentElement.HorizontalTextAlignmentProperty;

		/// <summary>Bindable property for <see cref="VerticalTextAlignment"/>. This is a bindable property.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty VerticalTextAlignmentProperty = TextAlignmentElement.VerticalTextAlignmentProperty;

		/// <summary>
		/// Bindable property for the color of the search text.
		/// This is a bindable property.
		/// </summary>
		[BindableProperty<Color>]
		public new static readonly BindableProperty TextColorProperty = InputView.TextColorProperty;

		/// <summary>
		/// Bindable property for the spacing between characters in the text.
		/// This is a bindable property.
		/// </summary>
		[BindableProperty<double>]
		public new static readonly BindableProperty CharacterSpacingProperty = InputView.CharacterSpacingProperty;

		readonly Lazy<PlatformConfigurationRegistry<SearchBar>> _platformConfigurationRegistry;

		/// <summary>
		/// Determines what the return key on the on-screen keyboard should look like. This is a bindable property.
		/// </summary>
		public ReturnType ReturnType
		{
			get => GetValue((BindableProperty<ReturnType>)ReturnTypeProperty);
			set => SetValue((BindableProperty<ReturnType>)ReturnTypeProperty, value);
		}

		/// <summary>
		/// Gets or sets the color of the cancel button.
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="Color"/> of the cancel button. The default is <see langword="null"/>, which uses the platform default.</value>
		/// <remarks>
		/// On iOS and Mac Catalyst, replacing the <c>CancelButtonColor</c> handler mapping with a no-op
		/// used to keep the outer cancel button hidden. The visibility mapping now runs independently,
		/// even with <see cref="Microsoft.Maui.ClearButtonVisibility.PlatformDefault"/>, so a focused
		/// search bar containing text can show the button. To hide it, set
		/// <see cref="ClearButtonVisibility"/> to <see cref="Microsoft.Maui.ClearButtonVisibility.Never"/>
		/// or customize the <c>ClearButtonVisibility</c> handler mapping.
		/// </remarks>
		public Color CancelButtonColor
		{
			get { return GetValue((BindableProperty<Color>)CancelButtonColorProperty); }
			set { SetValue((BindableProperty<Color>)CancelButtonColorProperty, value); }
		}

		/// <summary>
		/// Gets or sets when the platform's cancel and clear buttons are shown.
		/// This is a bindable property.
		/// </summary>
		/// <value>The default is <see cref="ClearButtonVisibility.WhileEditing"/>.</value>
		/// <remarks>
		/// <see cref="ClearButtonVisibility.Never"/> hides both buttons where available.
		/// <see cref="ClearButtonVisibility.WhileEditing"/> shows them only while the search bar
		/// has focus and its text is not null or empty.
		/// <para>
		/// Previously, an editable search bar containing text could show the clear icon on Android
		/// (Material 2 and Material 3) or the outer cancel button on iOS and Mac Catalyst even without
		/// focus. The default now hides those buttons in that case. On Windows, the default no longer
		/// reserves space for a dedicated delete-button column while the search bar is empty or unfocused.
		/// </para>
		/// <para>
		/// To restore the platform's previous default visibility and layout, set
		/// <see cref="ClearButtonVisibility.PlatformDefault"/> on individual controls or add the
		/// following implicit style to the application's resource dictionary. See
		/// <see cref="CancelButtonColor"/> for apps that customized the Apple color mapper.
		/// </para>
		/// </remarks>
		/// <example>
		/// <code language="xaml">
		/// &lt;Style TargetType="SearchBar"&gt;
		///     &lt;Setter Property="ClearButtonVisibility" Value="PlatformDefault" /&gt;
		/// &lt;/Style&gt;
		/// </code>
		/// </example>
		public ClearButtonVisibility ClearButtonVisibility
		{
			get => GetValue((BindableProperty<ClearButtonVisibility>)ClearButtonVisibilityProperty);
			set => SetValue((BindableProperty<ClearButtonVisibility>)ClearButtonVisibilityProperty, value);
		}

		/// <summary>
		/// Gets or sets the color of the search icon in the <see cref="SearchBar"/>.
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="Color"/> of the search icon. The default is <see langword="null"/>, which uses the platform default.</value>
		public Color SearchIconColor
		{
			get { return GetValue((BindableProperty<Color>)SearchIconColorProperty); }
			set { SetValue((BindableProperty<Color>)SearchIconColorProperty, value); }
		}

		/// <summary>
		/// Gets or sets the horizontal alignment of the text within the search bar.
		/// This is a bindable property.
		/// </summary>
		/// <value>A <see cref="TextAlignment"/> value. The default is <see cref="TextAlignment.Start"/>.</value>
		public TextAlignment HorizontalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty, value); }
		}

		/// <summary>
		/// Gets or sets the vertical alignment of the text within the search bar.
		/// This is a bindable property.
		/// </summary>
		/// <value>A <see cref="TextAlignment"/> value. The default is <see cref="TextAlignment.Start"/>.</value>
		public TextAlignment VerticalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)TextAlignmentElement.VerticalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)TextAlignmentElement.VerticalTextAlignmentProperty, value); }
		}

		/// <summary>
		/// Gets or sets the command to execute when the user performs a search.
		/// This is a bindable property.
		/// </summary>
		/// <value>An <see cref="ICommand"/> to execute. The default is <see langword="null"/>.</value>
		/// <remarks>
		/// This command is executed when the user presses the search button on the keyboard or when <see cref="OnSearchButtonPressed"/> is called.
		/// The <see cref="SearchCommandParameter"/> is passed as the command parameter.
		/// </remarks>
		public ICommand SearchCommand
		{
			get { return GetValue((BindableProperty<ICommand>)SearchCommandProperty); }
			set { SetValue((BindableProperty<ICommand>)SearchCommandProperty, value); }
		}

		/// <summary>
		/// Gets or sets the parameter to pass to the <see cref="SearchCommand"/>.
		/// This is a bindable property.
		/// </summary>
		/// <value>The parameter object. The default is <see langword="null"/>.</value>
		public object SearchCommandParameter
		{
			get { return GetValue(SearchCommandParameterProperty); }
			set { SetValue(SearchCommandParameterProperty, value); }
		}

		/// <summary>
		/// Occurs when the user finalizes the search text by pressing the search/return button on the keyboard.
		/// </summary>
		public event EventHandler SearchButtonPressed;

		/// <summary>
		/// Initializes a new instance of the <see cref="SearchBar"/> class.
		/// </summary>
		public SearchBar()
		{
			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<SearchBar>>(() => new PlatformConfigurationRegistry<SearchBar>(this));
		}

		private protected override void OnHandlerChangingCore(HandlerChangingEventArgs args)
		{
			base.OnHandlerChangingCore(args);

			if (Application.Current == null)
				return;

			if (args.NewHandler == null || args.OldHandler is not null)
				Application.Current.RequestedThemeChanged -= OnRequestedThemeChanged;
			if (args.NewHandler != null && args.OldHandler == null)
				Application.Current.RequestedThemeChanged += OnRequestedThemeChanged;
		}

		private void OnRequestedThemeChanged(object sender, AppThemeChangedEventArgs e)
		{
			OnPropertyChanged(nameof(PlaceholderColor));
			OnPropertyChanged(nameof(TextColor));
			OnPropertyChanged(nameof(CancelButtonColor));
		}

		ICommand ICommandElement.Command => SearchCommand;

		object ICommandElement.CommandParameter => SearchCommandParameter;

		protected override bool IsEnabledCore =>
			base.IsEnabledCore && CommandElement.GetCanExecute(this, SearchCommandProperty);

		void ICommandElement.CanExecuteChanged(object sender, EventArgs e) =>
			RefreshIsEnabledProperty();

		/// <summary>
		/// For internal use by the .NET MAUI platform. Raises the <see cref="SearchButtonPressed"/> event and executes the <see cref="SearchCommand"/>.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void OnSearchButtonPressed()
		{
			ICommand cmd = SearchCommand;

			if (cmd != null && !cmd.CanExecute(SearchCommandParameter))
				return;

			cmd?.Execute(SearchCommandParameter);
			SearchButtonPressed?.Invoke(this, EventArgs.Empty);
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, SearchBar> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

		void ITextAlignmentElement.OnHorizontalTextAlignmentPropertyChanged(TextAlignment oldValue, TextAlignment newValue)
		{
		}

		bool ITextInput.IsTextPredictionEnabled => IsTextPredictionEnabled;

		void ISearchBar.SearchButtonPressed()
		{
			(this as ISearchBarController).OnSearchButtonPressed();
		}

		private protected override string GetDebuggerDisplay()
		{
			var debugText = DebuggerDisplayHelpers.GetDebugText(nameof(SearchCommand), SearchCommand);
			return $"{base.GetDebuggerDisplay()}, {debugText}";
		}

		WeakCommandSubscription ICommandElement.CleanupTracker
		{
			get;
			set;
		}
	}
}
