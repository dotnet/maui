#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Sets a property value within a <see cref="Style"/> or <see cref="TriggerBase"/>.
	/// </summary>
	[ContentProperty(nameof(Value))]
	[RequireService(
		[typeof(IValueConverterProvider),
		 typeof(XamlLineInfo)])]
	public sealed class Setter : IValueProvider
	{
		/// <summary>
		/// Gets or sets the name of the element to which the setter applies.
		/// </summary>
		public string TargetName { get; set; }

		/// <summary>
		/// Gets or sets the <see cref="BindableProperty"/> to set.
		/// </summary>
		public BindableProperty Property { get; set; }

		/// <summary>
		/// Gets or sets the value to apply to the property.
		/// </summary>
		public object Value { get; set; }

		object IValueProvider.ProvideValue(IServiceProvider serviceProvider)
		{
			if (Property == null)
				throw new XamlParseException("Property not set", serviceProvider);
			var valueconverter = serviceProvider.GetService(typeof(IValueConverterProvider)) as IValueConverterProvider;

			MemberInfo minforetriever()
			{
				MemberInfo minfo = null;
				try
				{
					minfo = Property.DeclaringType.GetRuntimeProperty(Property.PropertyName);
				}
				catch (AmbiguousMatchException e)
				{
					throw new XamlParseException($"Multiple properties with name '{Property.DeclaringType}.{Property.PropertyName}' found.", serviceProvider, innerException: e);
				}
				if (minfo != null)
					return minfo;
				try
				{
					return Property.DeclaringType.GetRuntimeMethod("Get" + Property.PropertyName, new[] { typeof(BindableObject) });
				}
				catch (AmbiguousMatchException e)
				{
					throw new XamlParseException($"Multiple methods with name '{Property.DeclaringType}.Get{Property.PropertyName}' found.", serviceProvider, innerException: e);
				}
			}

			object value = valueconverter.Convert(Value, Property.ReturnType, minforetriever, serviceProvider);
			Value = value;
			return this;
		}

		internal void Apply(BindableObject target, SetterSpecificity specificity)
		{
			if (target == null)
				throw new ArgumentNullException(nameof(target));

			var targetObject = target;

			if (!string.IsNullOrEmpty(TargetName) && target is Element element)
				targetObject = FindTargetByName(element, TargetName) ?? throw new XamlParseException($"Cannot resolve '{TargetName}' as Setter Target for '{target}'.");

			if (Property == null)
				return;

			if (Value is StyleSheets.PseudoClassStyleHandler.CssStateValue css)
				css.Apply(targetObject, Property);
			else if (AppThemeSetterValues.CanApply(targetObject, Property, GetThemeSnapshot(), specificity, out var themedElement, out var themeValues))
				AppThemeSetterValues.Apply(themedElement, Property, themeValues, specificity);
			else if (Value is BindingBase binding)
				targetObject.SetBinding(Property, binding.Clone(), specificity);
			else if (Value is DynamicResource dynamicResource)
				targetObject.SetDynamicResource(Property, dynamicResource.Key, specificity);
			else if (Value is IList<VisualStateGroup> visualStateGroupCollection)
				targetObject.SetValue(Property, visualStateGroupCollection.Clone(), specificity);
			else if (Value is Style style && (Property == StyleableElement.StyleProperty || Property == Span.StyleProperty))
			{
				// When setting a Style through a Setter (e.g., in VisualStateManager),
				// we need to call the Style's Apply method to ensure all its setters are applied
				((IStyle)style).Apply(targetObject, specificity);
			}
			else
				targetObject.SetValue(Property, Value, specificity: specificity);
		}

		AppThemeBinding _themeSnapshot;
		AppThemeBinding _themeSnapshotSource;
		int _themeSnapshotVersion;

		// Targets share one copy of the theme values, like the per-target clones they replace: editing the
		// setter's AppThemeBinding afterwards affects only targets the setter is applied to later.
		object GetThemeSnapshot()
		{
			if (Value is not AppThemeBinding binding)
				return Value;

			if (!ReferenceEquals(_themeSnapshotSource, binding) || _themeSnapshotVersion != binding.Version)
			{
				_themeSnapshot = (AppThemeBinding)binding.Clone();
				_themeSnapshotSource = binding;
				_themeSnapshotVersion = binding.Version;
			}

			return _themeSnapshot;
		}

		internal void UnApply(BindableObject target, SetterSpecificity specificity)
		{
			if (target == null)
				throw new ArgumentNullException(nameof(target));

			var targetObject = target;

			if (!string.IsNullOrEmpty(TargetName) && target is Element element)
				targetObject = FindTargetByName(element, TargetName) ?? throw new ArgumentNullException(nameof(targetObject));

			if (Property == null)
				return;
			if (Value is StyleSheets.PseudoClassStyleHandler.CssStateValue css)
			{
				css.Unapply(targetObject, Property);
				return;
			}
			// Remove a themed entry even if Value has changed since Apply (e.g. Hot Reload).
			if (targetObject is Element themedElement)
				AppThemeSetterValues.Remove(themedElement, Property, specificity);
			if (Value is BindingBase binding)
				targetObject.RemoveBinding(Property, specificity);
			else if (Value is DynamicResource dynamicResource)
				targetObject.RemoveDynamicResource(Property, specificity);
			else if (Value is Style style && (Property == StyleableElement.StyleProperty || Property == Span.StyleProperty))
			{
				// When un-applying a Style that was set through a Setter,
				// we need to call the Style's UnApply method to properly clean up
				((IStyle)style).UnApply(targetObject);
				return;
			}
			targetObject.ClearValue(Property, specificity);
		}

		internal static BindableObject FindTargetByName(Element element, string name)
		{
			// Try standard lookup first (works for same or child namescopes)
			if (element.FindByName(name) is BindableObject target)
				return target;

			// Walk up parent tree to handle ControlTemplate namescope boundaries
			var current = element.Parent;
			while (current != null)
			{
				var namescope = current.GetNameScope();
				if (namescope?.FindByName(name) is BindableObject parentTarget)
					return parentTarget;

				current = current.Parent;
			}

			return null;
		}
	}
}
