#nullable enable
using System;
using System.ComponentModel;
using System.Reflection;

namespace Microsoft.Maui.Controls.Xaml.Internals
{
	/// <summary>
	/// Resolves <c>{StaticResource}</c> values for source-generated XAML without building a service provider.
	/// </summary>
	/// <remarks>
	/// The lookup order and missing-resource handling match <see cref="StaticResourceExtension.ProvideValue(IServiceProvider)"/>:
	/// the target object and its parents, then the dictionaries being merged, then <see cref="Application.Resources"/>,
	/// then the Generic.xaml dictionaries (see <see cref="Controls.Internals.GenericResourceRegistry"/>).
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public static class StaticResourceResolver
	{
		/// <summary>Resolves a resource assigned to a bindable property.</summary>
		/// <param name="key">The resource key.</param>
		/// <param name="parentObjects">The target object followed by its parents, innermost first.</param>
		/// <param name="targetProperty">The bindable property the resource is assigned to.</param>
		/// <param name="rootObject">The root object of the XAML file.</param>
		/// <param name="lineNumber">The line of the markup extension in the XAML file.</param>
		/// <param name="linePosition">The position of the markup extension in the line.</param>
		public static object? Resolve(string key, ReadOnlySpan<object?> parentObjects, BindableProperty targetProperty, object rootObject, int lineNumber, int linePosition)
			=> Resolve(key, parentObjects, targetProperty, targetProperty.ReturnType, null, rootObject, lineNumber, linePosition);

		/// <summary>Resolves a resource assigned to a CLR property, or to no known property.</summary>
		/// <param name="key">The resource key.</param>
		/// <param name="parentObjects">The target object followed by its parents, innermost first.</param>
		/// <param name="targetPropertyType">The type of the target property, used to convert the resource; <see langword="null"/> when unknown.</param>
		/// <param name="getTargetProperty">Returns the target <see cref="PropertyInfo"/>. It's only called when diagnostics or a deferred <see cref="Style.BasedOn"/> need it.</param>
		/// <param name="rootObject">The root object of the XAML file.</param>
		/// <param name="lineNumber">The line of the markup extension in the XAML file.</param>
		/// <param name="linePosition">The position of the markup extension in the line.</param>
		public static object? Resolve(string key, ReadOnlySpan<object?> parentObjects, Type? targetPropertyType, Func<PropertyInfo?>? getTargetProperty, object rootObject, int lineNumber, int linePosition)
			=> Resolve(key, parentObjects, null, targetPropertyType, getTargetProperty, rootObject, lineNumber, linePosition);

		/// <summary>Tries the shortcut for a key known to be in the application's Generic.xaml dictionary.</summary>
		/// <param name="key">The resource key.</param>
		/// <param name="parentObjects">The target object followed by its parents, innermost first.</param>
		/// <param name="targetPropertyType">The type of the target property.</param>
		/// <param name="value">The resolved value when the shortcut succeeds.</param>
		/// <returns><see langword="false"/> when the caller must perform the full lookup.</returns>
		/// <remarks>Resources supplied by code or another XAML file may not be visible to the generator.
		/// The shortcut preserves the full lookup when any local dictionary exists, or when diagnostics are enabled.
		/// Merge targets and application resources are checked before Generic.xaml.</remarks>
		public static bool TryResolveGeneric(string key, ReadOnlySpan<object?> parentObjects, Type targetPropertyType, out object? value)
		{
			value = null;
			if (VisualDiagnostics.IsEnabled)
				return false;

			foreach (var parent in parentObjects)
			{
				if (parent is ResourceDictionary or IResourcesProvider { IsResourcesCreated: true })
					return false;
			}

			if (ResourceDictionary.TryGetValueFromMergeTargets(key, out var resource, out _)
				|| StaticResourceExtension.TryGetApplicationLevelResource(key, out resource, out _))
			{
				value = StaticResourceExtension.CastTo(resource, targetPropertyType);
				return true;
			}

			return Controls.Internals.GenericResourceRegistry.TryGetApplicationGenericResource(key, out value)
				&& targetPropertyType.IsInstanceOfType(value);
		}

		static object? Resolve(string key, ReadOnlySpan<object?> parentObjects, BindableProperty? bindableProperty, Type? targetPropertyType, Func<PropertyInfo?>? getTargetProperty, object rootObject, int lineNumber, int linePosition)
		{
			if (key is null)
				throw new ArgumentNullException(nameof(key));

			var targetObject = parentObjects.Length > 0 ? parentObjects[0] : null;
			if (!TryGetResource(key, parentObjects, out var resource, out var resourceDictionary)
				&& !ResourceDictionary.TryGetValueFromMergeTargets(key, out resource, out resourceDictionary)
				&& !StaticResourceExtension.TryGetApplicationLevelResource(key, out resource, out resourceDictionary))
			{
				// Only a CLR property can be Style.BasedOn, and only when the root is a ResourceDictionary.
				var targetProperty = targetObject is Style && rootObject is ResourceDictionary ? getTargetProperty?.Invoke() : null;
				if (StaticResourceExtension.TryDeferBaseStyle(key, targetObject!, targetProperty!, rootObject))
					return null;
				if (!Controls.Internals.GenericResourceRegistry.TryGetValueAndSource(key, out resource, out resourceDictionary))
					return StaticResourceExtension.OnResourceNotFound(key, rootObject, new XamlLineInfo(lineNumber, linePosition));
			}

			if (VisualDiagnostics.IsEnabled)
				Diagnostics.ResourceDictionaryDiagnostics.OnStaticResourceResolved(resourceDictionary!, key, targetObject!, (object?)bindableProperty ?? getTargetProperty?.Invoke()!);

			return StaticResourceExtension.CastTo(resource!, targetPropertyType!);
		}

		static bool TryGetResource(string key, ReadOnlySpan<object?> parentObjects, out object? resource, out ResourceDictionary? resourceDictionary)
		{
			foreach (var p in parentObjects)
			{
				var resDict = p is IResourcesProvider irp && irp.IsResourcesCreated ? irp.Resources : p as ResourceDictionary;
				if (resDict is not null && resDict.TryGetValueAndSource(key, out resource, out resourceDictionary))
					return true;
			}

			resource = null;
			resourceDictionary = null;
			return false;
		}
	}
}
