#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Microsoft.Maui.Controls
{
	static class BrushBindingContext
	{
		static readonly ConditionalWeakTable<Brush, Owners> BrushOwners = new();

		public static void Apply(Brush brush, VisualElement owner, BindableProperty property)
		{
			if (brush is ImmutableBrush)
				return;

			var owners = BrushOwners.GetValue(brush, static _ => new());
			owners.HasInputStroke |= property == InputBorderElement.StrokeProperty;
			var entry = owners.Find(owner, property);
			if (entry is null)
			{
				entry = new(brush, owner, property);
				owners.Entries.Add(entry);
			}

			Update(brush, owners, entry, owner);
		}

		public static void Release(Brush brush, VisualElement owner, BindableProperty property)
		{
			if (!BrushOwners.TryGetValue(brush, out var owners))
				return;

			var entry = owners.Find(owner, property);
			if (entry is null)
				return;

			entry.Detach(owner);
			owners.Entries.Remove(entry);
			if (owners.Entries.Count == 0)
				BrushOwners.Remove(brush);

			if (owners.Current is not { } current || current == entry || !current.Owner.TryGetTarget(out _))
				SelectRemainingOwner(brush, owners);
		}

		static void Update(Brush brush, Owners owners, OwnerEntry entry, VisualElement owner)
		{
			if (entry.CanSupplyContext(owners, owner))
			{
				owners.Current = entry;
				BindableObject.SetInheritedBindingContext(brush, owner.BindingContext);
			}
			else if (owners.Current == entry)
			{
				SelectRemainingOwner(brush, owners);
			}
		}

		static void SelectRemainingOwner(Brush brush, Owners owners)
		{
			for (int i = owners.Entries.Count - 1; i >= 0; i--)
			{
				var remaining = owners.Entries[i];
				if (remaining.Owner.TryGetTarget(out var target) && remaining.CanSupplyContext(owners, target))
				{
					owners.Current = remaining;
					BindableObject.SetInheritedBindingContext(brush, target.BindingContext);
					return;
				}
			}

			owners.Current = null;
			BindableObject.SetInheritedBindingContext(brush, null);
		}

		sealed class Owners
		{
			public readonly List<OwnerEntry> Entries = new();
			public OwnerEntry? Current;
			public bool HasInputStroke;

			public OwnerEntry? Find(VisualElement owner, BindableProperty property)
			{
				OwnerEntry? match = null;
				for (int i = Entries.Count - 1; i >= 0; i--)
				{
					var entry = Entries[i];
					if (!entry.Owner.TryGetTarget(out var target))
						Entries.RemoveAt(i);
					else if (ReferenceEquals(target, owner) && entry.Property == property)
						match = entry;
				}

				return match;
			}
		}

		sealed class OwnerEntry
		{
			readonly Brush _brush;
			bool _wasInWindow;

			public readonly WeakReference<VisualElement> Owner;
			public readonly BindableProperty Property;

			public OwnerEntry(Brush brush, VisualElement owner, BindableProperty property)
			{
				_brush = brush;
				Owner = new(owner);
				Property = property;
				_wasInWindow = owner.Window is not null;

				// Input strokes already watch the window in InputBorderStrokeObserver.
				if (property != InputBorderElement.StrokeProperty)
					((IControlsVisualElement)owner).WindowChanged += OnWindowChanged;
			}

			public bool CanSupplyContext(Owners owners, VisualElement owner) =>
				!owners.HasInputStroke || !_wasInWindow || owner.Window is not null;

			public void Detach(VisualElement owner)
			{
				if (Property != InputBorderElement.StrokeProperty)
					((IControlsVisualElement)owner).WindowChanged -= OnWindowChanged;
			}

			void OnWindowChanged(object? sender, EventArgs e)
			{
				if (sender is VisualElement owner)
				{
					_wasInWindow |= owner.Window is not null;
					if (BrushOwners.TryGetValue(_brush, out var owners) && owners.HasInputStroke && owners.Entries.Contains(this))
						Update(_brush, owners, this, owner);
				}
			}
		}
	}
}
