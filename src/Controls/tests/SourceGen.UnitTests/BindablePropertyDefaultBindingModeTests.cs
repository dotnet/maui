using System;
using System.Linq;
using System.Reflection;
using Microsoft.Maui.Controls.BindingSourceGen;
using Microsoft.Maui.Controls.SourceGen;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class BindablePropertyDefaultBindingModeTests
{
	[Fact]
	public void KnownControlsDefaultModesMatchRuntime()
	{
		var actual = typeof(BindableObject).Assembly.GetExportedTypes()
			.SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
				.Where(field => field.FieldType == typeof(BindableProperty))
				.Select(field => (Key: $"{type.FullName}.{field.Name}", Mode: GetDefaultBindingMode(type, field))))
			.Where(entry => entry.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
			.OrderBy(entry => entry.Key, StringComparer.Ordinal)
			.Select(entry => $"{entry.Key}={entry.Mode}")
			.ToArray();

		var known = BindablePropertyDefaultBindingMode.KnownControlsDefaultModes
			.OrderBy(entry => entry.Key, StringComparer.Ordinal)
			.Select(entry => $"{entry.Key}={entry.Value}")
			.ToArray();

		Assert.Equal(actual, known);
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
