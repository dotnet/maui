#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Microsoft.Maui.Controls.Xaml.Diagnostics;

/// <summary>
/// Provides diagnostic events for XAML Incremental Hot Reload operations.
/// Subscribe to these events to observe hot reload lifecycle in tooling or diagnostics overlays.
/// </summary>
/// <remarks>
/// Events are only raised when the <c>Microsoft.Maui.RuntimeFeature.IsIncrementalHotReloadEnabled</c>
/// feature switch is <see langword="true"/>. All events are raised on the thread where the work occurs:
/// <see cref="UpdateRequested"/> and <see cref="UpdateSkipped"/> on the calling thread,
/// <see cref="UpdateApplied"/> and <see cref="UpdateFailed"/> on the main/UI thread.
/// </remarks>
//
// ── XamlTools contract (please don't break) ──────────────────────────────────────────────────────────
// The VS / VS Code MAUI hot reload diagnostics ("XamlTools") consume this API BY REFLECTION, binding
// members BY NAME. Breaking it produces NO compile- or run-time error — XamlTools just silently loses
// its hot reload reporting (update-type classification, instance/version/duration stats, per-instance
// failure surfacing). Please treat the following as a stable contract, and coordinate changes with the
// XamlTools team (VS repo: src\Xaml Diagnostics) — thank you!
//   • This namespace + type name, and the event names UpdateRequested / UpdateApplied / UpdateFailed
//     / UpdateSkipped (each an EventHandler<T>). Please don't rename/remove them or change the delegate shape.
//   • The event-arg property names/types XamlTools reads (see HotReloadEventArgs.cs). New members
//     (e.g. ReloadRequiredTypes) are additive and don't change the meaning of existing ones.
//   • The firing order/semantics from XamlIncrementalHotReloadHandler: UpdateRequested is synchronous
//     and pre-dispatch; a DISPATCHED batch raises UpdateApplied once as its terminal event, AFTER every
//     UpdateFailed for that batch; a recognized-but-empty batch raises UpdateSkipped instead. Please
//     don't raise BOTH for one batch — XamlTools reads UpdateSkipped as "no apply coming" and would then drop
//     the apply's stats. A MISSING terminal is non-fatal (XamlTools waits a bounded time, then reports
//     without the apply stats), but UpdateApplied must stay the LAST event so the failure list it reads
//     is complete. Keep the version stream gap-free (each increment paired with an UpdateApplied).
//   • The [DynamicDependency] attributes on OnUpdateRequested, which keep the events and arg properties
//     when Debug builds trim this assembly (e.g. Mac Catalyst arm64, where the default is TrimMode=partial).
public static class HotReloadDiagnostics
{
	const string StrongUpdateRequestedSubscriptionsSwitch = "Microsoft.Maui.RuntimeFeature.UseStrongHotReloadUpdateRequestedSubscriptions";
	static readonly RequestedSubscriptions s_requested = new();
	static int _version;

	/// <summary>Raised when the MUH receives an update request from the runtime.</summary>
	/// <remarks>
	/// By default, instance handler targets are held weakly, so a capturing lambda can stop receiving
	/// updates after garbage collection. Keep a strong reference to the delegate while updates are needed,
	/// or set the <c>Microsoft.Maui.RuntimeFeature.UseStrongHotReloadUpdateRequestedSubscriptions</c>
	/// AppContext switch to <see langword="true"/> before subscribing to retain handlers until removed.
	/// </remarks>
	public static event EventHandler<HotReloadRequestedEventArgs>? UpdateRequested
	{
		add => s_requested.Add(value);
		remove => s_requested.Remove(value);
	}

	/// <summary>Subscribes to update requests until the returned subscription is disposed.</summary>
	/// <param name="handler">The handler to call when an update is requested.</param>
	/// <returns>A subscription that removes only this registration when disposed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
	internal static IDisposable SubscribeUpdateRequested(EventHandler<HotReloadRequestedEventArgs> handler)
	{
		if (handler is null)
			throw new ArgumentNullException(nameof(handler));

		return new UpdateRequestedSubscription(handler);
	}

	/// <summary>Raised after UpdateComponent() has been applied to all live instances.</summary>
	public static event EventHandler<HotReloadAppliedEventArgs>? UpdateApplied;

	/// <summary>Raised when UpdateComponent() fails on a specific instance.</summary>
	public static event EventHandler<HotReloadErrorEventArgs>? UpdateFailed;

	/// <summary>
	/// Raised when an update was recognized but nothing was dispatched (no live instances to
	/// patch), guaranteeing a terminal event for the request even when <see cref="UpdateApplied"/>
	/// never fires. Raised synchronously on the calling thread.
	/// </summary>
	public static event EventHandler<HotReloadSkippedEventArgs>? UpdateSkipped;

	/// <summary>Gets the current global version counter (monotonically increasing).</summary>
	public static int CurrentVersion => Volatile.Read(ref _version);

	internal static int IncrementVersion() => Interlocked.Increment(ref _version);

	// Subscribers bind these events and read their argument properties by reflection, and nothing in
	// MAUI references the event accessors or getters. Without these dependencies, Debug builds that
	// trim framework assemblies (for example, Mac Catalyst arm64 TrimMode=partial) strip them while
	// keeping this type. They apply only when the XIHR handler keeps this method.
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicEvents | DynamicallyAccessedMemberTypes.PublicProperties, typeof(HotReloadDiagnostics))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(HotReloadRequestedEventArgs))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(HotReloadAppliedEventArgs))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(HotReloadErrorEventArgs))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(HotReloadSkippedEventArgs))]
	internal static void OnUpdateRequested(IReadOnlyList<Type> updatedTypes, IReadOnlyList<Type> handledTypes)
	{
		if (s_requested.Snapshot() is not { } handlers)
			return;

		var args = new HotReloadRequestedEventArgs(updatedTypes, handledTypes, DateTimeOffset.Now);
		foreach (var handler in handlers)
			InvokeSubscriber(handler, args);
	}

	internal static void OnUpdateApplied(IReadOnlyList<Type> updatedTypes, int instanceCount, int fromVersion, int toVersion, TimeSpan duration, IReadOnlyList<Type>? reloadRequiredTypes = null)
	{
		Raise(UpdateApplied, new HotReloadAppliedEventArgs(updatedTypes, instanceCount, fromVersion, toVersion, duration, DateTimeOffset.Now, reloadRequiredTypes));
	}

	internal static void OnUpdateFailed(Type updatedType, object instance, Exception exception, int version)
	{
		Raise(UpdateFailed, new HotReloadErrorEventArgs(updatedType, instance, exception, version, DateTimeOffset.Now));
	}

	internal static void OnUpdateSkipped(IReadOnlyList<Type> updatedTypes, IReadOnlyList<Type> handledTypes, IReadOnlyList<Type>? reloadRequiredTypes = null)
	{
		Raise(UpdateSkipped, new HotReloadSkippedEventArgs(updatedTypes, handledTypes, DateTimeOffset.Now, reloadRequiredTypes));
	}

	// Diagnostics are observational only: a throwing or slow subscriber must never abort the
	// in-progress hot-reload batch. Invoke each handler in isolation and swallow exceptions.
	static void Raise<TArgs>(EventHandler<TArgs>? handler, TArgs args) where TArgs : EventArgs
	{
		if (handler is null)
			return;

		foreach (var d in handler.GetInvocationList())
			InvokeSubscriber((EventHandler<TArgs>)d, args);
	}

	static void InvokeSubscriber<TArgs>(EventHandler<TArgs> handler, TArgs args) where TArgs : EventArgs
	{
		try
		{
			handler.Invoke(null, args);
		}
#pragma warning disable CA1031
		catch (Exception ex)
		{
			System.Diagnostics.Debug.WriteLine($"[XIHR] HotReloadDiagnostics subscriber threw: {ex.Message}");
		}
#pragma warning restore CA1031
	}

	sealed class RequestedSubscriptions
	{
		// The table keeps each callback callable while its target is alive, without
		// rooting the target through the callback. Targetless and opted-in callbacks use a permanent key.
		static readonly object s_processLifetime = new();
		readonly ConditionalWeakTable<object, HashSet<Registration>> _byTarget = new();
		readonly List<WeakReference<Registration>> _ordered = new();
		int _untilPrune = 16;

		sealed class Registration(EventHandler<HotReloadRequestedEventArgs> handler, bool retainStrongly)
		{
			public EventHandler<HotReloadRequestedEventArgs> Handler { get; } = handler;
			public object LifetimeKey => retainStrongly ? s_processLifetime : Handler.Target ?? s_processLifetime;
		}

		public void Add(EventHandler<HotReloadRequestedEventArgs>? handler)
		{
			if (handler is null)
				return;

			var retainStrongly = AppContext.TryGetSwitch(StrongUpdateRequestedSubscriptionsSwitch, out var enabled) && enabled;
			lock (_ordered)
			{
				foreach (var callback in Delegate.EnumerateInvocationList(handler))
				{
					if (--_untilPrune == 0)
						Prune();

					var registration = new Registration(callback, retainStrongly);
					_byTarget.GetOrCreateValue(registration.LifetimeKey).Add(registration);
					_ordered.Add(new WeakReference<Registration>(registration));
				}
			}
		}

		public void Remove(EventHandler<HotReloadRequestedEventArgs>? handler)
		{
			if (handler is null)
				return;

			var callbacks = handler.GetInvocationList();
			lock (_ordered)
			{
				Prune();
				// Delegate.Remove removes the last contiguous match, including for multicast handlers.
				for (var start = _ordered.Count - callbacks.Length; start >= 0; start--)
				{
					var offset = 0;
					while (offset < callbacks.Length &&
						_ordered[start + offset].TryGetTarget(out var registration) &&
						registration.Handler.Equals(callbacks[offset]))
					{
						offset++;
					}

					if (offset != callbacks.Length)
						continue;

					for (var i = start; i < start + callbacks.Length; i++)
					{
						if (_ordered[i].TryGetTarget(out var registration))
						{
							var key = registration.LifetimeKey;
							if (_byTarget.TryGetValue(key, out var registrations) &&
								registrations.Remove(registration) && registrations.Count == 0)
							{
								_byTarget.Remove(key);
							}
						}
					}

					_ordered.RemoveRange(start, callbacks.Length);
					_untilPrune = Math.Min(_untilPrune, Math.Max(16, _ordered.Count));
					return;
				}
			}
		}

		public List<EventHandler<HotReloadRequestedEventArgs>>? Snapshot()
		{
			List<EventHandler<HotReloadRequestedEventArgs>>? handlers = null;
			lock (_ordered)
			{
				foreach (var entry in _ordered)
				{
					if (entry.TryGetTarget(out var registration))
						(handlers ??= new(_ordered.Count)).Add(registration.Handler);
				}
			}

			return handlers;
		}

		void Prune()
		{
			_ordered.RemoveAll(static entry => !entry.TryGetTarget(out _));
			_untilPrune = Math.Max(16, _ordered.Count);
		}
	}

	sealed class UpdateRequestedSubscription : IDisposable
	{
		EventHandler<HotReloadRequestedEventArgs>? _registration;

		public UpdateRequestedSubscription(EventHandler<HotReloadRequestedEventArgs> handler)
		{
			// A distinct delegate target ensures disposal removes only this registration.
			_registration = (_, args) => Raise(handler, args);
			UpdateRequested += _registration;
		}

		public void Dispose()
		{
			var registration = Interlocked.Exchange(ref _registration, null);
			if (registration is not null)
				UpdateRequested -= registration;
		}
	}
}
