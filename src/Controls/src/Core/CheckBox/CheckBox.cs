#nullable disable
using System;
using System.Diagnostics;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
#if IOS || MACCATALYST
using Microsoft.Maui.Handlers;
#endif

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a control that a user can select or clear.
	/// </summary>
	/// <remarks>
	/// A <see cref="CheckBox"/> is a type of button that can either be checked or not. 
	/// When a user taps a checkbox, it toggles between checked and unchecked states.
	/// Use the <see cref="IsChecked"/> property to determine or set the state.
	/// </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	[ElementHandler(typeof(CheckBoxHandler))]
	[ContentProperty(nameof(Content))]
	public partial class CheckBox : View, IElementConfiguration<CheckBox>, IBorderElement, IColorElement, ICheckBox, ICommandElement, ICheckBoxContent
	{
		readonly Lazy<PlatformConfigurationRegistry<CheckBox>> _platformConfigurationRegistry;

#nullable enable
		/// <summary>Bindable property for <see cref="Content"/>.</summary>
		public static readonly BindableProperty ContentProperty = BindableProperty.Create(
			nameof(Content), typeof(object), typeof(CheckBox), null,
			validateValue: static (bindable, value) => IsValidContent((CheckBox)bindable, value),
			propertyChanged: (bindable, oldValue, newValue) =>
			{
				var checkBox = (CheckBox)bindable;
				if (oldValue is View oldView)
				{
					// ChildRemoved can immediately move the view to another connected host.
					if (checkBox.Handler is CheckBoxHandler handler)
					{
						handler.DetachContentBeforeLogicalRemoval();
					}

					checkBox.RemoveLogicalChild(oldView);
					if (oldView.RealParent is null)
					{
						oldView.DisconnectHandlers();
					}
				}

				if (newValue is View newView)
				{
					checkBox.AddLogicalChild(newView);
				}

				checkBox.InvalidateMeasure();
			});

		static bool IsValidContent(CheckBox checkBox, object? value)
		{
			if (value is null or string)
			{
				return true;
			}

			if (value is not View view ||
				(view.Parent is { } parent && parent != checkBox) ||
				(view.RealParent is { } realParent && realParent != checkBox))
			{
				return false;
			}

			for (Element? ancestor = checkBox; ancestor is not null; ancestor = ancestor.RealParent)
			{
				if (ReferenceEquals(ancestor, view))
				{
					return false;
				}
			}

			return true;
		}

		/// <summary>Gets or sets the text or view displayed beside the checkbox.</summary>
		/// <remarks>
		/// Use a <see cref="string"/> or an unparented <see cref="View"/> that does not contain the checkbox.
		/// Set <see cref="SemanticProperties.DescriptionProperty"/> to give a checkbox with view content an accessible name.
		/// </remarks>
		public object? Content
		{
			get => GetValue(ContentProperty);
			set => SetValue(ContentProperty, value);
		}
#nullable disable

		object ICheckBoxContent.Content => Content;

#if IOS || MACCATALYST
		protected override void OnParentSet()
		{
			base.OnParentSet();

			if (Content is not View content || Handler is not CheckBoxHandler handler)
				return;

			if (RealParent is null)
			{
				if (content.Handler is not null &&
					HandlerProperties.GetDisconnectPolicy(this) != HandlerDisconnectPolicy.Manual &&
					HandlerProperties.GetDisconnectPolicy(content) != HandlerDisconnectPolicy.Manual)
				{
					handler.DetachContentBeforeLogicalRemoval();
					content.DisconnectHandlers();
				}
			}
			else if (content.Handler is null)
			{
				handler.UpdateValue(nameof(Content));
			}
		}
#endif

		internal override void OnChildMeasureInvalidated(VisualElement child, InvalidationTrigger trigger)
		{
			if (child == Content)
			{
				InvalidateMeasure();
			}
			else
			{
				base.OnChildMeasureInvalidated(child, trigger);
			}
		}
		
		/// <summary>
		/// The visual state name for the checked state of the <see cref="CheckBox"/>.
		/// </summary>
		/// <value>The string "IsChecked".</value>
		public const string IsCheckedVisualState = "IsChecked";

		/// <summary>Bindable property for <see cref="IsChecked"/>. This is a bindable property.</summary>
		public static readonly BindableProperty IsCheckedProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsChecked), typeof(CheckBox), false,
				propertyChanged: (bindable, oldValue, newValue) =>
				{
					if (bindable is not CheckBox checkBox)
					{
						return;
					}

					checkBox.Handler?.UpdateValue(nameof(ICheckBox.Foreground));
					checkBox.CheckedChanged?.Invoke(bindable, new CheckedChangedEventArgs(newValue));
					if (checkBox.Command?.CanExecute(checkBox.CommandParameter) == true)
					{
						checkBox.Command.Execute(checkBox.CommandParameter);
					}

					checkBox.ChangeVisualState();
				}, defaultBindingMode: BindingMode.TwoWay);

		/// <summary>Bindable property for the <see cref="Command"/> property.</summary>
		public static readonly BindableProperty CommandProperty = BindableProperty<ICommand>.CreateCompatible(nameof(Command), typeof(CheckBox), null, propertyChanging: CommandElement.OnCommandChanging, propertyChanged: CommandElement.OnCommandChanged);

		/// <summary>Bindable property for the <see cref="CommandParameter"/> property.</summary>
		public static readonly BindableProperty CommandParameterProperty = BindableProperty.Create(nameof(CommandParameter), typeof(object), typeof(CheckBox), null, propertyChanged: CommandElement.OnCommandParameterChanged);

		/// <summary>
		/// Gets or sets the command that is executed when the CheckBox is checked or unchecked. This is a bindable property.
		/// </summary>
		public ICommand Command
		{
			get => GetValue((BindableProperty<ICommand>)CommandProperty);
			set => SetValue((BindableProperty<ICommand>)CommandProperty, value);
		}

		/// <summary>
		/// Gets or sets the parameter to pass to the <see cref="Command"/> when it is executed. This is a bindable property.
		/// </summary>
		public object CommandParameter
		{
			get => GetValue(CommandParameterProperty);
			set => SetValue(CommandParameterProperty, value);
		}

		/// <summary>Bindable property for <see cref="Color"/>. This is a bindable property.</summary>
		public static readonly BindableProperty ColorProperty = ColorElement.ColorProperty;

		/// <summary>
		/// Gets or sets the color of the checkbox.
		/// This is a bindable property.
		/// </summary>
		/// <value>The <see cref="Graphics.Color"/> of the checkbox. The default is platform-specific.</value>
		public Color Color
		{
			get => GetValue((BindableProperty<Color>)ColorProperty);
			set => SetValue((BindableProperty<Color>)ColorProperty, value);
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="CheckBox"/> class.
		/// </summary>
		public CheckBox() => _platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<CheckBox>>(() => new PlatformConfigurationRegistry<CheckBox>(this));

		/// <summary>
		/// Gets or sets a value indicating whether the <see cref="CheckBox"/> is checked.
		/// This is a bindable property.
		/// </summary>
		/// <value><see langword="true"/> if the checkbox is checked; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
		public bool IsChecked
		{
			get => GetValue((BindableProperty<bool>)IsCheckedProperty);
			set => SetValue((BindableProperty<bool>)IsCheckedProperty, value);
		}

		protected internal override void ChangeVisualState()
		{
			if (IsEnabled && IsChecked)
			{
				bool isCheckedStateAvailable = false;
				var visualStates = VisualStateManager.GetVisualStateGroups(this);
				foreach (var group in visualStates)
				{
					if (group.Name is not "CommonStates")
					{
						continue;
					}

					foreach (var state in group.States)
					{
						if (state.Name is IsCheckedVisualState)
						{
							isCheckedStateAvailable = true;
							break;
						}
					}

					break;
				}

				if (isCheckedStateAvailable)
				{
					VisualStateManager.GoToState(this, IsCheckedVisualState);
				}
				else
				{
					VisualStateManager.GoToState(this, VisualStateManager.CommonStates.Normal);
				}
			}
			else
				base.ChangeVisualState();
		}

		/// <summary>
		/// Occurs when the <see cref="IsChecked"/> property changes.
		/// </summary>
		public event EventHandler<CheckedChangedEventArgs> CheckedChanged;

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, CheckBox> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

		void IBorderElement.OnBorderColorPropertyChanged(Color oldValue, Color newValue)
		{
		}

		Color IBorderElement.BorderColor => Colors.Transparent;
		int IBorderElement.CornerRadius => 0;
		double IBorderElement.BorderWidth => 0;
		int IBorderElement.CornerRadiusDefaultValue => 0;
		Color IBorderElement.BorderColorDefaultValue => Colors.Transparent;
		double IBorderElement.BorderWidthDefaultValue => 0;
		bool IBorderElement.IsCornerRadiusSet() => false;
		bool IBorderElement.IsBackgroundColorSet() => IsSet(BackgroundColorProperty);
		bool IBorderElement.IsBackgroundSet() => IsSet(BackgroundProperty);
		bool IBorderElement.IsBorderColorSet() => false;
		bool IBorderElement.IsBorderWidthSet() => false;
		void ICommandElement.CanExecuteChanged(object sender, EventArgs e) =>
			RefreshIsEnabledProperty();

		protected override bool IsEnabledCore =>
			base.IsEnabledCore && CommandElement.GetCanExecute(this, CommandProperty);
		public Paint Foreground => Color?.AsPaint();

		bool ICheckBox.IsChecked
		{
			get => IsChecked;
			set => SetValue(IsCheckedProperty, BooleanBoxes.Box(value), SetterSpecificity.FromHandler);
		}

		ICommand ICommandElement.Command => Command;

		object ICommandElement.CommandParameter => CommandParameter;

		WeakCommandSubscription ICommandElement.CleanupTracker { get; set; }

		private protected override string GetDebuggerDisplay()
		{
			return $"{base.GetDebuggerDisplay()}, IsChecked = {IsChecked}";
		}

		internal override bool TrySetValue(string text)
		{
			if (bool.TryParse(text, out bool result))
			{
				IsChecked = result;
				return true;
			}

			return false;
		}
	}
}