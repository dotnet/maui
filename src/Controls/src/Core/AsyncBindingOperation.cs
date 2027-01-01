#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Internals;

// Each read owns an operation. Stopping an old operation also invalidates its queued UI deliveries.
internal sealed class AsyncBindingOperation<T>
{
	readonly Action<AsyncBindingOperation<T>, T, Exception?> _publish;
	readonly IDispatcher _dispatcher;
	readonly CancellationTokenSource _cancellation = new();
	readonly CancellationToken _token;
	readonly object _gate = new();
	bool _completed;
	bool _stopped;
	(T Value, Exception? Error)? _delivery;
	internal AsyncBindingContext? Context { get; set; }

	internal AsyncBindingOperation(IDispatcher dispatcher, Action<AsyncBindingOperation<T>, T, Exception?> publish)
	{
		_dispatcher = dispatcher;
		_publish = publish;
		_token = _cancellation.Token;
	}

	internal CancellationToken Token => _token;
	internal bool IsStopped { get { lock (_gate) return _stopped; } }

	void Deliver()
	{
		(T Value, Exception? Error) delivery;
		lock (_gate)
		{
			if (_stopped || _delivery is not { } pending)
				return;
			delivery = pending;
			_delivery = null;
		}
		_publish(this, delivery.Value, delivery.Error);
	}

	internal void Observe(Task<T>? task) => ObserveCore(task, isGetter: true);

	internal void Observe(Task task) => ObserveCore(task, isGetter: false);

	// Like other binding callbacks, delivery exceptions surface on the dispatcher rather than in an unobserved Task.
	async void ObserveCore(Task? task, bool isGetter)
	{
		if (task is null)
			return;
		if (IsStopped)
		{
			AsyncBindingTaskObserver.ObserveDiscardedFault(task);
			return;
		}

		T value = default!;
		Exception? error = null;
		try
		{
			await task.WaitAsync(Token).ConfigureAwait(false);
			if (isGetter)
				value = ((Task<T>)task).GetAwaiter().GetResult();
		}
		catch (OperationCanceledException) when (IsStopped)
		{
			// Cancellation stops our wait, not a task owned by the view model. Observe a later fault without retaining us.
			AsyncBindingTaskObserver.ObserveDiscardedFault(task);
			return;
		}
		catch (Exception ex) when (isGetter && Context is not null
			&& ex is AsyncBindingContext.MissingReceiverException or AsyncBindingContext.MissingIndexException)
		{
			Complete();
			return;
		}
		catch (Exception ex)
		{
			error = ex;
		}
		Publish(value, error);
	}

	void Publish(T value, Exception? error)
	{
		lock (_gate)
		{
			if (_completed || _stopped)
				return;
			_completed = true;
			_delivery = (value, error);
		}
		try
		{
			if (!_dispatcher.IsDispatchRequired)
				Deliver();
			else if (!_dispatcher.Dispatch(Deliver))
			{
				lock (_gate)
					_delivery = null;
				MauiLogger<AsyncBindingOperation<T>>.Log(LogLevel.Warning, "The dispatcher rejected an asynchronous binding update.");
			}
		}
		catch
		{
			lock (_gate)
				_delivery = null;
			throw;
		}
	}

	internal void Complete()
	{
		lock (_gate)
			_completed = true;
	}

	internal void Fail(Exception error) => Publish(default!, error);

	bool TryStop()
	{
		lock (_gate)
		{
			if (_stopped)
				return false;
			_stopped = true;
			_completed = true;
			_delivery = null;
			return true;
		}
	}

	Exception? StopContext()
	{
		// Invalidate registrations before invoking user cancellation callbacks or continuations.
		try
		{
			return Context?.Stop();
		}
		catch (Exception ex)
		{
			return ex;
		}
	}

	internal Exception? Stop()
	{
		if (!TryStop())
			return null;
		var error = StopContext();
		try
		{
			_cancellation.Cancel();
		}
		catch (Exception ex)
		{
			error ??= ex;
		}
		_cancellation.Dispose();
		return error;
	}

	async Task StopOnAbandon()
	{
		if (!TryStop())
			return;
		Context?.StopOnAbandon();
		try
		{
			// Remove the wait without running producer cancellation callbacks on the finalizer thread.
			await _cancellation.CancelAsync().ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			MauiLogger<AsyncBindingOperation<T>>.Log(LogLevel.Warning, ex, "A cancellation callback failed for an abandoned asynchronous binding.");
		}
		finally
		{
			_cancellation.Dispose();
		}
	}

	// Producers can retain individual operations. Only the binding owns the cleanup sentinel.
	internal sealed class OwnerCleanup
	{
		internal AsyncBindingOperation<T>? Getter;
		internal AsyncBindingOperation<T>? Setter;

		~OwnerCleanup()
		{
			_ = Getter?.StopOnAbandon();
			_ = Setter?.StopOnAbandon();
		}
	}
}

static class AsyncBindingTaskObserver
{
	sealed class Observation
	{
		internal int Registered;
	}

	static readonly ConditionalWeakTable<Task, Observation> s_observations = new();

	internal static void ObserveDiscardedFault(Task task)
	{
		var observation = s_observations.GetValue(task, static _ => new Observation());
		// A shared producer needs only one fault observer, not one per abandoned binding.
		if (Interlocked.Exchange(ref observation.Registered, 1) != 0)
			return;
		using var flow = ExecutionContext.IsFlowSuppressed() ? default : ExecutionContext.SuppressFlow();
		_ = task.ContinueWith(static faulted => _ = faulted.Exception, CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
	}
}
