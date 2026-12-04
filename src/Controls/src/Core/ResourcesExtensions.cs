#nullable disable
using System;
using System.Collections.Generic;

namespace Microsoft.Maui.Controls
{
	static class ResourcesExtensions
	{
		public static IEnumerable<KeyValuePair<string, object>> GetMergedResources(this IElementDefinition element)
		{
			return GetMergedResources(element, null);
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
				if (app != null && app.SystemResources != null)
				{
					if (requestedKeys == null)
						resources = resources ?? new Dictionary<string, object>(8, StringComparer.Ordinal);

					foreach (KeyValuePair<string, object> res in app.SystemResources)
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
		{
			HashSet<string> keys = null;
			while (element != null)
			{
				var ve = element as IResourcesProvider;
				if (ve != null && ve.IsResourcesCreated)
				{
					keys = keys ?? new(StringComparer.Ordinal);
					foreach (string key in ve.Resources.MergedResourcesKeys)
					{
						keys.Add(key);
					}
				}
				var app = element as Application;
				if (app != null && app.SystemResources != null)
				{
					keys = keys ?? new(StringComparer.Ordinal);
					foreach (var kvp in app.SystemResources)
						keys.Add(kvp.Key);
				}
				if (app != null)
				{
					keys = keys ?? new(StringComparer.Ordinal);
					keys.Add(AppThemeBinding.AppThemeResource);
				}

				element = element.Parent;
			}
			return keys;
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
				if (element is Application app && app.SystemResources != null && app.SystemResources.TryGetValue(key, out value))
					return true;
				element = element.Parent;
			}

			//Fallback for the XF previewer
			if (Application.Current != null && ((IResourcesProvider)Application.Current).IsResourcesCreated && Application.Current.Resources.TryGetValue(key, out value))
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
				if (element is Application app && app.SystemResources != null && app.SystemResources.TryGetValue(key, out var sysValue) && sysValue is IList<Style> sysStyles)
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
