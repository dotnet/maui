#nullable enable
using System;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// The dynamic-resource registrations of one element: one record per property and specificity.
	/// </summary>
	/// <remarks>
	/// Most elements register one to three records (their implicit-style levels and a few style setters), so a
	/// dictionary's object, bucket and entry arrays cost several times the records themselves. The records live in
	/// a single array that grows by one up to <see cref="ExactCapacityLimit"/> records and then doubles; unused
	/// trailing slots have a null property. The records of a property are contiguous and ordered from lowest to
	/// highest specificity. Lookups are linear, which is cheaper than hashing at these sizes.
	/// </remarks>
	internal struct DynamicResourceRegistrations
	{
		const int ExactCapacityLimit = 4;

		Registration[]? _registrations;

		public readonly bool IsEmpty => _registrations is null || _registrations[0].Property is null;

		/// <summary>Gets the number of records (not properties).</summary>
		public readonly int Count => GetCount(_registrations);

		/// <summary>Returns whether <paramref name="property"/> has any record.</summary>
		public readonly bool Contains(BindableProperty property) => IndexOf(property) >= 0;

		/// <summary>Gets the key registered for <paramref name="property"/> at <paramref name="specificity"/>, or null.</summary>
		public readonly string? GetKey(BindableProperty property, SetterSpecificity specificity)
		{
			var registrations = _registrations;
			var i = IndexOf(property);
			if (i < 0)
				return null;

			for (; i < registrations!.Length && ReferenceEquals(registrations[i].Property, property); i++)
			{
				if (registrations[i].Specificity == specificity)
					return registrations[i].Key;
			}

			return null;
		}

		/// <summary>Gets the record of <paramref name="property"/> with the highest specificity.</summary>
		public readonly bool TryGetHighest(BindableProperty property, out SetterSpecificity specificity, out string key)
		{
			var registrations = _registrations;
			var i = IndexOf(property);
			if (i < 0)
			{
				specificity = default;
				key = null!;
				return false;
			}

			while (i + 1 < registrations!.Length && ReferenceEquals(registrations[i + 1].Property, property))
				i++;

			specificity = registrations[i].Specificity;
			key = registrations[i].Key;
			return true;
		}

		/// <summary>Allocates room for <paramref name="capacity"/> records if none are registered yet.</summary>
		public void EnsureCapacity(int capacity)
		{
			if (_registrations is null && capacity > 0)
				_registrations = new Registration[capacity];
		}

		/// <summary>Adds or replaces the record of <paramref name="property"/> at <paramref name="specificity"/>.</summary>
		public void Set(BindableProperty property, SetterSpecificity specificity, string key)
		{
			var registrations = _registrations;
			var count = GetCount(registrations);
			var insertAt = count;
			var i = IndexOf(property);
			if (i >= 0)
			{
				for (; i < count && ReferenceEquals(registrations![i].Property, property); i++)
				{
					var existing = registrations[i].Specificity;
					if (existing == specificity)
					{
						registrations[i] = new Registration(property, specificity, key);
						return;
					}

					if (existing > specificity)
						break;
				}

				insertAt = i;
			}

			if (registrations is null || count == registrations.Length)
			{
				var length = registrations is null ? 0 : registrations.Length;
				var expanded = new Registration[length < ExactCapacityLimit ? length + 1 : length * 2];
				if (registrations is not null)
				{
					Array.Copy(registrations, expanded, insertAt);
					Array.Copy(registrations, insertAt, expanded, insertAt + 1, count - insertAt);
				}
				_registrations = registrations = expanded;
			}
			else if (insertAt < count)
			{
				Array.Copy(registrations, insertAt, registrations, insertAt + 1, count - insertAt);
			}

			registrations[insertAt] = new Registration(property, specificity, key);
		}

		/// <summary>Removes the record of <paramref name="property"/> at <paramref name="specificity"/>, keeping the order of the others.</summary>
		public void Remove(BindableProperty property, SetterSpecificity specificity)
		{
			var registrations = _registrations;
			var i = IndexOf(property);
			if (i < 0)
				return;

			var count = GetCount(registrations);
			for (; i < count && ReferenceEquals(registrations![i].Property, property); i++)
			{
				if (registrations[i].Specificity != specificity)
					continue;

				if (count == 1)
				{
					_registrations = null;
					return;
				}

				Array.Copy(registrations, i + 1, registrations, i, count - i - 1);
				registrations[count - 1] = default;
				return;
			}
		}

		/// <summary>Enumerates a snapshot of the records; callers must not mutate the registrations meanwhile.</summary>
		public readonly Enumerator GetEnumerator() => new Enumerator(_registrations);

		readonly int IndexOf(BindableProperty property)
		{
			var registrations = _registrations;
			if (registrations is null)
				return -1;

			for (var i = 0; i < registrations.Length; i++)
			{
				var registered = registrations[i].Property;
				if (registered is null)
					break;
				if (ReferenceEquals(registered, property))
					return i;
			}

			return -1;
		}

		static int GetCount(Registration[]? registrations)
		{
			if (registrations is null)
				return 0;
			if (registrations[registrations.Length - 1].Property is not null)
				return registrations.Length;

			var count = 0;
			while (registrations[count].Property is not null)
				count++;
			return count;
		}

		internal readonly struct Registration(BindableProperty property, SetterSpecificity specificity, string key)
		{
			public readonly BindableProperty Property = property;
			public readonly SetterSpecificity Specificity = specificity;
			public readonly string Key = key;
		}

		public struct Enumerator
		{
			readonly Registration[]? _registrations;
			int _index;

			internal Enumerator(Registration[]? registrations)
			{
				_registrations = registrations;
				_index = -1;
			}

			public bool MoveNext()
			{
				var registrations = _registrations;
				if (registrations is null)
					return false;

				var next = _index + 1;
				if (next >= registrations.Length || registrations[next].Property is null)
					return false;

				_index = next;
				return true;
			}

			public readonly Registration Current => _registrations![_index];
		}
	}
}
