using System;
using System.Runtime;
using System.Threading;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Defers garbage collections while the user scrolls, drags or watches an animation, so that a
	/// collection pause does not cost frames in the middle of the motion.
	/// </summary>
	/// <remarks>
	/// <para>
	/// While at least one interaction is in progress, a no-GC region with a small allocation budget
	/// is active. When the last interaction ends, the region ends and the runtime collects
	/// whenever it next needs to, which is usually once nothing is moving. If the interaction
	/// allocates more than the budget, the runtime ends the region with a collection, as it would
	/// have collected anyway.
	/// </para>
	/// <para>
	/// The region is process-wide. It is not started while another no-GC region is active (such
	/// as the Android startup region), and it is never held for longer than a fixed timeout, so an
	/// interaction that never reports its end cannot defer collections indefinitely.
	/// </para>
	/// <para>
	/// Callers keep the token returned by <see cref="BeginInteraction"/> and pass it to
	/// <see cref="EndInteraction(ref long)"/>; a token of 0 means "no interaction in progress".
	/// Tokens issued before a timeout are ignored afterwards.
	/// </para>
	/// </remarks>
	internal sealed class InteractionGCRegion
	{
		internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

		// 32-bit runtimes use the segment-based GC, where the budget cannot exceed the gen0 segment.
		internal static long DefaultBudget => (Environment.Is64BitProcess ? 32L : 15L) * 1024 * 1024;

		// Part of DefaultBudget reserved for the large object heap. Without an explicit LOH size, the
		// runtime reserves the whole budget for the LOH in addition to the small object heap.
		internal const long DefaultLohBudget = 4L * 1024 * 1024;

		static readonly InteractionGCRegion? s_shared = CreateShared();

		readonly object _lock = new();
		readonly INoGCRegionRuntime _runtime;
		readonly TimeProvider _timeProvider;
		readonly TimeSpan _timeout;
		readonly long _budget;
		readonly long _lohBudget;
		ITimer? _timer;
		int _count;
		long _generation = 1;
		long _armedAt;
		bool _ownsRegion;

		internal InteractionGCRegion(INoGCRegionRuntime runtime, TimeProvider timeProvider, TimeSpan timeout, long budget, long lohBudget)
		{
			_runtime = runtime;
			_timeProvider = timeProvider;
			_timeout = timeout;
			_budget = budget;
			_lohBudget = lohBudget;
		}

		static InteractionGCRegion? CreateShared()
		{
#if ANDROID || (IOS && !MACCATALYST)
			return new InteractionGCRegion(new RuntimeNoGCRegion(), TimeProvider.System, DefaultTimeout, DefaultBudget, DefaultLohBudget);
#else
			return null;
#endif
		}

		/// <summary>Starts an interaction and returns its token, or 0 on platforms where this is disabled.</summary>
		internal static long BeginInteraction() => s_shared?.Begin() ?? 0;

		/// <summary>Ends the interaction identified by <paramref name="token"/> and resets the token to 0.</summary>
		internal static void EndInteraction(ref long token)
		{
			if (token == 0)
				return;

			s_shared?.End(token);
			token = 0;
		}

		internal long Begin()
		{
			lock (_lock)
			{
				if (_count++ == 0)
				{
					_ownsRegion = !_runtime.IsActive && _runtime.TryStart(_budget, _lohBudget);

					_timer ??= _timeProvider.CreateTimer(static state => ((InteractionGCRegion)state!).OnTimeout(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
					_armedAt = _timeProvider.GetTimestamp();
					_timer.Change(_timeout, Timeout.InfiniteTimeSpan);
				}

				return _generation;
			}
		}

		internal void End(long token)
		{
			lock (_lock)
			{
				// Tokens from before a timeout no longer count towards the current interactions.
				if (token != _generation || _count == 0)
					return;

				if (--_count == 0)
					Release();
			}
		}

		void OnTimeout()
		{
			lock (_lock)
			{
				if (_count == 0)
					return;

				// A callback from a previous interaction may already be queued.
				var remaining = _timeout - _timeProvider.GetElapsedTime(_armedAt);
				if (remaining > TimeSpan.Zero)
				{
					_timer?.Change(TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)), Timeout.InfiniteTimeSpan);
					return;
				}

				_count = 0;
				Release();
			}
		}

		void Release()
		{
			_timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
			_generation++;

			if (_ownsRegion)
			{
				_ownsRegion = false;

				// The runtime has already ended the region if the budget ran out or a collection was induced.
				if (_runtime.IsActive)
					_runtime.End();
			}
		}

		internal interface INoGCRegionRuntime
		{
			bool IsActive { get; }

			bool TryStart(long budget, long lohBudget);

			void End();
		}

		sealed class RuntimeNoGCRegion : INoGCRegionRuntime
		{
			public bool IsActive => GCSettings.LatencyMode == GCLatencyMode.NoGCRegion;

			public bool TryStart(long budget, long lohBudget)
			{
				try
				{
					// Never run a full blocking collection just to make room for the region.
					return GC.TryStartNoGCRegion(budget, lohBudget, disallowFullBlockingGC: true);
				}
				catch (ArgumentOutOfRangeException)
				{
					return false;
				}
				catch (InvalidOperationException)
				{
					return false;
				}
			}

			public void End()
			{
				try
				{
					GC.EndNoGCRegion();
				}
				catch (InvalidOperationException)
				{
					// Another collection ended the region between the check and this call.
				}
			}
		}
	}
}
