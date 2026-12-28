#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Handlers;
using static Microsoft.Maui.Controls.VisualElement;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Provides search functionality in a <see cref="Shell"/> application.
	/// </summary>
	public class SearchHandler : BindableObject, ISearchHandlerController, IPlaceholderElement, IFontElement, ITextElement, ITextAlignmentElement, IPlaceholder, ITextStyle
	{
		internal DataFlowDirection DataFlowDirection { get; set; }

		/// <summary>Initializes a new instance of the <see cref="SearchHandler"/> class.</summary>
		public SearchHandler()
		{
			// Only apps that create a search handler need the platform search UI.
#if ANDROID
			Platform.Compatibility.ShellToolbarTracker.SearchViewFactory ??=
				static (context, shellContext) => new Platform.Compatibility.ShellSearchView(context, shellContext);
#elif IOS || MACCATALYST
			Platform.Compatibility.ShellPageRendererTracker.SearchHandlerAppearanceTrackerFactory ??=
				static (searchBar, searchHandler, fontManager) => new Platform.Compatibility.SearchHandlerAppearanceTracker(searchBar, searchHandler, fontManager);
#endif
		}

		// The shared character-spacing helpers require ITextStyle, which also requires a Font property.
		Font ITextStyle.Font => this.ToFont();

		/// <summary>Bindable property key for <see cref="IsFocused"/>.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static readonly BindablePropertyKey IsFocusedPropertyKey = BindableProperty<bool>.CreateReadOnlyCompatible(nameof(IsFocused),
			typeof(VisualElement), default(bool), propertyChanged: OnIsFocusedPropertyChanged);

		public event EventHandler<EventArgs> Focused;
		public event EventHandler<EventArgs> Unfocused;

		internal event EventHandler<EventArgs> ShowSoftInputRequested;
		internal event EventHandler<EventArgs> HideSoftInputRequested;

		/// <summary>Bindable property for <see cref="IsFocused"/>.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty IsFocusedProperty = IsFocusedPropertyKey.BindableProperty;

		/// <summary>Gets a value indicating whether this search handler currently has focus. This is a bindable property.</summary>
		public bool IsFocused
		{
			get { return GetValue((BindableProperty<bool>)IsFocusedProperty); }
		}

		static void OnIsFocusedPropertyChanged(BindableObject bindable, bool oldvalue, bool newvalue)
		{
			var element = (SearchHandler)bindable;

			if (element == null)
			{
				return;
			}

			var isFocused = newvalue;
			if (isFocused)
			{
				element.Focused?.Invoke(element, new EventArgs());
				element.OnFocused();
			}
			else
			{
				element.Unfocused?.Invoke(element, new EventArgs());
				element.OnUnfocus();
			}
		}

		/// <summary>Sets the value of the <see cref="IsFocused"/> property. For internal use by platform renderers.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SetIsFocused(bool value)
		{
			SetValue(IsFocusedPropertyKey, BooleanBoxes.Box(value), specificity: SetterSpecificity.FromHandler);
		}
		[EditorBrowsable(EditorBrowsableState.Never)]
		public event EventHandler<FocusRequestArgs> FocusChangeRequested;

		/// <summary>Sets focus to the search handler, causing the input field to become the current focus.</summary>
		/// <returns><see langword="true"/> if the search handler gained focus; otherwise, <see langword="false"/>.</returns>
		public bool Focus()
		{
			if (IsFocused)
				return true;

			if (FocusChangeRequested == null)
				return false;

			var arg = new FocusRequestArgs { Focus = true };
			FocusChangeRequested(this, arg);
			return arg.Result;
		}

		/// <summary>Removes focus from the search handler.</summary>
		public void Unfocus()
		{
			if (!IsFocused)
				return;

			FocusChangeRequested?.Invoke(this, new FocusRequestArgs());
		}

		public void ShowSoftInputAsync()
		{
			ShowSoftInputRequested?.Invoke(this, new EventArgs());
		}

		public void HideSoftInputAsync()
		{
			HideSoftInputRequested?.Invoke(this, new EventArgs());
		}

		protected virtual void OnFocused()
		{

		}

		protected virtual void OnUnfocus()
		{

		}

		/// <summary>Bindable property for <see cref="Keyboard"/>.</summary>
		[BindableProperty<Keyboard>]
		public static readonly BindableProperty KeyboardProperty = BindableProperty<Keyboard>.CreateCompatible(nameof(Keyboard), typeof(SearchHandler), Keyboard.Default, coerceValue: (o, v) => v ?? Keyboard.Default);

		/// <summary>Gets or sets the keyboard type for the search input. This is a bindable property.</summary>
		public Keyboard Keyboard
		{
			get { return GetValue((BindableProperty<Keyboard>)KeyboardProperty); }
			set { SetValue((BindableProperty<Keyboard>)KeyboardProperty, value); }
		}

		/// <summary>Bindable property for <see cref="HorizontalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty HorizontalTextAlignmentProperty = TextAlignmentElement.HorizontalTextAlignmentProperty;

		/// <summary>Bindable property for <see cref="VerticalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty VerticalTextAlignmentProperty = TextAlignmentElement.VerticalTextAlignmentProperty;

		void ITextAlignmentElement.OnHorizontalTextAlignmentPropertyChanged(TextAlignment oldValue, TextAlignment newValue)
		{
		}

		/// <summary>Gets or sets the horizontal alignment of the search text. This is a bindable property.</summary>
		public TextAlignment HorizontalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)TextAlignmentElement.HorizontalTextAlignmentProperty, value); }
		}

		/// <summary>Gets or sets the vertical alignment of the search text. This is a bindable property.</summary>
		public TextAlignment VerticalTextAlignment
		{
			get { return GetValue((BindableProperty<TextAlignment>)TextAlignmentElement.VerticalTextAlignmentProperty); }
			set { SetValue((BindableProperty<TextAlignment>)TextAlignmentElement.VerticalTextAlignmentProperty, value); }
		}

		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TextColorProperty = TextElement.TextColorProperty;

		/// <summary>Bindable property for <see cref="CharacterSpacing"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CharacterSpacingProperty = TextElement.CharacterSpacingProperty;

		/// <summary>Gets or sets the color of the search text. This is a bindable property.</summary>
		public Color TextColor
		{
			get { return GetValue((BindableProperty<Color>)TextElement.TextColorProperty); }
			set { SetValue((BindableProperty<Color>)TextElement.TextColorProperty, value); }
		}

		/// <summary>Bindable property for <see cref="CancelButtonColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty CancelButtonColorProperty = BindableProperty<Color>.CreateCompatible(nameof(CancelButtonColor), typeof(SearchHandler), default(Color));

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

		/// <summary>Bindable property for <see cref="Placeholder"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty PlaceholderProperty = PlaceholderElement.PlaceholderProperty;

		/// <summary>Bindable property for <see cref="PlaceholderColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty PlaceholderColorProperty = PlaceholderElement.PlaceholderColorProperty;

		/// <summary>Bindable property for <see cref="TextTransform"/>.</summary>
		[BindableProperty<TextTransform>]
		public static readonly BindableProperty TextTransformProperty = TextElement.TextTransformProperty;

		/// <summary>Gets or sets the text transformation applied to the search text. This is a bindable property.</summary>
		public TextTransform TextTransform
		{
			get => GetValue((BindableProperty<TextTransform>)TextTransformProperty);
			set => SetValue((BindableProperty<TextTransform>)TextTransformProperty, value);
		}

		void ITextElement.OnTextTransformChanged(TextTransform oldValue, TextTransform newValue)
		{
		}

		/// <summary>Returns the transformed text using the specified <see cref="TextTransform"/>.</summary>
		public virtual string UpdateFormsText(string source, TextTransform textTransform)
			=> TextTransformUtilities.GetTransformedText(source, textTransform);

		/// <summary>Gets or sets the color of the cancel button. This is a bindable property.</summary>
		public Color CancelButtonColor
		{
			get { return GetValue((BindableProperty<Color>)CancelButtonColorProperty); }
			set { SetValue((BindableProperty<Color>)CancelButtonColorProperty, value); }
		}


		/// <summary>Gets or sets the font attributes for the search text. This is a bindable property.</summary>
		public FontAttributes FontAttributes
		{
			get { return GetValue((BindableProperty<FontAttributes>)FontAttributesProperty); }
			set { SetValue((BindableProperty<FontAttributes>)FontAttributesProperty, value); }
		}

		/// <summary>Gets or sets the font family for the search text. This is a bindable property.</summary>
		public string FontFamily
		{
			get { return GetValue((BindableProperty<string>)FontFamilyProperty); }
			set { SetValue((BindableProperty<string>)FontFamilyProperty, value); }
		}

		/// <summary>Gets or sets the character spacing for the search text. This is a bindable property.</summary>
		public double CharacterSpacing
		{
			get { return GetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty); }
			set { SetValue((BindableProperty<double>)TextElement.CharacterSpacingProperty, value); }
		}

		/// <summary>Gets or sets the font size for the search text. This is a bindable property.</summary>
		[System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
		public double FontSize
		{
			get { return GetValue((BindableProperty<double>)FontSizeProperty); }
			set { SetValue((BindableProperty<double>)FontSizeProperty, value); }
		}

		public bool FontAutoScalingEnabled
		{
			get => GetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty);
			set => SetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty, value);
		}

		void IFontElement.OnFontFamilyChanged(string oldValue, string newValue)
		{
		}

		void IFontElement.OnFontSizeChanged(double oldValue, double newValue)
		{
		}

		void IFontElement.OnFontAutoScalingEnabledChanged(bool oldValue, bool newValue)
		{
		}

		double IFontElement.FontSizeDefaultValueCreator() =>
			Application.Current.GetDefaultFontSize();

		void IFontElement.OnFontAttributesChanged(FontAttributes oldValue, FontAttributes newValue)
		{
		}

		/// <summary>Gets or sets the color of the placeholder text. This is a bindable property.</summary>
		public Color PlaceholderColor
		{
			get => GetValue((BindableProperty<Color>)PlaceholderElement.PlaceholderColorProperty);
			set => SetValue((BindableProperty<Color>)PlaceholderElement.PlaceholderColorProperty, value);
		}

		/// <summary>Gets or sets the text displayed when the search box is empty. This is a bindable property.</summary>
		public string Placeholder
		{
			get => GetValue((BindableProperty<string>)PlaceholderElement.PlaceholderProperty);
			set => SetValue((BindableProperty<string>)PlaceholderElement.PlaceholderProperty, value);
		}

		/// <summary>Bindable property for <see cref="BackgroundColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BackgroundColorProperty = BindableProperty<Color>.CreateCompatible(nameof(BackgroundColor), typeof(SearchHandler), null);

		/// <summary>Gets or sets the background color of the search box. This is a bindable property.</summary>
		public Color BackgroundColor
		{
			get { return GetValue((BindableProperty<Color>)BackgroundColorProperty); }
			set { SetValue((BindableProperty<Color>)BackgroundColorProperty, value); }
		}

		event EventHandler<ListProxyChangedEventArgs> ISearchHandlerController.ListProxyChanged
		{
			add { _listProxyChanged += value; }
			remove { _listProxyChanged -= value; }
		}

		event EventHandler<ListProxyChangedEventArgs> _listProxyChanged;

		IReadOnlyList<object> ISearchHandlerController.ListProxy => ListProxy;

		ListProxy ListProxy
		{
			get { return _listProxy; }
			set
			{
				if (_listProxy == value)
					return;
				var oldProxy = _listProxy;
				_listProxy = value;
				_listProxyChanged?.Invoke(this, new ListProxyChangedEventArgs(oldProxy, value));
			}
		}

		void ISearchHandlerController.ClearPlaceholderClicked()
		{
			OnClearPlaceholderClicked();
		}

		void ISearchHandlerController.ItemSelected(object obj)
		{
			OnItemSelected(obj);
			SetValue(SelectedItemPropertyKey, obj, specificity: SetterSpecificity.FromHandler);
			if (!(DeviceInfo.Platform == DevicePlatform.WinUI))
			{
				// For WinUI the query is confirmed in the QuerySubmitted event, 
				// so we don't want to call OnQueryConfirmed here as it would cause the command to execute twice
				OnQueryConfirmed();
			}
		}

		void ISearchHandlerController.QueryConfirmed()
		{
			OnQueryConfirmed();
		}

		/// <summary>Bindable property for <see cref="AutomationId"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty AutomationIdProperty = BindableProperty<string>.CreateCompatible(nameof(AutomationId), typeof(SearchHandler), null);

		/// <summary>Bindable property for <see cref="ClearIconHelpText"/>.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty ClearIconHelpTextProperty =
			BindableProperty<string>.CreateCompatible(nameof(ClearIconHelpText), typeof(SearchHandler), null, BindingMode.OneTime,
				propertyChanged: (b, o, n) => ((SearchHandler)b).UpdateAutomationProperties());

		/// <summary>Bindable property for <see cref="ClearIconName"/>.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty ClearIconNameProperty =
			BindableProperty<string>.CreateCompatible(nameof(ClearIconName), typeof(SearchHandler), null, BindingMode.OneTime,
				propertyChanged: (b, o, n) => ((SearchHandler)b).UpdateAutomationProperties());

		/// <summary>Bindable property for <see cref="ClearIcon"/>.</summary>
		[BindableProperty<ImageSource>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty ClearIconProperty =
			BindableProperty<ImageSource>.CreateCompatible(nameof(ClearIcon), typeof(SearchHandler), null, BindingMode.OneTime);

		/// <summary>Bindable property for <see cref="ClearPlaceholderCommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty ClearPlaceholderCommandParameterProperty =
			BindableProperty<object>.CreateCompatible(nameof(ClearPlaceholderCommandParameter), typeof(SearchHandler), null,
				propertyChanged: OnClearPlaceholderCommandParameterChanged);

		/// <summary>Bindable property for <see cref="ClearPlaceholderCommand"/>.</summary>
		[BindableProperty<ICommand>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty ClearPlaceholderCommandProperty =
			BindableProperty<ICommand>.CreateCompatible(nameof(ClearPlaceholderCommand), typeof(SearchHandler), null, BindingMode.OneTime,
				propertyChanged: OnClearPlaceholderCommandChanged);

		/// <summary>Bindable property for <see cref="ClearPlaceholderEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty ClearPlaceholderEnabledProperty =
			BindableProperty<bool>.CreateCompatible(nameof(ClearPlaceholderEnabled), typeof(SearchHandler), false);

		/// <summary>Bindable property for <see cref="ClearPlaceholderHelpText"/>.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty ClearPlaceholderHelpTextProperty =
			BindableProperty<string>.CreateCompatible(nameof(ClearPlaceholderHelpText), typeof(SearchHandler), null, BindingMode.OneTime,
				propertyChanged: (b, o, n) => ((SearchHandler)b).UpdateAutomationProperties());

		/// <summary>Bindable property for <see cref="ClearPlaceholderIcon"/>.</summary>
		[BindableProperty<ImageSource>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty ClearPlaceholderIconProperty =
			BindableProperty<ImageSource>.CreateCompatible(nameof(ClearPlaceholderIcon), typeof(SearchHandler), null, BindingMode.OneTime,
				propertyChanged: (b, o, n) => ((SearchHandler)b).UpdateAutomationProperties());

		/// <summary>Bindable property for <see cref="ClearPlaceholderName"/>.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty ClearPlaceholderNameProperty =
			BindableProperty<string>.CreateCompatible(nameof(ClearPlaceholderName), typeof(SearchHandler), null, BindingMode.OneTime,
				propertyChanged: (b, o, n) => ((SearchHandler)b).UpdateAutomationProperties());

		/// <summary>Bindable property for <see cref="CommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty CommandParameterProperty =
			BindableProperty<object>.CreateCompatible(nameof(CommandParameter), typeof(SearchHandler), null,
				propertyChanged: OnCommandParameterChanged);

		/// <summary>Bindable property for <see cref="Command"/>.</summary>
		[BindableProperty<ICommand>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty CommandProperty =
			BindableProperty<ICommand>.CreateCompatible(nameof(Command), typeof(SearchHandler), null, BindingMode.OneTime,
				propertyChanged: OnCommandChanged);

#pragma warning disable CS0618
		/// <summary>Bindable property for <see cref="DisplayMemberName"/>.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty DisplayMemberNameProperty =
			BindableProperty<string>.CreateCompatible(nameof(DisplayMemberName), typeof(SearchHandler), null, BindingMode.OneTime);
#pragma warning restore CS0618

		/// <summary>Bindable property for <see cref="IsSearchEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsSearchEnabledProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsSearchEnabled), typeof(SearchHandler), true, BindingMode.OneWay);

		/// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
		[BindableProperty<IEnumerable>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty ItemsSourceProperty =
			BindableProperty<IEnumerable>.CreateCompatible(nameof(ItemsSource), typeof(SearchHandler), null, BindingMode.OneTime,
				propertyChanged: OnItemsSourceChanged);

		/// <summary>Bindable property for <see cref="ItemTemplate"/>.</summary>
		[BindableProperty<DataTemplate>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty ItemTemplateProperty =
			BindableProperty<DataTemplate>.CreateCompatible(nameof(ItemTemplate), typeof(SearchHandler), null, BindingMode.OneTime);

		/// <summary>Bindable property for <see cref="QueryIconHelpText"/>.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty QueryIconHelpTextProperty =
			BindableProperty<string>.CreateCompatible(nameof(QueryIconHelpText), typeof(SearchHandler), null, BindingMode.OneTime,
				propertyChanged: (b, o, n) => ((SearchHandler)b).UpdateAutomationProperties());

		/// <summary>Bindable property for <see cref="QueryIconName"/>.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty QueryIconNameProperty =
			BindableProperty<string>.CreateCompatible(nameof(QueryIconName), typeof(SearchHandler), null, BindingMode.OneTime,
				propertyChanged: (b, o, n) => ((SearchHandler)b).UpdateAutomationProperties());

		/// <summary>Bindable property for <see cref="QueryIcon"/>.</summary>
		[BindableProperty<ImageSource>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty QueryIconProperty =
			BindableProperty<ImageSource>.CreateCompatible(nameof(QueryIcon), typeof(SearchHandler), null, BindingMode.OneTime,
				propertyChanged: (b, o, n) => ((SearchHandler)b).UpdateAutomationProperties());

		/// <summary>Bindable property for <see cref="Query"/>.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty QueryProperty =
			BindableProperty<string>.CreateCompatible(nameof(Query), typeof(SearchHandler), null, BindingMode.TwoWay,
				propertyChanged: OnQueryChanged);

		/// <summary>Bindable property for <see cref="SearchBoxVisibility"/>.</summary>
		[BindableProperty<SearchBoxVisibility>]
		public static readonly BindableProperty SearchBoxVisibilityProperty =
			BindableProperty<SearchBoxVisibility>.CreateCompatible(nameof(SearchBoxVisibility), typeof(SearchHandler), SearchBoxVisibility.Expanded, BindingMode.OneWay);

		static readonly BindablePropertyKey SelectedItemPropertyKey =
			BindableProperty.CreateReadOnly(nameof(SelectedItem), typeof(object), typeof(SearchHandler), null, BindingMode.OneWayToSource);

		/// <summary>Bindable property for <see cref="SelectedItem"/>.</summary>
		public static BindableProperty SelectedItemProperty = SelectedItemPropertyKey.BindableProperty;

		/// <summary>Bindable property for <see cref="ShowsResults"/>.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty ShowsResultsProperty =
			BindableProperty<bool>.CreateCompatible(nameof(ShowsResults), typeof(SearchHandler), false, BindingMode.OneTime);

		private ListProxy _listProxy;

		public string AutomationId
		{
			get { return GetValue((BindableProperty<string>)AutomationIdProperty); }
			set { SetValue((BindableProperty<string>)AutomationIdProperty, value); }
		}

		/// <summary>Gets or sets the icon displayed for the clear button. This is a bindable property.</summary>
		public ImageSource ClearIcon
		{
			get { return GetValue((BindableProperty<ImageSource>)ClearIconProperty); }
			set { SetValue((BindableProperty<ImageSource>)ClearIconProperty, value); }
		}

		/// <summary>Gets or sets the accessibility help text for the clear icon. This is a bindable property.</summary>
		public string ClearIconHelpText
		{
			get { return GetValue((BindableProperty<string>)ClearIconHelpTextProperty); }
			set { SetValue((BindableProperty<string>)ClearIconHelpTextProperty, value); }
		}

		/// <summary>Gets or sets the accessibility name for the clear icon. This is a bindable property.</summary>
		public string ClearIconName
		{
			get { return GetValue((BindableProperty<string>)ClearIconNameProperty); }
			set { SetValue((BindableProperty<string>)ClearIconNameProperty, value); }
		}

		/// <summary>Gets or sets the command invoked when the clear placeholder button is pressed. This is a bindable property.</summary>
		public ICommand ClearPlaceholderCommand
		{
			get { return GetValue((BindableProperty<ICommand>)ClearPlaceholderCommandProperty); }
			set { SetValue((BindableProperty<ICommand>)ClearPlaceholderCommandProperty, value); }
		}

		/// <summary>Gets or sets the parameter passed to <see cref="ClearPlaceholderCommand"/>. This is a bindable property.</summary>
		public object ClearPlaceholderCommandParameter
		{
			get { return GetValue(ClearPlaceholderCommandParameterProperty); }
			set { SetValue(ClearPlaceholderCommandParameterProperty, value); }
		}

		/// <summary>Gets or sets a value indicating whether the clear placeholder button is enabled. This is a bindable property.</summary>
		public bool ClearPlaceholderEnabled
		{
			get { return GetValue((BindableProperty<bool>)ClearPlaceholderEnabledProperty); }
			set { SetValue((BindableProperty<bool>)ClearPlaceholderEnabledProperty, value); }
		}

		/// <summary>Gets or sets the accessibility help text for the clear placeholder icon. This is a bindable property.</summary>
		public string ClearPlaceholderHelpText
		{
			get { return GetValue((BindableProperty<string>)ClearPlaceholderHelpTextProperty); }
			set { SetValue((BindableProperty<string>)ClearPlaceholderHelpTextProperty, value); }
		}

		/// <summary>Gets or sets the icon displayed for the clear placeholder button. This is a bindable property.</summary>
		public ImageSource ClearPlaceholderIcon
		{
			get { return GetValue((BindableProperty<ImageSource>)ClearPlaceholderIconProperty); }
			set { SetValue((BindableProperty<ImageSource>)ClearPlaceholderIconProperty, value); }
		}

		/// <summary>Gets or sets the accessibility name for the clear placeholder icon. This is a bindable property.</summary>
		public string ClearPlaceholderName
		{
			get { return GetValue((BindableProperty<string>)ClearPlaceholderNameProperty); }
			set { SetValue((BindableProperty<string>)ClearPlaceholderNameProperty, value); }
		}

		/// <summary>Gets or sets the command invoked when the search query is confirmed. This is a bindable property.</summary>
		public ICommand Command
		{
			get { return GetValue((BindableProperty<ICommand>)CommandProperty); }
			set { SetValue((BindableProperty<ICommand>)CommandProperty, value); }
		}

		/// <summary>Gets or sets the parameter passed to <see cref="Command"/>. This is a bindable property.</summary>
		public object CommandParameter
		{
			get { return (object)GetValue(CommandParameterProperty); }
			set { SetValue(CommandParameterProperty, value); }
		}

		/// <summary>Gets or sets the name of the property to display for search results. This is a bindable property.</summary>
		[Obsolete("Use ItemTemplate instead.")]
		public string DisplayMemberName
		{
			get { return GetValue((BindableProperty<string>)DisplayMemberNameProperty); }
			set { SetValue((BindableProperty<string>)DisplayMemberNameProperty, value); }
		}

		/// <summary>Gets or sets a value indicating whether search is enabled. This is a bindable property.</summary>
		public bool IsSearchEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsSearchEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsSearchEnabledProperty, value); }
		}

		/// <summary>Gets or sets the collection of items to display as search suggestions. This is a bindable property.</summary>
		public IEnumerable ItemsSource
		{
			get { return GetValue((BindableProperty<IEnumerable>)ItemsSourceProperty); }
			set { SetValue((BindableProperty<IEnumerable>)ItemsSourceProperty, value); }
		}

		/// <summary>Gets or sets the template for displaying search result items. This is a bindable property.</summary>
		public DataTemplate ItemTemplate
		{
			get { return GetValue((BindableProperty<DataTemplate>)ItemTemplateProperty); }
			set { SetValue((BindableProperty<DataTemplate>)ItemTemplateProperty, value); }
		}

		/// <summary>Gets or sets the current search query text. This is a bindable property.</summary>
		public string Query
		{
			get { return GetValue((BindableProperty<string>)QueryProperty); }
			set { SetValue((BindableProperty<string>)QueryProperty, value); }
		}

		/// <summary>Gets or sets the icon displayed for the search query. This is a bindable property.</summary>
		public ImageSource QueryIcon
		{
			get { return GetValue((BindableProperty<ImageSource>)QueryIconProperty); }
			set { SetValue((BindableProperty<ImageSource>)QueryIconProperty, value); }
		}

		/// <summary>Gets or sets the accessibility help text for the query icon. This is a bindable property.</summary>
		public string QueryIconHelpText
		{
			get { return GetValue((BindableProperty<string>)QueryIconHelpTextProperty); }
			set { SetValue((BindableProperty<string>)QueryIconHelpTextProperty, value); }
		}

		/// <summary>Gets or sets the accessibility name for the query icon. This is a bindable property.</summary>
		public string QueryIconName
		{
			get { return GetValue((BindableProperty<string>)QueryIconNameProperty); }
			set { SetValue((BindableProperty<string>)QueryIconNameProperty, value); }
		}

		/// <summary>Gets or sets the visibility mode of the search box. This is a bindable property.</summary>
		public SearchBoxVisibility SearchBoxVisibility
		{
			get { return GetValue((BindableProperty<SearchBoxVisibility>)SearchBoxVisibilityProperty); }
			set { SetValue((BindableProperty<SearchBoxVisibility>)SearchBoxVisibilityProperty, value); }
		}

		/// <summary>Gets the currently selected search result item. This is a bindable property.</summary>
		public object SelectedItem => GetValue(SelectedItemProperty);

		/// <summary>Gets or sets a value indicating whether search results are displayed. This is a bindable property.</summary>
		public bool ShowsResults
		{
			get { return GetValue((BindableProperty<bool>)ShowsResultsProperty); }
			set { SetValue((BindableProperty<bool>)ShowsResultsProperty, value); }
		}

		bool ClearPlaceholderEnabledCore { set => SetValue((BindableProperty<bool>)ClearPlaceholderEnabledProperty, value); }

		bool IsSearchEnabledCore { set => SetValue((BindableProperty<bool>)IsSearchEnabledProperty, value); }

		protected virtual void OnClearPlaceholderClicked()
		{
			var command = ClearPlaceholderCommand;
			var commandParameter = ClearPlaceholderCommandParameter;
			if (command != null && command.CanExecute(commandParameter))
			{
				command.Execute(commandParameter);
			}
		}

		protected virtual void OnItemSelected(object item)
		{
		}

		protected virtual void OnQueryChanged(string oldValue, string newValue)
		{
		}

		protected virtual void OnQueryConfirmed()
		{
			var command = Command;
			var commandParameter = CommandParameter;
			if (command?.CanExecute(commandParameter) == true)
			{
				command.Execute(commandParameter);
			}
		}

		static void OnClearPlaceholderCommandChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var self = (SearchHandler)bindable;
			var oldCommand = (ICommand)oldValue;
			var newCommand = (ICommand)newValue;
			self.OnClearPlaceholderCommandChanged(oldCommand, newCommand);
		}

		static void OnClearPlaceholderCommandParameterChanged(BindableObject bindable, object oldValue, object newValue)
		{
			((SearchHandler)bindable).OnClearPlaceholderCommandParameterChanged();
		}

		static void OnCommandChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var self = (SearchHandler)bindable;
			var oldCommand = (ICommand)oldValue;
			var newCommand = (ICommand)newValue;
			self.OnCommandChanged(oldCommand, newCommand);
		}

		static void OnCommandParameterChanged(BindableObject bindable, object oldValue, object newValue)
		{
			((SearchHandler)bindable).OnCommandParameterChanged();
		}

		void ITextElement.OnCharacterSpacingPropertyChanged(double oldValue, double newValue)
		{

		}

		void ITextElement.OnTextColorPropertyChanged(Color oldValue, Color newValue)
		{

		}

		static void OnItemsSourceChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var self = (SearchHandler)bindable;
			if (newValue == null)
				self.ListProxy = null;
			else
				self.ListProxy = new ListProxy((IEnumerable)newValue, dispatcher: self.Dispatcher);
		}

		static void OnQueryChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var searchHandler = (SearchHandler)bindable;
			searchHandler.OnQueryChanged((string)oldValue, (string)newValue);
		}

		void CanExecuteChanged(object sender, EventArgs e)
		{
			IsSearchEnabledCore = Command.CanExecute(CommandParameter);
		}

		void ClearPlaceholderCanExecuteChanged(object sender, EventArgs e)
		{
			ClearPlaceholderEnabledCore = ClearPlaceholderCommand.CanExecute(ClearPlaceholderCommandParameter);
		}

		internal WeakCommandSubscription ClearPlaceholderCommandSubscription { get; set; }

		void OnClearPlaceholderCommandChanged(ICommand oldCommand, ICommand newCommand)
		{
			ClearPlaceholderCommandSubscription?.Dispose();
			ClearPlaceholderCommandSubscription = null;

			if (newCommand != null)
			{
				ClearPlaceholderCommandSubscription = new WeakCommandSubscription(this, newCommand, ClearPlaceholderCanExecuteChanged);
				ClearPlaceholderEnabledCore = ClearPlaceholderCommand.CanExecute(ClearPlaceholderCommandParameter);
			}
			else
			{
				ClearPlaceholderEnabledCore = true;
			}
		}

		void OnClearPlaceholderCommandParameterChanged()
		{
			if (ClearPlaceholderCommand != null)
				ClearPlaceholderEnabledCore = ClearPlaceholderCommand.CanExecute(CommandParameter);
		}

		internal WeakCommandSubscription CommandSubscription { get; set; }

		void OnCommandChanged(ICommand oldCommand, ICommand newCommand)
		{
			CommandSubscription?.Dispose();
			CommandSubscription = null;

			if (newCommand is not null)
			{
				CommandSubscription = new WeakCommandSubscription(this, newCommand, CanExecuteChanged);
				IsSearchEnabledCore = Command.CanExecute(CommandParameter);
			}
			else
			{
				IsSearchEnabledCore = true;
			}
		}

		void OnCommandParameterChanged()
		{
			if (Command != null)
				IsSearchEnabledCore = Command.CanExecute(CommandParameter);
		}

		void UpdateAutomationProperties()
		{
			var queryIcon = QueryIcon;
			var clearIcon = ClearIcon;
			var clearPlaceholderIcon = ClearPlaceholderIcon;

			if (queryIcon != null)
			{
				var queryIconName = QueryIconName;
				var queryIconHelpText = QueryIconHelpText;
				if (queryIconName != null)
					queryIcon.SetValue(AutomationProperties.LegacyNameProperty, queryIconName);

				if (queryIconHelpText != null)
					queryIcon.SetValue(AutomationProperties.LegacyHelpTextProperty, queryIconHelpText);
			}

			if (clearIcon != null)
			{
				var clearIconName = ClearIconName;
				var clearIconHelpText = ClearIconHelpText;
				if (clearIconName != null)
					clearIcon.SetValue(AutomationProperties.LegacyNameProperty, clearIconName);

				if (clearIconHelpText != null)
					clearIcon.SetValue(AutomationProperties.LegacyHelpTextProperty, clearIconHelpText);
			}

			if (clearPlaceholderIcon != null)
			{
				var clearPlaceholderName = ClearPlaceholderName;
				var clearPlacholderHelpText = ClearPlaceholderHelpText;
				if (clearPlaceholderName != null)
					clearPlaceholderIcon.SetValue(AutomationProperties.LegacyNameProperty, clearPlaceholderName);

				if (clearPlacholderHelpText != null)
					clearPlaceholderIcon.SetValue(AutomationProperties.LegacyHelpTextProperty, clearPlacholderHelpText);
			}
		}
	}
}
