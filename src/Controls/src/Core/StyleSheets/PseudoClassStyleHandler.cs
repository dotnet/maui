#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Controls.StyleSheets
{
	/// <summary>
	/// Handles CSS pseudo-class selectors (:hover, :focus, :disabled) by mapping them to VisualStateManager states.
	/// </summary>
	internal static class PseudoClassStyleHandler
	{
		private const string CommonStatesGroupName = "CommonStates";

		/// <summary>
		/// Checks if a selector contains a pseudo-class selector (Hover, Focused, or Disabled).
		/// Returns the pseudo-class type and the remaining selector without the pseudo-class.
		/// </summary>
		internal static bool TryExtractPseudoClass(Selector selector, out PseudoClass pseudoClass, out Selector remaining)
		{
			pseudoClass = PseudoClass.None;
			remaining = selector;

			if (selector == null || selector == Selector.Invalid)
				return false;

			// Check if selector is an And expression
			if (selector is Selector.And andSel)
			{
				// Check if either side is a pseudo-class
				if (TryGetPseudoClassType(andSel.Right, out var pc))
				{
					pseudoClass = pc;
					remaining = andSel.Left; // Left side is the remaining selector
					return true;
				}

				if (TryGetPseudoClassType(andSel.Left, out pc))
				{
					pseudoClass = pc;
					remaining = andSel.Right;
					return true;
				}
			}
			else if (TryGetPseudoClassType(selector, out var pc))
			{
				pseudoClass = pc;
				remaining = Selector.All;
				return true;
			}

			return false;
		}

		private static bool TryGetPseudoClassType(Selector selector, out PseudoClass pseudoClass)
		{
			pseudoClass = PseudoClass.None;

			if (selector == null || selector == Selector.Invalid)
				return false;

			var typeName = selector.GetType().Name;

			if (string.Equals(typeName, "Hover", StringComparison.Ordinal))
			{
				pseudoClass = PseudoClass.Hover;
				return true;
			}
			else if (string.Equals(typeName, "Focused", StringComparison.Ordinal))
			{
				pseudoClass = PseudoClass.Focused;
				return true;
			}
			else if (string.Equals(typeName, "Disabled", StringComparison.Ordinal))
			{
				pseudoClass = PseudoClass.Disabled;
				return true;
			}

			return false;
		}

		/// <summary>
		/// Applies pseudo-class styles to an element by creating VisualStateManager states.
		/// </summary>
		internal static void ApplyPseudoClassStyle(VisualElement element, PseudoClass pseudoClass, Style style,
			Selector.SelectorSpecificity specificity, IDictionary<string, string> variables, CssAppliedValueTracker tracker = null)
		{
			if (element == null || pseudoClass == PseudoClass.None)
				return;

			// Build the setters first so that a state is never added (and possibly entered) half-populated
			var setters = new List<Setter>();
			foreach (var decl in style.Declarations)
			{
				var property = ((IStylable)element).GetProperty(decl.Key, false);
				if (property == null)
					continue;

				var resolvedValue = CssVariableResolver.Resolve(decl.Value, variables);
				if (string.IsNullOrEmpty(resolvedValue))
					continue;

				resolvedValue = Style.NormalizeValue(decl.Key, CssValueResolver.ResolveUnits(resolvedValue));

				object value;
				var cacheKey = (property, resolvedValue);
				try
				{
					lock (Style.ConvertedValues)
					{
						if (!Style.ConvertedValues.TryGetValue(cacheKey, out value))
							Style.ConvertedValues[cacheKey] = value = Style.Convert(element, resolvedValue, property);
					}
				}
				catch
				{
					// If conversion fails, skip this declaration
					continue;
				}

				setters.Add(new Setter { Property = property, Value = value });
			}

			if (setters.Count == 0)
				return;

			var vsm = VisualStateManager.GetVisualStateGroups(element);
			if (vsm == null)
			{
				vsm = new VisualStateGroupList();
				VisualStateManager.SetVisualStateGroups(element, vsm);
			}

			// Find or create the CommonStates group
			var commonStatesGroup = vsm.FirstOrDefault(g => string.Equals(g.Name, CommonStatesGroupName, StringComparison.Ordinal));
			bool newGroup = commonStatesGroup == null;
			if (newGroup)
				commonStatesGroup = new VisualStateGroup { Name = CommonStatesGroupName };

			// Without Normal/Unfocused states, leaving :hover/:focus would never unapply the pseudo-class setters
			EnsureState(commonStatesGroup, VisualStateManager.CommonStates.Normal, element);
			EnsureState(commonStatesGroup, VisualStateManager.CommonStates.Unfocused, element);

			var stateName = GetVsmStateName(pseudoClass);
			var visualState = commonStatesGroup.States.FirstOrDefault(s => string.Equals(s.Name, stateName, StringComparison.Ordinal));
			if (visualState == null)
			{
				visualState = new VisualState { Name = stateName, TargetType = element.GetType() };
				foreach (var setter in setters)
				{
					visualState.Setters.Add(setter);
					tracker?.TrackSetter(element, visualState, setter.Property, setter);
				}
				commonStatesGroup.States.Add(visualState);
			}
			else
			{
				UpdateStateSetters(element, visualState, stateSetters =>
				{
					foreach (var setter in setters)
					{
						// Replace instead of duplicating: re-applying a stylesheet must not accumulate setters
						for (int i = stateSetters.Count - 1; i >= 0; i--)
						{
							if (stateSetters[i].Property == setter.Property)
								stateSetters.RemoveAt(i);
						}
						stateSetters.Add(setter);
						tracker?.TrackSetter(element, visualState, setter.Property, setter);
					}
				});
			}

			if (newGroup)
				vsm.Add(commonStatesGroup);

			element.ChangeVisualStateInternal();
		}

		static void EnsureState(VisualStateGroup group, string name, VisualElement element)
		{
			if (!group.States.Any(s => string.Equals(s.Name, name, StringComparison.Ordinal)))
				group.States.Add(new VisualState { Name = name, TargetType = element.GetType() });
		}

		/// <summary>
		/// Mutates the setters of <paramref name="state"/>. If the state is currently active on
		/// <paramref name="element"/>, its setters are unapplied first and the state is re-entered afterwards,
		/// so the element reflects the new setters.
		/// </summary>
		internal static void UpdateStateSetters(VisualElement element, VisualState state, Action<IList<Setter>> update)
		{
			var context = element.GetContext(VisualStateManager.VisualStateGroupsProperty);
			bool isCurrent = false;
			SetterSpecificity vsgSpecificity = default;
			if (context != null)
			{
				var specificityAndValue = context.Values.GetSpecificityAndValue();
				vsgSpecificity = specificityAndValue.Key;
				if (specificityAndValue.Value is VisualStateGroupList groups)
				{
					foreach (var group in groups)
					{
						if (group.CurrentState == state)
						{
							isCurrent = true;
							break;
						}
					}
				}
			}

			if (isCurrent)
				VisualStateManager.UnapplyState(element, state, vsgSpecificity);

			update(state.Setters);

			if (isCurrent)
				VisualStateManager.GoToState(element, state.Name, force: true);
		}

		private static string GetVsmStateName(PseudoClass pseudoClass)
		{
			return pseudoClass switch
			{
				PseudoClass.Hover => VisualStateManager.CommonStates.PointerOver,
				PseudoClass.Focused => VisualStateManager.CommonStates.Focused,
				PseudoClass.Disabled => VisualStateManager.CommonStates.Disabled,
				_ => VisualStateManager.CommonStates.Normal
			};
		}
	}

	/// <summary>
	/// Enum for pseudo-class types.
	/// </summary>
	internal enum PseudoClass
	{
		None,
		Hover,
		Focused,
		Disabled
	}
}
