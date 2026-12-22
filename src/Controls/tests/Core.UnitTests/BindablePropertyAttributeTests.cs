#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// The source generators trust [BindableProperty<T>]: they bind the field with a slim binding of T, in the declared default
	// mode, without seeing the BindableProperty that it holds.
	public class BindablePropertyAttributeTests
	{
		static readonly Assembly[] s_assemblies =
		[
			typeof(BindableObject).Assembly,
			typeof(Maps.Map).Assembly,
		];

		const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

		[Fact]
		public void AttributesMatchTheirProperties()
		{
			var declared = 0;
			var wrong = new List<string>();
			foreach (var type in s_assemblies.SelectMany(assembly => assembly.GetTypes()))
			{
				if (Close(type) is not { } closed)
					continue;

				foreach (var field in closed.GetFields(StaticFields))
				{
					var attributes = field.GetCustomAttributes(inherit: false)
						.Where(attribute => attribute.GetType().IsGenericType && attribute.GetType().GetGenericTypeDefinition() == typeof(BindablePropertyAttribute<>))
						.ToArray();
					if (attributes.Length == 0)
						continue;

					declared++;
					var name = $"{type}.{field.Name}";
					if (attributes.Length > 1)
					{
						wrong.Add($"{name} has {attributes.Length} attributes.");
						continue;
					}

					var attribute = attributes[0];
					var expected = typeof(BindableProperty<>).MakeGenericType(attribute.GetType().GetGenericArguments());
					var property = field.GetValue(null) as BindableProperty;
					if (property?.GetType() != expected)
					{
						wrong.Add($"{name} is a {property?.GetType().ToString() ?? "null"}, not a {expected}.");
						continue;
					}

					var mode = (BindingMode)attribute.GetType().GetProperty(nameof(BindablePropertyAttribute<object>.DefaultBindingMode))!.GetValue(attribute)!;
					if (property.DefaultBindingMode != mode)
						wrong.Add($"{name} declares {mode}, but its default binding mode is {property.DefaultBindingMode}.");
				}
			}

			Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
			Assert.NotEqual(0, declared);
		}

		// Without the attribute, the generators can't see that a readonly field of these assemblies holds a BindableProperty<T>,
		// and an app binds it with a TypedBinding.
		[Fact]
		public void NongenericFieldsOfTypedPropertiesDeclareTheirValueType()
		{
			var missing = new List<string>();
			foreach (var type in s_assemblies.SelectMany(assembly => assembly.GetExportedTypes()))
			{
				if (Close(type) is not { } closed)
					continue;

				foreach (var field in closed.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly))
				{
					if (field.FieldType != typeof(BindableProperty) || !field.IsInitOnly || field.GetValue(null) is not { } value
						|| !value.GetType().IsGenericType || value.GetType().GetGenericTypeDefinition() != typeof(BindableProperty<>))
						continue;

					var expected = typeof(BindablePropertyAttribute<>).MakeGenericType(value.GetType().GetGenericArguments());
					if (!field.IsDefined(expected, inherit: false))
						missing.Add($"{type}.{field.Name} isn't declared as a {value.GetType()}.");
				}
			}

			Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
		}

		// The static fields of a generic type, such as MultiPage<T>, are read from an instantiation with its constraints.
		static Type? Close(Type type)
		{
			if (!type.ContainsGenericParameters)
				return type;
			if (!type.IsGenericTypeDefinition || type.IsNested)
				return null;

			var arguments = type.GetGenericArguments()
				.Select(parameter => parameter.GetGenericParameterConstraints().FirstOrDefault(constraint => !constraint.IsInterface) ?? typeof(object))
				.ToArray();
			try
			{
				return type.MakeGenericType(arguments);
			}
			catch (ArgumentException)
			{
				return null;
			}
		}
	}
}
