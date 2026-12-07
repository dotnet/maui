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
	/// set the eager notification delivered, but it is only built if a listener enumerates it. Listeners that
	/// may retain the notification receive <see cref="ToSnapshot"/> instead of this live scope.
	/// </summary>
	sealed class ResourceScopeChangedEventArgs : ResourcesChangedEventArgs
	{
		// The new parent; its chain defines which keys changed.
		readonly IElementDefinition _scope;

		// Set when a VisualElement with its own resources forwards the notification: keys it defines shadow the
		// ancestors' keys for its subtree, as they did when it filtered the eager key set.
		readonly ResourceDictionary _shadowingResources;
		readonly ResourceScopeChangedEventArgs _outer;
		readonly string[] _mergedStyleClasses;

		ResourceScopeChangedEventArgs(ScopeKeys keys, Func<string, object> resolver, IElementDefinition scope, ResourceDictionary shadowingResources, ResourceScopeChangedEventArgs outer, string[] mergedStyleClasses = null)
			: base(keys, resolver)
		{
			keys.Owner = this;
			_scope = scope;
			_shadowingResources = shadowingResources;
			_outer = outer;
			_mergedStyleClasses = mergedStyleClasses;
		}

		/// <param name="scope">The new parent.</param>
		/// <param name="resolver">Resolves values from the element whose parent changed.</param>
		public static ResourceScopeChangedEventArgs Create(IElementDefinition scope, Func<string, object> resolver)
			=> new ResourceScopeChangedEventArgs(new ScopeKeys(), resolver, scope, null, null);

		/// <summary>Returns the notification as seen below an element that defines <paramref name="resources"/>.</summary>
		public ResourceScopeChangedEventArgs ShadowedBy(ResourceDictionary resources, string[] mergedStyleClasses)
			=> new ResourceScopeChangedEventArgs(new ScopeKeys(), Resolver, _scope, resources, this, mergedStyleClasses);

		/// <summary>Captures keys and values before delivering the notification to a retaining listener.</summary>
		public ResourcesChangedEventArgs ToSnapshot()
		{
			var values = new Dictionary<string, object>(StringComparer.Ordinal);
			foreach (var key in Keys)
				values.Add(key, ResolveValue(key));

			return new ResourcesChangedEventArgs(values.Keys, key => values.TryGetValue(key, out var value) ? value : null);
		}

		public bool IsMergedStyleClassPhase => _shadowingResources is null && _mergedStyleClasses is not null;

		public ResourceScopeChangedEventArgs TakeMergedStyleClasses(ResourceDictionary resources, out string[] keys)
		{
			List<string> matches = null;
			foreach (var key in resources.Keys)
			{
				if (key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal) && Reaches(key))
					(matches ??= new List<string>()).Add(key);
			}

			keys = matches?.ToArray();
			if (keys is null)
				return null;

			_scope.SortInMergedResourceKeyOrder(keys, keys.Length);
			return new ResourceScopeChangedEventArgs(new ScopeKeys(), Resolver, _scope, null, null, keys);
		}

		/// <summary>Returns whether <paramref name="key"/> is in <see cref="ResourcesChangedEventArgs.Keys"/>.</summary>
		public bool Reaches(string key)
		{
			if (IsMergedStyleClassPhase)
				return Array.IndexOf(_mergedStyleClasses, key) >= 0;

			if (key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal))
			{
				// Classes that were already merged have been sent in an earlier phase.
				for (var e = this; e._shadowingResources is not null; e = e._outer)
				{
					if (e.WasMergedHere(key))
						return false;
				}
			}
			else
			{
				for (var e = this; e._shadowingResources is not null; e = e._outer)
				{
					if (e._shadowingResources.KeysContains(key))
						return false;
				}
			}

			return _scope.DefinesResourceKey(key);
		}

		bool WasMergedHere(string key) => _mergedStyleClasses is not null && Array.IndexOf(_mergedStyleClasses, key) >= 0;

		/// <summary>Sorts keys the receiver reached in <see cref="ResourcesChangedEventArgs.Keys"/> order.</summary>
		public void SortInMergedResourceKeyOrder(string[] keys, int count, int pendingCount = 0)
		{
			if (!IsMergedStyleClassPhase)
			{
				_scope.SortInMergedResourceKeyOrder(keys, count, pendingCount);
				return;
			}

			// A style-only phase has a fixed order even if a callback changes the resource scope.
			int next = pendingCount;
			foreach (var key in _mergedStyleClasses)
			{
				if (next == count)
					break;

				var index = Array.IndexOf(keys, key, next, count - next);
				if (index >= 0)
				{
					(keys[next], keys[index]) = (keys[index], keys[next]);
					next++;
				}
			}
		}

		IEnumerable<string> BuildKeys()
		{
			if (IsMergedStyleClassPhase)
				return _mergedStyleClasses;

			if (_shadowingResources is null)
				return _scope.GetMergedResourceKeySet();

			var keys = new List<string>();
			foreach (var key in _outer.Keys)
			{
				if (key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal) ? !WasMergedHere(key) : !_shadowingResources.KeysContains(key))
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
