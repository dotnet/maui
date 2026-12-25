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
			var entry = owners.Find(owner, property);
			if (entry is null)
			{
				entry = new(owner, property);
				owners.Entries.Add(entry);
			}

			owners.Current = entry;
			BindableObject.SetInheritedBindingContext(brush, owner.BindingContext);
		}

		public static void Release(Brush brush, VisualElement owner, BindableProperty property)
		{
			if (!BrushOwners.TryGetValue(brush, out var owners))
				return;

			var entry = owners.Find(owner, property);
			if (entry is null)
				return;

			owners.Entries.Remove(entry);
			if (owners.Current is { } current && current != entry && current.Owner.TryGetTarget(out _))
				return;

			for (int i = owners.Entries.Count - 1; i >= 0; i--)
			{
				var remaining = owners.Entries[i];
				if (remaining.Owner.TryGetTarget(out var target))
				{
					owners.Current = remaining;
					BindableObject.SetInheritedBindingContext(brush, target.BindingContext);
					return;
				}
			}

			BrushOwners.Remove(brush);
			BindableObject.SetInheritedBindingContext(brush, null);
		}

		sealed class Owners
		{
			public readonly List<OwnerEntry> Entries = new();
			public OwnerEntry? Current;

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

		sealed class OwnerEntry(VisualElement owner, BindableProperty property)
		{
			public readonly WeakReference<VisualElement> Owner = new(owner);
			public readonly BindableProperty Property = property;
		}
	}
}
