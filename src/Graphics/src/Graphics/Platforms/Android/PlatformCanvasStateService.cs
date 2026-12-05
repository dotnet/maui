using System;
using System.Collections.Generic;

namespace Microsoft.Maui.Graphics.Platform
{
	public class PlatformCanvasStateService : IDisposable, ICanvasStateService<PlatformCanvasState>
	{
		// Enough for the states a drawable usually saves; more are disposed when released.
		const int MaxPooledStates = 4;

		// A new state as CreateNew returns it. It has no paints: states create theirs from the shared
		// default paints when they're first used. Pooled states are reset by copying it.
		private static readonly PlatformCanvasState s_defaultState = new PlatformCanvasState();

		// States that PlatformCanvas no longer uses. Reusing them saves creating Java paints for every state.
		private Stack<PlatformCanvasState> _pooledStates;
		private bool _disposed;

		public PlatformCanvasState CreateNew(object context)
		{
			if (TryTakePooledState(out var pooledState))
			{
				pooledState.CopyFrom(s_defaultState);
				return pooledState;
			}

			return new PlatformCanvasState();
		}

		public PlatformCanvasState CreateCopy(PlatformCanvasState prototype)
		{
			if (TryTakePooledState(out var pooledState))
			{
				pooledState.CopyFrom(prototype);
				return pooledState;
			}

			return new PlatformCanvasState(prototype);
		}

		public void Reset(PlatformCanvasState currentState)
		{
			currentState.Reset(
				PlatformCanvasState.DefaultPaints.Font,
				PlatformCanvasState.DefaultPaints.Fill,
				PlatformCanvasState.DefaultPaints.Stroke);
		}

		/// <summary>
		/// Takes back a state that the canvas no longer uses, to be returned by a later <see cref="CreateNew"/> or <see cref="CreateCopy"/>.
		/// </summary>
		internal void ReleaseState(PlatformCanvasState state)
		{
			if (_disposed || _pooledStates?.Count >= MaxPooledStates)
			{
				state.Dispose();
				return;
			}

			state.PrepareForReuse();
			(_pooledStates ??= new Stack<PlatformCanvasState>(MaxPooledStates)).Push(state);
		}

		private bool TryTakePooledState(out PlatformCanvasState state)
		{
			if (_pooledStates is { Count: > 0 })
			{
				state = _pooledStates.Pop();
				return true;
			}

			state = null;
			return false;
		}

		public void Dispose()
		{
			_disposed = true;

			while (_pooledStates is { Count: > 0 })
				_pooledStates.Pop().Dispose();
		}
	}
}
