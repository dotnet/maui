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
		readonly IList _internalCollection;
		readonly IDispatcher _dispatcher;
		readonly WeakNotifyCollectionChangedProxy _proxy;
		readonly NotifyCollectionChangedEventHandler _internalCollectionChanged;
		readonly Func<bool> _isComputingLayout;
		Queue<NotifyCollectionChangedEventArgs> _layoutChanges;
		bool _disposed;
		// Unsubscribes _proxy from the source when this collection is collected without being disposed; otherwise
		// a long-lived source that rarely changes would accumulate a dead proxy for every discarded collection.
		WeakEventProxyFinalizer _proxyFinalizer;

		/// <param name="list">The list parameter.</param>
		public MarshalingObservableCollection(IList list) : this(list, null)
		{
		}

		internal MarshalingObservableCollection(IList list, Func<bool> isComputingLayout)
		{
			if (!(list is INotifyCollectionChanged incc))
				throw new ArgumentException($"{nameof(list)} must implement {nameof(INotifyCollectionChanged)}");

			_internalCollection = list;
			_dispatcher = Dispatcher.GetForCurrentThread();
			_isComputingLayout = isComputingLayout;
			_internalCollectionChanged = InternalCollectionChanged;
			_proxy = new WeakNotifyCollectionChangedProxy(incc, _internalCollectionChanged);
			WeakEventProxyFinalizer.Track(ref _proxyFinalizer, _proxy);

			foreach (var item in _internalCollection)
			{
				Add(item);
			}
		}

		internal bool HasPendingLayoutChanges => _layoutChanges is not null;

		class ResetNotifyCollectionChangedEventArgs : NotifyCollectionChangedEventArgs
		{
			public IList Items { get; }
			public ResetNotifyCollectionChangedEventArgs(IList items)
				: base(NotifyCollectionChangedAction.Reset) => Items = items;
		}

		public event NotifyCollectionChangedEventHandler CollectionChanged;

		void OnCollectionChanged(NotifyCollectionChangedEventArgs args)
		{
			CollectionChanged?.Invoke(this, args);
		}

		void InternalCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			if (args.Action == NotifyCollectionChangedAction.Reset)
			{
				var items = new List<object>();
				for (int n = 0; n < _internalCollection.Count; n++)
				{
					items.Add(_internalCollection[n]);
				}

				args = new ResetNotifyCollectionChangedEventArgs(items);
			}

			_dispatcher.DispatchIfRequired((Collection: this, Args: args), static state => state.Collection.ApplyOrDeferChange(state.Args));
		}

		void ApplyOrDeferChange(NotifyCollectionChangedEventArgs args)
		{
			if (_isComputingLayout is null)
			{
				HandleCollectionChange(args);
				return;
			}

			if (_disposed)
				return;

			if (_layoutChanges is { } pending)
			{
				pending.Enqueue(args);
				return;
			}

			if (args.Action != NotifyCollectionChangedAction.Move || !_isComputingLayout())
			{
				HandleCollectionChange(args);
				return;
			}

			// RecyclerView must see both the old item order and the old notification state
			// until layout returns. Later changes must not overtake this move.
			_layoutChanges = new();
			_layoutChanges.Enqueue(args);
			PostLayoutChanges();
		}

		void PostLayoutChanges()
		{
			if (!_dispatcher.Dispatch(DrainLayoutChanges))
			{
				_layoutChanges = null;
				throw new InvalidOperationException("Could not dispatch CollectionView changes after layout.");
			}
		}

		void DrainLayoutChanges()
		{
			if (_layoutChanges is not { } pending)
				return;

			if (_isComputingLayout())
			{
				PostLayoutChanges();
				return;
			}

			try
			{
				while (pending.TryDequeue(out var args))
					HandleCollectionChange(args);
			}
			finally
			{
				_layoutChanges = null;
			}
		}

		void HandleCollectionChange(NotifyCollectionChangedEventArgs args)
		{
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

			for (int n = 0; n < count; n++)
			{
				var toMove = this[args.OldStartingIndex];
				RemoveAt(args.OldStartingIndex);
				Insert(args.NewStartingIndex, toMove);
			}

			OnCollectionChanged(args);
		}

		void Remove(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.OldStartingIndex + args.OldItems.Count - 1;
			for (int n = startIndex; n >= args.OldStartingIndex; n--)
			{
				RemoveAt(n);
			}

			OnCollectionChanged(args);
		}

		void Replace(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.NewStartingIndex;
			foreach (var item in args.NewItems)
			{
				this[startIndex] = item;
				startIndex += 1;
			}

			OnCollectionChanged(args);
		}

		void Add(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.NewStartingIndex;
			foreach (var item in args.NewItems)
			{
				Insert(startIndex, item);
				startIndex += 1;
			}

			OnCollectionChanged(args);
		}

		void Reset(NotifyCollectionChangedEventArgs args)
		{
			if (!(args is ResetNotifyCollectionChangedEventArgs resetArgs))
			{
				throw new InvalidOperationException($"Cannot guarantee collection accuracy for Resets which do not use {nameof(ResetNotifyCollectionChangedEventArgs)}");
			}

			Clear();
			foreach (var item in resetArgs.Items)
			{
				Add(item);
			}

			OnCollectionChanged(args);
		}

		internal void Dispose()
		{
			_disposed = true;
			_layoutChanges?.Clear();
			_layoutChanges = null;
			_proxy.Unsubscribe();
			WeakEventProxyFinalizer.Untrack(_proxyFinalizer, _proxy);
		}
	}
}
