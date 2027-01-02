#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.Maui.ApplicationModel;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Tracks style setters and dynamic resources whose value is an <see cref="AppThemeBinding"/> with only
	/// constant values, so they follow theme changes without a cloned binding per target property.
	/// </summary>
	/// <remarks>
	/// One instance per element, created on demand. The owning <see cref="Element"/> forwards its resource
	/// change notifications directly, so no listener delegate is registered. Each entry references the
	/// setter's own (shared) <see cref="AppThemeBinding"/> for the values.
	/// </remarks>
	sealed class AppThemeSetterValues
	{
		readonly Element _owner;
		Entry[] _entries = new Entry[2];
		int _count;
		AppTheme _appliedTheme;
		bool _suspended;

		AppThemeSetterValues(Element owner) => _owner = owner;

		/// <summary>
		/// Whether a setter with <paramref name="value"/> applied at <paramref name="specificity"/> can use this
		/// lightweight form instead of a cloned binding.
		/// </summary>
		/// <remarks>
		/// Setters at or above <see cref="SetterSpecificity.FromBinding"/> (such as visual state setters) keep the
		/// binding path, because <see cref="BindableObject.SetBinding(BindableProperty, IBinding, SetterSpecificity)"/>
		/// demotes higher manual values for those.
		/// </remarks>
		internal static bool CanApply(BindableObject target, BindableProperty property, object? value, SetterSpecificity specificity, out Element element, out AppThemeBinding values)
		{
			if (target is Element e && value is AppThemeBinding binding && specificity < SetterSpecificity.FromBinding &&
				property != BindableObject.BindingContextProperty && !property.IsReadOnly &&
				binding.HasOnlyConstantValues && !e.GetIsBound(property) &&
				(e.AppThemeSetterValues?.IndexOf(property) ?? -1) < 0)
			{
				element = e;
				values = binding;
				return true;
			}

			element = null!;
			values = null!;
			return false;
		}

		internal static void Apply(Element element, BindableProperty property, AppThemeBinding values, SetterSpecificity specificity)
		{
			var setterValues = element.AppThemeSetterValues ??= new AppThemeSetterValues(element);
			setterValues.Set(property, values, specificity, fromDynamicResource: false);
		}

		/// <summary>Removes the setter entry for <paramref name="property"/> at <paramref name="specificity"/>, if any.</summary>
		internal static bool Remove(Element element, BindableProperty property, SetterSpecificity specificity)
			=> Remove(element, property, specificity, fromDynamicResource: false);

		/// <summary>
		/// Whether a dynamic resource that resolved to <paramref name="value"/> should follow the app theme
		/// instead of assigning the <see cref="AppThemeBinding"/> object itself to <paramref name="property"/>.
		/// </summary>
		internal static bool CanApplyDynamicResource(BindableProperty property, object value, out AppThemeBinding values)
		{
			if (value is AppThemeBinding binding && binding.HasOnlyConstantValues && !property.IsReadOnly &&
				!property.ReturnType.IsInstanceOfType(binding))
			{
				values = binding;
				return true;
			}

			values = null!;
			return false;
		}

		/// <summary>Applies the theme value of a dynamic resource and keeps it in sync with theme changes.</summary>
		/// <remarks>The value is set without clearing the dynamic resource, so a later resource change still applies.</remarks>
		internal static void ApplyDynamicResource(Element element, BindableProperty property, AppThemeBinding values, SetterSpecificity specificity)
		{
			var setterValues = element.AppThemeSetterValues ??= new AppThemeSetterValues(element);
			setterValues.Set(property, values, specificity, fromDynamicResource: true);
		}

		/// <summary>Stops following the theme for the dynamic resource on <paramref name="property"/> at <paramref name="specificity"/>.</summary>
		internal static bool RemoveDynamicResource(Element element, BindableProperty property, SetterSpecificity specificity)
			=> Remove(element, property, specificity, fromDynamicResource: true);

		static bool Remove(Element element, BindableProperty property, SetterSpecificity specificity, bool fromDynamicResource)
		{
			var setterValues = element.AppThemeSetterValues;
			if (setterValues is null)
				return false;

			var index = setterValues.IndexOf(property, specificity, fromDynamicResource);
			if (index < 0)
				return false;

			setterValues.RemoveEntry(index);
			return true;
		}

		internal bool RemoveBinding(BindableProperty property)
		{
			var index = IndexOf(property);
			if (index < 0)
				return false;

			RemoveEntry(index);
			return true;
		}

		internal bool TryTakeBinding(BindableProperty property, out AppThemeBinding binding, out SetterSpecificity specificity)
		{
			var index = IndexOf(property);
			if (index < 0)
			{
				binding = null!;
				specificity = default;
				return false;
			}

			var entry = _entries[index];
			RemoveEntry(index);
			binding = (AppThemeBinding)entry.Values.Clone();
			specificity = entry.Specificity;
			return true;
		}

		/// <summary>Called by the owner for every resource change it observes, including parent changes.</summary>
		internal void OnResourcesChanged(IEnumerable<string> keys, Func<string, object?>? resolver, bool isRemoval)
		{
			if (isRemoval || !AppThemeBinding.ContainsAppThemeResource(keys))
				return;

			object? theme = resolver is not null
				? resolver(AppThemeBinding.AppThemeResource)
				: _owner.TryGetResource(AppThemeBinding.AppThemeResource, out var resolved) ? resolved : null;

			ApplyIfThemeChanged(theme);
		}

		/// <summary>Called by the owner when it gets a new parent and its resource scope changes.</summary>
		internal void OnResourceScopeChanged(ResourceScopeChangedEventArgs e)
		{
			if (e.Reaches(AppThemeBinding.AppThemeResource))
				ApplyIfThemeChanged(e.Resolver(AppThemeBinding.AppThemeResource));
		}

		/// <summary>Called by the owner for value-based (legacy) resource change notifications.</summary>
		internal void OnResourcesChanged(IEnumerable<KeyValuePair<string, object>> values)
		{
			if (values is Dictionary<string, object> dictionary && ReferenceEquals(dictionary.Comparer, StringComparer.Ordinal))
			{
				if (dictionary.TryGetValue(AppThemeBinding.AppThemeResource, out var theme))
					ApplyIfThemeChanged(theme);
				return;
			}

			foreach (var value in values)
			{
				if (string.Equals(value.Key, AppThemeBinding.AppThemeResource, StringComparison.Ordinal))
				{
					ApplyIfThemeChanged(value.Value);
					return;
				}
			}
		}

		/// <summary>Stops following theme changes, like <see cref="AppThemeBinding.Unapply(bool)"/> for bound setters.</summary>
		internal void Suspend() => _suspended = true;

		/// <summary>Resumes following theme changes and reapplies the current theme values.</summary>
		internal void Resume()
		{
			if (!_suspended)
				return;

			_suspended = false;
			_appliedTheme = AppTheme.Unspecified;
			ApplyAll();
		}

		void ApplyIfThemeChanged(object? theme)
		{
			if (_suspended || !AppThemeBinding.TryUpdateTheme(theme, ref _appliedTheme))
				return;

			ApplyAll();
		}

		void ApplyAll()
		{
			// Applying a value can run property-changed callbacks that apply or remove setters on this element.
			if (_count == 1)
			{
				Apply(_entries[0]);
				return;
			}

			var entries = new Entry[_count];
			Array.Copy(_entries, entries, _count);
			foreach (var entry in entries)
			{
				var index = IndexOf(entry.Property, entry.Specificity, entry.FromDynamicResource);
				if (index >= 0)
					Apply(_entries[index]);
			}
		}

		void Apply(Entry entry)
			=> entry.Values.ApplyValue(_owner, entry.Property, entry.Specificity, entry.FromDynamicResource);

		void Set(BindableProperty property, AppThemeBinding values, SetterSpecificity specificity, bool fromDynamicResource)
		{
			var index = IndexOf(property, specificity, fromDynamicResource);
			if (index < 0)
			{
				if (_count == _entries.Length)
					Array.Resize(ref _entries, _count * 2);
				index = _count++;
			}

			var entry = new Entry(property, specificity, values, fromDynamicResource);
			_entries[index] = entry;
			_appliedTheme = AppTheme.Unspecified;
			Apply(entry);
		}

		void RemoveEntry(int index)
		{
			_count--;
			if (index < _count)
				Array.Copy(_entries, index + 1, _entries, index, _count - index);
			_entries[_count] = default;
			if (_count == 0)
				_owner.AppThemeSetterValues = null;
		}

		// Setter entries stand in for bindings; dynamic resource entries are not bindings and are skipped.
		int IndexOf(BindableProperty property)
		{
			for (var i = 0; i < _count; i++)
				if (_entries[i].Property == property && !_entries[i].FromDynamicResource)
					return i;

			return -1;
		}

		int IndexOf(BindableProperty property, SetterSpecificity specificity, bool fromDynamicResource)
		{
			for (var i = 0; i < _count; i++)
			{
				var entry = _entries[i];
				if (entry.Property == property && entry.Specificity == specificity && entry.FromDynamicResource == fromDynamicResource)
					return i;
			}

			return -1;
		}

		readonly struct Entry
		{
			public Entry(BindableProperty property, SetterSpecificity specificity, AppThemeBinding values, bool fromDynamicResource)
			{
				Property = property;
				Specificity = specificity;
				Values = values;
				FromDynamicResource = fromDynamicResource;
			}

			public BindableProperty Property { get; }
			public SetterSpecificity Specificity { get; }
			public AppThemeBinding Values { get; }
			public bool FromDynamicResource { get; }
		}
	}
}
