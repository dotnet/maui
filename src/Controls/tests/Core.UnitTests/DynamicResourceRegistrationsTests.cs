using System;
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
		public void PresizedStoreIsEmptyUntilSetAndFillsExactly()
		{
			var registrations = new DynamicResourceRegistrations();
			registrations.EnsureCapacity(2);
			Assert.True(registrations.IsEmpty);
			Assert.Equal(0, registrations.Count);
			Assert.Empty(Keys(registrations));

			registrations.Set(s_properties[0], SetterSpecificity.DynamicResourceSetter, "k0");
			Assert.False(registrations.IsEmpty);
			registrations.Set(s_properties[1], SetterSpecificity.DynamicResourceSetter, "k1");
			registrations.Set(s_properties[2], SetterSpecificity.DynamicResourceSetter, "k2");
			Assert.Equal(new[] { "k0", "k1", "k2" }, Keys(registrations));
		}

		[Fact]
		public void ImplicitStyleRegistrationAllocatesOnlyOneRegistrationArray()
		{
			const int count = 100;
			var presized = MeasureImplicitStyleRegistration(count, presize: true);
			var actual = MeasureImplicitStyleRegistration(count, presize: false);

			// The probe has two style levels. Allow for noise, but not an intermediate array per target.
			Assert.True(actual <= presized + count * IntPtr.Size,
				$"Implicit styles allocated {actual / count} bytes per element, versus {presized / count} with capacity reserved.");
		}

		static long MeasureImplicitStyleRegistration(int count, bool presize)
		{
			var targets = new ImplicitStyleProbe[count];

			var allocated = long.MaxValue;
			for (var attempt = 0; attempt < 6; attempt++)
			{
				for (var i = 0; i < count; i++)
					targets[i] = new ImplicitStyleProbe();

				var before = GC.GetAllocatedBytesForCurrentThread();
				foreach (var target in targets)
				{
					if (presize)
						target.EnsureDynamicResourceCapacity(2);
					MergedStyle.RegisterImplicitStyles(target);
				}
				if (attempt > 0)
					allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
			}

			return allocated;
		}

		class ImplicitStyleProbeBase : Element;

		sealed class ImplicitStyleProbe : ImplicitStyleProbeBase;

		[Fact]
		public void FewRegistrationsAllocateLessThanHalfOfADictionary()
		{
			SetCompact(2, presize: true);
			SetCompact(2, presize: false);
			SetDictionary(2);

			for (var count = 1; count <= 3; count++)
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				SetCompact(count, presize: true);
				var presized = GC.GetAllocatedBytesForCurrentThread() - before;

				before = GC.GetAllocatedBytesForCurrentThread();
				SetCompact(count, presize: false);
				var grown = GC.GetAllocatedBytesForCurrentThread() - before;

				before = GC.GetAllocatedBytesForCurrentThread();
				SetDictionary(count);
				var dictionary = GC.GetAllocatedBytesForCurrentThread() - before;

				var message = $"{count} registrations: presized {presized} B, grown {grown} B, dictionary {dictionary} B";
				Assert.True(presized * 2 < dictionary, message);
				Assert.True(grown < dictionary, message);
			}
		}

		static void SetCompact(int count, bool presize)
		{
			var registrations = new DynamicResourceRegistrations();
			if (presize)
				registrations.EnsureCapacity(count);
			for (var i = 0; i < count; i++)
				registrations.Set(s_properties[i], SetterSpecificity.DynamicResourceSetter, "k");
			GC.KeepAlive(registrations.GetEnumerator());
		}

		// Mirrors the previous Element storage: a dictionary of specificity lists created with capacity 2.
		static void SetDictionary(int count)
		{
			var registrations = new Dictionary<BindableProperty, SetterSpecificityList<string>>();
			for (var i = 0; i < count; i++)
			{
				var list = new SetterSpecificityList<string>(2);
				list[SetterSpecificity.DynamicResourceSetter] = "k";
				registrations[s_properties[i]] = list;
			}
			GC.KeepAlive(registrations);
		}
	}
}
