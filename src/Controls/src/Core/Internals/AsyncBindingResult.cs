using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls.Internals;

/// <summary>Provides a distinct return type for an explicitly async compiled binding getter.</summary>
[AsyncMethodBuilder(typeof(AsyncBindingResultBuilder<>))]
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class AsyncBindingResult<T>
{
	readonly ValueTask<T> _value;

	internal AsyncBindingResult(ValueTask<T> value) => _value = value;

	/// <summary>Gets the awaiter for this result.</summary>
	public ValueTaskAwaiter<T> GetAwaiter() => _value.GetAwaiter();
}

/// <summary>Implements the compiler's async method builder pattern for binding getters.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class AsyncBindingResultBuilder<T>
{
	AsyncValueTaskMethodBuilder<T> _builder = AsyncValueTaskMethodBuilder<T>.Create();

	AsyncBindingResultBuilder() { }

	/// <summary>Creates a builder.</summary>
	public static AsyncBindingResultBuilder<T> Create() => new();

	/// <summary>Gets the asynchronous result.</summary>
	public AsyncBindingResult<T> Task => new(_builder.Task);

	/// <summary>Starts the state machine.</summary>
	public void Start<TStateMachine>(ref TStateMachine stateMachine) where TStateMachine : IAsyncStateMachine
		=> _builder.Start(ref stateMachine);

	/// <summary>Associates the state machine with this builder.</summary>
	public void SetStateMachine(IAsyncStateMachine stateMachine) => _builder.SetStateMachine(stateMachine);

	/// <summary>Completes the operation successfully.</summary>
	public void SetResult(T result) => _builder.SetResult(result);

	/// <summary>Completes the operation with an error.</summary>
	public void SetException(Exception exception) => _builder.SetException(exception);

	/// <summary>Schedules the state machine's continuation.</summary>
	public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
		where TAwaiter : INotifyCompletion where TStateMachine : IAsyncStateMachine
		=> _builder.AwaitOnCompleted(ref awaiter, ref stateMachine);

	/// <summary>Schedules the state machine's continuation through a critical awaiter.</summary>
	public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
		where TAwaiter : ICriticalNotifyCompletion where TStateMachine : IAsyncStateMachine
		=> _builder.AwaitUnsafeOnCompleted(ref awaiter, ref stateMachine);
}
