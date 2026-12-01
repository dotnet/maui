#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls
{
	// Wraps a List which implements INotifyCollectionChanged (usually an ObservableCollection)
	// and marshals all of the list modifications to the main thread. Modifications to the underlying 
	// collection which are made off of the main thread remain invisible to consumers on the main thread
	// until they have been processed by the main thread.

	/// <summary>
	/// A thread-safe observable collection that marshals all collection changes to the main thread.
	/// </summary>
	/// <remarks>
	/// This collection wraps an <see cref="INotifyCollectionChanged"/> collection and ensures that all collection change notifications
	/// are processed on the main UI thread, making it safe to bind to UI controls even when the underlying collection is modified from background threads.
	/// </remarks>
	public class MarshalingObservableCollection : List<object>, INotifyCollectionChanged
	{
		readonly IEnumerable _internalCollection;
		readonly IDispatcher _dispatcher;
		readonly bool _preserveIndexlessSingleReplacement;
		readonly WeakNotifyCollectionChangedProxy _proxy;
		readonly NotifyCollectionChangedEventHandler _internalCollectionChanged;
		bool _disposed;

		/// <param name="list">The list parameter.</param>
		public MarshalingObservableCollection(IList list)
			: this(list, Dispatcher.GetForCurrentThread())
		{
		}

		internal MarshalingObservableCollection(IEnumerable list, IDispatcher dispatcher, bool preserveIndexlessSingleReplacement = false)
		{
			if (!(list is INotifyCollectionChanged incc))
				throw new ArgumentException($"{nameof(list)} must implement {nameof(INotifyCollectionChanged)}");

			_internalCollection = list;
			_dispatcher = dispatcher;
			_preserveIndexlessSingleReplacement = preserveIndexlessSingleReplacement;
			_internalCollectionChanged = InternalCollectionChanged;
			_proxy = new WeakNotifyCollectionChangedProxy(incc, _internalCollectionChanged);

			foreach (var item in _internalCollection)
			{
				Add(item);
			}
		}

		class ResetNotifyCollectionChangedEventArgs : NotifyCollectionChangedEventArgs
		{
			public IList Items { get; }
			public NotifyCollectionChangedEventArgs Replacement { get; }

			public ResetNotifyCollectionChangedEventArgs(IList items, NotifyCollectionChangedEventArgs replacement)
				: base(NotifyCollectionChangedAction.Reset)
			{
				Items = items;
				Replacement = replacement;
			}
		}

		public event NotifyCollectionChangedEventHandler CollectionChanged;

		void OnCollectionChanged(NotifyCollectionChangedEventArgs args)
		{
			CollectionChanged?.Invoke(this, args);
		}

		void InternalCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			if (args.Action == NotifyCollectionChangedAction.Reset ||
				(args.NewStartingIndex < 0 && args.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Move) ||
				(args.OldStartingIndex < 0 && args.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Move))
			{
				var items = new List<object>();
				if (_internalCollection is IList list)
				{
					for (int n = 0; n < list.Count; n++)
						items.Add(list[n]);
				}
				else
				{
					foreach (var item in _internalCollection)
						items.Add(item);
				}

				// CarouselView uses the Replace action to preserve its current position.
				var replacement = _preserveIndexlessSingleReplacement &&
					args.Action == NotifyCollectionChangedAction.Replace &&
					args.OldItems.Count == 1 && args.NewItems.Count == 1 ? args : null;
				args = new ResetNotifyCollectionChangedEventArgs(items, replacement);
			}

			_dispatcher.DispatchIfRequired(() => HandleCollectionChange(args));
		}

		void HandleCollectionChange(NotifyCollectionChangedEventArgs args)
		{
			if (_disposed)
				return;

			switch (args.Action)
			{
				case NotifyCollectionChangedAction.Add:
					Add(args);
					break;
				case NotifyCollectionChangedAction.Move:
					Move(args);
					break;
				case NotifyCollectionChangedAction.Remove:
					Remove(args);
					break;
				case NotifyCollectionChangedAction.Replace:
					Replace(args);
					break;
				case NotifyCollectionChangedAction.Reset:
					Reset(args);
					break;
			}
		}

		void Move(NotifyCollectionChangedEventArgs args)
		{
			var count = args.OldItems.Count;

			if (count == 1)
			{
				var toMove = this[args.OldStartingIndex];
				RemoveAt(args.OldStartingIndex);
				Insert(args.NewStartingIndex, toMove);
			}
			else
			{
				var toMove = GetRange(args.OldStartingIndex, count);
				RemoveRange(args.OldStartingIndex, count);
				InsertRange(args.NewStartingIndex, toMove);
			}

			OnCollectionChanged(args);
		}

		void Remove(NotifyCollectionChangedEventArgs args)
		{
			RemoveRange(args.OldStartingIndex, args.OldItems.Count);

			OnCollectionChanged(args);
		}

		void Replace(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.NewStartingIndex;
			if (args.OldItems.Count != args.NewItems.Count)
			{
				var items = new object[args.NewItems.Count];
				for (int i = 0; i < items.Length; i++)
					items[i] = args.NewItems[i];

				RemoveRange(args.OldStartingIndex, args.OldItems.Count);
				InsertRange(startIndex, items);
				OnCollectionChanged(args);
				return;
			}

			foreach (var item in args.NewItems)
			{
				this[startIndex] = item;
				startIndex += 1;
			}

			OnCollectionChanged(args);
		}

		void Add(NotifyCollectionChangedEventArgs args)
		{
			var items = args.NewItems;
			if (items.Count == 1)
			{
				Insert(args.NewStartingIndex, items[0]);
			}
			else
			{
				var added = new object[items.Count];
				for (int i = 0; i < added.Length; i++)
					added[i] = items[i];

				InsertRange(args.NewStartingIndex, added);
			}

			OnCollectionChanged(args);
		}

		void Reset(NotifyCollectionChangedEventArgs args)
		{
			if (!(args is ResetNotifyCollectionChangedEventArgs resetArgs))
			{
				throw new InvalidOperationException($"Cannot guarantee collection accuracy for Resets which do not use {nameof(ResetNotifyCollectionChangedEventArgs)}");
			}

			var replacement = resetArgs.Replacement;
			if (replacement != null && resetArgs.Items.Count == Count)
			{
				// Compare snapshots before refreshing so equal values elsewhere don't select the wrong cell.
				var index = -1;
				for (int i = 0; i < Count; i++)
				{
					var previous = this[i];
					var current = resetArgs.Items[i];
					if (ReferenceEquals(previous, current) || (previous is ValueType && Equals(previous, current)))
						continue;

					if (index >= 0)
					{
						index = -1;
						break;
					}

					index = i;
				}

				if (index >= 0)
				{
					replacement = new NotifyCollectionChangedEventArgs(
						NotifyCollectionChangedAction.Replace, replacement.NewItems, replacement.OldItems, index);
				}
			}

			Clear();
			foreach (var item in resetArgs.Items)
			{
				Add(item);
			}

			OnCollectionChanged(replacement ?? args);
		}

		internal void Dispose()
		{
			_disposed = true;
			_proxy.Unsubscribe();
		}
	}
}
