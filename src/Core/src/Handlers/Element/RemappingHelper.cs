using System;
using System.Collections.Generic;
using System.Threading;

#if !NET9_0_OR_GREATER
using Lock = object;
#endif

namespace Microsoft.Maui.Handlers;

internal static class RemappingHelper
{
	private static readonly Dictionary<Type, RemapState> s_states = new();
	private static readonly Lock s_lock = new();

	public static void RemapIfNeeded(Type handlerType, Action remapForControls)
	{
		RemapState state;
		lock (s_lock)
		{
			if (!s_states.TryGetValue(handlerType, out state!))
			{
				state = new RemapState();
				s_states.Add(handlerType, state);
			}
		}

		if (state.Completed)
		{
			return;
		}

		// Remaps run from static constructors and initialize other types (for example Label's remap
		// requires VisualElement's), so a shared lock held across them can deadlock with a thread that
		// is inside one of those type initializers. Each type therefore gets its own lock.
		lock (state)
		{
			if (state.Started)
			{
				return;
			}

			state.Started = true;
			try
			{
				remapForControls();
			}
			finally
			{
				state.Completed = true;
			}
		}
	}

	sealed class RemapState
	{
		public bool Started;
		public volatile bool Completed;
	}
}
