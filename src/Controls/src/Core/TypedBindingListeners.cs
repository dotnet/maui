#nullable enable
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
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
		readonly TypedBindingSubscriptions? _subscriptions;
		readonly int _walk;
		int _position;

		internal TypedBindingListeners(TypedBindingSubscriptions subscriptions, int walk)
		{
			_subscriptions = subscriptions;
			_walk = walk;
			_position = 0;
		}

		internal readonly TypedBindingSubscriptions? Subscriptions => _subscriptions;

		internal readonly int Walk => _walk;

		internal int Position
		{
			readonly get => _position;
			set => _position = value;
		}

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
				_subscriptions?.ListenToNothing(_walk, _position++);
			else
				_subscriptions?.Listen(_walk, _position++, part, propertyName);
		}

		/// <summary>Observes <paramref name="propertyName"/> on <paramref name="part"/> when it implements <see cref="INotifyPropertyChanged"/>.</summary>
		/// <param name="part">The object that owns the observed property.</param>
		/// <param name="propertyName">The name of the observed property.</param>
		/// <remarks>
		/// Calls bind to this overload instead of <see cref="Listen{T}(T, string)"/> when the argument is typed as an object, is
		/// a <see langword="null"/> literal, or is a ref struct that converts to an object.
		/// </remarks>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Listen(object? part, string propertyName) =>
			_subscriptions?.Listen(_walk, _position++, part, propertyName);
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
	/// </remarks>
	internal sealed class TypedBindingSubscriptions
	{
		// Bounds how many times in a row user code in event accessors can apply or unapply the binding again. A chain of
		// objects that select the next one in their accessors settles synchronously, as it did before. Only a cycle reaches
		// this bound in practice: the binding then stops following the path and reports it, instead of blocking the thread.
		const int MaxDeferredUpdates = 100_000;

		readonly WeakReference<TypedBindingSubscriptions> _owner;
		readonly Action _notify;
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

		public TypedBindingSubscriptions(int capacity, Action notify)
		{
			_owner = new WeakReference<TypedBindingSubscriptions>(this);
			_notify = notify;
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
							_notify();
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
				listener.Attach(source, propertyName);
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
				((sender as BindableObject)?.Dispatcher).DispatchIfRequired(_notify);
		}

		sealed class Listener
		{
			const byte Detached = 0;

			// The event accessor threw while the handler was being added, so the handler may or may not be registered.
			// Events are delivered, and the next walk removes the handler and adds it again.
			const byte Uncertain = 1;

			// The event accessor is adding the handler. Events that the accessor raises are ignored, as they were before.
			const byte Adding = 2;

			const byte Attached = 3;

			// The event accessor is removing the handler, or threw while it did, so the next removal tries again. Events are
			// ignored.
			const byte Removing = 4;

			readonly WeakReference<TypedBindingSubscriptions> _owner;
			readonly PropertyChangedEventHandler _handler;

			// The object that the handler is, or was last, registered on.
			WeakReference<INotifyPropertyChanged>? _source;
			EventHandler? _bindingContextChanged;
			byte _state;
			bool _listensToBindingContext;

			public Listener(WeakReference<TypedBindingSubscriptions> owner)
			{
				_owner = owner;
				_handler = OnPropertyChanged;
			}

			public string? PropertyName { get; set; }

			public bool IsDetached => _state == Detached;

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public bool IsListening(object? part, string propertyName) =>
				ReferenceEquals(PropertyName, propertyName) && IsListeningTo(part);

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public bool IsListeningTo(object? part) =>
				_state == Attached && _source is { } source && source.TryGetTarget(out var target) && ReferenceEquals(target, part);

			public void Attach(INotifyPropertyChanged source, string propertyName)
			{
				if (_source is null)
					_source = new WeakReference<INotifyPropertyChanged>(source);
				else
					_source.SetTarget(source);
				PropertyName = propertyName;

				_state = Adding;
				try
				{
					source.PropertyChanged += _handler;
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
					bindable.BindingContextChanged += _bindingContextChanged ??= OnBindingContextChanged;
				}
			}

			// The box of a value type is passed by the binding, which keeps it, because the weak reference doesn't.
			public void Detach(INotifyPropertyChanged? box)
			{
				if (_state == Detached)
					return;

				// Until the handler is removed: the finalizer of the binding passes the box of a value type that nothing else
				// references, which the weak reference no longer returns.
				_state = Removing;
				var source = box;
				if (source is null && (_source is null || !_source.TryGetTarget(out source)))
					return;

				if (_listensToBindingContext)
				{
					_listensToBindingContext = false;
					if (source is BindableObject bindable)
						bindable.BindingContextChanged -= _bindingContextChanged;
				}

				source.PropertyChanged -= _handler;
				_state = Detached;
			}

			void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
			{
				var propertyName = e.PropertyName;
				if (string.IsNullOrEmpty(propertyName) || string.Equals(propertyName, PropertyName, StringComparison.Ordinal))
					OnChanged(sender);
			}

			void OnBindingContextChanged(object? sender, EventArgs e) => OnChanged(sender);

			void OnChanged(object? sender)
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
	}
}
