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

		bool IsEnabledCore
		{
			set
			{
				_commandEnabled = value;
				SetValue((BindableProperty<bool>)IsEnabledProperty, _userDefinedIsEnabled && value);
			}
		}

		void ICommandElement.CanExecuteChanged(object sender, EventArgs e)
		{
			IsEnabledCore = CommandElement.GetCanExecute(this);
		}

		WeakCommandSubscription ICommandElement.CleanupTracker { get; set; }
	}
}
