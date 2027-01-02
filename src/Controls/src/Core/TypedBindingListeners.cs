#nullable enable
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Internals
{
	/// <summary>Reports the objects and properties that a compiled binding observes on <paramref name="source"/>.</summary>
	/// <param name="source">The binding source. It is never <see langword="null"/> when called by the binding.</param>
	/// <param name="listeners">Receives a <see cref="TypedBindingListeners.Listen{T}(T, string)"/> call for every observed property, in path order.</param>
	/// <remarks>
	/// A subscriber reads the objects of the binding path from the source, calls
	/// <see cref="TypedBindingListeners.Listen{T}(T, string)"/> for each of them before it reads the next one, and returns
	/// when an object of the path is <see langword="null"/>. The binding runs it on every apply and whenever an observed
	/// property changes, so it must report the same calls for the same objects.
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public delegate void TypedBindingSubscriber<TSource>(TSource source, ref TypedBindingListeners listeners);

	/// <summary>Collects the property change subscriptions of a compiled binding while its path is read.</summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public ref struct TypedBindingListeners
	{
		// At most one of the two is set: the subscriptions of a TypedBinding, or those of a slim binding, which is the owner. A
		// null check selects them, which is cheaper than a virtual call for every position.
		readonly TypedBindingSubscriptions? _subscriptions;
		readonly TypedBindingSlimSubscriptions? _slim;
		readonly TypedBindingSlimSubscriptions.IOwner? _owner;
		readonly int _walk;
		int _position;

		// The first exception that an event accessor threw during a walk of slim subscriptions.
		Exception? _failure;

		internal TypedBindingListeners(TypedBindingSubscriptions subscriptions, int walk)
		{
			_subscriptions = subscriptions;
			_walk = walk;
			_position = 0;
		}

		internal TypedBindingListeners(TypedBindingSlimSubscriptions subscriptions, TypedBindingSlimSubscriptions.IOwner owner, int walk)
		{
			_slim = subscriptions;
			_owner = owner;
			_walk = walk;
			_position = 0;
		}

		internal readonly TypedBindingSubscriptions? Subscriptions => _subscriptions;

		internal readonly TypedBindingSlimSubscriptions.IOwner? Owner => _owner;

		internal readonly int Walk => _walk;

		internal int Position
		{
			readonly get => _position;
			set => _position = value;
		}

		internal readonly Exception? Failure => _failure;

		internal void Fail(Exception exception) => _failure ??= exception;

		/// <summary>Observes <paramref name="propertyName"/> on <paramref name="part"/> when it implements <see cref="INotifyPropertyChanged"/>.</summary>
		/// <typeparam name="T">The type of <paramref name="part"/>.</typeparam>
		/// <param name="part">The object that owns the observed property.</param>
		/// <param name="propertyName">The name of the observed property.</param>
		/// <remarks>
		/// Each call occupies the next position of the path, even when <paramref name="part"/> can't notify, so that a
		/// position keeps its subscription while the same object stays at that position. A value type that doesn't
		/// implement <see cref="INotifyPropertyChanged"/> isn't boxed.
		/// </remarks>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Listen<T>(T part, string propertyName)
		{
			// The JIT evaluates the condition for each value type, and removes it for reference types.
			if (typeof(T).IsValueType && part is not INotifyPropertyChanged)
			{
				if (_slim is { } slim)
					slim.ListenToNothing(ref this);
				else
					_subscriptions?.ListenToNothing(_walk, _position++);
			}
			else if (_slim is { } slim)
				slim.Listen(ref this, part, propertyName);
			else
				_subscriptions?.Listen(_walk, _position++, part, propertyName);
		}
	}

	/// <summary>
	/// The property change subscriptions of one typed binding, by position in its path.
	/// A position keeps its subscription while the same object and property name are reported at that position.
	/// </summary>
	/// <remarks>
	/// User code in property getters and event accessors can apply or unapply the binding while its path is read.
	/// The latest walk owns the subscriptions: a superseded walk, or one that ran when the binding was unapplied, leaves
	/// them alone, because the later walk read the objects of the path after it. The subscriptions don't change while an
	/// event accessor runs, because its user code can't tell which of the registrations of a handler it is changing: an
	/// apply or unapply during an accessor is deferred, and <see cref="Settle"/> completes it once the accessor returns.
	/// By default, listeners of typed bindings that observe the same object can share a handler on it.
	/// </remarks>
	internal sealed class TypedBindingSubscriptions
	{
		// Bounds how many times in a row user code in event accessors can apply or unapply the binding again. A chain of
		// objects that select the next one in their accessors settles synchronously, as it did before. Only a cycle reaches
		// this bound in practice: the binding then stops following the path and reports it, instead of blocking the thread.
		internal const int MaxDeferredUpdates = 100_000;

		internal const string DisablePropertyChangedHandlerSharingSwitch = "Microsoft.Maui.Controls.DisableCompiledBindingPropertyChangedHandlerSharing";

#if DEBUG
		// Unit tests can compact the shared list between the two snapshot reads without timing the race.
		[ThreadStatic]
		internal static Action? SharedDispatchBetweenSnapshotReads;
#endif

		readonly WeakReference<TypedBindingSubscriptions> _owner;
		readonly IOwner _binding;
		readonly bool _disableHandlerSharing;
		Listener?[] _listeners;

		// The boxed value types that the listeners are registered on, by position. Nothing else references a box, but its
		// event accessor can register the handler on another object, so the box is kept until the handler is removed.
		// The binding keeps it, rather than the listener that the observed object references.
		object?[]? _boxes;

		// Every listener that holds an event registration is at a position below _count.
		int _count;

		// Identifies the latest walk. Clear() supersedes the running walk too.
		int _walk;

		// False after Clear() until the next walk, so that queued notifications can't apply an unapplied binding.
		bool _active;

		// The number of event accessors that are running, and whether user code applied or unapplied the binding while
		// one of them ran.
		int _accessors;
		bool _deferred;
		bool _settling;

		// The first exception that an event accessor threw during the running walk. The walk continues with the next
		// position, so that the other member chains of the path stay observed.
		Exception? _failure;

		// True after the binding was removed without leaving a handler, until it observes an object again.
		bool _released;

		/// <summary>The binding that owns the subscriptions.</summary>
		internal interface IOwner
		{
			/// <summary>Called, through the dispatcher of the sender, when an observed property changes.</summary>
			void OnSourceChanged();
		}

		public TypedBindingSubscriptions(int capacity, IOwner binding)
		{
			_disableHandlerSharing = AppContext.TryGetSwitch(DisablePropertyChangedHandlerSharingSwitch, out var disabled) && disabled;
			_owner = new WeakReference<TypedBindingSubscriptions>(this);
			_binding = binding;
			_listeners = capacity > 0 ? new Listener?[capacity] : Array.Empty<Listener?>();
		}

		// Removes the event handlers from sources that outlive the binding.
		~TypedBindingSubscriptions()
		{
			var listeners = _listeners;
			var boxes = _boxes;
			for (var i = 0; i < listeners.Length; i++)
			{
				try
				{
					listeners[i]?.Detach(boxes?[i] as INotifyPropertyChanged);
				}
				catch (Exception)
				{
					// A finalizer must not throw. A source whose event accessor throws keeps the handler, which ignores it.
				}
			}
		}

		public bool IsActive => _active;

		/// <summary>Starts a walk of the path, unless an event accessor is running.</summary>
		/// <returns><see langword="false"/> when the walk is deferred until <see cref="Settle"/> runs.</returns>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public bool TryBeginWalk(out TypedBindingListeners listeners)
		{
			_active = true;
			if (_accessors > 0)
			{
				// The running walk read the path before user code changed it.
				_walk++;
				_deferred = true;
				listeners = default;
				return false;
			}

			_failure = null;
			listeners = new TypedBindingListeners(this, ++_walk);
			return true;
		}

		/// <summary>Returns the first exception that an event accessor threw during the walk.</summary>
		public Exception? TakeFailure()
		{
			var failure = _failure;
			_failure = null;
			return failure;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void EndWalk(int walk, int position)
		{
			if (walk == _walk && position < _count)
				TrimFrom(position, walk);
		}

		/// <summary>Removes every handler.</summary>
		/// <returns>The first exception that an event accessor threw.</returns>
		public Exception? Clear()
		{
			_active = false;
			_walk++;
			if (_accessors > 0)
			{
				_deferred = true;
				return null;
			}

			return DetachFrom(0);
		}

		/// <summary>True while the binding reports that its path didn't settle.</summary>
		public bool ReportingNotSettled { get; set; }

		/// <summary>Skips the finalizer, which has nothing to remove once the binding is removed without leaving a handler.</summary>
		public void Release()
		{
			if (_count == 0 && !_deferred && !_released)
			{
				_released = true;
				GC.SuppressFinalize(this);
			}
		}

		/// <summary>Applies or unapplies the binding again when user code did so while an event accessor ran.</summary>
		/// <returns>The first exception that applying or unapplying the binding threw.</returns>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public Exception? Settle() => _deferred ? SettleDeferred() : null;

		[MethodImpl(MethodImplOptions.NoInlining)]
		Exception? SettleDeferred()
		{
			if (_accessors > 0 || _settling)
				return null;

			Exception? exception = null;
			_settling = true;
			try
			{
				for (var i = 0; _deferred && i < MaxDeferredUpdates; i++)
				{
					_deferred = false;
					try
					{
						if (_active)
						{
							_binding.OnSourceChanged();
						}
						else if (DetachFrom(0) is { } failure)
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
				_settling = false;
			}

			// The subscriptions stay as the last walk left them. A change that the objects notify walks the path again.
			if (_deferred)
			{
				_deferred = false;
				exception = new NotSettledException(exception);
			}

			return exception;
		}

		/// <summary>Reports that user code in event accessors kept changing the path, so the binding stopped following it.</summary>
		/// <remarks>The inner exception is the first one that applying or unapplying the binding threw.</remarks>
		internal sealed class NotSettledException : InvalidOperationException
		{
			public NotSettledException(Exception? innerException)
				: base($"The event accessors of the objects in the binding path changed it {MaxDeferredUpdates} times in a row, so the binding stopped following it.", innerException)
			{
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public bool IsListeningOnlyTo(object source) =>
			_count == 1 && _listeners[0] is { } listener && listener.IsListeningTo(source);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Listen(int walk, int position, object? part, string propertyName)
		{
			var listeners = _listeners;
			if ((uint)position < (uint)listeners.Length && listeners[position] is { } listener && listener.IsListening(part, propertyName))
				return;

			ListenSlow(walk, position, part, propertyName);
		}

		// Reports a position whose object can't notify. Generated subscribers report objects of one type at a position, so a
		// value type that can't notify never finds a handler at its position. Any other subscriber may have reported an
		// object that notifies there in an earlier walk: its handler is removed.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void ListenToNothing(int walk, int position)
		{
			var listeners = _listeners;
			if ((uint)position < (uint)listeners.Length && listeners[position] is { IsDetached: false } listener)
				DetachSlow(walk, position, listener);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		void DetachSlow(int walk, int position, Listener listener)
		{
			if (walk == _walk && TryDetach(listener, position) is { } failure)
				_failure ??= failure;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		void ListenSlow(int walk, int position, object? part, string propertyName)
		{
			if (walk != _walk)
				return;

			var listener = position < _listeners.Length ? _listeners[position] : null;
			if (part is not INotifyPropertyChanged source)
			{
				if (listener is not null && TryDetach(listener, position) is { } failure)
					_failure ??= failure;
				return;
			}

			if (listener is null)
			{
				if (position >= _listeners.Length)
				{
					var length = Math.Max(position + 1, _listeners.Length * 2);
					Array.Resize(ref _listeners, length);
					if (_boxes is not null)
						Array.Resize(ref _boxes, length);
				}

				listener = _listeners[position] = new Listener(_owner);
			}
			else if (listener.IsListeningTo(source) && string.Equals(listener.PropertyName, propertyName, StringComparison.Ordinal))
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
					_failure ??= failure;
					return;
				}

				// User code in the event accessor changed the path or unapplied the binding.
				if (walk != _walk)
					return;
			}

			_count = Math.Max(_count, position + 1);
			if (source is ValueType)
				(_boxes ??= new object?[_listeners.Length])[position] = source;

			// A removed binding that is applied again needs its finalizer again.
			if (_released)
			{
				_released = false;
				GC.ReRegisterForFinalize(this);
			}

			_accessors++;
			try
			{
				listener.Attach(source, propertyName, _disableHandlerSharing);
			}
			catch (Exception ex)
			{
				// The listener is uncertain: the next walk removes the handler and adds it again.
				_failure ??= ex;
			}
			finally
			{
				_accessors--;
			}
		}

		// Removes the handlers from the given position on. A handler whose event accessor throws keeps its position counted,
		// so that the next walk or Clear() retries, and the others are still removed.
		Exception? DetachFrom(int position)
		{
			Exception? exception = null;
			var count = position;
			for (var index = _count - 1; index >= position; index--)
			{
				if (_listeners[index] is { } listener && TryDetach(listener, index) is { } failure)
				{
					exception ??= failure;
					count = Math.Max(count, index + 1);
				}
			}

			_count = count;
			return exception;
		}

		// Releases the positions that the walk didn't reach, unless user code in an event accessor changed the path, which
		// the deferred walk reconciles.
		void TrimFrom(int position, int walk)
		{
			var count = position;
			var index = _count - 1;
			for (; index >= position && walk == _walk; index--)
			{
				if (_listeners[index] is { } listener && TryDetach(listener, index) is { } failure)
				{
					_failure ??= failure;
					count = Math.Max(count, index + 1);
				}
			}

			// The positions that a superseded trim didn't reach stay counted.
			_count = Math.Max(count, index + 1);
		}

		Exception? TryDetach(Listener listener, int position)
		{
			var boxes = _boxes;
			_accessors++;
			try
			{
				listener.Detach(boxes?[position] as INotifyPropertyChanged);
			}
			catch (Exception ex)
			{
				return ex;
			}
			finally
			{
				_accessors--;
			}

			if (boxes is not null)
				boxes[position] = null;
			return null;
		}

		void OnChanged(object? sender)
		{
			if (_active)
				((sender as BindableObject)?.Dispatcher).DispatchIfRequired(_binding, static binding => binding.OnSourceChanged());
		}

		/// <summary>
		/// A listener that can share a <see cref="SharedSubscription"/>. The typed bindings and the slim typed bindings each
		/// derive their own listener from it.
		/// </summary>
		internal abstract class SharedListener
		{
			internal const byte Detached = 0;

			// The event accessor threw while the handler was being added, so the handler may or may not be registered.
			// Events are delivered, and the next walk removes the handler and adds it again.
			internal const byte Uncertain = 1;

			// The event accessor is adding the handler. Events that the accessor raises are ignored, as they were before.
			internal const byte Adding = 2;

			internal const byte Attached = 3;

			// The event accessor is removing the handler, or threw while it did, so the next removal tries again. Events are
			// ignored.
			internal const byte Removing = 4;

			// A new listener looks for other listeners of its object, and shares their handler. When it finds none, it adds its
			// own, which the next listener of the object finds.
			internal const byte Look = 0;

			// Other listeners observed the object of the listener: it adds a handler that the next listeners share.
			internal const byte Share = 1;

			// No other listener observed the object of the listener: it joins a shared subscription on its object that the
			// thread used recently, and otherwise adds its own handler without registering it for others.
			internal const byte Alone = 2;

			long _sharedGeneration;
			private protected byte _state;
			private protected byte _mode;
			private protected bool _listensToBindingContext;

			// Whether the thread records the object of the listener when the listener adds its own handler, because the
			// listener doesn't reference it.
			readonly bool _recordsSource;

			private protected SharedListener(bool recordsSource) => _recordsSource = recordsSource;

			public string? PropertyName { get; set; }

			public bool IsDetached => _state == Detached;

			// The position of the listener in the list of its shared subscription.
			public int Slot { get; set; }

			public bool RecordsSource => _recordsSource;

			public long SharedGeneration => Volatile.Read(ref _sharedGeneration);

			// Old snapshots can still contain this listener after its current slot is removed.
			public void InvalidateSharedSlot() => Interlocked.Increment(ref _sharedGeneration);

			// Another listener of the object registered a handler, which the listener shares when it observes an object again.
			public void ShareNextTime()
			{
				if (_mode == Look)
					_mode = Share;
			}

			/// <summary>True while the handler of the listener itself is registered on <paramref name="source"/>.</summary>
			/// <param name="source">The object that another listener observes.</param>
			/// <param name="recorded">The object that the thread recorded when the listener added its own handler, if it records it.</param>
			public abstract bool HasOwnHandlerOn(object source, WeakReference<INotifyPropertyChanged>? recorded);

			public abstract void AddOwnHandler(INotifyPropertyChanged source);

			// The listener joins a shared subscription, or registers it. It runs before user code, so that the listener can
			// leave it when the event accessor throws.
			public abstract void Enter(SharedSubscription shared, WeakReference<INotifyPropertyChanged> source);

			private protected abstract void OnChanged(object? sender);

			public void OnSharedPropertyChanged(object? sender, PropertyChangedEventArgs e, long generation)
			{
				if (MatchesProperty(e.PropertyName) && generation == SharedGeneration)
					OnChanged(sender);
			}

			private protected void OnBindingContextChanged(object? sender, EventArgs e) => OnChanged(sender);

			private protected bool MatchesProperty(string? propertyName)
			{
				return string.IsNullOrEmpty(propertyName)
					|| string.Equals(propertyName, PropertyName, StringComparison.Ordinal)
					|| IsIndexerNotification(propertyName);
			}

			bool IsIndexerNotification(string propertyName) =>
				PropertyName is string observed
				&& propertyName.EndsWith("[]", StringComparison.Ordinal)
				&& observed.EndsWith("]", StringComparison.Ordinal)
				&& observed.Length >= propertyName.Length
				&& string.CompareOrdinal(propertyName, 0, observed, 0, propertyName.Length - 1) == 0;
		}

		sealed class Listener : SharedListener
		{
			// Every binding has a listener per notifying part of its path, so the fields below are packed to keep a listener
			// in the 64-byte size class on 64-bit runtimes, which it had before listeners shared handlers.
			readonly WeakReference<TypedBindingSubscriptions> _owner;

			// The handler that the listener adds itself, or the BindingContextHandlers of a listener that observed the
			// BindingContext of a BindableObject.
			object? _handler;

			// The object that the listener observes, or last observed: the weak reference of the listener, or the shared
			// subscription that the listener is in, or whose removal threw, whose weak reference it is.
			object? _source;

			public Listener(WeakReference<TypedBindingSubscriptions> owner)
				: base(recordsSource: false)
			{
				_owner = owner;
			}

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public bool IsListening(object? part, string propertyName) =>
				ReferenceEquals(PropertyName, propertyName) && IsListeningTo(part);

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public bool IsListeningTo(object? part) =>
				_state == Attached && Source is { } source && source.TryGetTarget(out var target) && ReferenceEquals(target, part);

			public override bool HasOwnHandlerOn(object source, WeakReference<INotifyPropertyChanged>? recorded) =>
				_state == Attached && _source is WeakReference<INotifyPropertyChanged> own && own.TryGetTarget(out var target) && ReferenceEquals(target, source);

			WeakReference<INotifyPropertyChanged>? Source => _source is SharedSubscription shared
				? shared.Source
				: (WeakReference<INotifyPropertyChanged>?)_source;

			PropertyChangedEventHandler OwnHandler
			{
				get
				{
					if (_handler is PropertyChangedEventHandler handler)
						return handler;

					if (_handler is BindingContextHandlers handlers)
						return handlers.PropertyChanged ??= OnPropertyChanged;

					handler = OnPropertyChanged;
					_handler = handler;
					return handler;
				}
			}

			EventHandler BindingContextChangedHandler
			{
				get
				{
					if (_handler is BindingContextHandlers handlers)
						return handlers.BindingContextChanged;

					handlers = new BindingContextHandlers(_handler as PropertyChangedEventHandler, OnBindingContextChanged);
					_handler = handlers;
					return handlers.BindingContextChanged;
				}
			}

			public void Attach(INotifyPropertyChanged source, string propertyName, bool disableHandlerSharing)
			{
				PropertyName = propertyName;
				_state = Adding;
				try
				{
					// Every walk boxes a value type again, so its listener can't find it.
					if (disableHandlerSharing || source is ValueType)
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
				if (source is BindableObject bindable && string.Equals(propertyName, nameof(BindableObject.BindingContext), StringComparison.Ordinal))
				{
					_listensToBindingContext = true;
					bindable.BindingContextChanged += BindingContextChangedHandler;
				}
			}

			public override void AddOwnHandler(INotifyPropertyChanged source)
			{
				if (_source is WeakReference<INotifyPropertyChanged> own)
					own.SetTarget(source);
				else
					_source = new WeakReference<INotifyPropertyChanged>(source);

				source.PropertyChanged += OwnHandler;
			}

			// Each sealed listener has its own handler, so that a notification calls OnChanged without a virtual call.
			void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
			{
				if (MatchesProperty(e.PropertyName))
					OnChanged(sender);
			}

			// The listener observes the weak reference of the subscription, which it passes as source.
			public override void Enter(SharedSubscription shared, WeakReference<INotifyPropertyChanged> source)
			{
				_source = shared;
				_mode = Share;
			}

			// The box of a value type is passed by the binding, which keeps it, because the weak reference doesn't.
			public void Detach(INotifyPropertyChanged? box)
			{
				if (_state == Detached)
					return;

				_state = Removing;
				if (_source is SharedSubscription)
				{
					LeaveShared();
					return;
				}

				// Until the handler is removed: the finalizer of the binding passes the box of a value type that nothing else
				// references, which the weak reference no longer returns.
				var source = box;
				if (source is null && (_source is not WeakReference<INotifyPropertyChanged> own || !own.TryGetTarget(out source)))
					return;

				if (_listensToBindingContext)
				{
					_listensToBindingContext = false;
					if (source is BindableObject bindable)
						bindable.BindingContextChanged -= ((BindingContextHandlers)_handler!).BindingContextChanged;
				}

				source.PropertyChanged -= _handler as PropertyChangedEventHandler ?? (_handler as BindingContextHandlers)?.PropertyChanged;
				_state = Detached;

				// No other listener found the object while the listener observed it.
				if (_mode == Look && source is not ValueType)
					_mode = Alone;
			}

			[MethodImpl(MethodImplOptions.NoInlining)]
			void LeaveShared()
			{
				var shared = (SharedSubscription)_source!;
				if (_listensToBindingContext)
				{
					_listensToBindingContext = false;
					if (shared.Source.TryGetTarget(out var observed) && observed is BindableObject bindable)
						bindable.BindingContextChanged -= ((BindingContextHandlers)_handler!).BindingContextChanged;
				}

				if (!shared.WasShared)
					_mode = Alone;

				// Until the handler is removed: the listener stays in the subscription, which it removes again next time.
				shared.Remove(this);

				// The weak reference of the subscription observes the next object that the subscription is registered on.
				_source = null;
				_state = Detached;
			}

			// Only listeners that observe the BindingContext of a BindableObject need a second handler.
			sealed class BindingContextHandlers(PropertyChangedEventHandler? propertyChanged, EventHandler bindingContextChanged)
			{
				public PropertyChangedEventHandler? PropertyChanged = propertyChanged;
				public readonly EventHandler BindingContextChanged = bindingContextChanged;
			}

			private protected override void OnChanged(object? sender)
			{
				if (_state is not (Attached or Uncertain))
					return;

				if (_owner.TryGetTarget(out var owner))
				{
					owner.OnChanged(sender);
					return;
				}

				// The binding was collected. The handler must not throw into the code that raised the event.
				try
				{
					Detach(null);
				}
				catch (Exception)
				{
				}
			}
		}

		/// <summary>
		/// One <see cref="INotifyPropertyChanged.PropertyChanged"/> handler on an object, shared by listeners of typed bindings.
		/// </summary>
		/// <remarks>
		/// <para>
		/// The bindings of an item template, or of a page, observe the same objects. Every handler that is added to or removed
		/// from an event copies the list of handlers, so when a recycled row gets its next item, adding and removing a handler
		/// for each binding of the row costs time and memory in proportion to the square of their number. A shared handler
		/// moves once.
		/// </para>
		/// <para>
		/// A thread finds the shared subscriptions, and the listeners with a handler of their own, that it used last. The first
		/// listener of an object adds its own handler, as before. The next one registers a shared subscription, which the
		/// later ones join, and which the first one joins when it observes an object again. A listener that observed an object
		/// alone adds its own handler from then on, so an object that one binding observes costs what it did.
		/// </para>
		/// <para>
		/// The listeners are notified in the order in which they joined, at the position of the shared handler in the handlers
		/// of the object. A notification reaches the listeners that were in the subscription when the shared handler started,
		/// unless they left. A listener added by an earlier event handler can receive that same notification.
		/// Listeners are added by the thread that registered the handler, and removed by any thread.
		/// </para>
		/// </remarks>
		internal sealed class SharedSubscription
		{
			// No listeners and no handler. The thread that freed it reuses it.
			const byte Free = 0;

			// The first listener is adding the handler. No other listener joins.
			const byte Adding = 1;

			const byte Attached = 2;

			// Adding the handler threw, so it may or may not be registered. No other listener joins.
			const byte Uncertain = 3;

			// The last listener left, and is removing the handler.
			const byte Removing = 4;

			// Removing the handler threw. The listener that removed it tries again.
			const byte NotRemoved = 5;

			// The number of shared subscriptions and listeners with a handler of their own that a thread finds.
			const int RecentCount = 16;

			[ThreadStatic]
			static ThreadSubscriptions? t_subscriptions;

			readonly Lock _lock = new();
			readonly WeakReference<INotifyPropertyChanged> _source = new(null!);

			// The subscription adds the same handler to every object that it is registered on, and numbers its registrations:
			// a notification that is running stops when the subscription is removed or registered again. An event that still
			// holds a snapshot of the handler after the subscription moved to another object refreshes its listeners once more,
			// as the own handler of a listener does.
			PropertyChangedEventHandler? _handler;
			int _registrations;

			// The number of the current registration, or 0 when the handler isn't registered.
			int _registration;

			// A listener that leaves empties its slot, and the empty slots at the end are trimmed, so that a listener that leaves
			// and joins again reuses its slot. A full list is copied without the empty slots into a new list, so that a
			// notification that is running keeps reading the list, and the count, that it started with.
			ListenerList _list = new(4);
			int _live;

			// Numbers the joins of listeners. A notification skips the listeners that joined after it started, in a slot that
			// was trimmed and reused.
			int _joins;

			// The thread that registered the handler, which adds the listeners.
			int _thread;
			byte _state;

			// The listeners are in the slots below Count. A copy gets its count before it is published, and the count of a list
			// that was replaced no longer grows, so a notification reads a consistent list and count.
			sealed class ListenerList(int length)
			{
				public readonly ListenerSlot[] Items = new ListenerSlot[length];
				public int Count;
			}

			// A listener is written last, so a notification that reads it also reads the generation and join of its slot.
			struct ListenerSlot
			{
				public SharedListener? Listener;
				public long Generation;
				public int Joined;
			}

			// More than one listener observed the object.
			public bool WasShared { get; private set; }

			// The object that the handler is, or was last, registered on.
			public WeakReference<INotifyPropertyChanged> Source => _source;

			/// <summary>
			/// Adds <paramref name="listener"/> to a shared subscription on <paramref name="source"/> that this thread used
			/// recently, or registers one, or adds the own handler of the listener.
			/// </summary>
			/// <param name="source">The object that the listener observes.</param>
			/// <param name="listener">The listener, which isn't in a subscription.</param>
			/// <param name="mode">
			/// <see cref="SharedListener.Share"/> to register a shared subscription when there's none, rather than the own handler
			/// of the listener, and <see cref="SharedListener.Alone"/> to add the own handler without looking for other listeners
			/// that have one.
			/// </param>
			/// <remarks>Throws what the event accessor throws, once the listener can remove what was added.</remarks>
			public static void Attach(INotifyPropertyChanged source, SharedListener listener, byte mode)
			{
				var thread = t_subscriptions ??= new ThreadSubscriptions();
				var recent = thread.Recent;
				SharedListener? alone = null;
				for (var i = 0; i < recent.Length; i++)
				{
					var entry = recent[i].Entry;
					if (entry is null)
						break;

					if (entry is SharedSubscription shared)
					{
						if (shared._state == Attached && shared.TryJoin(source, listener, thread.Id))
						{
							recent[i].Used = thread.Tick();
							return;
						}
					}
					else if (alone is null && mode != SharedListener.Alone && entry is SharedListener previous && previous.HasOwnHandlerOn(source, recent[i].Source))
					{
						// A shared subscription on the object, which a later listener registered, is joined instead.
						alone = previous;
					}
				}

				if (mode == SharedListener.Alone)
				{
					listener.AddOwnHandler(source);
					return;
				}

				if (alone is null && mode != SharedListener.Share)
				{
					listener.AddOwnHandler(source);
					thread.Use(listener, listener.RecordsSource ? source : null);
					return;
				}

				alone?.ShareNextTime();
				thread.Rent().Register(source, listener, thread, wasShared: alone is not null);
			}

			/// <summary>Removes <paramref name="listener"/>, and the handler after the last listener.</summary>
			/// <remarks>
			/// Throws what the event accessor throws. The handler then stays registered, nothing joins the subscription, and the
			/// listener that removed it tries again.
			/// </remarks>
			public void Remove(SharedListener listener)
			{
				lock (_lock)
				{
					var slot = listener.Slot;
					var list = _list;
					if ((uint)slot < (uint)list.Count && ReferenceEquals(list.Items[slot].Listener, listener))
					{
						listener.InvalidateSharedSlot();
						Volatile.Write(ref list.Items[slot].Listener, null);
						_live--;

						// A notification that is running keeps the count that it read.
						if (slot == list.Count - 1)
						{
							while (slot > 0 && list.Items[slot - 1].Listener is null)
								slot--;
							Volatile.Write(ref list.Count, slot);
						}
					}

					if (_live > 0 || _state is not (Attached or Uncertain or NotRemoved))
						return;

					_state = Removing;
				}

				if (_source.TryGetTarget(out var source))
				{
					try
					{
						source.PropertyChanged -= _handler;
					}
					catch
					{
						Volatile.Write(ref _state, NotRemoved);
						throw;
					}
				}

				// Nothing else uses the subscription until it is registered again. Its weak reference doesn't keep the object.
				Volatile.Write(ref _registration, 0);
				_list.Count = 0;
				Volatile.Write(ref _state, Free);
				if (t_subscriptions is { } thread && thread.Id == _thread)
					thread.Return(this);
			}

			// No other thread uses a free subscription.
			void Register(INotifyPropertyChanged source, SharedListener listener, ThreadSubscriptions thread, bool wasShared)
			{
				_thread = thread.Id;
				_source.SetTarget(source);
				WasShared = wasShared;
				listener.Enter(this, _source);
				Join(_list, 0, listener);
				_list.Count = 1;
				_live = 1;
				// Never 0, which means that the handler isn't registered.
				var registration = ++_registrations == 0 ? ++_registrations : _registrations;
				Volatile.Write(ref _registration, registration);
				Volatile.Write(ref _state, Adding);
				try
				{
					source.PropertyChanged += _handler ??= OnPropertyChanged;
				}
				catch
				{
					Volatile.Write(ref _state, Uncertain);
					throw;
				}

				Volatile.Write(ref _state, Attached);
				thread.Use(this);
			}

			bool TryJoin(INotifyPropertyChanged source, SharedListener listener, int thread)
			{
				if (_thread != thread || !_source.TryGetTarget(out var target) || !ReferenceEquals(target, source))
					return false;

				lock (_lock)
				{
					// The finalizer of a binding removed the last listener.
					if (_state != Attached)
						return false;

					listener.Enter(this, _source);
					Add(listener);
					WasShared = true;
				}

				return true;
			}

			// Requires the lock.
			void Add(SharedListener listener)
			{
				var list = _list;
				var count = list.Count;
				if (count == list.Items.Length)
				{
					var copy = new ListenerList(_live < count / 2 ? count : count * 2);
					count = 0;
					for (var i = 0; i < list.Count; i++)
					{
						if (list.Items[i].Listener is { } member)
						{
							member.Slot = count;
							copy.Items[count++] = list.Items[i];
						}
					}

					// The listener joins the copy before it is published. A notification that started with the previous list
					// keeps reading it, so it doesn't reach the listener.
					Join(copy, count, listener);
					copy.Count = count + 1;
					Volatile.Write(ref _list, copy);
					_live++;
					return;
				}

				Join(list, count, listener);
				Volatile.Write(ref list.Count, count + 1);
				_live++;
			}

			// Requires the lock, or a free subscription.
			void Join(ListenerList list, int index, SharedListener listener)
			{
				listener.Slot = index;
				ref var slot = ref list.Items[index];
				slot.Generation = listener.SharedGeneration;
				slot.Joined = Volatile.Read(ref _joins) + 1;
				Volatile.Write(ref slot.Listener, listener);
				Volatile.Write(ref _joins, slot.Joined);
			}

			void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
			{
				var registration = Volatile.Read(ref _registration);
				if (registration == 0)
					return;

				// The count belongs to the list that was read, so a listener that joined a compacted copy isn't notified.
				var joined = Volatile.Read(ref _joins);
				var list = Volatile.Read(ref _list);
#if DEBUG
				SharedDispatchBetweenSnapshotReads?.Invoke();
#endif
				var count = Volatile.Read(ref list.Count);
				var listeners = list.Items;
				for (var i = 0; i < count; i++)
				{
					ref var slot = ref listeners[i];
					if (Volatile.Read(ref slot.Listener) is { } listener && slot.Joined - joined <= 0)
					{
						var generation = slot.Generation;
						if (Volatile.Read(ref _registration) != registration)
							return;

						listener.OnSharedPropertyChanged(sender, e, generation);
					}
				}
			}

			// A shared subscription or a listener with a handler of its own, and when the thread last used it.
			struct RecentEntry
			{
				public object? Entry;

				// The object of a listener that doesn't reference it, which the thread reuses for the next ones.
				public WeakReference<INotifyPropertyChanged>? Source;
				public int Used;
			}

			// The shared subscriptions, and the listeners with a handler of their own, that a thread used last, which the next
			// listeners of their objects find, and the free subscriptions that it reuses.
			sealed class ThreadSubscriptions
			{
				public readonly int Id = Environment.CurrentManagedThreadId;
				public readonly RecentEntry[] Recent = new RecentEntry[RecentCount];
				readonly SharedSubscription?[] _free = new SharedSubscription?[8];
				int _freeCount;
				int _clock;

				public int Tick() => ++_clock;

				// Marks entry as used, or adds it in place of the entry that was used least recently.
				public void Use(object entry, INotifyPropertyChanged? source = null)
				{
					var recent = Recent;
					var oldest = 0;
					for (var i = 0; i < recent.Length; i++)
					{
						var current = recent[i].Entry;
						if (current is null || ReferenceEquals(current, entry))
						{
							oldest = i;
							break;
						}

						if (recent[i].Used < recent[oldest].Used)
							oldest = i;
					}

					recent[oldest].Entry = entry;
					recent[oldest].Used = Tick();
					if (source is null)
						return;

					if (recent[oldest].Source is { } recorded)
						recorded.SetTarget(source);
					else
						recent[oldest].Source = new WeakReference<INotifyPropertyChanged>(source);
				}

				public SharedSubscription Rent()
				{
					if (_freeCount == 0)
						return new SharedSubscription();

					var subscription = _free[--_freeCount]!;
					_free[_freeCount] = null;
					return subscription;
				}

				public void Return(SharedSubscription subscription)
				{
					if (_freeCount < _free.Length)
						_free[_freeCount++] = subscription;
				}
			}
		}
	}
}
