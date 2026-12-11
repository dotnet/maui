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
		static readonly ConditionalWeakTable<VisualElement, WindowValues> s_windowValues = new();

		readonly Dictionary<Key, Setter> _entries = new Dictionary<Key, Setter>();
		readonly WeakReference<Window> _window;
		int _pruneThreshold = 64;

		internal CssAppliedValueTracker(Element scope)
			=> _window = scope is Window window ? new(window) : null;

		internal static void PrepareForScope(VisualElement element, Element scope)
		{
			if (!s_windowValues.TryGetValue(element, out var values)
				|| (values.Window.TryGetTarget(out var previous) && ReferenceEquals(previous, scope)))
				return;

			// Remove only the outgoing window's contributions, before evaluating the destination cascade.
			s_windowValues.Remove(element);
			foreach (var (tracker, key) in values.Entries)
			{
				if (tracker._entries.TryGetValue(key, out var setter))
				{
					tracker._entries.Remove(key);
					RevertEntry(element, key, setter);
				}
			}
		}

		public void TrackValue(VisualElement target, BindableProperty property, SetterSpecificity specificity)
			=> Add(target, new Key(target, property, specificity, element: null), null);

		public void TrackSetter(VisualElement element, VisualState state, BindableProperty property, Setter setter)
			=> Add(element, new Key(state, property, default, element,
				setter.Value is PseudoClassStyleHandler.CssStateValue value ? value.FontComponent : 0), setter);

		public void TrackFontAttribute(VisualElement target, BindableProperty property, SetterSpecificity specificity, bool isWeight)
			=> Add(target, new Key(target, property, specificity, element: null, component: isWeight ? 2 : 1), null);

		void Add(VisualElement element, Key key, Setter setter)
		{
			if (_entries.Count >= _pruneThreshold)
			{
				PruneDeadEntries();
				_pruneThreshold = Math.Max(64, _entries.Count * 2);
			}
			_entries[key] = setter;
			if (_window != null)
			{
				if (!s_windowValues.TryGetValue(element, out var values))
				{
					values = new WindowValues(_window);
					s_windowValues.Add(element, values);
				}
				values.Entries.Add((this, key));
			}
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

				var element = target as VisualElement;
				if (key.Element != null)
					key.Element.TryGetTarget(out element);
				if (element == null)
					continue;

				if (_window != null && s_windowValues.TryGetValue(element, out var values))
				{
					values.Entries.Remove((this, key));
					if (values.Entries.Count == 0)
						s_windowValues.Remove(element);
				}

				RevertEntry(element, key, entry.Value);
			}
		}

		static void RevertEntry(VisualElement element, Key key, Setter setter)
		{
			if (setter != null)
			{
				if (key.Target.TryGetTarget(out var target) && target is VisualState state && state.Setters.Contains(setter))
					PseudoClassStyleHandler.UpdateStateSetters(element, state, setters => setters.Remove(setter));
			}
			else if (key.Component == 0)
				element.ClearValue(key.Property, key.Specificity);
			else
				CssFontAttributes.Clear(element, key.Property, key.Specificity, key.Component == 2);
		}

		sealed class WindowValues(WeakReference<Window> window)
		{
			public readonly WeakReference<Window> Window = window;
			public readonly HashSet<(CssAppliedValueTracker Tracker, Key Key)> Entries = new();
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
