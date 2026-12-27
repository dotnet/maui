#nullable disable
using System;
using System.Runtime.CompilerServices;

namespace Microsoft.Maui.Controls
{
	internal class RadioButtonGroupController
	{
		static readonly ConditionalWeakTable<RadioButton, RadioButtonGroupController> groupControllers = new();
		readonly Element _layout;
		string _groupName;
		private object _selectedValue;
		bool _reconcileAfterBindingContextPropagation;
		bool _applySelectionAfterBindingContextPropagation;
		bool _isRefreshingAncestorBindings;

		internal Element Layout => _layout;

		public string GroupName { get => _groupName; set => SetGroupName(value); }
		public object SelectedValue { get => _selectedValue; set => SetSelectedValue(value); }

		public RadioButtonGroupController(Maui.ILayout layout)
		{
			if (layout is null)
			{
				throw new ArgumentNullException(nameof(layout));
			}

			_layout = (Element)layout;
			_layout.DescendantAdded += DescendantAdded;
			_layout.DescendantRemoved += DescendantRemoved;

			if (!string.IsNullOrEmpty(_groupName))
			{
				UpdateGroupNames(_layout, _groupName);
			}
		}

		internal static RadioButtonGroupController GetGroupController(RadioButton radioButton)
		{
			if (radioButton is not null && groupControllers.TryGetValue(radioButton, out var controller))
			{
				return controller;
			}
			return null;
		}

		internal void HandleRadioButtonGroupSelectionChanged(RadioButton radioButton)
		{
			if (radioButton.GroupName != _groupName)
				return;

			// Don't publish a check from an incoming binding, but honor choices made by child event handlers.
			if (_reconcileAfterBindingContextPropagation &&
				(_layout.IsApplyingBindingContext || radioButton.IsApplyingBindingContext || _isRefreshingAncestorBindings))
			{
				return;
			}

			// Don't replace a binding's value with a manual value when reflecting its selection.
			if (object.Equals(_selectedValue, radioButton.Value) && _layout.GetIsBound(RadioButtonGroup.SelectedValueProperty))
				return;

			_layout.SetValue(RadioButtonGroup.SelectedValueProperty, radioButton.Value);
		}

		void DescendantAdded(object sender, ElementEventArgs e)
		{
			if (string.IsNullOrEmpty(_groupName) || _layout == null)
			{
				return;
			}

			if (e.Element is RadioButton radioButton)
			{
				AddRadioButton(radioButton);
			}
		}

		void DescendantRemoved(object sender, ElementEventArgs e)
		{
			if (e.Element is RadioButton radioButton)
			{
				if (groupControllers.TryGetValue(radioButton, out _))
				{
					groupControllers.Remove(radioButton);
				}
			}
		}

		internal void HandleRadioButtonValueChanged(RadioButton radioButton)
		{
			if (_reconcileAfterBindingContextPropagation || radioButton?.GroupName != _groupName)
			{
				return;
			}

			_layout.SetValue(RadioButtonGroup.SelectedValueProperty, radioButton.Value);
		}

		internal void HandleRadioButtonGroupNameChanged(string oldGroupName)
		{
			if (oldGroupName != _groupName)
			{
				return;
			}

			_layout.ClearValue(RadioButtonGroup.SelectedValueProperty);
		}

		void AddRadioButton(RadioButton radioButton)
		{
			UpdateGroupName(radioButton, _groupName);

			if (radioButton.IsChecked)
			{
				_layout.SetValue(RadioButtonGroup.SelectedValueProperty, radioButton.Value);
			}

			// Only auto-check if SelectedValue is explicitly set (non-null).
			// When SelectedValue is null (no selection), adding a RadioButton whose Value is also
			// null must not cause it to be auto-checked (fixes issue #34759).
			if (this.SelectedValue is not null && object.Equals(radioButton.Value, this.SelectedValue))
			{
				radioButton.SetValue(RadioButton.IsCheckedProperty, true, specificity: SetterSpecificity.FromHandler);
			}
		}

		void UpdateGroupName(Element element, string name, string oldName = null)
		{
			if (!(element is RadioButton radioButton))
			{
				return;
			}

			var currentName = radioButton.GroupName;

			if (string.IsNullOrEmpty(currentName) || currentName == oldName)
			{
				radioButton.GroupName = name;
			}

			if (!groupControllers.TryGetValue(radioButton, out _))
			{
				groupControllers.Add(radioButton, this);
			}
		}

		void UpdateGroupNames(Element element, string name, string oldName = null)
		{
			foreach (Element descendant in element.Descendants())
			{
				UpdateGroupName(descendant, name, oldName);
			}
		}

		void SetSelectedValue(object radioButtonValue)
		{
			if (object.Equals(_selectedValue, radioButtonValue))
			{
				return;
			}

			_selectedValue = radioButtonValue;

			// SelectedValue can be rebound before the layout receives its first GroupName.
			if (_layout.IsApplyingBindingContext && string.IsNullOrEmpty(_groupName) &&
				_layout.GetIsBound(RadioButtonGroup.GroupNameProperty))
				_applySelectionAfterBindingContextPropagation = true;

			if (_reconcileAfterBindingContextPropagation || _applySelectionAfterBindingContextPropagation)
				return;

			ApplySelectedValue(radioButtonValue);
		}

		void ApplySelectedValue(object radioButtonValue)
		{
			foreach (var child in _layout.Descendants())
			{
				if (child is RadioButton radioButton && radioButton.GroupName == _groupName)
				{
					if (radioButtonValue is not null)
					{
						if (radioButton.Value is not null && radioButton.Value.Equals(radioButtonValue))
						{
							radioButton.SetValue(RadioButton.IsCheckedProperty, true, specificity: SetterSpecificity.FromHandler);
						}
					}
					else
					{
						// Setting null - uncheck the selected radio button in the group
						if (radioButton.IsChecked)
						{
							radioButton.SetValue(RadioButton.IsCheckedProperty, false, specificity: SetterSpecificity.FromHandler);
						}
					}
				}
			}
		}

		void SetGroupName(string groupName)
		{
			var oldName = _groupName;
			_groupName = groupName;
			UpdateGroupNames(_layout, _groupName, oldName);

			if (string.IsNullOrEmpty(_groupName) || !string.IsNullOrEmpty(oldName))
				return;

			// Child bindings still use the previous context, even when SelectedValue is not bound.
			if (_layout.IsNotifyingBindingContextChange || _layout.IsApplyingBindingContext || _layout.IsPropagatingBindingContext)
			{
				_reconcileAfterBindingContextPropagation = true;
				return;
			}

			ReconcileLateGroupName();
		}

		internal void OnLayoutBindingContextPropagated()
		{
			if (_layout.IsApplyingBindingContext || _isRefreshingAncestorBindings ||
				!(_reconcileAfterBindingContextPropagation || _applySelectionAfterBindingContextPropagation))
				return;

			// Only the group with pending selection needs to read ancestor bindings before app handlers.
			_isRefreshingAncestorBindings = true;
			try
			{
				foreach (var child in _layout.Descendants())
				{
					if (child is not RadioButton button || button.GroupName != _groupName)
						continue;

					if (GetGroupController(button) is { } controller && controller != this)
						continue;

					RefreshAncestorBinding(button, RadioButton.GroupNameProperty);
					if (button.GroupName != _groupName)
						continue;

					RefreshAncestorBinding(button, RadioButton.ValueProperty);
					RefreshAncestorBinding(button, RadioButton.IsCheckedProperty);
				}
			}
			finally
			{
				_isRefreshingAncestorBindings = false;
			}

			var reconcileLateGroupName = _reconcileAfterBindingContextPropagation;
			var applySelection = _applySelectionAfterBindingContextPropagation;
			_reconcileAfterBindingContextPropagation = false;
			_applySelectionAfterBindingContextPropagation = false;

			if (reconcileLateGroupName && !string.IsNullOrEmpty(_groupName))
				ReconcileLateGroupName();
			else if (applySelection)
				ApplySelectedValue(_selectedValue);
		}

		void RefreshAncestorBinding(RadioButton button, BindableProperty property) =>
			button.GetContext(property)?.Bindings.GetValue()?.RefreshAncestorBindingContext(_layout);

		void ReconcileLateGroupName()
		{
			var isSelectionBound = _layout.GetIsBound(RadioButtonGroup.SelectedValueProperty);
			foreach (var child in _layout.Descendants())
			{
				if (child is not RadioButton button || button.GroupName != _groupName)
					continue;

				if (_selectedValue is not null && object.Equals(button.Value, _selectedValue))
				{
					button.SetValue(RadioButton.IsCheckedProperty, true, specificity: SetterSpecificity.FromHandler);
					break;
				}

				if (_selectedValue is null && button.IsChecked)
				{
					if (isSelectionBound)
					{
						button.SetValue(RadioButton.IsCheckedProperty, false, specificity: SetterSpecificity.FromHandler);
					}
					else
					{
						HandleRadioButtonGroupSelectionChanged(button);
						break;
					}
				}
			}
		}
	}
}
