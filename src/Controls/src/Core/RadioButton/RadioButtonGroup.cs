#nullable disable
using System;
using System.Collections.Generic;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Provides attached properties for managing groups of <see cref="RadioButton"/> controls.
	/// </summary>
	public static class RadioButtonGroup
	{
		[BindableProperty<RadioButtonGroupController>]
		static readonly BindableProperty RadioButtonGroupControllerProperty =
			BindableProperty<RadioButtonGroupController>.CreateCompatible("RadioButtonGroupController", typeof(Maui.ILayout), default(RadioButtonGroupController),
			defaultValueCreator: (b) => new RadioButtonGroupController(b as Maui.ILayout),
			propertyChanged: (b, o, n) => OnControllerChanged(b, o, n));

		static RadioButtonGroupController GetRadioButtonGroupController(BindableObject b)
		{
			return b.GetValue((BindableProperty<RadioButtonGroupController>)RadioButtonGroupControllerProperty);
		}

		/// <summary>Bindable property for attached property <c>GroupName</c>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty GroupNameProperty =
			BindableProperty<string>.CreateCompatible("GroupName", typeof(Maui.ILayout), null,
			propertyChanged: (b, o, n) => { GetRadioButtonGroupController(b).GroupName = n; });

		/// <summary>
		/// Gets the group name for the specified layout, used to logically group radio buttons.
		/// </summary>
		/// <param name="b">The bindable object to query.</param>
		/// <returns>The group name assigned to the layout.</returns>
		public static string GetGroupName(BindableObject b)
		{
			return b.GetValue((BindableProperty<string>)GroupNameProperty);
		}

		/// <summary>
		/// Sets the group name for the specified layout, used to logically group radio buttons.
		/// </summary>
		/// <param name="bindable">The bindable object to update.</param>
		/// <param name="groupName">The group name to assign.</param>
		public static void SetGroupName(BindableObject bindable, string groupName)
		{
			bindable.SetValue((BindableProperty<string>)GroupNameProperty, groupName);
		}

		/// <summary>Bindable property for attached property <c>SelectedValue</c>.</summary>
		[BindableProperty<object>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty SelectedValueProperty =
			BindableProperty<object>.CreateCompatible("SelectedValue", typeof(Maui.ILayout), null,
			defaultBindingMode: BindingMode.TwoWay,
			propertyChanged: (b, o, n) => { GetRadioButtonGroupController(b).SelectedValue = n; });

		/// <summary>
		/// Gets the currently selected value from the radio button group.
		/// </summary>
		/// <param name="bindableObject">The bindable object to query.</param>
		/// <returns>The value of the selected radio button in the group.</returns>
		public static object GetSelectedValue(BindableObject bindableObject)
		{
			return bindableObject.GetValue(SelectedValueProperty);
		}

		/// <summary>
		/// Sets the selected value for the radio button group.
		/// </summary>
		/// <param name="bindable">The bindable object to update.</param>
		/// <param name="selectedValue">The value to select.</param>
		public static void SetSelectedValue(BindableObject bindable, object selectedValue)
		{
			bindable.SetValue(SelectedValueProperty, selectedValue);
		}

		internal static void UpdateRadioButtonGroup(RadioButton radioButton)
		{
			UncheckOtherRadioButtonsInScope(radioButton);
			radioButton.OnGroupSelectionChanged(radioButton);
		}

		internal static void UncheckOtherRadioButtonsInScope(RadioButton radioButton)
		{
			if (!string.IsNullOrEmpty(radioButton.GroupName))
			{
				var root = GetVisualRoot(radioButton);

				// If no Page ancestor exists (e.g., during initial layout construction before the
				// layout is attached to a Page), fall back to the controller's layout element.
				// This ensures RadioButtons inside ContentView ControlTemplates are correctly found
				// and unchecked even before the visual tree has a Page root (fixes issue #34759).
				root ??= RadioButtonGroupController.GetGroupController(radioButton)?.Layout;
				root ??= (Element)radioButton.Parent;

				if (root is not IElementController rootController)
				{
					return;
				}

				foreach (var child in new LogicalChildren(rootController))
				{
					UncheckMatchingDescendants(child, radioButton.GroupName, radioButton);
				}
			}
			else
			{
				if (radioButton.Parent is not IElementController parentController)
				{
					return;
				}

				foreach (var child in new LogicalChildren(parentController))
				{
					if (child is RadioButton rb && string.IsNullOrEmpty(rb.GroupName))
					{
						UncheckRadioButtonIfChecked(rb, radioButton);
					}
				}
			}
		}

		static void UncheckRadioButtonIfChecked(RadioButton child, RadioButton radioButton)
		{
			if (child != radioButton && child.IsChecked)
			{
				child.SetValue(RadioButton.IsCheckedProperty, false, specificity: SetterSpecificity.FromHandler);
			}
		}

		static void UncheckMatchingDescendants(Element element, string groupName, RadioButton radioButton)
		{
			if (element is RadioButton rb && rb.GroupName == groupName)
			{
				UncheckRadioButtonIfChecked(rb, radioButton);
			}

			if (element is IElementController controller)
			{
				foreach (var child in new LogicalChildren(controller))
				{
					UncheckMatchingDescendants(child, groupName, radioButton);
				}
			}
		}

		readonly struct LogicalChildren(IElementController controller)
		{
			public Enumerator GetEnumerator()
			{
				var children = controller.LogicalChildren;
				// Unchecking raises callbacks that can mutate the tree. Keep the list's
				// fail-fast enumeration, and honor custom logical children collections.
				return (controller as Element)?.GetLogicalChildrenList(children) is { } list
					? new Enumerator(list)
					: new Enumerator(children.GetEnumerator());
			}

			public struct Enumerator : IDisposable
			{
				List<Element>.Enumerator _list;
				readonly IEnumerator<Element> _other;

				public Enumerator(List<Element> list) => _list = list.GetEnumerator();

				public Enumerator(IEnumerator<Element> other) => _other = other;

				public readonly Element Current => _other is null ? _list.Current : _other.Current;

				public bool MoveNext() => _other is null ? _list.MoveNext() : _other.MoveNext();

				public readonly void Dispose() => _other?.Dispose();
			}
		}

		static void OnControllerChanged(BindableObject bindableObject, RadioButtonGroupController oldController,
			RadioButtonGroupController newController)
		{
			if (newController == null)
			{
				return;
			}

			newController.GroupName = GetGroupName(bindableObject);
			newController.SelectedValue = GetSelectedValue(bindableObject);
		}

		internal static Element GetVisualRoot(Element element)
		{
			Element parent = element.Parent;
			while (parent != null && !(parent is Page))
			{
				parent = parent.Parent;
			}
			return parent;
		}
	}
}
