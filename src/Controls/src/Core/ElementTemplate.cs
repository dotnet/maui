#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>Base class for <see cref="Microsoft.Maui.Controls.DataTemplate"/> and <see cref="Microsoft.Maui.Controls.ControlTemplate"/> classes.</summary>
	public class ElementTemplate : IElementDefinition
	{
		List<(Action<object, ResourcesChangedEventArgs> Handler, bool IncludeRemovals)> _changeHandlers;
		Element _parent;
		bool _canRecycle; // aka IsDeclarative

		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
		readonly Type _type;

		internal ElementTemplate()
		{
		}

		internal ElementTemplate(
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type type)
			: this()
		{
			if (type == null)
				throw new ArgumentNullException(nameof(type));

			_canRecycle = true;
			_type = type;

			LoadTemplate = () => Activator.CreateInstance(type);
		}

		internal ElementTemplate(Func<object> loadTemplate) : this() => LoadTemplate = loadTemplate ?? throw new ArgumentNullException(nameof(loadTemplate));

		public Func<object> LoadTemplate { get; set; }

		void IElementDefinition.AddResourcesChangedListener(Action<object, ResourcesChangedEventArgs> onchanged, bool includeRemovals)
		{
			_changeHandlers ??= new List<(Action<object, ResourcesChangedEventArgs>, bool)>(1);
			_changeHandlers.Add((onchanged, includeRemovals));
		}

		internal bool CanRecycle => _canRecycle;

		internal bool HasResourcesChangedListeners => _changeHandlers?.Count > 0;

		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
		internal Type Type => _type;

		Element IElementDefinition.Parent
		{
			get { return _parent; }
			set
			{
				if (_parent == value)
					return;
				_parent?.RemoveTemplateResourcesChangedListener(this);
				_parent = value;
				_parent?.AddTemplateResourcesChangedListener(this);
			}
		}

		void IElementDefinition.RemoveResourcesChangedListener(Action<object, ResourcesChangedEventArgs> onchanged)
		{
			if (_changeHandlers == null)
				return;
			for (var i = 0; i < _changeHandlers.Count; i++)
			{
				if (_changeHandlers[i].Handler != onchanged)
					continue;
				_changeHandlers.RemoveAt(i);
				break;
			}
		}

		/// <summary>Used by the XAML infrastructure to load data templates and set up the content of the resulting UI.</summary>
		public object CreateContent()
		{
			if (LoadTemplate == null)
			{
				// Returning a Label here instead of throwing an exception because HotReload may temporarily be in state
				// where the user is creating a template; this keeps everything else (which expects a result from CreateContent)
				// from crashing during that time. 
				return new Label();
			}

			if (this is DataTemplateSelector)
				throw new InvalidOperationException("Cannot call CreateContent directly on a DataTemplateSelector");

			object item = LoadTemplate();
			SetupContent(item);

			if (item is Element elem)
				elem.IsTemplateRoot = true;

			return item;
		}

		internal virtual void SetupContent(object item)
		{
		}

		internal void OnResourcesChanged(ResourcesChangedEventArgs e)
		{
			if (!HasResourcesChangedListeners)
				return;
			// A preceding callback can add the first listener after the element's snapshot check.
			if (e is ResourceScopeChangedEventArgs scope)
				e = scope.ToSnapshot();
			if (e.IsRemoval)
			{
				foreach (var (handler, includeRemovals) in _changeHandlers.ToArray())
					if (includeRemovals)
						handler(this, e);
			}
			else
			{
				foreach (var (handler, _) in _changeHandlers)
					handler(this, e);
			}
		}
	}
}
