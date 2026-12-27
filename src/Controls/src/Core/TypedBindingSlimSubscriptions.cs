#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using static Microsoft.Maui.Controls.Internals.TypedBindingSubscriptions;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>
	/// The property change subscriptions of one slim binding, such as <see cref="OneWayBindingSlim{TSource, TProperty}"/>, by position in its path.
	/// </summary>
	/// <remarks>
	/// <para>
	/// They follow the rules of <see cref="TypedBindingSubscriptions"/>: a position keeps its subscription while the same object
	/// and property name are reported at it, the latest walk owns the subscriptions, an apply or unapply during an event
	/// accessor is deferred until <see cref="Settle"/>, and listeners of objects that other bindings observe share a handler.
	/// They keep less state for each binding and each position:
	/// </para>
	/// <list type="bullet">
	/// <item>The subscriptions, not the listeners, reference the objects of the path, strongly. An object references its
	/// listener through the handler, and the listener references neither the object nor the subscriptions, so an object
	/// whose event accessor forwards the handler to a longer-lived one can't keep the binding alive, and a position needs no
	/// weak reference to its object.</item>
	/// <item>The listeners share one weak reference to the binding, and a listener holds its own handler or its shared
	/// subscription in one field.</item>
	/// <item>The first position is stored inline, and the first exception of a walk is kept by its <see cref="TypedBindingListeners"/>.</item>
	/// </list>
	/// <para>
	/// Only the binding references the subscriptions: their finalizer removes the handlers from objects that outlive it.
	/// </para>
	/// </remarks>
	internal sealed class TypedBindingSlimSubscriptions
	{
		static readonly bool s_disableHandlerSharing =
			AppContext.TryGetSwitch(DisablePropertyChangedHandlerSharingSwitch, out var disabled) && disabled;

		// False after Clear() until the next walk, so that queued notifications can't apply an unapplied binding.
		const byte Active = 1;

		// User code applied or unapplied the binding while an event accessor ran.
		const byte Deferred = 2;
		const byte Settling = 4;

		// The binding was removed without leaving a handler, until it observes an object again.
		const byte Released = 8;

		// An event accessor is running. Applying or unapplying the binding then only defers, so accessors don't nest.
		const byte InAccessor = 16;

		Entry _first;
		// The positions after the first.
		Entry[] _rest;

		// Identifies the latest walk. Clear() supersedes the running walk too.
		int _walk;
		byte _flags;

		/// <summary>The binding that owns the subscriptions.</summary>
		internal interface IOwner
		{
			/// <summary>Called, on the thread that raised it, when an observed property changes.</summary>
			void OnSourceChanged(object? sender);

			/// <summary>Walks the path again and updates the target.</summary>
			void Refresh();
		}

		// A position of the path. The source is the object that the listener is registered on, or whose removal threw. A box of
		// a value type is kept here too, because its event accessor can register the handler on another object.
		struct Entry
		{
			public Listener? Listener;
			public object? Source;

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public readonly bool IsListening(object? part, string propertyName) =>
				ReferenceEquals(Source, part) && Listener is { } listener && listener.IsListening(propertyName);
		}

		public TypedBindingSlimSubscriptions(int capacity)
		{
			_rest = capacity > 1 ? new Entry[capacity - 1] : [];
		}

		// Removes the event handlers from sources that outlive the binding.
		~TypedBindingSlimSubscriptions()
		{
			for (var index = Count - 1; index >= 0; index--)
			{
				var entry = At(index);
				try
				{
					entry.Listener?.Detach(entry.Source as INotifyPropertyChanged);
				}
				catch (Exception)
				{
					// A finalizer must not throw. A source whose event accessor throws keeps the handler, which ignores it.
				}
			}
		}

		public bool IsActive => Is(Active);

		int Count => 1 + _rest.Length;

		bool Is(byte flag) => (_flags & flag) != 0;

		void Set(byte flag) => _flags |= flag;

		void Reset(byte flag) => _flags = (byte)(_flags & ~flag);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		ref Entry At(int position) => ref position == 0 ? ref _first : ref _rest[position - 1];

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		bool Has(int position) => position == 0 || (uint)(position - 1) < (uint)_rest.Length;

		/// <summary>Starts a walk of the path, unless an event accessor is running.</summary>
		/// <returns><see langword="false"/> when the walk is deferred until <see cref="Settle"/> runs.</returns>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public bool TryBeginWalk(IOwner owner, out TypedBindingListeners listeners)
		{
			Set(Active);
			if (Is(InAccessor))
			{
				// The running walk read the path before user code changed it.
				_walk++;
				Set(Deferred);
				listeners = default;
				return false;
			}

			listeners = new TypedBindingListeners(this, owner, ++_walk);
			return true;
		}

		/// <summary>Releases the positions that the walk didn't reach.</summary>
		/// <remarks>The exceptions of event accessors are added to <paramref name="listeners"/>.</remarks>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void EndWalk(scoped ref TypedBindingListeners listeners)
		{
			if (listeners.Walk == _walk && Has(listeners.Position))
				TrimFrom(ref listeners);
		}

		/// <summary>Removes every handler.</summary>
		/// <returns>The first exception that an event accessor threw.</returns>
		public Exception? Clear()
		{
			Reset(Active);
			_walk++;
			if (Is(InAccessor))
			{
				Set(Deferred);
				return null;
			}

			return DetachAll();
		}

		/// <summary>Skips the finalizer, which has nothing to remove once the binding is removed without leaving a handler.</summary>
		public void Release()
		{
			if ((_flags & (Deferred | Released)) != 0)
				return;

			for (var index = Count - 1; index >= 0; index--)
			{
				if (At(index).Listener is { IsDetached: false })
					return;
			}

			Set(Released);
			GC.SuppressFinalize(this);
		}

		/// <summary>Applies or unapplies the binding again when user code did so while an event accessor ran.</summary>
		/// <returns>The first exception that applying or unapplying the binding threw.</returns>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public Exception? Settle(IOwner owner) => Is(Deferred) ? SettleDeferred(owner) : null;

		[MethodImpl(MethodImplOptions.NoInlining)]
		Exception? SettleDeferred(IOwner owner)
		{
			if ((_flags & (InAccessor | Settling)) != 0)
				return null;

			Exception? exception = null;
			Set(Settling);
			try
			{
				for (var i = 0; Is(Deferred) && i < MaxDeferredUpdates; i++)
				{
					Reset(Deferred);
					try
					{
						if (Is(Active))
						{
							owner.Refresh();
						}
						else if (DetachAll() is { } failure)
						{
							exception ??= failure;
						}
					}
					catch (Exception ex)
					{
						exception ??= ex;
					}
				}
			}
			finally
			{
				Reset(Settling);
			}

			// The subscriptions stay as the last walk left them. A change that the objects notify walks the path again.
			if (Is(Deferred))
			{
				Reset(Deferred);
				exception = new NotSettledException(exception);
			}

			return exception;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public bool IsListeningOnlyTo(object? source) =>
			_rest.Length == 0 && _first.Listener is { IsAttached: true } && ReferenceEquals(_first.Source, source);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Listen(scoped ref TypedBindingListeners listeners, object? part, string propertyName)
		{
			var position = listeners.Position++;
			if (!Has(position) || !At(position).IsListening(part, propertyName))
				ListenSlow(ref listeners, position, part, propertyName);
		}

		// Reports a position whose object is a value type that can't notify. Generated subscribers report objects of one type
		// at a position, so it never finds a handler there. Any other subscriber may have reported an object that notifies
		// there in an earlier walk: its handler is removed.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void ListenToNothing(scoped ref TypedBindingListeners listeners)
		{
			var position = listeners.Position++;
			if (Has(position) && At(position).Listener is { IsDetached: false } listener)
				DetachSlow(ref listeners, position, listener);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		void DetachSlow(scoped ref TypedBindingListeners listeners, int position, Listener listener)
		{
			if (listeners.Walk == _walk && TryDetach(listener, position) is { } failure)
				listeners.Fail(failure);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		void ListenSlow(scoped ref TypedBindingListeners listeners, int position, object? part, string propertyName)
		{
			if (listeners.Walk != _walk)
				return;

			var listener = Has(position) ? At(position).Listener : null;
			if (part is not INotifyPropertyChanged source)
			{
				if (listener is not null && TryDetach(listener, position) is { } failure)
					listeners.Fail(failure);
				return;
			}

			if (listener is null)
			{
				if (!Has(position))
					Array.Resize(ref _rest, Math.Max(position, _rest.Length * 2));

				var owner = listeners.Owner ?? throw new InvalidOperationException("The listeners of a slim binding have no owner.");
				listener = At(position).Listener = new Listener(OwnerReference(owner));
			}
			else if (listener.IsAttached && ReferenceEquals(At(position).Source, source) && string.Equals(listener.PropertyName, propertyName, StringComparison.Ordinal))
			{
				// The same name in another string instance.
				listener.PropertyName = propertyName;
				return;
			}
			else
			{
				// The handler stays registered on the previous object until it is removed: the next walk retries.
				if (TryDetach(listener, position) is { } failure)
				{
					listeners.Fail(failure);
					return;
				}

				// User code in the event accessor changed the path or unapplied the binding.
				if (listeners.Walk != _walk)
					return;
			}

			At(position).Source = source;

			// A removed binding that is applied again needs its finalizer again.
			if (Is(Released))
			{
				Reset(Released);
				GC.ReRegisterForFinalize(this);
			}

			Debug.Assert(!Is(InAccessor));
			Set(InAccessor);
			try
			{
				listener.Attach(source, propertyName);
			}
			catch (Exception ex)
			{
				// The listener is uncertain: the next walk removes the handler and adds it again.
				listeners.Fail(ex);
			}
			finally
			{
				Reset(InAccessor);
			}
		}

		// The listeners share the weak reference to the binding.
		WeakReference<IOwner> OwnerReference(IOwner owner)
		{
			if (_first.Listener is { } first)
				return first.Owner;

			foreach (var entry in _rest)
			{
				if (entry.Listener is { } listener)
					return listener.Owner;
			}

			return new WeakReference<IOwner>(owner);
		}

		// Removes the handlers from the end of the path. A handler whose event accessor throws stays, so that the next walk or
		// Clear() retries, and the others are still removed.
		Exception? DetachAll()
		{
			Exception? exception = null;
			for (var index = Count - 1; index >= 0; index--)
			{
				if (At(index).Listener is { IsDetached: false } listener && TryDetach(listener, index) is { } failure)
					exception ??= failure;
			}

			return exception;
		}

		// Releases the positions that the walk didn't reach, unless user code in an event accessor changed the path, which
		// the deferred walk reconciles.
		[MethodImpl(MethodImplOptions.NoInlining)]
		void TrimFrom(scoped ref TypedBindingListeners listeners)
		{
			for (var index = Count - 1; index >= listeners.Position && listeners.Walk == _walk; index--)
			{
				if (At(index).Listener is { IsDetached: false } listener && TryDetach(listener, index) is { } failure)
					listeners.Fail(failure);
			}
		}

		Exception? TryDetach(Listener listener, int position)
		{
			Debug.Assert(!Is(InAccessor));
			Set(InAccessor);
			try
			{
				listener.Detach(At(position).Source as INotifyPropertyChanged);
			}
			catch (Exception ex)
			{
				return ex;
			}
			finally
			{
				Reset(InAccessor);
			}

			// Nothing keeps the object of the path any longer.
			At(position).Source = null;
			return null;
		}

		internal sealed class Listener : SharedListener
		{
			readonly WeakReference<IOwner> _owner;

			// The handler that the listener adds itself, or the shared subscription that it is in, or whose removal threw.
			object? _subscription;

			public Listener(WeakReference<IOwner> owner)
				: base(recordsSource: true)
			{
				_owner = owner;
			}

			public WeakReference<IOwner> Owner => _owner;

			public bool IsAttached => _state == Attached;

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public bool IsListening(string propertyName) =>
				_state == Attached && ReferenceEquals(PropertyName, propertyName);

			// The thread recorded the object when the listener added its own handler. The listener may have added it to another
			// object since then, without the thread recording it: the next listener of the recorded object then shares a
			// handler that this one doesn't join, which only costs the shared subscription.
			public override bool HasOwnHandlerOn(object source, WeakReference<INotifyPropertyChanged>? recorded) =>
				_state == Attached && _subscription is PropertyChangedEventHandler
				&& recorded is not null && recorded.TryGetTarget(out var target) && ReferenceEquals(target, source);

			public void Attach(INotifyPropertyChanged source, string propertyName)
			{
				PropertyName = propertyName;
				_state = Adding;
				try
				{
					// Every walk boxes a value type again, so its listener can't find it.
					if (s_disableHandlerSharing || source is ValueType)
						AddOwnHandler(source);
					else
						SharedSubscription.Attach(source, this, _mode);
				}
				catch
				{
					_state = Uncertain;
					throw;
				}

				_state = Attached;

				// An inherited binding context doesn't raise PropertyChanged.
				if (source is BindableObject bindable && string.Equals(propertyName, nameof(BindableObject.BindingContext), StringComparison.Ordinal))
				{
					_listensToBindingContext = true;
					bindable.BindingContextChanged += OnBindingContextChanged;
				}
			}

			public override void AddOwnHandler(INotifyPropertyChanged source)
			{
				if (_subscription is not PropertyChangedEventHandler handler)
					_subscription = handler = OnPropertyChanged;

				source.PropertyChanged += handler;
			}

			// Calls OnChanged without a virtual call, as the listener of a TypedBinding does.
			void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
			{
				if (MatchesProperty(e.PropertyName))
					OnChanged(sender);
			}

			public override void Enter(SharedSubscription shared, WeakReference<INotifyPropertyChanged> source)
			{
				_subscription = shared;
				_mode = Share;
			}

			/// <summary>Removes the handler from <paramref name="source"/>, the object that the subscriptions keep for the position.</summary>
			public void Detach(INotifyPropertyChanged? source)
			{
				if (_state == Detached)
					return;

				_state = Removing;
				if (_listensToBindingContext)
				{
					_listensToBindingContext = false;
					// A delegate of the same method and target removes the handler.
					if (source is BindableObject bindable)
						bindable.BindingContextChanged -= OnBindingContextChanged;
				}

				if (_subscription is SharedSubscription shared)
				{
					if (!shared.WasShared)
						_mode = Alone;

					// Until the handler is removed: the listener stays in the subscription, which it removes again next time.
					shared.Remove(this);
					_subscription = null;
					_state = Detached;
					return;
				}

				if (source is not null)
					source.PropertyChanged -= _subscription as PropertyChangedEventHandler;
				_state = Detached;

				// No other listener found the object while the listener observed it.
				if (_mode == Look && source is not ValueType)
					_mode = Alone;
			}

			private protected override void OnChanged(object? sender)
			{
				if (_state is not (Attached or Uncertain))
					return;

				if (_owner.TryGetTarget(out var owner))
				{
					owner.OnSourceChanged(sender);
					return;
				}

				// The binding was collected. Its finalizer removes the handler from the object, which only it references, so the
				// listener only stops forwarding, and leaves a shared handler, which keeps notifying the other bindings. The
				// handler must not throw into the code that raised the event.
				_state = Removing;
				if (_subscription is SharedSubscription shared)
				{
					try
					{
						shared.Remove(this);
						_subscription = null;
					}
					catch (Exception)
					{
					}
				}
			}
		}
	}
}
