using System;
using System.Collections.Generic;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal sealed class ItemsViewCollectionChangedDispatcher : IDispatcher, IDisposable
	{
		readonly IDispatcher _dispatcher;
		readonly Action _drain;
		readonly Queue<Action> _pending = new();
		RecyclerView? _recyclerView;
		internal Action? ItemsInsertedWithReset { get; set; }
		bool _scheduled;
		volatile bool _hasPendingChanges;
		bool _disposed;

		public ItemsViewCollectionChangedDispatcher(IDispatcher dispatcher)
		{
			_dispatcher = dispatcher;
			_drain = Drain;
		}

		// Once Drain takes the last queued change, observer-triggered changes can run inline again.
		public bool IsDispatchRequired => _dispatcher.IsDispatchRequired || _hasPendingChanges || _recyclerView?.IsComputingLayout == true;

		// EmptyView temporarily replaces the adapter, but its collection still belongs to this RecyclerView.
		internal void Attach(RecyclerView recyclerView) => _recyclerView = recyclerView;

		public bool Dispatch(Action action)
		{
			lock (_pending)
			{
				if (_disposed)
					return false;

				// Publish pending work before enqueueing so the lock-free UI guard cannot miss it.
				_hasPendingChanges = true;
				_pending.Enqueue(action);
				if (_scheduled)
					return true;

				_scheduled = true;
			}

			if (_dispatcher.Dispatch(_drain))
				return true;

			Dispose();
			throw new InvalidOperationException("Unable to dispatch CollectionView collection changes.");
		}

		void Drain()
		{
			while (true)
			{
				Action action;
				lock (_pending)
				{
					if (_pending.Count == 0)
					{
						_scheduled = false;
						return;
					}

					if (_recyclerView?.IsComputingLayout == true)
					{
						if (!_dispatcher.Dispatch(_drain))
						{
							Dispose();
							throw new InvalidOperationException("Unable to dispatch CollectionView collection changes.");
						}
						return;
					}

					action = _pending.Dequeue();
					_hasPendingChanges = _pending.Count != 0;
				}

				try
				{
					action();
				}
				catch
				{
					Dispose();
					throw;
				}
			}
		}

		public bool DispatchDelayed(TimeSpan delay, Action action) => _dispatcher.DispatchDelayed(delay, action);

		public IDispatcherTimer CreateTimer() => _dispatcher.CreateTimer();

		public void Dispose()
		{
			lock (_pending)
			{
				_disposed = true;
				_pending.Clear();
				_hasPendingChanges = false;
				_recyclerView = null;
				ItemsInsertedWithReset = null;
				_scheduled = false;
			}
		}
	}
}
