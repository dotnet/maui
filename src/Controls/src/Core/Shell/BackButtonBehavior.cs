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
		public static readonly BindableProperty CommandParameterProperty =
			BindableProperty.Create(nameof(CommandParameter), typeof(object), typeof(BackButtonBehavior), null, BindingMode.OneTime,
				propertyChanged: CommandElement.OnCommandParameterChanged);

		/// <summary>Bindable property for <see cref="Command"/>.</summary>
		public static readonly BindableProperty CommandProperty =
			BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(BackButtonBehavior), null, BindingMode.OneTime,
				propertyChanging: CommandElement.OnCommandChanging, propertyChanged: CommandElement.OnCommandChanged);

		/// <summary>Bindable property for <see cref="IconOverride"/>.</summary>
		public static readonly BindableProperty IconOverrideProperty =
			BindableProperty.Create(nameof(IconOverride), typeof(ImageSource), typeof(BackButtonBehavior), null, BindingMode.OneTime);

		/// <summary>Bindable property for <see cref="IsEnabled"/>.</summary>
		public static readonly BindableProperty IsEnabledProperty =
			BindableProperty.Create(nameof(IsEnabled), typeof(bool), typeof(BackButtonBehavior), BooleanBoxes.TrueBox, BindingMode.OneWay,
				coerceValue: CoerceIsEnabled);

		/// <summary>Bindable property for <see cref="IsVisible"/>.</summary>
		public static readonly BindableProperty IsVisibleProperty =
			BindableProperty.Create(nameof(IsVisible), typeof(bool), typeof(BackButtonBehavior), BooleanBoxes.TrueBox, BindingMode.OneWay);

		/// <summary>Bindable property for <see cref="TextOverride"/>.</summary>
		public static readonly BindableProperty TextOverrideProperty =
			BindableProperty.Create(nameof(TextOverride), typeof(string), typeof(BackButtonBehavior), null, BindingMode.OneTime);

		/// <summary>Bindable property for <see cref="AccessibilityLabel"/>.</summary>
		public static readonly BindableProperty AccessibilityLabelProperty =
			BindableProperty.Create(nameof(AccessibilityLabel), typeof(string), typeof(BackButtonBehavior), null, BindingMode.OneWay);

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
			get { return (ICommand)GetValue(CommandProperty); }
			set { SetValue(CommandProperty, value); }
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
			get { return (ImageSource)GetValue(IconOverrideProperty); }
			set { SetValue(IconOverrideProperty, value); }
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
			get { return (bool)GetValue(IsEnabledProperty); }
			set { SetValue(IsEnabledProperty, BooleanBoxes.Box(value)); }
		}

		/// <summary>
		/// Gets or sets a value indicating whether the back button is visible. This is a bindable property.
		/// </summary>
		public bool IsVisible
		{
			get { return (bool)GetValue(IsVisibleProperty); }
			set { SetValue(IsVisibleProperty, BooleanBoxes.Box(value)); }
		}

		/// <summary>
		/// Gets or sets the text to display instead of the default back button text. This is a bindable property.
		/// </summary>
		public string TextOverride
		{
			get { return (string)GetValue(TextOverrideProperty); }
			set { SetValue(TextOverrideProperty, value); }
		}

		/// <summary>
		/// Gets or sets the accessibility label announced by the screen reader for the back button,
		/// independent of the visible text (<see cref="TextOverride"/>). This is a bindable property.
		/// </summary>
		public string AccessibilityLabel
		{
			get { return (string)GetValue(AccessibilityLabelProperty); }
			set { SetValue(AccessibilityLabelProperty, value); }
		}

		static object CoerceIsEnabled(BindableObject bindable, object value)
		{
			var behavior = (BackButtonBehavior)bindable;
			behavior._userDefinedIsEnabled = (bool)value;
			return BooleanBoxes.Box(behavior._userDefinedIsEnabled && behavior._commandEnabled);
		}

		private protected override object CoerceValueForSet(BindableProperty property, object value, SetterSpecificity specificity)
		{
			if (property == IsEnabledProperty && specificity == SetterSpecificity.ManualValueSetter)
				_localIsEnabled = (bool)value;

			return base.CoerceValueForSet(property, value, specificity);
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
