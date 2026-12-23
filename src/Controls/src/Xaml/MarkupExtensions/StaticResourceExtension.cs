using System;
using System.Collections.Generic;
using System.Reflection;

namespace Microsoft.Maui.Controls.Xaml
{
	/// <summary>
	/// Provides a XAML markup extension that resolves a resource from a <see cref="ResourceDictionary"/>.
	/// </summary>
	[ContentProperty(nameof(Key))]
	[RequireService([typeof(XamlLineInfo), typeof(IProvideParentValues), typeof(IRootObjectProvider)])]
	public sealed class StaticResourceExtension : IMarkupExtension
	{
		/// <summary>
		/// Gets or sets the key of the resource to retrieve.
		/// </summary>
		public string Key { get; set; }

		public object ProvideValue(IServiceProvider serviceProvider)
		{
			if (serviceProvider is null)
				throw new ArgumentNullException(nameof(serviceProvider));
			if (Key is null)
				throw new XamlParseException("you must specify a key in {StaticResource}", serviceProvider);
			if (serviceProvider.GetService(typeof(IProvideValueTarget)) is not IProvideParentValues valueProvider)
				throw new ArgumentException(null, nameof(serviceProvider));

			if (!TryGetResource(Key, valueProvider.ParentObjects, out var resource, out var resourceDictionary)
				&& !ResourceDictionary.TryGetValueFromMergeTargets(Key, out resource, out resourceDictionary)
				&& !TryGetApplicationLevelResource(Key, out resource, out resourceDictionary))
			{
				var rootObject = (serviceProvider.GetService(typeof(IRootObjectProvider)) as IRootObjectProvider)?.RootObject;
				if (TryDeferBaseStyle(Key, valueProvider.TargetObject, valueProvider.TargetProperty as PropertyInfo, rootObject))
					return null;
				if (!Controls.Internals.GenericResourceRegistry.TryGetValueAndSource(Key, out resource, out resourceDictionary))
					return OnResourceNotFound(Key, rootObject, XamlLineInfo.FromServiceProvider(serviceProvider));
			}

			Diagnostics.ResourceDictionaryDiagnostics.OnStaticResourceResolved(resourceDictionary, Key, valueProvider.TargetObject, valueProvider.TargetProperty);

			return CastTo(resource, valueProvider.TargetProperty);
		}

		internal static bool TryDeferBaseStyle(string key, object targetObject, PropertyInfo targetProperty, object rootObject)
		{
			// A base style living in a sibling merged dictionary isn't reachable while this
			// ResourceDictionary is still being loaded (#24667): defer the lookup to apply time.
			if (targetObject is Style style
				&& targetProperty is not null
				&& targetProperty.Name == nameof(Style.BasedOn)
				&& rootObject is ResourceDictionary)
			{
				style.BaseResourceKey = key;
				return true;
			}
			return false;
		}

		internal static object OnResourceNotFound(string key, object rootObject, XamlLineInfo xamlLineInfo)
		{
			var ex = new XamlParseException($"StaticResource not found for key {key}", xamlLineInfo);
			if (Controls.Internals.ResourceLoader.ExceptionHandler2 is var ehandler && ehandler != null)
			{
				ehandler.Invoke((ex, XamlFilePathAttribute.GetFilePathForObject(rootObject)));
				// During Hot Reload the IDE sets ExceptionHandler2 to collect errors.
				// Return null so the page loads with degraded styling instead of crashing.
				// On iOS, throwing here propagates through UIKit lifecycle callbacks during
				// Shell item setup, corrupting Shell state (#35018).
				// Note: null clears reference-type properties (Style, ImageSource). For
				// non-nullable value-type properties (FontSize, Thickness), the assignment
				// is skipped and an additional diagnostic may be reported.
				return null;
			}
			throw ex;
		}

		//used by X.HR.F
		internal static object CastTo(object value, object targetProperty)
			=> CastTo(value, (targetProperty as BindableProperty)?.ReturnType ?? (targetProperty as PropertyInfo)?.PropertyType);

		internal static object CastTo(object value, Type propertyType)
		{
			Type valueType = value.GetType();
			if (propertyType is null || propertyType.IsAssignableFrom(valueType))
				return value;

			if (TypeConversionHelper.TryConvert(value, propertyType, out var convertedValue))
			{
				return convertedValue;
			}

			return value;
		}

		static bool TryGetResource(string key, IEnumerable<object> parentObjects, out object resource, out ResourceDictionary resourceDictionary)
		{
			resource = null;
			resourceDictionary = null;

			foreach (var p in parentObjects)
			{
				var resDict = p is IResourcesProvider irp && irp.IsResourcesCreated ? irp.Resources : p as ResourceDictionary;
				if (resDict == null)
					continue;
				if (resDict.TryGetValueAndSource(key, out resource, out resourceDictionary))
					return true;
			}
			return false;
		}

		internal static bool TryGetApplicationLevelResource(string key, out object resource, out ResourceDictionary resourceDictionary)
		{
			resource = null;
			resourceDictionary = null;
			return Application.Current != null
				&& ((IResourcesProvider)Application.Current).IsResourcesCreated
				&& Application.Current.Resources.TryGetValueAndSource(key, out resource, out resourceDictionary);
		}
	}
}