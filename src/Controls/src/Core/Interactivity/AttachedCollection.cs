#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Microsoft.Maui.Controls
{
	internal class AttachedCollection<T> : ObservableCollection<T>, ICollection<T>, IAttachedObject where T : BindableObject, IAttachedObject
	{
		// Null when the owner tracks the associated objects and supplies them through _getAssociatedObjects.
		readonly WeakList<BindableObject> _associatedObjects;
		readonly Func<IEnumerable<BindableObject>> _getAssociatedObjects;

		public AttachedCollection()
		{
			_associatedObjects = new();
		}

		public AttachedCollection(IEnumerable<T> collection) : base(collection)
		{
			_associatedObjects = new();
		}

		public AttachedCollection(IList<T> list) : base(list)
		{
			_associatedObjects = new();
		}

		/// <summary>
		/// Creates a collection whose owner already tracks the objects it is attached to. Items added or
		/// removed later are attached to or detached from the objects that <paramref name="getAssociatedObjects"/>
		/// returns, and the collection keeps no references of its own.
		/// </summary>
		internal AttachedCollection(Func<IEnumerable<BindableObject>> getAssociatedObjects)
		{
			_getAssociatedObjects = getAssociatedObjects ?? throw new ArgumentNullException(nameof(getAssociatedObjects));
		}

		IEnumerable<BindableObject> AssociatedObjects => _associatedObjects ?? _getAssociatedObjects();

		public void AttachTo(BindableObject bindable)
		{
			if (bindable == null)
				throw new ArgumentNullException(nameof(bindable));
			OnAttachedTo(bindable);
		}

		public void DetachFrom(BindableObject bindable)
		{
			OnDetachingFrom(bindable);
		}

		protected override void ClearItems()
		{
			foreach (var bindable in AssociatedObjects)
				UpdateItems(bindable, attach: false);
			base.ClearItems();
		}

		protected override void InsertItem(int index, T item)
		{
			base.InsertItem(index, item);
			foreach (var bindable in AssociatedObjects)
			{
				item.AttachTo(bindable);
			}
		}

		protected virtual void OnAttachedTo(BindableObject bindable)
		{
			if (_associatedObjects is not null)
			{
				lock (_associatedObjects)
				{
					_associatedObjects.Add(bindable);
				}
			}
			UpdateItems(bindable, attach: true);
		}

		protected virtual void OnDetachingFrom(BindableObject bindable)
		{
			UpdateItems(bindable, attach: false);
			if (_associatedObjects is not null)
			{
				lock (_associatedObjects)
				{
					_associatedObjects.Remove(bindable);
				}
			}
		}

		void UpdateItems(BindableObject bindable, bool attach)
		{
			// Keep the list's mutation checks without boxing its enumerator.
			if (Items is List<T> list)
			{
				foreach (T item in list)
					UpdateItem(item, bindable, attach);
			}
			else
			{
				foreach (T item in this)
					UpdateItem(item, bindable, attach);
			}

			static void UpdateItem(T item, BindableObject bindable, bool attach)
			{
				if (attach)
					item.AttachTo(bindable);
				else
					item.DetachFrom(bindable);
			}
		}

		protected override void RemoveItem(int index)
		{
			T item = this[index];
			foreach (var bindable in AssociatedObjects)
			{
				item.DetachFrom(bindable);
			}

			base.RemoveItem(index);
		}

		protected override void SetItem(int index, T item)
		{
			T old = this[index];
			foreach (var bindable in AssociatedObjects)
			{
				old.DetachFrom(bindable);
			}

			base.SetItem(index, item);

			foreach (var bindable in AssociatedObjects)
			{
				item.AttachTo(bindable);
			}
		}
	}
}