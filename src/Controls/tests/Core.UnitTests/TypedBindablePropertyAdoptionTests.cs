using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// Framework properties adopt BindableProperty<T> while their public fields stay typed as BindableProperty, so every
	// accessor casts the field back to BindableProperty<T>. A cast that disagrees with the declaration only fails at run time.
	public class TypedBindablePropertyAdoptionTests : BaseTestFixture
	{
		static readonly Assembly[] FrameworkAssemblies =
		{
			typeof(BindableObject).Assembly,
			typeof(Maps.Map).Assembly,
		};

		static readonly Type[] ClosedGenericOwners =
		{
			typeof(MultiPage<Page>),
			typeof(ItemsView<Cell>),
			typeof(TemplatedItemsList<ItemsView<Cell>, Cell>),
		};

		static IEnumerable<(Type Owner, FieldInfo Field, BindableProperty Property)> PublicProperties()
		{
			var owners = FrameworkAssemblies.SelectMany(assembly => assembly.GetExportedTypes())
				.Where(type => !type.ContainsGenericParameters)
				.Concat(ClosedGenericOwners);
			foreach (var type in owners)
				foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
					if (field.FieldType == typeof(BindableProperty) && field.GetValue(null) is BindableProperty property)
						yield return (type, field, property);
		}

		static bool IsTyped(BindableProperty property)
			=> property.GetType().IsGenericType && property.GetType().GetGenericTypeDefinition() == typeof(BindableProperty<>);

		[Fact]
		public void FrameworkPropertiesUseTypedStorageUnlessTheyAreObjects()
		{
			var untyped = PublicProperties()
				.Where(p => !IsTyped(p.Property) && p.Property.ReturnType != typeof(object))
				.Select(p => $"{p.Owner.FullName}.{p.Field.Name}")
				.ToList();

			Assert.True(untyped.Count == 0, "Declare these with BindableProperty<T>.CreateCompatible: " + string.Join(", ", untyped));
		}

		[Fact]
		public void TypedPropertiesMatchTheirReturnType()
		{
			foreach (var (owner, field, property) in PublicProperties().Where(p => IsTyped(p.Property)))
				Assert.True(property.GetType().GetGenericArguments()[0] == property.ReturnType, $"{owner.FullName}.{field.Name}");
		}

		[Fact]
		public void ToolbarItemVisibilitySharesTypedAndObjectStorage()
		{
			var item = new ToolbarItem();
			var property = ToolbarItem.IsVisibleProperty;
			Assert.IsType<BindableProperty<bool>>(property);

			item.SetValue(property, false);
			Assert.False(item.IsVisible);

			item.IsVisible = true;
			Assert.True(Assert.IsType<bool>(item.GetValue(property)));
		}

		[Fact]
		public void LinearItemsLayoutRoundTripsSpacingAndSnapPoints()
		{
			var layout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			{
				ItemSpacing = 12.5,
				SnapPointsType = SnapPointsType.Mandatory,
				SnapPointsAlignment = SnapPointsAlignment.End,
			};

			Assert.Equal(12.5, layout.ItemSpacing);
			Assert.Equal(SnapPointsType.Mandatory, layout.SnapPointsType);
			Assert.Equal(SnapPointsAlignment.End, layout.SnapPointsAlignment);
		}

		[Fact]
		public void AccessorsReadAndWriteTheirTypedProperties()
		{
			var linearLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);
			var listView = new ListView();
			var instances = new Dictionary<Type, BindableObject>
			{
				// Invoke accessors declared on the base owner on a representative concrete target.
				[typeof(ItemsLayout)] = linearLayout,
				[typeof(LinearItemsLayout)] = linearLayout,
				[typeof(GridItemsLayout)] = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical),
				[typeof(MultiPage<Page>)] = new TabbedPage(),
				[typeof(ItemsView<Cell>)] = listView,
				[typeof(TemplatedItemsList<ItemsView<Cell>, Cell>)] = listView.TemplatedItems,
			};
			BindableObject GetInstance(Type type)
			{
				if (instances.TryGetValue(type, out var existing))
					return existing;
				BindableObject created = null;
				if (!type.IsAbstract && !type.ContainsGenericParameters && type.GetConstructor(Type.EmptyTypes) is { } ctor)
				{
					try
					{
						created = ctor.Invoke(null) as BindableObject;
					}
					catch (TargetInvocationException)
					{
					}
				}
				return instances[type] = created;
			}

			var failures = new List<string>();
			int checkedAccessors = 0;
			void Check(string name, Func<object> get, Action<object> set)
			{
				checkedAccessors++;
				try
				{
					var value = get();
					set?.Invoke(value);
				}
				catch (TargetInvocationException e) when (e.InnerException is InvalidCastException)
				{
					failures.Add($"{name}: {e.InnerException.Message}");
				}
				catch (TargetInvocationException)
				{
					// Some accessors need a handler, a window or a parent; only casts are under test here.
				}
			}

			foreach (var (owner, field, property) in PublicProperties().Where(p => IsTyped(p.Property)))
			{
				var name = field.Name.Substring(0, field.Name.Length - "Property".Length);

				var clr = owner.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
				if (clr?.GetMethod is { } getter && GetInstance(owner) is { } target)
				{
					var setter = clr.SetMethod is { IsPublic: true } s ? s : null;
					Check($"{owner.FullName}.{name}", () => getter.Invoke(target, null), setter is null ? null : v => setter.Invoke(target, new[] { v }));
				}

				var staticGetter = owner.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(m => m.Name == "Get" + name
					&& m.GetParameters() is { Length: 1 } mps && typeof(BindableObject).IsAssignableFrom(mps[0].ParameterType));
				if (staticGetter?.GetParameters() is { } ps)
				{
					var attachedTarget = GetInstance(ps[0].ParameterType == typeof(BindableObject) || ps[0].ParameterType.IsAbstract ? typeof(Label) : ps[0].ParameterType);
					if (attachedTarget is not null && ps[0].ParameterType.IsInstanceOfType(attachedTarget))
					{
						var staticSetter = owner.GetMethod("Set" + name, BindingFlags.Public | BindingFlags.Static, null, new[] { ps[0].ParameterType, staticGetter.ReturnType }, null);
						Check($"{owner.FullName}.Get/Set{name}", () => staticGetter.Invoke(null, new object[] { attachedTarget }),
							staticSetter is null ? null : v => staticSetter.Invoke(null, new[] { attachedTarget, v }));
					}
				}
			}

			Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
			Assert.True(checkedAccessors > 500, $"Only {checkedAccessors} accessors were exercised");
		}
	}
}
