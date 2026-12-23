#nullable enable
using System;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// The dynamic-resource registrations of one element: one record per property and specificity.
	/// </summary>
	/// <remarks>
	/// An element can share its type's implicit-style records until it adds its own registrations. Mutable records
	/// live in a single array that grows by one up to <see cref="ExactCapacityLimit"/> records and then doubles.
	/// Each property's records are contiguous and ordered from lowest to highest specificity. Removing a
	/// property's last record leaves a vacancy so a new property can reuse it in the old dictionary's order.
	/// Lookups are linear, which is cheaper than hashing at these sizes.
	/// </remarks>
	internal struct DynamicResourceRegistrations
	{
		const int ExactCapacityLimit = 4;

		Registration[]? _registrations;
		// Nonzero while using a shared array; only this prefix is registered during construction.
		int _sharedCount;

		public readonly bool IsEmpty => _registrations is null || !_registrations[0].IsUsed;

		/// <summary>Gets the number of records (not properties).</summary>
		public readonly int Count
		{
			get
			{
				if (_sharedCount != 0)
					return _sharedCount;

				var count = 0;
				foreach (var registration in this)
					count++;
				return count;
			}
		}

		/// <summary>Returns whether <paramref name="property"/> has any record.</summary>
		public readonly bool Contains(BindableProperty property) => IndexOf(property) >= 0;

		/// <summary>Gets the key registered for <paramref name="property"/> at <paramref name="specificity"/>, or null.</summary>
		public readonly string? GetKey(BindableProperty property, SetterSpecificity specificity)
		{
			var i = IndexOf(property);
			if (i < 0)
				return null;

			var registrations = _registrations!;
			var length = _sharedCount == 0 ? registrations.Length : _sharedCount;
			for (; i < length && ReferenceEquals(registrations[i].Property, property); i++)
			{
				if (registrations[i].Specificity == specificity)
					return registrations[i].Key;
			}

			return null;
		}

		/// <summary>Gets the record of <paramref name="property"/> with the highest specificity.</summary>
		public readonly bool TryGetHighest(BindableProperty property, out SetterSpecificity specificity, out string key)
		{
			var i = IndexOf(property);
			if (i < 0)
			{
				specificity = default;
				key = null!;
				return false;
			}

			var registrations = _registrations!;
			var length = _sharedCount == 0 ? registrations.Length : _sharedCount;
			while (i + 1 < length && ReferenceEquals(registrations[i + 1].Property, property))
				i++;

			specificity = registrations[i].Specificity;
			key = registrations[i].Key;
			return true;
		}

		/// <summary>Registers one entry from an immutable, type-wide array in constructor order.</summary>
		public void AddSharedRegistration(Registration[] registrations, int index)
		{
			if ((index == 0 && _registrations is null) || ReferenceEquals(_registrations, registrations))
			{
				_registrations = registrations;
				_sharedCount = index + 1;
				return;
			}

			// A style that resolves early can add dynamic resource setters before the remaining levels.
			var registration = registrations[index];
			Set(registration.Property, registration.Specificity, registration.Key);
		}

		void MakeWritable(int capacity)
		{
			var copy = new Registration[capacity];
			Array.Copy(_registrations!, copy, _sharedCount);
			_registrations = copy;
			_sharedCount = 0;
		}

		/// <summary>Adds or replaces the record of <paramref name="property"/> at <paramref name="specificity"/>.</summary>
		public void Set(BindableProperty property, SetterSpecificity specificity, string key)
		{
			if (_sharedCount != 0)
				MakeWritable(_sharedCount < ExactCapacityLimit ? _sharedCount + 1 : _sharedCount * 2);

			var registrations = _registrations;
			var usedLength = GetUsedLength(registrations);
			var insertAt = usedLength;
			var vacancy = -1;
			for (var i = 0; i < usedLength; i++)
			{
				ref readonly var record = ref registrations![i];
				if (record.Property is null)
				{
					if (vacancy < 0 || record.Specificity > registrations[vacancy].Specificity)
						vacancy = i;
					continue;
				}
				if (!ReferenceEquals(record.Property, property))
					continue;

				for (; i < usedLength && ReferenceEquals(registrations[i].Property, property); i++)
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
				vacancy = -1;
				break;
			}

			if (vacancy >= 0)
			{
				registrations![vacancy] = new Registration(property, specificity, key);
				return;
			}

			if (registrations is null || usedLength == registrations.Length)
			{
				var length = registrations is null ? 0 : registrations.Length;
				var expanded = new Registration[length < ExactCapacityLimit ? length + 1 : length * 2];
				if (registrations is not null)
				{
					Array.Copy(registrations, expanded, insertAt);
					Array.Copy(registrations, insertAt, expanded, insertAt + 1, usedLength - insertAt);
				}
				_registrations = registrations = expanded;
			}
			else if (insertAt < usedLength)
			{
				Array.Copy(registrations, insertAt, registrations, insertAt + 1, usedLength - insertAt);
			}

			registrations[insertAt] = new Registration(property, specificity, key);
		}

		/// <summary>Removes the record of <paramref name="property"/> at <paramref name="specificity"/>, keeping the order of the others.</summary>
		public void Remove(BindableProperty property, SetterSpecificity specificity)
		{
			var i = IndexOf(property);
			if (i < 0)
				return;

			if (_sharedCount != 0)
				MakeWritable(_sharedCount);

			var registrations = _registrations;
			var usedLength = GetUsedLength(registrations);
			var start = i;
			for (; i < usedLength && ReferenceEquals(registrations![i].Property, property); i++)
			{
				if (registrations[i].Specificity != specificity)
					continue;

				if (i == start && (i + 1 == usedLength || !ReferenceEquals(registrations[i + 1].Property, property)))
				{
					// Reuse vacancies last-freed-first, like Dictionary. Their ranks remain
					// consecutive even when moving slots to make room for more specificities.
					var rank = 1;
					for (var slot = 0; slot < usedLength; slot++)
						if (registrations[slot].Property is null)
							rank++;

					if (rank == usedLength)
						_registrations = null;
					else
						registrations[i] = Registration.Vacated(rank);
					return;
				}

				Array.Copy(registrations, i + 1, registrations, i, usedLength - i - 1);
				registrations[usedLength - 1] = default;
				return;
			}
		}

		/// <summary>Enumerates a snapshot of the records; callers must not mutate the registrations meanwhile.</summary>
		public readonly Enumerator GetEnumerator() => new Enumerator(_registrations, _sharedCount);

		readonly int IndexOf(BindableProperty property)
		{
			var registrations = _registrations;
			if (registrations is null)
				return -1;

			var length = _sharedCount == 0 ? registrations.Length : _sharedCount;
			for (var i = 0; i < length; i++)
			{
				ref readonly var registration = ref registrations[i];
				if (!registration.IsUsed)
					break;
				if (ReferenceEquals(registration.Property, property))
					return i;
			}

			return -1;
		}

		static int GetUsedLength(Registration[]? registrations)
		{
			if (registrations is null)
				return 0;
			if (registrations[registrations.Length - 1].IsUsed)
				return registrations.Length;

			var count = 0;
			while (registrations[count].IsUsed)
				count++;
			return count;
		}

		internal readonly struct Registration(BindableProperty property, SetterSpecificity specificity, string key)
		{
			public readonly BindableProperty Property = property;
			public readonly SetterSpecificity Specificity = specificity;
			public readonly string Key = key;

			// A vacancy has no property or key. Use its specificity field for the rank
			// so live registrations do not grow to hold vacancy bookkeeping.
			internal static Registration Vacated(int rank) => new Registration(null!, new SetterSpecificity((ulong)rank), null!);

			internal bool IsUsed => Property is not null || !Specificity.IsDefault;
		}

		public struct Enumerator
		{
			readonly Registration[]? _registrations;
			readonly int _length;
			int _index;

			internal Enumerator(Registration[]? registrations, int sharedCount)
			{
				_registrations = registrations;
				_length = sharedCount == 0 ? registrations?.Length ?? 0 : sharedCount;
				_index = -1;
			}

			public bool MoveNext()
			{
				var registrations = _registrations;
				if (registrations is null)
					return false;

				for (var next = _index + 1; next < _length && registrations[next].IsUsed; next++)
				{
					if (registrations[next].Property is null)
						continue;

					_index = next;
					return true;
				}

				return false;
			}

			public readonly Registration Current => _registrations![_index];
		}
	}
}
