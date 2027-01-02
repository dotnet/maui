using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Threading;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Devices;

using MaybeNullWhenAttribute = System.Diagnostics.CodeAnalysis.MaybeNullWhenAttribute;

namespace Microsoft.Maui.Controls
{
	/// <summary>A weak event subscription that can be detached from its source.</summary>
	interface IWeakEventProxy
	{
		void Unsubscribe();
	}

	/// <summary>
	/// Unsubscribes weak event proxies from their sources once their owner has been collected.
	/// </summary>
	/// <remarks>
	/// A proxy is rooted by the event of the source it subscribes to, so it outlives its owner until the source next
	/// raises the event. A long-lived source that rarely raises it, such as a shared brush, would otherwise collect a
	/// dead proxy for every owner it has ever had. Cleaning up from the owner's finalizer made every owner
	/// finalizable, even though most never create a proxy, and a finalizable owner keeps its whole subtree alive for
	/// an extra collection. This object is finalizable instead: the owner creates it on its first subscription, and it
	/// must reference only the proxies, never the owner, so the owner can be collected immediately.
	/// </remarks>
	sealed class WeakEventProxyFinalizer
	{
		IWeakEventProxy? _first;
		List<IWeakEventProxy>? _more;

		/// <summary>Tracks <paramref name="proxy"/> in <paramref name="finalizer"/>, creating it on first use.</summary>
		public static void Track(ref WeakEventProxyFinalizer? finalizer, IWeakEventProxy proxy)
			=> (finalizer ??= new WeakEventProxyFinalizer()).Add(proxy);

		/// <summary>Tracks <paramref name="proxy"/>; tracking the same proxy again has no effect.</summary>
		public void Add(IWeakEventProxy proxy)
		{
			if (_first is null)
			{
				_first = proxy;
			}
			else if (!ReferenceEquals(_first, proxy))
			{
				var more = _more ??= new List<IWeakEventProxy>(2);
				for (int i = 0; i < more.Count; i++)
				{
					if (ReferenceEquals(more[i], proxy))
					{
						return;
					}
				}

				more.Add(proxy);
			}
		}

		/// <summary>Stops tracking <paramref name="finalizer"/>'s <paramref name="proxy"/>, if it is tracked.</summary>
		/// <remarks>
		/// Untrack proxies an owner discards, so this object does not keep them, or anything an owner keys them by, alive.
		/// </remarks>
		public static void Untrack(WeakEventProxyFinalizer? finalizer, IWeakEventProxy proxy)
			=> finalizer?.Remove(proxy);

		void Remove(IWeakEventProxy proxy)
		{
			if (ReferenceEquals(_first, proxy))
			{
				if (_more is { Count: > 0 } more)
				{
					_first = more[more.Count - 1];
					more.RemoveAt(more.Count - 1);
				}
				else
				{
					_first = null;
				}

				return;
			}

			if (_more is { } list)
			{
				for (int i = 0; i < list.Count; i++)
				{
					if (ReferenceEquals(list[i], proxy))
					{
						list.RemoveAt(i);
						return;
					}
				}
			}
		}

		~WeakEventProxyFinalizer()
		{
			_first?.Unsubscribe();

			if (_more is { } more)
			{
				for (int i = 0; i < more.Count; i++)
				{
					more[i].Unsubscribe();
				}
			}
		}
	}

	/// <summary>
	/// An abstract base class for subscribing to an event via WeakReference.
	/// See WeakNotifyCollectionChangedProxy below for sublcass usage.
	/// </summary>
	/// <typeparam name="TSource">The object type that has the event</typeparam>
	/// <typeparam name="TEventHandler">The event handler type of the event</typeparam>
	abstract class WeakEventProxy<TSource, TEventHandler> : IWeakEventProxy
		where TSource : class
		where TEventHandler : Delegate
	{
		WeakReference<TSource>? _source;
		WeakReference<TEventHandler>? _handler;

		public bool TryGetSource([MaybeNullWhen(false)] out TSource source)
		{
			var sourceReference = _source;
			if (sourceReference is not null && sourceReference.TryGetTarget(out source))
			{
				return source is not null;
			}

			source = default;
			return false;
		}

		public bool TryGetHandler([MaybeNullWhen(false)] out TEventHandler handler)
		{
			var handlerReference = _handler;
			if (handlerReference is not null && handlerReference.TryGetTarget(out handler))
			{
				return handler is not null;
			}

			handler = default;
			return false;
		}

		public virtual void Subscribe(TSource source, TEventHandler handler)
		{
			WeakReferenceExtensions.SetWeakTarget(ref _source, source);
			WeakReferenceExtensions.SetWeakTarget(ref _handler, handler);
		}

		public virtual void Unsubscribe()
		{
			// This can run from an owner's finalizer after the weak-reference handles have been finalized.
			_source = null;
			_handler = null;
		}

		/// <summary>Clears the source and handler, keeping the weak references for the next <see cref="Subscribe"/>.</summary>
		/// <remarks>Do not use during finalizer cleanup; the weak-reference handles may already be finalized.</remarks>
		protected void ClearTargets()
		{
			WeakReferenceExtensions.SetWeakTarget(ref _source, null);
			WeakReferenceExtensions.SetWeakTarget(ref _handler, null);
		}
	}

	/// <summary>
	/// A "proxy" class for subscribing INotifyCollectionChanged via WeakReference.
	/// General usage is to store this in a member variable and call Subscribe()/Unsubscribe() appropriately.
	/// Register it with Element.TrackWeakEventProxy (or a WeakEventProxyFinalizer) so its owner being collected unsubscribes it, preventing WeakNotifyCollectionChangedProxy objects from leaking.
	/// </summary>
	class WeakNotifyCollectionChangedProxy : WeakEventProxy<INotifyCollectionChanged, NotifyCollectionChangedEventHandler>
	{
		sealed class MoveLifetime
		{
			public bool Invalidated;
		}

		MoveLifetime? _moveLifetime;
		WeakReference<Action<NotifyCollectionChangedEventArgs, int>>? _inFlightReplacementHandler;
		int _snapshotVersion;
		int _moveThreadId;

		public WeakNotifyCollectionChangedProxy() { }

		public WeakNotifyCollectionChangedProxy(INotifyCollectionChanged source, NotifyCollectionChangedEventHandler handler)
		{
			Subscribe(source, handler);
		}

		void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			if (_moveLifetime is { } lifetime && Volatile.Read(ref lifetime.Invalidated))
				return;

			if (_moveThreadId != 0 && _moveThreadId == Environment.CurrentManagedThreadId
				&& (e.Action == NotifyCollectionChangedAction.Move
					|| e.Action == NotifyCollectionChangedAction.Replace && e.NewItems?.Count == e.OldItems?.Count))
			{
				if (_inFlightReplacementHandler is not null && _inFlightReplacementHandler.TryGetTarget(out var replacementHandler))
				{
					replacementHandler(e, _snapshotVersion);
					return;
				}
				if (e.Action == NotifyCollectionChangedAction.Replace)
					return;
			}

			if (TryGetHandler(out var handler))
			{
				handler(sender, e);
			}
			else if (_moveThreadId == 0)
			{
				Unsubscribe();
			}
		}

		// Reconcile reentrant moves and replacements on the thread moving the subscription.
		// Other structural edits still need to advance the published counts.
		internal WeakNotifyCollectionChangedProxy MoveToEnd(
			Action<NotifyCollectionChangedEventArgs, int>? inFlightReplacementHandler = null, int snapshotVersion = 0)
		{
			if (!TryGetSource(out var source) || !TryGetHandler(out var handler))
				return this;

			if (inFlightReplacementHandler is not null)
				_inFlightReplacementHandler = new(inFlightReplacementHandler);
			_snapshotVersion = snapshotVersion;
			var lifetime = _moveLifetime ??= new MoveLifetime();
			_moveThreadId = Environment.CurrentManagedThreadId;
			source.CollectionChanged -= OnCollectionChanged;
			return new(source, handler) { _moveLifetime = lifetime };
		}

		public override void Subscribe(INotifyCollectionChanged source, NotifyCollectionChangedEventHandler handler)
		{
			if (TryGetSource(out var s))
			{
				s.CollectionChanged -= OnCollectionChanged;
			}

			source.CollectionChanged += OnCollectionChanged;
			base.Subscribe(source, handler);
		}

		public override void Unsubscribe()
		{
			// Removing the current listener also invalidates retired listeners which
			// may still appear in an event invocation already under way.
			if (_moveLifetime is { } lifetime)
				Volatile.Write(ref lifetime.Invalidated, true);

			if (TryGetSource(out var s))
			{
				s.CollectionChanged -= OnCollectionChanged;
			}
			base.Unsubscribe();
			_moveLifetime = null;
		}
	}

	/// <summary>
	/// A "proxy" class for subscribing BindableObject.PropertyChanging via WeakReference.
	/// General usage is to store this in a member variable and call Subscribe()/Unsubscribe() appropriately.
	/// Register it with Element.TrackWeakEventProxy (or a WeakEventProxyFinalizer) so its owner being collected unsubscribes it, preventing WeakNotifyPropertyChangingProxy objects from leaking.
	/// </summary>
	class WeakNotifyPropertyChangingProxy : WeakEventProxy<BindableObject, PropertyChangingEventHandler>
	{
		public WeakNotifyPropertyChangingProxy() { }

		public WeakNotifyPropertyChangingProxy(BindableObject source, PropertyChangingEventHandler handler)
		{
			Subscribe(source, handler);
		}

		void OnPropertyChanging(object? sender, PropertyChangingEventArgs e)
		{
			if (TryGetHandler(out var handler))
			{
				handler(sender, e);
			}
			else
			{
				Unsubscribe();
			}
		}

		public override void Subscribe(BindableObject source, PropertyChangingEventHandler handler)
		{
			if (TryGetSource(out var s))
			{
				s.PropertyChanging -= OnPropertyChanging;
			}

			source.PropertyChanging += OnPropertyChanging;
			base.Subscribe(source, handler);
		}

		public override void Unsubscribe()
		{
			if (TryGetSource(out var s))
			{
				s.PropertyChanging -= OnPropertyChanging;
			}
			base.Unsubscribe();
		}
	}

	/// <summary>
	/// A "proxy" class for subscribing INotifyPropertyChanged via WeakReference.
	/// General usage is to store this in a member variable and call Subscribe()/Unsubscribe() appropriately.
	/// Register it with Element.TrackWeakEventProxy (or a WeakEventProxyFinalizer) so its owner being collected unsubscribes it, preventing WeakNotifyPropertyChangedProxy objects from leaking.
	/// </summary>
	class WeakNotifyPropertyChangedProxy : WeakEventProxy<INotifyPropertyChanged, PropertyChangedEventHandler>
	{
		public WeakNotifyPropertyChangedProxy() { }

		public WeakNotifyPropertyChangedProxy(INotifyPropertyChanged source, PropertyChangedEventHandler handler)
		{
			Subscribe(source, handler);
		}

		void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (TryGetHandler(out var handler))
			{
				handler(sender, e);
			}
			else
			{
				Unsubscribe();
			}
		}

		public override void Subscribe(INotifyPropertyChanged source, PropertyChangedEventHandler handler)
		{
			if (TryGetSource(out var s))
			{
				s.PropertyChanged -= OnPropertyChanged;
			}

			source.PropertyChanged += OnPropertyChanged;

			base.Subscribe(source, handler);
		}

		public override void Unsubscribe()
		{
			if (TryGetSource(out var s))
			{
				s.PropertyChanged -= OnPropertyChanged;
			}

			base.Unsubscribe();
		}
	}

	/// <summary>
	/// A <see cref="WeakNotifyPropertyChangedProxy"/> that also tracks how many times the same source was subscribed.
	/// Keeping the count on the proxy lets callers use a reference-typed dictionary value instead of a
	/// value tuple, which avoids a separate generic instantiation under Native AOT.
	/// </summary>
	sealed class RefCountedNotifyPropertyChangedProxy : WeakNotifyPropertyChangedProxy
	{
		public RefCountedNotifyPropertyChangedProxy(INotifyPropertyChanged source, PropertyChangedEventHandler handler)
			: base(source, handler)
		{
		}

		public int Count { get; set; } = 1;
	}

	/// <summary>
	/// A "proxy" class for subscribing Geometry and PathGeometry invalidation via WeakReference.
	/// General usage is to store this in a member variable and call Subscribe()/Unsubscribe() appropriately.
	/// Register it with Element.TrackWeakEventProxy (or a WeakEventProxyFinalizer) so its owner being collected unsubscribes it, preventing WeakGeometryChangedProxy objects from leaking.
	/// </summary>
	class WeakGeometryChangedProxy : WeakEventProxy<Geometry, EventHandler>
	{
		public WeakGeometryChangedProxy() { }

		public WeakGeometryChangedProxy(Geometry source, EventHandler handler)
		{
			Subscribe(source, handler);
		}

		void OnGeometryChanged(object? sender, EventArgs e)
		{
			if (TryGetHandler(out var handler))
			{
				handler(sender, e);
			}
			else
			{
				Unsubscribe();
			}
		}

		public override void Subscribe(Geometry source, EventHandler handler)
		{
			if (TryGetSource(out var s))
			{
				s.PropertyChanged -= OnGeometryChanged;

				if (s is PathGeometry oldPathGeometry)
					oldPathGeometry.InvalidatePathGeometryRequested -= OnGeometryChanged;
			}

			source.PropertyChanged += OnGeometryChanged;

			if (source is PathGeometry pathGeometry)
				pathGeometry.InvalidatePathGeometryRequested += OnGeometryChanged;

			base.Subscribe(source, handler);
		}

		public override void Unsubscribe()
		{
			if (TryGetSource(out var s))
			{
				s.PropertyChanged -= OnGeometryChanged;

				if (s is PathGeometry pathGeometry)
					pathGeometry.InvalidatePathGeometryRequested -= OnGeometryChanged;
			}

			base.Unsubscribe();
		}
	}

	/// <summary>
	/// A "proxy" class for subscribing IDeviceDisplay.MainDisplayInfoChanged via WeakReference.
	/// Don't call Unsubscribe() from a finalizer: removing the last handler stops the platform display listeners.
	/// A proxy whose handler was collected unsubscribes on the next display change.
	/// </summary>
	class WeakDisplayInfoChangedProxy : WeakEventProxy<IDeviceDisplay, EventHandler<DisplayInfoChangedEventArgs>>
	{
		void OnMainDisplayInfoChanged(object? sender, DisplayInfoChangedEventArgs e)
		{
			if (TryGetHandler(out var handler))
			{
				handler(sender, e);
			}
			else
			{
				Unsubscribe();
			}
		}

		public override void Subscribe(IDeviceDisplay source, EventHandler<DisplayInfoChangedEventArgs> handler)
		{
			if (TryGetSource(out var s))
			{
				s.MainDisplayInfoChanged -= OnMainDisplayInfoChanged;
			}

			source.MainDisplayInfoChanged += OnMainDisplayInfoChanged;
			base.Subscribe(source, handler);
		}

		public override void Unsubscribe()
		{
			if (TryGetSource(out var s))
			{
				s.MainDisplayInfoChanged -= OnMainDisplayInfoChanged;
			}
			base.Unsubscribe();
		}
	}

	sealed class WeakBrushChangedProxy : WeakEventProxy<Brush, EventHandler>
	{
		readonly PropertyChangedEventHandler _propertyChangedHandler;
		readonly bool _observeGradientInvalidation;
		EventHandler? _gradientChangedHandler;

		public WeakBrushChangedProxy(bool observeGradientInvalidation = true)
		{
			_propertyChangedHandler = OnBrushChanged;
			_observeGradientInvalidation = observeGradientInvalidation;
		}

		void OnBrushChanged(object? sender, EventArgs e)
		{
			if (TryGetHandler(out var handler))
			{
				handler(sender, e);
			}
			else
			{
				Unsubscribe();
			}
		}

		public override void Subscribe(Brush source, EventHandler handler)
		{
			if (TryGetSource(out var previous))
			{
				if (ReferenceEquals(previous, source))
				{
					base.Subscribe(source, handler);
					return;
				}

				DetachFrom(previous);
			}

			source.PropertyChanged += _propertyChangedHandler;
			if (_observeGradientInvalidation && source is GradientBrush gradientBrush)
				gradientBrush.InvalidateGradientBrushRequested += _gradientChangedHandler ??= OnBrushChanged;

			base.Subscribe(source, handler);
		}

		public override void Unsubscribe()
		{
			if (TryGetSource(out var source))
				DetachFrom(source);

			base.Unsubscribe();
		}

		/// <summary>Unsubscribes on rebind while retaining the reusable weak references.</summary>
		/// <remarks>Finalizer cleanup must call <see cref="Unsubscribe"/> instead.</remarks>
		public void Detach()
		{
			if (TryGetSource(out var source))
				DetachFrom(source);

			ClearTargets();
		}

		void DetachFrom(Brush source)
		{
			source.PropertyChanged -= _propertyChangedHandler;
			if (_gradientChangedHandler is not null && source is GradientBrush gradientBrush)
				gradientBrush.InvalidateGradientBrushRequested -= _gradientChangedHandler;
		}
	}
}
