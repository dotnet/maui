using System;
using System.Collections.Generic;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal sealed class ItemsViewCollectionChangedDispatcher : IDispatcher, MarshalingObservableCollection.ICollectionChangeDispatcher, IDisposable
	{
		readonly IDispatcher _dispatcher;
		readonly Action _drain;
		enum PendingKind { FollowUp, BackgroundChange, MainThreadChange, ReentrantReplacement }

		readonly Queue<(Action Action, PendingKind Kind)> _pending = new();
		RecyclerView? _recyclerView;
		internal Action<RecyclerView.Adapter>? NotifyItemsInsertedWithReset { get; set; }
		bool _scheduled;
		volatile int _pendingChangeCount;
		volatile int _pendingMainThreadChangeCount;
		int _pendingReentrantReplacementCount;
		bool _deliveringBackgroundChange;
		bool _disposed;

		public ItemsViewCollectionChangedDispatcher(IDispatcher dispatcher)
		{
			_dispatcher = dispatcher;
			_drain = Drain;
		}

		// Once Drain takes the last queued change, observer-triggered changes can run inline again.
		public bool IsDispatchRequired => _dispatcher.IsDispatchRequired || _pendingChangeCount > 0 || _recyclerView?.IsComputingLayout == true;

		internal bool HasPendingChanges => _pendingChangeCount > 0;
		internal bool HasPendingMainThreadChanges => _pendingMainThreadChangeCount > 0;
		internal bool HasPendingMainThreadChangesBeforeIndexScroll =>
			_pendingMainThreadChangeCount > _pendingReentrantReplacementCount;

		internal bool TryDispatchAfterPendingChanges(Action action)
		{
			lock (_pending)
			{
				if (_pendingChangeCount == 0)
					return false;

				// The collection changes have already scheduled a drain; this follow-up isn't itself a mutation.
				_pending.Enqueue((action, PendingKind.FollowUp));
				return true;
			}
		}

		// EmptyView temporarily replaces the adapter, but its collection still belongs to this RecyclerView.
		internal void Attach(RecyclerView recyclerView) => _recyclerView = recyclerView;

		public bool Dispatch(Action action) => DispatchChange(action, preservesIndices: false);

		void MarshalingObservableCollection.ICollectionChangeDispatcher.DispatchChange(Action action, bool preservesIndices)
			=> DispatchChange(action, preservesIndices);

		bool DispatchChange(Action action, bool preservesIndices)
		{
			lock (_pending)
			{
				if (_disposed)
					return false;

				// Publish pending work before enqueueing so the lock-free UI guard cannot miss it.
				_pendingChangeCount++;
				var kind = _dispatcher.IsDispatchRequired ? PendingKind.BackgroundChange : PendingKind.MainThreadChange;
				if (kind == PendingKind.MainThreadChange)
				{
					_pendingMainThreadChangeCount++;
					if (preservesIndices && _deliveringBackgroundChange && _recyclerView?.IsComputingLayout != true)
					{
						kind = PendingKind.ReentrantReplacement;
						_pendingReentrantReplacementCount++;
					}
				}
				_pending.Enqueue((action, kind));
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
				(Action Action, PendingKind Kind) pending;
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

					pending = _pending.Dequeue();
					if (pending.Kind != PendingKind.FollowUp)
						_pendingChangeCount--;
					if (pending.Kind is PendingKind.MainThreadChange or PendingKind.ReentrantReplacement)
						_pendingMainThreadChangeCount--;
					if (pending.Kind == PendingKind.ReentrantReplacement)
						_pendingReentrantReplacementCount--;
				}

				try
				{
					_deliveringBackgroundChange = pending.Kind == PendingKind.BackgroundChange;
					pending.Action();
				}
				catch
				{
					Dispose();
					throw;
				}
				finally
				{
					_deliveringBackgroundChange = false;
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
				_pendingChangeCount = 0;
				_pendingMainThreadChangeCount = 0;
				_pendingReentrantReplacementCount = 0;
				_recyclerView = null;
				NotifyItemsInsertedWithReset = null;
				_scheduled = false;
			}
		}
	}
}
