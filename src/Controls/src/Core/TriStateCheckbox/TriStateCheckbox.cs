#nullable enable
using System;
using System.Diagnostics;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a checkbox that cycles through checked, indeterminate, and unchecked states.
	/// </summary>
	/// <remarks>
	/// <see cref="IsChecked"/> is <see langword="true"/> when checked, <see langword="null"/> when indeterminate,
	/// and <see langword="false"/> when unchecked. User activation and <see cref="Toggle"/> both advance the state
	/// through the cycle true -> null -> false -> true when <see cref="TriState"/> is enabled.
	/// </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	[ElementHandler(typeof(TriStateCheckboxHandler))]
	[ContentProperty(nameof(Content))]
	public partial class TriStateCheckbox : View, IColorElement, ITriStateCheckbox, ICheckBoxContent, ICommandElement
	{
		/// <summary>Bindable property for <see cref="Content"/>.</summary>
		public static readonly BindableProperty ContentProperty = BindableProperty.Create(
			nameof(Content), typeof(object), typeof(TriStateCheckbox), null,
			validateValue: static (bindable, value) => CheckBoxContent.IsValid((TriStateCheckbox)bindable, value),
			propertyChanged: static (bindable, oldValue, newValue) =>
			{
				var checkBox = (TriStateCheckbox)bindable;
				// ChildRemoved can immediately move the view to another connected host.
				if (oldValue is View && checkBox.Handler is TriStateCheckboxHandler handler)
				{
					handler.DetachContentBeforeLogicalRemoval();
				}

				CheckBoxContent.UpdateLogicalChildren(checkBox, oldValue, newValue);
				checkBox.InvalidateMeasure();
			});

		/// <summary>The visual state name for the checked state.</summary>
		public const string IsCheckedVisualState = "IsChecked";

		/// <summary>The visual state name for the indeterminate state.</summary>
		public const string IsIndeterminateVisualState = "IsIndeterminate";

		/// <summary>Bindable property for <see cref="IsChecked"/>.</summary>
		public static readonly BindableProperty IsCheckedProperty =
			BindableProperty<bool?>.CreateCompatible(nameof(IsChecked), typeof(TriStateCheckbox), false,
				propertyChanged: OnIsCheckedChanged, defaultBindingMode: BindingMode.TwoWay,
				coerceValue: static (bindable, value) =>
					value is null && !((TriStateCheckbox)bindable).TriState ? false : value);

		/// <summary>Bindable property for <see cref="TriState"/>.</summary>
		public static readonly BindableProperty TriStateProperty =
			BindableProperty<bool>.CreateCompatible(nameof(TriState), typeof(TriStateCheckbox), true,
				propertyChanged: static (bindable, _, newValue) =>
				{
					if (!newValue)
					{
						((TriStateCheckbox)bindable).NormalizeIndeterminateValues();
					}
				});

		/// <summary>Bindable property for <see cref="Command"/>.</summary>
		public static readonly BindableProperty CommandProperty = BindableProperty<ICommand?>.CreateCompatible(nameof(Command), typeof(TriStateCheckbox), null, propertyChanging: CommandElement.OnCommandChanging, propertyChanged: CommandElement.OnCommandChanged);

		/// <summary>Bindable property for <see cref="CommandParameter"/>.</summary>
		public static readonly BindableProperty CommandParameterProperty = BindableProperty.Create(nameof(CommandParameter), typeof(object), typeof(TriStateCheckbox), null, propertyChanged: CommandElement.OnCommandParameterChanged);

		/// <summary>Bindable property for <see cref="Color"/>.</summary>
		public static readonly BindableProperty ColorProperty = ColorElement.ColorProperty;

		/// <summary>Initializes a new instance of the <see cref="TriStateCheckbox"/> class.</summary>
		public TriStateCheckbox()
		{
		}

		/// <summary>Gets or sets the text or MAUI view displayed beside the checkbox glyph.</summary>
		/// <remarks>The default is <see langword="null"/>, which displays only the glyph.
		/// For custom content without an accessible name, set <see cref="SemanticProperties.DescriptionProperty"/>.</remarks>
		public object? Content
		{
			get => GetValue(ContentProperty);
			set => SetValue(ContentProperty, value);
		}

		internal override void OnChildMeasureInvalidated(VisualElement child, InvalidationTrigger trigger)
		{
			if (ReferenceEquals(child, Content))
			{
				InvalidateMeasure();
			}
			else
			{
				base.OnChildMeasureInvalidated(child, trigger);
			}
		}

		/// <summary>
		/// Gets or sets the state of the checkbox: <see langword="true"/> (checked), <see langword="null"/> (indeterminate),
		/// or <see langword="false"/> (unchecked). The default is <see langword="false"/>. This is a bindable property.
		/// A null assignment becomes false when <see cref="TriState"/> is disabled.
		/// </summary>
		public bool? IsChecked
		{
			get => GetValue((BindableProperty<bool?>)IsCheckedProperty);
			set => SetValue((BindableProperty<bool?>)IsCheckedProperty, value);
		}

		/// <summary>
		/// Gets or sets whether user activation and <see cref="Toggle"/> include the indeterminate state.
		/// The default is <see langword="true"/>. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// When disabled, checked advances to unchecked, and unchecked advances to checked.
		/// Disabling this property resets indeterminate values to unchecked.
		/// Null assignments are normalized to false while disabled.
		/// </remarks>
		public bool TriState
		{
			get => GetValue((BindableProperty<bool>)TriStateProperty);
			set => SetValue((BindableProperty<bool>)TriStateProperty, value);
		}

		/// <summary>
		/// Gets or sets the color of the checkbox. The default is platform-specific. This is a bindable property.
		/// </summary>
		public Color? Color
		{
			get => (Color?)GetValue(ColorProperty);
			set => SetValue(ColorProperty, value);
		}

		/// <summary>
		/// Gets or sets the command that is executed whenever <see cref="IsChecked"/> changes. This is a bindable property.
		/// </summary>
		public ICommand? Command
		{
			get => GetValue((BindableProperty<ICommand?>)CommandProperty);
			set => SetValue((BindableProperty<ICommand?>)CommandProperty, value);
		}

		/// <summary>
		/// Gets or sets the parameter to pass to <see cref="Command"/> when it is executed. This is a bindable property.
		/// </summary>
		public object? CommandParameter
		{
			get => GetValue(CommandParameterProperty);
			set => SetValue(CommandParameterProperty, value);
		}

		/// <summary>Occurs when the <see cref="IsChecked"/> property changes.</summary>
		public event EventHandler<StateChangedEventArgs>? CheckedChanged;

		/// <summary>
		/// Advances <see cref="IsChecked"/> through true -> null -> false -> true when <see cref="TriState"/> is enabled;
		/// otherwise toggles between checked and unchecked. An indeterminate state advances to unchecked in either mode.
		/// </summary>
		public void Toggle() => IsChecked = GetNextState(IsChecked);

		/// <summary>Gets the platform foreground paint derived from <see cref="Color"/>.</summary>
		public Paint? Foreground => Color?.AsPaint();

		internal bool? GetNextState(bool? state) => state switch
		{
			true => TriState ? null : false,
			null => false,
			false => true,
		};

		void NormalizeIndeterminateValues()
		{
			var context = GetContext(IsCheckedProperty);
			if (context is null)
			{
				return;
			}

			// Delayed setters have already been coerced and are not coerced again when applied.
			if (context.DelayedSetters is { } delayedSetters)
			{
				foreach (var setter in delayedSetters)
				{
					if (setter.Value is null)
					{
						setter.Value = BooleanBoxes.FalseBox;
					}
				}
			}

			// Discard hidden mixed values too, so clearing a local value cannot restore one.
			var values = context.Values;
			for (int i = 0; i < values.Count - 1; i++)
			{
				var entry = values.GetEntryAt(i);
				if (entry.Value is null)
				{
					values.SetValue(entry.Key, BooleanBoxes.FalseBox);
				}
			}

			var specificity = values.GetSpecificity();
			if (IsChecked is null && (specificity != SetterSpecificity.Animation || context.AnimationOwner is not null))
			{
				SetValueCoreAfterCoerce(IsCheckedProperty, context, BooleanBoxes.FalseBox, SetValueFlags.None,
					SetValuePrivateFlags.Default, specificity, onlyIfNull: true);
			}
		}

		static void OnIsCheckedChanged(BindableObject bindable, bool? oldValue, bool? newValue)
		{
			var checkbox = (TriStateCheckbox)bindable;

			checkbox.CheckedChanged?.Invoke(checkbox, new StateChangedEventArgs(newValue));

			if (checkbox.Command is { } command && command.CanExecute(checkbox.CommandParameter))
			{
				command.Execute(checkbox.CommandParameter);
			}

			checkbox.ChangeVisualState();
		}

		protected internal override void ChangeVisualState()
		{
			if (!this.HasVisualStateGroups())
			{
				return;
			}

			var isChecked = IsChecked;
			if (IsEnabled && isChecked is not false)
			{
				var visualStates = VisualStateManager.GetVisualStateGroups(this);
				var checkState = isChecked == true ? IsCheckedVisualState : IsIndeterminateVisualState;
				VisualStateManager.GoToState(this, IsVisualStateAvailable(visualStates, checkState)
					? checkState
					: VisualStateManager.CommonStates.Normal);

				var focusState = IsFocused ? VisualStateManager.CommonStates.Focused : VisualStateManager.CommonStates.Unfocused;
				// A focus state in CommonStates would replace the checked or mixed state.
				if (!IsVisualStateAvailable(visualStates, focusState))
					VisualStateManager.GoToState(this, focusState);
			}
			else
			{
				base.ChangeVisualState();
			}
		}

		internal static bool IsVisualStateAvailable(VisualStateGroupList visualStates, string stateName)
		{
			var groups = visualStates.Groups;
			if (groups is null)
				return false;

			for (int groupIndex = 0; groupIndex < groups.Count; groupIndex++)
			{
				var group = groups[groupIndex];
				if (group.Name is not "CommonStates")
				{
					continue;
				}

				for (int stateIndex = 0; stateIndex < group.StateList.Count; stateIndex++)
				{
					var state = group.StateList[stateIndex];
					if (state.Name == stateName)
					{
						return true;
					}
				}

				return false;
			}

			return false;
		}

		protected override bool IsEnabledCore =>
			base.IsEnabledCore && CommandElement.GetCanExecute(this, CommandProperty);

		bool? ITriStateCheckbox.IsChecked
		{
			get => IsChecked;
			set => SetValueFromHandler(value);
		}

		// User activation from the handler must preserve bindings.
		void ITriStateCheckbox.Toggle() =>
			SetValueFromHandler(GetNextState(IsChecked));

		void SetValueFromHandler(bool? value) =>
			SetValueTyped((BindableProperty<bool?>)IsCheckedProperty, value,
				SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetterSpecificity.FromHandler);

		void ICommandElement.CanExecuteChanged(object? sender, EventArgs e) =>
			RefreshIsEnabledProperty();

		ICommand? ICommandElement.Command => Command;
		object? ICommandElement.CommandParameter => CommandParameter;
		WeakCommandSubscription? ICommandElement.CleanupTracker { get; set; }
		Color IColorElement.Color => Color!;

		private protected override string GetDebuggerDisplay()
		{
			var state = IsChecked switch { true => "True", false => "False", null => "Indeterminate" };
			return $"{base.GetDebuggerDisplay()}, IsChecked = {state}";
		}
	}
}
