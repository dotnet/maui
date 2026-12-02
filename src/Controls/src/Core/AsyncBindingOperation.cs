#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls.Internals;

// Each read owns an operation. Disposing an old operation also invalidates its queued UI deliveries.
internal sealed class AsyncBindingOperation<T> : IObserver<T>
{
	readonly Action<AsyncBindingOperation<T>, T, Exception?> _publish;
	readonly bool _oneTime;
	readonly CancellationTokenSource _cancellation = new();
	readonly CancellationToken _token;
	readonly object _gate = new();
	IDisposable? _subscription;
	bool _completed;
	bool _stopped;

	internal AsyncBindingOperation(Action<AsyncBindingOperation<T>, T, Exception?> publish, bool oneTime)
	{
		_publish = publish;
		_oneTime = oneTime;
		_token = _cancellation.Token;
	}

	internal CancellationToken Token => _token;
	internal bool IsStopped { get { lock (_gate) return _stopped; } }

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
			_publish(this, value, null);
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
			_publish(this, default!, error);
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
			_publish(this, default!, ex);
		}
	}

	internal Exception? Stop()
	{
		lock (_gate)
			_stopped = true;
		Exception? error = null;
		try
		{
			_cancellation.Cancel();
		}
		catch (Exception ex)
		{
			error = ex;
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
