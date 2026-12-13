#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace Microsoft.Maui.Controls.Internals;

/// <summary>Tracks the dependencies read by one evaluation of an asynchronous compiled binding.</summary>
/// <remarks>
/// Notifications reevaluate the complete getter, including asynchronous method calls; results are not memoized.
/// Dependencies can be registered before or after an await. A superseded or removed evaluation no longer observes changes.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class AsyncBindingContext
{
	/// <summary>Reads a type value whose public properties are preserved by trimming.</summary>
	[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
	public delegate Type ReadType<TReceiver, TIndex>(TReceiver receiver, TIndex index);

	readonly object _gate = new();
	readonly List<(Listener Proxy, INotifyPropertyChanged? Box)> _listeners;
	readonly Action _notify;
	readonly Action<Exception> _report;
	bool _stopped;
	bool _detaching;
	int _accessors;

	internal AsyncBindingContext(int capacity, Action notify, Action<Exception> report, bool observe)
	{
		_report = report;
		_notify = Notify;
		_stopped = !observe;
		_listeners = new(capacity);

		void Notify()
		{
			lock (_gate)
			{
				if (!_stopped)
					notify();
			}
		}
	}

	~AsyncBindingContext() => StopOnAbandon();

	void StopOnAbandon()
	{
		try
		{
			if (Stop() is { } failure)
				_report(failure);
		}
		catch
		{
			// A finalizer cannot propagate an exception from an event accessor or diagnostics.
		}
	}

	// A producer may retain its context indefinitely. Only the binding owns this cleanup object.
	internal sealed class OwnerCleanup
	{
		internal AsyncBindingContext? Getter;
		internal AsyncBindingContext? Setter;

		~OwnerCleanup()
		{
			Getter?.StopOnAbandon();
			Setter?.StopOnAbandon();
		}
	}

	/// <summary>Observes a property or method-named notification on a source and returns that same source.</summary>
	/// <typeparam name="T">The type of the source.</typeparam>
	/// <param name="source">The receiver, which may be null or may not implement <see cref="INotifyPropertyChanged"/>.</param>
	/// <param name="propertyName">The property or method name whose notification reevaluates the complete getter.</param>
	/// <returns><paramref name="source"/>, unchanged.</returns>
	public T Listen<T>(T source, string propertyName)
	{
		lock (_gate)
		{
			if (_stopped || source is not INotifyPropertyChanged notifying)
				return source;

			var listener = new Listener(propertyName);
			_listeners.Add((listener, notifying is ValueType ? notifying : null));
			Exception? failure = null;
			_accessors++;
			try
			{
				listener.Subscribe(notifying, _notify);
			}
			catch (Exception ex)
			{
				failure = ex;
			}
			finally
			{
				_accessors--;
			}
			// An accessor can remove the binding before its event registration has completed.
			if (_stopped)
			{
				var detached = Stop();
				failure ??= detached;
			}
			if (failure is not null)
				_report(failure);
		}
		return source;
	}

	/// <summary>Observes a receiver that must be present to evaluate an unguarded binding path.</summary>
	/// <param name="source">The required receiver.</param>
	/// <param name="propertyName">The property or method name to observe.</param>
	/// <typeparam name="T">The type of the receiver.</typeparam>
	/// <returns><paramref name="source"/>, unchanged.</returns>
	public T ListenRequired<T>(T source, string propertyName) =>
		source is null ? throw new MissingReceiverException() : Listen(source, propertyName);

	/// <summary>Reads an indexed path in a generated binding, treating an absent index or key as a missing path.</summary>
	public TResult ReadIndex<TReceiver, TIndex, TResult>(TReceiver receiver, TIndex index, Func<TReceiver, TIndex, TResult> read)
	{
		try
		{
			return read(receiver, index);
		}
		catch (Exception ex) when (WrapMissingIndexException(ex) is { } missing)
		{
			throw missing;
		}
	}

	/// <summary>Reads an indexed <see cref="Type"/> while preserving its public-properties annotation.</summary>
	[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
	public Type ReadIndex<TReceiver, TIndex>(TReceiver receiver, TIndex index, ReadType<TReceiver, TIndex> read)
	{
		try
		{
			return read(receiver, index);
		}
		catch (Exception ex) when (WrapMissingIndexException(ex) is { } missing)
		{
			throw missing;
		}
	}

	/// <summary>Wraps a missing index or key from a generated binding, or returns null for other errors.</summary>
	public static Exception? WrapMissingIndexException(Exception exception)
		=> exception is KeyNotFoundException or IndexOutOfRangeException or ArgumentOutOfRangeException
			? new MissingIndexException(exception)
			: null;

	internal sealed class MissingReceiverException : NullReferenceException;
	internal sealed class MissingIndexException(Exception inner) : Exception(null, inner);

	internal Exception? Stop()
	{
		lock (_gate)
		{
			_stopped = true;
			if (_accessors != 0 || _detaching)
				return null;
			Exception? failure = null;
			_detaching = true;
			try
			{
				for (var i = _listeners.Count - 1; i >= 0; i--)
				{
					try
					{
						var listener = _listeners[i];
						listener.Proxy.Detach(listener.Box);
						_listeners.RemoveAt(i);
					}
					catch (Exception ex)
					{
						failure ??= ex;
					}
				}
			}
			finally
			{
				_detaching = false;
			}
			if (_listeners.Count == 0)
				GC.SuppressFinalize(this);
			return failure;
		}
	}

	// Unlike synchronous path subscriptions, dependencies must not hop through the sender's dispatcher.
	sealed class Listener(string propertyName) : WeakEventProxy<INotifyPropertyChanged, Action>
	{
		bool _adding;
		bool _removing;
		bool _bindingContext;

		public override void Subscribe(INotifyPropertyChanged source, Action handler)
		{
			// Record the source first: an accessor can throw after registering the handler.
			base.Subscribe(source, handler);
			_adding = true;
			try
			{
				source.PropertyChanged += OnPropertyChanged;
				if (source is BindableObject bindable && propertyName == nameof(BindableObject.BindingContext))
				{
					_bindingContext = true;
					bindable.BindingContextChanged += OnBindingContextChanged;
				}
			}
			finally
			{
				_adding = false;
			}
		}

		public void Detach(INotifyPropertyChanged? source)
		{
			_removing = true;
			if (source is not null || TryGetSource(out source))
			{
				source.PropertyChanged -= OnPropertyChanged;
				if (_bindingContext && source is BindableObject bindable)
					bindable.BindingContextChanged -= OnBindingContextChanged;
			}
			base.Unsubscribe();
		}

		void OnPropertyChanged(object? sender, PropertyChangedEventArgs args)
		{
			if (!_adding && !_removing && (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == propertyName || MatchesIndexer(args.PropertyName))
				&& TryGetHandler(out var handler))
				handler();
		}

		bool MatchesIndexer(string notifiedName)
		{
			var bracket = propertyName.IndexOf('[', StringComparison.Ordinal);
			if (bracket < 0 || notifiedName.Length < bracket ||
				!notifiedName.AsSpan(0, bracket).SequenceEqual(propertyName.AsSpan(0, bracket)))
				return false;
			return notifiedName.Length == bracket
				|| (notifiedName[bracket] == '[' && notifiedName[^1] == ']'
					&& (propertyName.Length == bracket + 2 || notifiedName.Length == bracket + 2));
		}

		void OnBindingContextChanged(object? sender, EventArgs args) =>
			OnPropertyChanged(sender, new PropertyChangedEventArgs(nameof(BindableObject.BindingContext)));
	}
}
