#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Internals;

// Each read owns an operation. Disposing an old operation also invalidates its queued UI deliveries.
internal sealed class AsyncBindingOperation<T> : IObserver<T>
{
	readonly Action<AsyncBindingOperation<T>, T, Exception?> _publish;
	readonly IDispatcher _dispatcher;
	readonly bool _oneTime;
	readonly CancellationTokenSource _cancellation = new();
	readonly CancellationToken _token;
	readonly object _gate = new();
	IDisposable? _subscription;
	bool _completed;
	bool _stopped;
	Queue<(T Value, Exception? Error)>? _deliveries;
	internal AsyncBindingContext? Context { get; set; }

	internal AsyncBindingOperation(IDispatcher dispatcher, Action<AsyncBindingOperation<T>, T, Exception?> publish, bool oneTime)
	{
		_dispatcher = dispatcher;
		_publish = publish;
		_oneTime = oneTime;
		_token = _cancellation.Token;
	}

	internal CancellationToken Token => _token;
	internal bool IsStopped { get { lock (_gate) return _stopped; } }

	void EnqueueDelivery(T value, Exception? error)
	{
		Queue<(T Value, Exception? Error)> deliveries;
		lock (_gate)
		{
			if (_stopped)
				return;
			if (_deliveries is not null)
			{
				_deliveries.Enqueue((value, error));
				return;
			}
			_deliveries = deliveries = new();
			deliveries.Enqueue((value, error));
		}

		// Once a drain is scheduled, even notifications from the UI thread join that drain.
		try
		{
			if (!_dispatcher.IsDispatchRequired)
				DrainDeliveries(deliveries);
			else if (!_dispatcher.Dispatch(() => DrainDeliveries(deliveries)))
				throw new InvalidOperationException("The dispatcher rejected an asynchronous binding update.");
		}
		catch
		{
			ResetDeliveries(deliveries);
			throw;
		}
	}

	void DrainDeliveries(Queue<(T Value, Exception? Error)> deliveries)
	{
		try
		{
			while (true)
			{
				(T Value, Exception? Error) delivery;
				lock (_gate)
				{
					if (!deliveries.TryDequeue(out delivery))
					{
						if (ReferenceEquals(_deliveries, deliveries))
							_deliveries = null;
						return;
					}
				}
				_publish(this, delivery.Value, delivery.Error);
			}
		}
		catch
		{
			ResetDeliveries(deliveries);
			throw;
		}
	}

	void ResetDeliveries(Queue<(T Value, Exception? Error)> deliveries)
	{
		lock (_gate)
		{
			deliveries.Clear();
			if (ReferenceEquals(_deliveries, deliveries))
				_deliveries = null;
		}
	}

	internal void Subscribe(IObservable<T>? observable)
	{
		if (observable is null || IsStopped)
			return;

		var subscription = observable.Subscribe(this);
		bool dispose;
		lock (_gate)
		{
			dispose = _completed || _stopped;
			if (!dispose)
				_subscription = subscription;
		}
		if (dispose)
			DisposeSubscription(subscription);
	}

	// Like other binding callbacks, delivery exceptions surface on the dispatcher rather than in an unobserved Task.
	internal async void Observe(Task<T>? task)
	{
		if (task is null)
			return;
		if (IsStopped)
		{
			ObserveDiscardedFault(task);
			return;
		}

		T value = default!;
		Exception? error = null;
		try
		{
			value = await task.WaitAsync(Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (IsStopped)
		{
			// Cancellation stops our wait, not a task owned by the view model. Observe a later fault without retaining us.
			ObserveDiscardedFault(task);
			return;
		}
		catch (Exception ex)
		{
			error = ex;
		}
		if (error is null)
			OnNext(value);
		else
			OnError(error);
	}

	static void ObserveDiscardedFault(Task task) =>
		_ = task.ContinueWith(static faulted => _ = faulted.Exception, CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

	internal void Observe(Task task) => Observe(Completion(task));

	static async Task<T> Completion(Task task)
	{
		await task.ConfigureAwait(false);
		return default!;
	}

	public void OnNext(T value)
	{
		lock (_gate)
		{
			if (_completed || _stopped)
				return;
			if (_oneTime)
				_completed = true;
		}
		try
		{
			EnqueueDelivery(value, null);
		}
		finally
		{
			if (_oneTime)
				OnCompleted();
		}
	}

	public void OnError(Exception error)
	{
		lock (_gate)
		{
			if (_completed || _stopped)
				return;
			_completed = true;
		}
		Fail(error);
	}

	internal void Fail(Exception error)
	{
		try
		{
			EnqueueDelivery(default!, error);
		}
		finally
		{
			OnCompleted();
		}
	}

	public void OnCompleted()
	{
		IDisposable? subscription;
		lock (_gate)
		{
			_completed = true;
			subscription = _subscription;
			_subscription = null;
		}
		if (subscription != null)
			DisposeSubscription(subscription);
	}

	void DisposeSubscription(IDisposable subscription)
	{
		try
		{
			subscription.Dispose();
		}
		catch (Exception ex)
		{
			if (IsStopped)
				throw;
			EnqueueDelivery(default!, ex);
		}
	}

	internal Exception? Stop()
	{
		lock (_gate)
		{
			if (_stopped)
				return null;
			_stopped = true;
			_deliveries?.Clear();
		}
		Exception? error = null;
		// Invalidate registrations before invoking user cancellation callbacks or continuations.
		try
		{
			error = Context?.Stop();
		}
		catch (Exception ex)
		{
			error = ex;
		}
		try
		{
			_cancellation.Cancel();
		}
		catch (Exception ex)
		{
			error ??= ex;
		}
		try
		{
			OnCompleted();
		}
		catch (Exception ex)
		{
			error ??= ex;
		}
		finally
		{
			_cancellation.Dispose();
		}
		return error;
	}
}
