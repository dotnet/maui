#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Base class for trigger classes that define conditional behavior in response to property or data changes.
	/// </summary>
	public abstract class TriggerBase : BindableObject, IAttachedObject
	{
		bool _isSealed;
		readonly SealedList<TriggerAction> _enterActions = new SealedList<TriggerAction>();
		readonly SealedList<TriggerAction> _exitActions = new SealedList<TriggerAction>();
		readonly SealedList<Setter> _setters;

		internal TriggerBase(Type targetType)
		{
			TargetType = targetType ?? throw new ArgumentNullException(nameof(targetType));
		}

		internal TriggerBase(Condition condition, Type targetType) : this(targetType)
		{
			_setters = new SealedList<Setter>();
			Condition = condition;
			Condition.ConditionChanged = OnConditionChanged;
		}

		/// <summary>
		/// Gets the collection of <see cref="TriggerAction" /> objects to invoke when the trigger condition becomes true.
		/// </summary>
		public IList<TriggerAction> EnterActions => _enterActions;

		/// <summary>
		/// Gets the collection of <see cref="TriggerAction" /> objects to invoke when the trigger condition becomes false.
		/// </summary>
		public IList<TriggerAction> ExitActions => _exitActions;

		/// <summary>
		/// Gets a value indicating whether this trigger has been attached to an element and can no longer be modified.
		/// </summary>
		public bool IsSealed
		{
			get { return _isSealed; }
			private set
			{
				if (_isSealed == value)
					return;
				if (!value)
					throw new InvalidOperationException("What is sealed cannot be unsealed.");
				_isSealed = value;
				OnSeal();
			}
		}

		/// <summary>
		/// Gets the type of object to which this trigger can be attached.
		/// </summary>
		public Type TargetType { get; }

		internal Condition Condition { get; }

		//Setters and Condition are used by Trigger, DataTrigger and MultiTrigger
		internal IList<Setter> Setters => _setters;

		void IAttachedObject.AttachTo(BindableObject bindable)
		{
			IsSealed = true;

			if (bindable == null)
				throw new ArgumentNullException(nameof(bindable));
			if (!TargetType.IsInstanceOfType(bindable))
				throw new InvalidOperationException("bindable not an instance of AssociatedType");
			OnAttachedTo(bindable);
		}

		void IAttachedObject.DetachFrom(BindableObject bindable)
		{
			if (bindable == null)
				throw new ArgumentNullException(nameof(bindable));
			OnDetachingFrom(bindable);
		}

		internal virtual void OnAttachedTo(BindableObject bindable)
		{
			if (Condition != null)
			{
				var triggerIndex = ++bindable._triggerCount;
				var manualSpecificity = (ushort)(SetterSpecificity.ManualTriggerBaseline + triggerIndex);
				var specificity = new SetterSpecificity(0, manualSpecificity, 0, 0, 0, 0, 0, 0);

				bindable._triggerSpecificity ??= new Dictionary<TriggerBase, SetterSpecificity>();
				bindable._triggerSpecificity[this] = specificity;
				Condition.SetUp(bindable);
			}
		}

		internal virtual void OnDetachingFrom(BindableObject bindable)
		{
			if (Condition != null)
			{
				Condition.TearDown(bindable);
				bindable._triggerSpecificity?.Remove(this);
			}
		}

		internal virtual void OnSeal()
		{
			_enterActions.IsReadOnly = true;
			_exitActions.IsReadOnly = true;
			if (_setters != null)
				_setters.IsReadOnly = true;
			if (Condition != null)
				Condition.IsSealed = true;
		}

		void OnConditionChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			if (bindable._triggerSpecificity?.TryGetValue(this, out var specificity) != true)
			{
				// this should never happen
				return;
			}

			// Iterate the concrete SealedList<T> so foreach uses List<T>'s struct enumerator instead of boxing one per condition change.
			if (newValue)
			{
				foreach (TriggerAction action in _enterActions)
					action.DoInvoke(bindable);
				foreach (Setter setter in _setters)
					setter.Apply(bindable, specificity);
			}
			else
			{
				foreach (Setter setter in _setters)
					setter.UnApply(bindable, specificity);
				foreach (TriggerAction action in _exitActions)
					action.DoInvoke(bindable);
			}
		}

		internal class SealedList<T> : IList<T>
		{
			readonly List<T> _actual;

			bool _isReadOnly;

			public SealedList()
			{
				_actual = new List<T>();
			}

			public void Add(T item)
			{
				if (IsReadOnly)
					throw new InvalidOperationException("This list is ReadOnly");
				_actual.Add(item);
			}

			public void Clear()
			{
				if (IsReadOnly)
					throw new InvalidOperationException("This list is ReadOnly");
				_actual.Clear();
			}

			public bool Contains(T item)
			{
				return _actual.Contains(item);
			}

			public void CopyTo(T[] array, int arrayIndex)
			{
				_actual.CopyTo(array, arrayIndex);
			}

			public int Count
			{
				get { return _actual.Count; }
			}

			public bool IsReadOnly
			{
				get { return _isReadOnly; }
				set
				{
					if (_isReadOnly == value)
						return;
					if (!value)
						throw new InvalidOperationException("Can't change this back to non readonly");
					_isReadOnly = value;
				}
			}

			public bool Remove(T item)
			{
				if (IsReadOnly)
					throw new InvalidOperationException("This list is ReadOnly");
				return _actual.Remove(item);
			}

			IEnumerator IEnumerable.GetEnumerator()
			{
				return _actual.GetEnumerator();
			}

			IEnumerator<T> IEnumerable<T>.GetEnumerator()
			{
				return _actual.GetEnumerator();
			}

			public List<T>.Enumerator GetEnumerator()
			{
				return _actual.GetEnumerator();
			}

			public int IndexOf(T item)
			{
				return _actual.IndexOf(item);
			}

			public void Insert(int index, T item)
			{
				if (IsReadOnly)
					throw new InvalidOperationException("This list is ReadOnly");
				_actual.Insert(index, item);
			}

			public T this[int index]
			{
				get { return _actual[index]; }
				set
				{
					if (IsReadOnly)
						throw new InvalidOperationException("This list is ReadOnly");
					_actual[index] = value;
				}
			}

			public void RemoveAt(int index)
			{
				if (IsReadOnly)
					throw new InvalidOperationException("This list is ReadOnly");
				_actual.RemoveAt(index);
			}
		}
	}
}