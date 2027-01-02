#nullable disable
using System;
using System.Buffers;
using System.Collections.Generic;
using Microsoft.Maui.ApplicationModel;

namespace Microsoft.Maui.Controls
{
	static class ResourcesExtensions
	{
		public static IEnumerable<KeyValuePair<string, object>> GetMergedResources(this IElementDefinition element)
		{
			return GetMergedResources(element, null);
		}

		/// <summary>
		/// Adds the same entries <see cref="GetMergedResources(IElementDefinition)"/> returns to <paramref name="resources"/>,
		/// without allocating iterators or resolving values that are not collected.
		/// </summary>
		internal static void CollectMergedResources(this IElementDefinition element, Dictionary<string, object> resources)
		{
			while (element != null)
			{
				if (element is IResourcesProvider { IsResourcesCreated: true } provider)
				{
					var dictionary = provider.Resources;
					dictionary.CollectMergedResourcesTo(dictionary, resources);
				}

				if (element is Application app)
				{
					var systemResources = app.SystemResources;
					if (systemResources is ResourceDictionary systemDictionary)
						systemDictionary.CollectOwnResourcesTo(resources);
					else if (systemResources is not null)
					{
						foreach (KeyValuePair<string, object> res in systemResources)
						{
							if (!resources.ContainsKey(res.Key))
								resources.Add(res.Key, res.Value);
							else if (res.Key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal))
								MergeStyleClass(resources, res.Key, res.Value);
						}
					}

					resources[AppThemeBinding.AppThemeResource] = BoxAppTheme(app.RequestedTheme);
				}

				element = element.Parent;
			}
		}

		static readonly object[] s_boxedAppThemes = { AppTheme.Unspecified, AppTheme.Light, AppTheme.Dark };

		static object BoxAppTheme(AppTheme theme)
			=> (uint)theme < (uint)s_boxedAppThemes.Length ? s_boxedAppThemes[(int)theme] : theme;

		internal static void MergeStyleClass(Dictionary<string, object> resources, string key, object styles)
		{
			var mergedClassStyles = new List<Style>(resources[key] as List<Style>);
			mergedClassStyles.AddRange(styles as List<Style>);
			resources[key] = mergedClassStyles;
		}

		static IEnumerable<KeyValuePair<string, object>> GetMergedResources(this IElementDefinition element, HashSet<string> requestedKeys)
		{
			Dictionary<string, object> resources = null;
			while (element != null)
			{
				var ve = element as IResourcesProvider;
				if (ve != null && ve.IsResourcesCreated)
				{
					if (requestedKeys == null)
						resources = resources ?? new(StringComparer.Ordinal);

					foreach (KeyValuePair<string, object> res in ve.Resources.MergedResources)
					{
						if (requestedKeys != null && !requestedKeys.Contains(res.Key))
							continue;

						resources = resources ?? new(StringComparer.Ordinal);
						// If a MergedDictionary value is overridden for a DynamicResource, 
						// it comes out later in the enumeration of MergedResources
						// TryGetValue ensures we pull the up-to-date value for the key
						if (!resources.ContainsKey(res.Key) && ve.Resources.TryGetValue(res.Key, out object value))
							resources.Add(res.Key, value);
						else if (res.Key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal))
						{
							var mergedClassStyles = new List<Style>(resources[res.Key] as List<Style>);
							mergedClassStyles.AddRange(res.Value as List<Style>);
							resources[res.Key] = mergedClassStyles;
						}
					}
				}
				var app = element as Application;
				if (app != null && GetSystemResources(app, requestedKeys) is { } systemResources)
				{
					if (requestedKeys == null)
						resources = resources ?? new Dictionary<string, object>(8, StringComparer.Ordinal);

					foreach (KeyValuePair<string, object> res in systemResources)
					{
						if (requestedKeys != null && !requestedKeys.Contains(res.Key))
							continue;

						resources = resources ?? new Dictionary<string, object>(8, StringComparer.Ordinal);
						if (!resources.ContainsKey(res.Key))
							resources.Add(res.Key, res.Value);
						else if (res.Key.StartsWith(Style.StyleClassPrefix, StringComparison.Ordinal))
						{
							var mergedClassStyles = new List<Style>(resources[res.Key] as List<Style>);
							mergedClassStyles.AddRange(res.Value as List<Style>);
							resources[res.Key] = mergedClassStyles;
						}
					}
				}
				if (app != null && (requestedKeys == null || requestedKeys.Contains(AppThemeBinding.AppThemeResource)))
				{
					resources = resources ?? new(StringComparer.Ordinal);
					resources[AppThemeBinding.AppThemeResource] = app.RequestedTheme;
				}

				element = element.Parent;
			}
			return resources;
		}

		static Internals.IResourceDictionary GetSystemResources(Application app, HashSet<string> requestedKeys)
		{
			if (requestedKeys == null)
				return app.SystemResources;

			foreach (var key in requestedKeys)
			{
				if (app.TryGetSystemResources(key, out var systemResources))
					return systemResources;
			}

			return null;
		}

		internal static IEnumerable<KeyValuePair<string, object>> GetMergedResourcesForKeys(this IElementDefinition element, IEnumerable<string> keys)
		{
			if (element == null || keys == null)
				return null;

			HashSet<string> requestedKeys = null;
			foreach (var key in keys)
			{
				if (string.IsNullOrEmpty(key))
					continue;

				requestedKeys ??= new HashSet<string>(StringComparer.Ordinal);
				requestedKeys.Add(key);
			}

			if (requestedKeys == null || requestedKeys.Count == 0)
				return null;

			return GetMergedResourcesForKeys(element, requestedKeys);
		}

		internal static IEnumerable<KeyValuePair<string, object>> GetMergedResourcesForKeys(this IElementDefinition element, HashSet<string> requestedKeys)
		{
			if (element == null || requestedKeys == null || requestedKeys.Count == 0)
				return null;

			return GetMergedResources(element, requestedKeys);
		}

		/// <summary>
		/// Gets all merged resource keys without resolving lazy values.
		/// Used for resource change propagation where values are looked up on-demand.
		/// </summary>
		public static IEnumerable<string> GetMergedResourceKeys(this IElementDefinition element)
			=> GetMergedResourceKeySet(element);

		internal static HashSet<string> GetMergedResourceKeySet(this IElementDefinition element)
		{
			// Size the set up front so propagating to recycled children doesn't repeatedly grow it.
			int capacity = 0;
			bool hasKeys = false;
			for (var current = element; current != null; current = current.Parent)
			{
				if (current is IResourcesProvider { IsResourcesCreated: true } provider)
				{
					hasKeys = true;
					capacity += provider.Resources.GetMergedResourceKeyCountEstimate();
				}
				if (current is Application app)
				{
					hasKeys = true;
					capacity += 1 + (app.SystemResourcesIfKeysUnknown is ResourceDictionary systemDictionary ? systemDictionary.Count : Application.SystemStyleKeys.Length);
				}
			}

			if (!hasKeys)
				return null;

#if NETSTANDARD2_0
			var keys = new HashSet<string>(StringComparer.Ordinal);
#else
			var keys = new HashSet<string>(capacity, StringComparer.Ordinal);
#endif
			while (element != null)
			{
				var ve = element as IResourcesProvider;
				if (ve != null && ve.IsResourcesCreated)
					ve.Resources.AddMergedResourceKeysTo(keys);

				if (element is Application app)
				{
					var systemResources = app.SystemResourcesIfKeysUnknown;
					if (systemResources is ResourceDictionary systemDictionary)
						systemDictionary.AddKeysTo(keys);
					else if (systemResources != null)
					{
						foreach (var kvp in systemResources)
							keys.Add(kvp.Key);
					}
					else
					{
						// Without creating the system resources, only these keys can be reached (see TryGetSystemResources).
						foreach (var key in Application.SystemStyleKeys)
							keys.Add(key);
					}

					keys.Add(AppThemeBinding.AppThemeResource);
				}

				element = element.Parent;
			}
			return keys;
		}

		/// <summary>
		/// Returns whether any element from <paramref name="element"/> up has a resource dictionary or is the
		/// application, i.e. whether <see cref="GetMergedResourceKeySet"/> returns a set.
		/// </summary>
		internal static bool HasResourceScope(this IElementDefinition element)
		{
			for (; element != null; element = element.Parent)
			{
				if (element is IResourcesProvider { IsResourcesCreated: true } || element is Application)
					return true;
			}

			return false;
		}

		/// <summary>
		/// Returns whether <see cref="GetMergedResourceKeySet"/> would contain <paramref name="key"/>,
		/// without building the set or creating system resources for keys they cannot contain.
		/// </summary>
		internal static bool DefinesResourceKey(this IElementDefinition element, string key)
		{
			for (; element != null; element = element.Parent)
			{
				if (element is IResourcesProvider { IsResourcesCreated: true } provider && provider.Resources.ContainsMergedResourceKey(key))
					return true;

				if (element is Application app)
				{
					if (key == AppThemeBinding.AppThemeResource)
						return true;
					if (app.TryGetSystemResources(key, out var systemResources))
					{
						if (systemResources is ResourceDictionary systemDictionary ? systemDictionary.ContainsKey(key) : systemResources.TryGetValue(key, out _))
							return true;
					}
				}
			}

			return false;
		}

		/// <summary>
		/// Sorts newly discovered keys in the order <see cref="GetMergedResourceKeySet"/> enumerates them,
		/// without building the set or changing the order of pending keys.
		/// </summary>
		internal static void SortInMergedResourceKeyOrder(this IElementDefinition element, string[] keys, int count, int pendingCount = 0)
		{
			if (count - pendingCount < 2)
				return;

			var ranks = ArrayPool<int>.Shared.Rent(count);
			try
			{
				for (int i = 0; i < count; i++)
					ranks[i] = -1;

				int rank = 0;
				int unranked = count;
				for (; element != null; element = element.Parent)
				{
					if (element is IResourcesProvider { IsResourcesCreated: true } provider &&
						provider.Resources.RankMergedResourceKeys(keys, ranks, count, ref rank, ref unranked))
						break;

					if (element is Application app)
					{
						// Uncreated system resources cannot hold any of the keys: looking one up would have created them.
						var systemResources = app.SystemResourcesIfCreated;
						if (systemResources is ResourceDictionary systemDictionary
							? systemDictionary.RankOwnKeys(keys, ranks, count, ref rank, ref unranked)
							: systemResources is not null && ResourceDictionary.RankKeys(GetKeys(systemResources), keys, ranks, count, ref rank, ref unranked))
							break;

						if (ResourceDictionary.RankKey(AppThemeBinding.AppThemeResource, keys, ranks, count, ref rank, ref unranked))
							break;
					}
				}

				for (int i = pendingCount + 1; i < count; i++)
				{
					var key = keys[i];
					var keyRank = ranks[i] < 0 ? int.MaxValue : ranks[i];
					int j = i - 1;
					for (; j >= pendingCount && (ranks[j] < 0 ? int.MaxValue : ranks[j]) > keyRank; j--)
					{
						keys[j + 1] = keys[j];
						ranks[j + 1] = ranks[j];
					}
					keys[j + 1] = key;
					ranks[j + 1] = keyRank;
				}
			}
			finally
			{
				ArrayPool<int>.Shared.Return(ranks);
			}

			static IEnumerable<string> GetKeys(Internals.IResourceDictionary resources)
			{
				foreach (var kvp in resources)
					yield return kvp.Key;
			}
		}

		public static bool TryGetResource(this IElementDefinition element, string key, out object value)
		{
			if (key == AppThemeBinding.AppThemeResource)
			{
				var parent = element;
				while (parent != null)
				{
					if (parent is Application app)
					{
						value = app.RequestedTheme;
						return true;
					}

					parent = parent.Parent;
				}
			}

			while (element != null)
			{
				if (element is IResourcesProvider ve && ve.IsResourcesCreated && ve.Resources.TryGetValue(key, out value))
					return true;
				if (element is Application app && app.TryGetSystemResources(key, out var systemResources) && systemResources.TryGetValue(key, out value))
					return true;
				element = element.Parent;
			}

			//Fallback for the XF previewer
			if (Application.Current != null && ((IResourcesProvider)Application.Current).IsResourcesCreated && Application.Current.Resources.TryGetValue(key, out value))
				return true;

			if (Internals.GenericResourceRegistry.TryGetValue(key, out value))
				return true;

			value = null;
			return false;
		}

		/// <summary>
		/// Returns every value defined for <paramref name="key"/> along the lookup chain used by
		/// <see cref="TryGetResource"/>, nearest first.
		/// </summary>
		internal static IEnumerable<object> GetResourcesAlongParentChain(this IElementDefinition element, string key)
		{
			var visitedCurrentApplication = false;
			object value;
			while (element != null)
			{
				if (element is IResourcesProvider ve && ve.IsResourcesCreated && ve.Resources.TryGetValue(key, out value))
					yield return value;
				if (element is Application app)
				{
					visitedCurrentApplication |= app == Application.Current;
					if (app.SystemResources != null && app.SystemResources.TryGetValue(key, out value))
						yield return value;
				}
				element = element.Parent;
			}

			if (!visitedCurrentApplication && Application.Current != null && ((IResourcesProvider)Application.Current).IsResourcesCreated && Application.Current.Resources.TryGetValue(key, out value))
				yield return value;
		}

		/// <summary>
		/// Merges style class resources across the entire parent chain.
		/// Style classes with the same key at different levels must be combined into a single list.
		/// </summary>
		public static object GetMergedStyleClassResource(this IElementDefinition element, string key)
		{
			List<Style> merged = null;
			while (element != null)
			{
				if (element is IResourcesProvider ve && ve.IsResourcesCreated && ve.Resources.TryGetValue(key, out var value) && value is IList<Style> styles)
				{
					merged ??= new List<Style>();
					merged.AddRange(styles);
				}
				if (element is Application app && app.TryGetSystemResources(key, out var systemResources) && systemResources.TryGetValue(key, out var sysValue) && sysValue is IList<Style> sysStyles)
				{
					merged ??= new List<Style>();
					merged.AddRange(sysStyles);
				}
				element = element.Parent;
			}
			return merged;
		}
	}
}
