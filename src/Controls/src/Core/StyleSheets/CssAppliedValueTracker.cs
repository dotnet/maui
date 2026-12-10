#nullable disable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Microsoft.Maui.Controls.StyleSheets
{
	/// <summary>
	/// Records the property values and visual-state setters applied by a @media group so they can be
	/// removed again when the group's condition stops matching. Targets are held weakly.
	/// </summary>
	sealed class CssAppliedValueTracker
	{
		readonly Dictionary<Key, Setter> _entries = new Dictionary<Key, Setter>();
		int _pruneThreshold = 64;

		public void TrackValue(BindableObject target, BindableProperty property, SetterSpecificity specificity)
			=> Add(new Key(target, property, specificity, element: null), null);

		public void TrackSetter(VisualElement element, VisualState state, BindableProperty property, Setter setter)
			=> Add(new Key(state, property, default, element,
				setter.Value is PseudoClassStyleHandler.CssStateValue value ? value.FontComponent : 0), setter);

		public void TrackFontAttribute(BindableObject target, BindableProperty property, SetterSpecificity specificity, bool isWeight)
			=> Add(new Key(target, property, specificity, element: null, component: isWeight ? 2 : 1), null);

		void Add(Key key, Setter setter)
		{
			if (_entries.Count >= _pruneThreshold)
			{
				PruneDeadEntries();
				_pruneThreshold = Math.Max(64, _entries.Count * 2);
			}
			_entries[key] = setter;
		}

		void PruneDeadEntries()
		{
			List<Key> dead = null;
			foreach (var key in _entries.Keys)
			{
				if (!key.IsAlive)
					(dead ??= new List<Key>()).Add(key);
			}
			if (dead != null)
				foreach (var key in dead)
					_entries.Remove(key);
		}

		/// <summary>Removes every tracked value and setter from its target and forgets them.</summary>
		public void Revert()
		{
			if (_entries.Count == 0)
				return;

			var entries = new List<KeyValuePair<Key, Setter>>(_entries);
			_entries.Clear();

			foreach (var entry in entries)
			{
				var key = entry.Key;
				if (!key.Target.TryGetTarget(out var target))
					continue;

				if (entry.Value is Setter setter)
				{
					if (target is VisualState state && key.Element != null && key.Element.TryGetTarget(out var element))
					{
						PseudoClassStyleHandler.UpdateStateSetters(element, state, setters => setters.Remove(setter));
					}
				}
				else if (target is BindableObject bindable)
				{
					if (key.Component == 0)
						bindable.ClearValue(key.Property, key.Specificity);
					else
						CssFontAttributes.Clear(bindable, key.Property, key.Specificity, key.Component == 2);
				}
			}
		}

		readonly struct Key : IEquatable<Key>
		{
			readonly int _hashCode;

			public Key(object target, BindableProperty property, SetterSpecificity specificity, VisualElement element, int component = 0)
			{
				Target = new WeakReference<object>(target);
				Element = element != null ? new WeakReference<VisualElement>(element) : null;
				Property = property;
				Specificity = specificity;
				Component = component;
				_hashCode = (RuntimeHelpers.GetHashCode(target) * 397) ^ property.GetHashCode() ^ specificity.GetHashCode() ^ component;
			}

			public WeakReference<object> Target { get; }
			public WeakReference<VisualElement> Element { get; }
			public BindableProperty Property { get; }
			public SetterSpecificity Specificity { get; }
			public int Component { get; }
			public bool IsAlive => Target.TryGetTarget(out _);

			public bool Equals(Key other)
				=> _hashCode == other._hashCode
				&& ReferenceEquals(Property, other.Property)
				&& Specificity.Equals(other.Specificity)
				&& Component == other.Component
				&& Target.TryGetTarget(out var a) && other.Target.TryGetTarget(out var b) && ReferenceEquals(a, b);

			public override bool Equals(object obj) => obj is Key other && Equals(other);

			public override int GetHashCode() => _hashCode;
		}
	}
}
