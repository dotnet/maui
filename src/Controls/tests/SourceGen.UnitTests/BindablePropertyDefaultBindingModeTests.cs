using System;
using System.Linq;
using System.Reflection;
using Microsoft.Maui.Controls.BindingSourceGen;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class BindablePropertyDefaultBindingModeTests
{
	// The generators take the default mode of a Controls field from its [BindableProperty<T>] attribute, or from the table
	// when it has none.
	[Fact]
	public void KnownControlsDefaultModesMatchRuntime()
	{
		var fields = typeof(BindableObject).Assembly.GetExportedTypes()
			.SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
				.Where(field => field.FieldType == typeof(BindableProperty))
				.Select(field => (Key: $"{type.FullName}.{field.Name}", Mode: GetDefaultBindingMode(type, field), Declared: GetDeclaredDefaultBindingMode(field))))
			.ToArray();

		var mismatches = fields
			.Where(entry => entry.Declared is { } declared && declared != entry.Mode)
			.Select(entry => $"{entry.Key}: declared {entry.Declared}, actual {entry.Mode}")
			.ToArray();
		Assert.Empty(mismatches);

		var actual = fields
			.Where(entry => entry.Declared is null && entry.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
			.OrderBy(entry => entry.Key, StringComparer.Ordinal)
			.Select(entry => $"{entry.Key}={entry.Mode}")
			.ToArray();

		var known = BindablePropertyDefaultBindingMode.KnownControlsDefaultModes
			.OrderBy(entry => entry.Key, StringComparer.Ordinal)
			.Select(entry => $"{entry.Key}={entry.Value}")
			.ToArray();

		Assert.Equal(actual, known);
	}

	static BindingMode? GetDeclaredDefaultBindingMode(FieldInfo field)
	{
		var attribute = field.GetCustomAttributes(inherit: false)
			.FirstOrDefault(a => a.GetType().IsGenericType && a.GetType().GetGenericTypeDefinition() == typeof(BindablePropertyAttribute<>));
		return attribute is null ? null : (BindingMode)attribute.GetType().GetProperty(nameof(BindablePropertyAttribute<object>.DefaultBindingMode))!.GetValue(attribute)!;
	}

	static BindingMode GetDefaultBindingMode(Type type, FieldInfo field)
	{
		if (type.IsGenericTypeDefinition)
		{
			// Static fields of open generic types can't be read, so read them from an instantiation used in the assembly.
			const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
			var constructed = type.Assembly.GetTypes()
				.SelectMany(t => GetBaseTypes(t)
					.Concat(t.GetFields(all).Select(f => f.FieldType))
					.Concat(t.GetProperties(all).Select(p => p.PropertyType))
					.Concat(t.GetMethods(all).Select(m => m.ReturnType)))
				.FirstOrDefault(t => t.IsConstructedGenericType && !t.ContainsGenericParameters && t.GetGenericTypeDefinition() == type)
				?? (type == typeof(Internals.TemplatedItemsList<,>) ? typeof(Internals.TemplatedItemsList<ItemsView<Cell>, Cell>) : null)
				?? throw new InvalidOperationException($"No instantiation of {type.FullName} found to read {field.Name}.");
			field = constructed.GetField(field.Name, BindingFlags.Public | BindingFlags.Static)!;
		}

		return ((BindableProperty)field.GetValue(null)!).DefaultBindingMode;
	}

	static System.Collections.Generic.IEnumerable<Type> GetBaseTypes(Type type)
	{
		for (var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
			yield return baseType;
	}
}
