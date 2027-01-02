using System.Collections.Generic;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class DynamicResourceRegistrationsTests
	{
		static readonly BindableProperty[] s_properties = CreateProperties(10);

		static BindableProperty[] CreateProperties(int count)
		{
			var properties = new BindableProperty[count];
			for (var i = 0; i < count; i++)
				properties[i] = BindableProperty.Create($"P{i}", typeof(string), typeof(DynamicResourceRegistrationsTests));
			return properties;
		}

		static List<string> Keys(DynamicResourceRegistrations registrations)
		{
			var keys = new List<string>();
			foreach (var registration in registrations)
				keys.Add(registration.Key);
			return keys;
		}

		[Fact]
		public void RecordsOfAPropertyStayOrderedBySpecificity()
		{
			var registrations = new DynamicResourceRegistrations();
			registrations.Set(s_properties[0], SetterSpecificity.DynamicResourceSetter, "a-dynamic");
			registrations.Set(s_properties[1], SetterSpecificity.DynamicResourceSetter, "b-dynamic");
			registrations.Set(s_properties[0], SetterSpecificity.VisualStateSetter, "a-state");
			registrations.Set(s_properties[0], SetterSpecificity.DefaultValue, "a-default");
			registrations.Set(s_properties[0], SetterSpecificity.DynamicResourceSetter, "a-replaced");

			Assert.Equal(4, registrations.Count);
			Assert.Equal(new[] { "a-default", "a-replaced", "a-state", "b-dynamic" }, Keys(registrations));
			Assert.Equal("a-replaced", registrations.GetKey(s_properties[0], SetterSpecificity.DynamicResourceSetter));
			Assert.Null(registrations.GetKey(s_properties[1], SetterSpecificity.VisualStateSetter));
			Assert.Null(registrations.GetKey(s_properties[2], SetterSpecificity.DynamicResourceSetter));

			Assert.True(registrations.TryGetHighest(s_properties[0], out var specificity, out var key));
			Assert.Equal(SetterSpecificity.VisualStateSetter, specificity);
			Assert.Equal("a-state", key);
			Assert.False(registrations.TryGetHighest(s_properties[2], out _, out _));
		}

		[Fact]
		public void RemoveKeepsOtherRecordsAndBecomesEmpty()
		{
			var registrations = new DynamicResourceRegistrations();
			for (var i = 0; i < s_properties.Length; i++)
				registrations.Set(s_properties[i], SetterSpecificity.DynamicResourceSetter, $"k{i}");
			registrations.Set(s_properties[1], SetterSpecificity.VisualStateSetter, "k1-state");

			registrations.Remove(s_properties[1], SetterSpecificity.VisualStateSetter);
			Assert.True(registrations.TryGetHighest(s_properties[1], out var specificity, out var key));
			Assert.Equal(SetterSpecificity.DynamicResourceSetter, specificity);
			Assert.Equal("k1", key);

			registrations.Remove(s_properties[1], SetterSpecificity.DynamicResourceSetter);
			registrations.Remove(s_properties[1], SetterSpecificity.DynamicResourceSetter);
			Assert.False(registrations.Contains(s_properties[1]));
			Assert.Equal(new[] { "k0", "k2", "k3", "k4", "k5", "k6", "k7", "k8", "k9" }, Keys(registrations));

			registrations.Set(s_properties[1], SetterSpecificity.DynamicResourceSetter, "again");
			Assert.Equal(new[] { "k0", "again", "k2", "k3", "k4", "k5", "k6", "k7", "k8", "k9" }, Keys(registrations));

			foreach (var property in s_properties)
				registrations.Remove(property, SetterSpecificity.DynamicResourceSetter);

			Assert.True(registrations.IsEmpty);
			Assert.Equal(0, registrations.Count);
			Assert.Empty(Keys(registrations));
		}

		[Fact]
		public void ReusesLastVacatedPropertySlotAcrossSpecificityChanges()
		{
			var registrations = new DynamicResourceRegistrations();
			for (var i = 0; i < 4; i++)
				registrations.Set(s_properties[i], SetterSpecificity.DynamicResourceSetter, $"k{i}");

			registrations.Remove(s_properties[3], SetterSpecificity.DynamicResourceSetter);
			registrations.Remove(s_properties[0], SetterSpecificity.DynamicResourceSetter);
			registrations.Set(s_properties[2], SetterSpecificity.VisualStateSetter, "state");
			registrations.Set(s_properties[4], SetterSpecificity.DynamicResourceSetter, "first");
			registrations.Set(s_properties[5], SetterSpecificity.DynamicResourceSetter, "second");

			Assert.Equal(new[] { "first", "k1", "k2", "state", "second" }, Keys(registrations));
			Assert.Equal(5, registrations.Count);
		}

		[Fact]
		public void CustomRegistrationDuringStyleInitializationDoesNotMutateSharedRecords()
		{
			var specificity = SetterSpecificity.DynamicResourceSetter;
			var shared = new DynamicResourceRegistrations.Registration[]
			{
				new(s_properties[0], specificity, "derived"),
				new(s_properties[1], specificity, "base"),
			};
			var first = new DynamicResourceRegistrations();
			var second = new DynamicResourceRegistrations();
			first.AddSharedRegistration(shared, 0);
			second.AddSharedRegistration(shared, 0);
			second.AddSharedRegistration(shared, 1);
			Assert.Null(first.GetKey(s_properties[1], specificity));

			first.Set(s_properties[2], specificity, "custom");
			first.AddSharedRegistration(shared, 1);
			Assert.Equal(new[] { "derived", "custom", "base" }, Keys(first));
			second.Remove(s_properties[0], specificity);
			Assert.Equal(new[] { "base" }, Keys(second));
			Assert.Equal("derived", first.GetKey(s_properties[0], specificity));
			Assert.Equal("derived", shared[0].Key);
		}
	}
}
