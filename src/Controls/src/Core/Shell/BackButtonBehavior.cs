#nullable disable
using System;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Customizes the appearance and behavior of the back button in a <see cref="Shell"/> application.
	/// </summary>
	public class BackButtonBehavior : BindableObject, ICommandElement
	{
		/// <summary>Bindable property for <see cref="CommandParameter"/>.</summary>
		[BindableProperty<object>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty CommandParameterProperty =
			BindableProperty<object>.CreateCompatible(nameof(CommandParameter), typeof(BackButtonBehavior), null, BindingMode.OneTime,
				propertyChanged: CommandElement.OnCommandParameterChanged);

		/// <summary>Bindable property for <see cref="Command"/>.</summary>
		[BindableProperty<ICommand>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty CommandProperty =
			BindableProperty<ICommand>.CreateCompatible(nameof(Command), typeof(BackButtonBehavior), null, BindingMode.OneTime,
				propertyChanging: CommandElement.OnCommandChanging, propertyChanged: CommandElement.OnCommandChanged);

		/// <summary>Bindable property for <see cref="IconOverride"/>.</summary>
		[BindableProperty<ImageSource>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty IconOverrideProperty =
			BindableProperty<ImageSource>.CreateCompatible(nameof(IconOverride), typeof(BackButtonBehavior), null, BindingMode.OneTime);

		/// <summary>Bindable property for <see cref="IsEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsEnabledProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsEnabled), typeof(BackButtonBehavior), true, BindingMode.OneWay);

		/// <summary>Bindable property for <see cref="IsVisible"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsVisibleProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsVisible), typeof(BackButtonBehavior), true, BindingMode.OneWay);

		/// <summary>Bindable property for <see cref="TextOverride"/>.</summary>
		[BindableProperty<string>(DefaultBindingMode = BindingMode.OneTime)]
		public static readonly BindableProperty TextOverrideProperty =
			BindableProperty<string>.CreateCompatible(nameof(TextOverride), typeof(BackButtonBehavior), null, BindingMode.OneTime);

		/// <summary>Bindable property for <see cref="AccessibilityLabel"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty AccessibilityLabelProperty =
			BindableProperty<string>.CreateCompatible(nameof(AccessibilityLabel), typeof(BackButtonBehavior), null, BindingMode.OneWay);

		/// <summary>
		/// Gets or sets the command to execute when the back button is pressed. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// On Windows, an enclosing Shell's Back command can handle Back before a nested Shell's root page.
		/// To give that root page's explicit <see cref="BackButtonBehavior"/> precedence, set the
		/// <c>Microsoft.Maui.Controls.Windows.PreferNestedShellRootBackBehavior</c> AppContext switch to
		/// <see langword="true"/> before creating the Shell. This does not change dispatch for pushed detail pages.
		/// A direct call to <see cref="Page.SendBackButtonPressed"/> on the nested Shell does not fall back
		/// to an enclosing Shell's command unless <c>Microsoft.Maui.Controls.Windows.UseEnclosingShellBackCommandForDirectBack</c>
		/// is set to <see langword="true"/>. Back that starts at the enclosing Shell can still run its command.
		/// After an enclosing Shell forwards Back, the nested Shell does not recheck commands on Shells that
		/// already forwarded the request. To allow one of those commands to handle the forwarded request,
		/// set <c>Microsoft.Maui.Controls.Windows.RecheckEnclosingShellBackCommandForForwardedBack</c>
		/// to <see langword="true"/>. This setting does not control toolbar visibility.
		/// A pushed detail page in a nested Shell keeps its local Back button visibility and accessibility label
		/// by default, even when an enclosing Shell handles Back. If no local behavior is set, apps can opt in
		/// to using those settings from a command-bearing enclosing Shell by setting
		/// <c>Microsoft.Maui.Controls.Windows.InheritEnclosingShellBackPresentationOnDetails</c>
		/// to <see langword="true"/>. This switch does not affect command dispatch or nested roots.
		/// </remarks>
		public ICommand Command
		{
			get { return GetValue((BindableProperty<ICommand>)CommandProperty); }
			set { SetValue((BindableProperty<ICommand>)CommandProperty, value); }
		}

		/// <summary>
		/// Gets or sets the parameter to pass to the <see cref="Command"/>. This is a bindable property.
		/// </summary>
		public object CommandParameter
		{
			get { return GetValue(CommandParameterProperty); }
			set { SetValue(CommandParameterProperty, value); }
		}

		/// <summary>
		/// Gets or sets the icon to use instead of the default back button icon. This is a bindable property.
		/// </summary>
		public ImageSource IconOverride
		{
			get { return GetValue((BindableProperty<ImageSource>)IconOverrideProperty); }
			set { SetValue((BindableProperty<ImageSource>)IconOverrideProperty, value); }
		}

		// Tracks the value explicitly set by the user (default matches IsEnabledProperty default of true).
		bool _userDefinedIsEnabled = true;
		bool _localIsEnabled = true;
		// Tracks the enabled state derived from the command's CanExecute result.
		bool _commandEnabled = true;

		/// <summary>
		/// Gets or sets a value indicating whether the back button is enabled. This is a bindable property.
		/// </summary>
		public bool IsEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsEnabledProperty); }
			set
			{
				_userDefinedIsEnabled = value;
				SetValue((BindableProperty<bool>)IsEnabledProperty, _userDefinedIsEnabled && _commandEnabled);
			}
		}

		/// <summary>
		/// Gets or sets a value indicating whether the back button is visible. This is a bindable property.
		/// </summary>
		public bool IsVisible
		{
			get { return GetValue((BindableProperty<bool>)IsVisibleProperty); }
			set { SetValue((BindableProperty<bool>)IsVisibleProperty, value); }
		}

		/// <summary>
		/// Gets or sets the text to display instead of the default back button text. This is a bindable property.
		/// </summary>
		public string TextOverride
		{
			get { return GetValue((BindableProperty<string>)TextOverrideProperty); }
			set { SetValue((BindableProperty<string>)TextOverrideProperty, value); }
		}

		/// <summary>
		/// Gets or sets the accessibility label announced by the screen reader for the back button,
		/// independent of the visible text (<see cref="TextOverride"/>). This is a bindable property.
		/// </summary>
		public string AccessibilityLabel
		{
			get { return GetValue((BindableProperty<string>)AccessibilityLabelProperty); }
			set { SetValue((BindableProperty<string>)AccessibilityLabelProperty, value); }
		}

		static object CoerceIsEnabled(BindableObject bindable, object value)
		{
			set
			{
				_commandEnabled = value;
				SetValue((BindableProperty<bool>)IsEnabledProperty, _userDefinedIsEnabled && value);
			}
		}

		void ICommandElement.CanExecuteChanged(object sender, EventArgs e)
		{
			_commandEnabled = CommandElement.GetCanExecute(this);
			this.RefreshPropertyValue(IsEnabledProperty, _userDefinedIsEnabled);

			// A one-way binding refresh updates the fallback, not an overriding local value.
			var context = GetContext(IsEnabledProperty);
			if (context?.Values.GetSpecificity() == SetterSpecificity.ManualValueSetter &&
				context.Bindings.GetValue()?.GetRealizedMode(IsEnabledProperty) == BindingMode.OneWay)
			{
				SetValueCore(IsEnabledProperty, BooleanBoxes.Box(_localIsEnabled), SetValueFlags.None,
					SetValuePrivateFlags.Default, SetterSpecificity.ManualValueSetter);
			}
		}

		WeakCommandSubscription ICommandElement.CleanupTracker { get; set; }
	}
}
