#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Notifies an element and its descendants that the resources above them were replaced because the element
	/// got a new parent. Instead of listing every key of the new ancestor chain, receivers check their own
	/// DynamicResource keys with <see cref="Reaches"/>. <see cref="ResourcesChangedEventArgs.Keys"/> is the same key
	/// set the eager notification delivered, but it is only built if a listener enumerates it.
	/// </summary>
	sealed class ResourceScopeChangedEventArgs : ResourcesChangedEventArgs
	{
		// The new parent; its chain defines which keys changed.
		readonly IElementDefinition _scope;

		// Set when a VisualElement with its own resources forwards the notification: keys it defines shadow the
		// ancestors' keys for its subtree, as they did when it filtered the eager key set.
		readonly ResourceDictionary _shadowingResources;
		readonly ResourceScopeChangedEventArgs _outer;

		ResourceScopeChangedEventArgs(ScopeKeys keys, Func<string, object> resolver, IElementDefinition scope, ResourceDictionary shadowingResources, ResourceScopeChangedEventArgs outer)
			: base(keys, resolver)
		{
			keys.Owner = this;
			_scope = scope;
			_shadowingResources = shadowingResources;
			_outer = outer;
		}

		/// <param name="scope">The new parent.</param>
		/// <param name="resolver">Resolves values from the element whose parent changed.</param>
		public static ResourceScopeChangedEventArgs Create(IElementDefinition scope, Func<string, object> resolver)
			=> new ResourceScopeChangedEventArgs(new ScopeKeys(), resolver, scope, null, null);

		/// <summary>Returns the notification as seen below an element that defines <paramref name="resources"/>.</summary>
		public ResourceScopeChangedEventArgs ShadowedBy(ResourceDictionary resources)
			=> new ResourceScopeChangedEventArgs(new ScopeKeys(), Resolver, _scope, resources, this);

		/// <summary>Returns whether <paramref name="key"/> is in <see cref="ResourcesChangedEventArgs.Keys"/>.</summary>
		public bool Reaches(string key)
		{
			// Style classes merge across levels instead of being shadowed; an element that also defines one
			// combines its own styles with the ancestors'.
			if (!key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal))
			{
				for (var e = this; e._shadowingResources is not null; e = e._outer)
				{
					if (e._shadowingResources.KeysContains(key))
						return false;
				}
			}

			return _scope.DefinesResourceKey(key);
		}

		/// <summary>Sorts keys the receiver reached in <see cref="ResourcesChangedEventArgs.Keys"/> order.</summary>
		public void SortInMergedResourceKeyOrder(string[] keys, int count) => _scope.SortInMergedResourceKeyOrder(keys, count);

		IEnumerable<string> BuildKeys()
		{
			if (_shadowingResources is null)
				return _scope.GetMergedResourceKeySet();

			var keys = new List<string>();
			foreach (var key in _outer.Keys)
			{
				if (!_shadowingResources.KeysContains(key))
					keys.Add(key);
			}

			return keys;
		}

		sealed class ScopeKeys : IEnumerable<string>
		{
			IEnumerable<string> _keys;

			internal ResourceScopeChangedEventArgs Owner;

			IEnumerable<string> Keys => _keys ??= Owner.BuildKeys() ?? Array.Empty<string>();

			public IEnumerator<string> GetEnumerator() => Keys.GetEnumerator();

			IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
		}
	}
}
