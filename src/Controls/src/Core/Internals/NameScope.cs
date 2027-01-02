#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>Provides XAML namescope functionality for resolving named elements.</summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public class NameScope : INameScope
	{
		/// <summary>Bindable property for <see cref="NameScope"/>.</summary>
		[BindableProperty<INameScope>]
		public static readonly BindableProperty NameScopeProperty =
			BindableProperty<INameScope>.CreateCompatible("NameScope", typeof(NameScope), default(INameScope));

		// Most scopes (style resources, template instances without x:Name) never register a name,
		// so both maps are created on the first RegisterName.
		Dictionary<string, object> _names;
		Dictionary<object, string> _values;

		object INameScope.FindByName(string name)
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			ArgumentNullException.ThrowIfNull(name);
			return _names is not null && _names.TryGetValue(name, out var element) ? element : null;
		}

		void INameScope.RegisterName(string name, object scopedElement)
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			ArgumentNullException.ThrowIfNull(name);
			_names ??= new Dictionary<string, object>(StringComparer.Ordinal);
			_values ??= new Dictionary<object, string>();
			if (_names.ContainsKey(name))
				throw new ArgumentException($"An element with the key '{name}' already exists in NameScope", nameof(name));

			_names[name] = scopedElement;
			_values[scopedElement] = name;
		}

		//used by VS Live Visual Tree
		internal string NameOf(object scopedObject)
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			ArgumentNullException.ThrowIfNull(scopedObject);
			return _values is not null && _values.TryGetValue(scopedObject, out var name) ? name : null;
		}

		/// <summary>Gets the namescope attached to the bindable object.</summary>
		public static INameScope GetNameScope(BindableObject bindable)
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			return bindable.GetValue((BindableProperty<INameScope>)NameScopeProperty);
		}

		/// <summary>Attaches a namescope to the bindable object.</summary>
		public static void SetNameScope(BindableObject bindable, INameScope value)
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			if (bindable.GetValue(NameScopeProperty) == null)
				bindable.SetValue((BindableProperty<INameScope>)NameScopeProperty, value);
		}

		void INameScope.UnregisterName(string name)
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			if (name == null)
				throw new ArgumentNullException(nameof(name));

			if (name == "")
				throw new ArgumentException("name was provided as empty string.", nameof(name));

			if (_names is null || !_names.Remove(name, out var scopedElement))
				throw new ArgumentException("name provided had not been registered.", nameof(name));

			_values.Remove(scopedElement);
		}
	}
}
