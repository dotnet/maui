#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>Base class for brushes that paint an area with a gradient of multiple colors.</summary>
	[ContentProperty(nameof(GradientStops))]
	public abstract class GradientBrush : Brush
	{
		// Keyed by reference identity so distinct GradientStop instances that compare equal by value
		// still get independent subscriptions.
		Dictionary<GradientStop, RefCountedNotifyPropertyChangedProxy> _stopSubscriptions;

		// Cached delegates: WeakNotifyXProxy only holds a WeakReference to the handler, so an
		// inline method-group delegate would have no other root and could be collected on its own.
		readonly NotifyCollectionChangedEventHandler _collectionChangedHandler;
		PropertyChangedEventHandler _stopChangedHandler;

		readonly WeakNotifyCollectionChangedProxy _collectionProxy = new();
		ScalableEventHandler<EventHandler> _invalidateGradientBrushRequested;

		/// <summary>Initializes a new instance of the <see cref="GradientBrush"/> class.</summary>
		public GradientBrush()
		{
			_collectionChangedHandler = OnGradientStopCollectionChanged;
			GradientStops = new GradientStopCollection();
		}

		/// <summary>Occurs when a change to the gradient requires the brush to be redrawn.</summary>
		public event EventHandler InvalidateGradientBrushRequested
		{
			add => _invalidateGradientBrushRequested.Add(value);
			remove => _invalidateGradientBrushRequested.Remove(value);
		}

		internal Delegate[] GetInvalidateGradientBrushRequestedInvocationList() => _invalidateGradientBrushRequested.GetInvocationList();

		/// <summary>Bindable property for <see cref="GradientStops"/>.</summary>
		[BindableProperty<GradientStopCollection>]
		public static readonly BindableProperty GradientStopsProperty =
			BindableProperty<GradientStopCollection>.CreateCompatible(nameof(GradientStops), typeof(GradientBrush), null,
				propertyChanged: OnGradientStopsChanged);

		/// <summary>Gets or sets the collection of <see cref="GradientStop"/> objects that define the gradient colors. This is a bindable property.</summary>
		public GradientStopCollection GradientStops
		{
			get => GetValue((BindableProperty<GradientStopCollection>)GradientStopsProperty);
			set => SetValue((BindableProperty<GradientStopCollection>)GradientStopsProperty, value);
		}

		public override bool IsEmpty =>
			GradientStops is null || GradientStops.Count == 0;

		internal GradientStopCollection CachedPaintStops { get; set; }

		// PropertyChanged can remap a border stroke before OnGradientStopsChanged runs.
		private protected override bool IsCachedPaintValid(Paint paint) =>
			ReferenceEquals(CachedPaintStops, GradientStops);

		static void OnGradientStopsChanged(BindableObject bindable, object oldValue, object newValue)
		{
			(bindable as GradientBrush)?.UpdateGradientStops(oldValue as GradientStopCollection, newValue as GradientStopCollection);
		}

		protected override void OnBindingContextChanged()
		{
			base.OnBindingContextChanged();

			foreach (var gradientStop in GradientStops)
			{
				SetInheritedBindingContext(gradientStop, BindingContext);
			}
		}

		void UpdateGradientStops(GradientStopCollection oldCollection, GradientStopCollection newCollection)
		{
			DetachCollection(oldCollection);
			AttachCollection(newCollection);
			Invalidate();
		}

		void AttachCollection(GradientStopCollection collection)
		{
			if (collection is null)
			{
				return;
			}

			TrackWeakEventProxy(_collectionProxy);
			_collectionProxy.Subscribe(collection, _collectionChangedHandler);

			foreach (var stop in collection)
			{
				SubscribeToGradientStop(stop);
			}
		}

		void DetachCollection(GradientStopCollection collection)
		{
			if (collection is null)
			{
				return;
			}

			_collectionProxy.Unsubscribe();
			UnsubscribeFromAllGradientStops();
		}

		void OnGradientStopCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			switch (e.Action)
			{
				case NotifyCollectionChangedAction.Add:
					if (e.NewItems is not null)
					{
						foreach (GradientStop stop in e.NewItems)
						{
							SubscribeToGradientStop(stop);
						}
					}
					break;

				case NotifyCollectionChangedAction.Remove:
					if (e.OldItems is not null)
					{
						foreach (GradientStop stop in e.OldItems)
						{
							UnsubscribeFromGradientStop(stop);
						}
					}
					break;

				case NotifyCollectionChangedAction.Replace:
					if (e.OldItems is not null)
					{
						foreach (GradientStop stop in e.OldItems)
						{
							UnsubscribeFromGradientStop(stop);
						}
					}
					if (e.NewItems is not null)
					{
						foreach (GradientStop stop in e.NewItems)
						{
							SubscribeToGradientStop(stop);
						}
					}
					break;

				case NotifyCollectionChangedAction.Move:
					// No subscription changes required.
					break;

				case NotifyCollectionChangedAction.Reset:
					ResubscribeCollection(sender as GradientStopCollection);
					break;
			}

			Invalidate();
		}

		void SubscribeToGradientStop(GradientStop stop)
		{
			if (stop is null)
			{
				return;
			}

			var subscriptions = _stopSubscriptions ??= new(ReferenceEqualityComparer.Instance);

			if (subscriptions.TryGetValue(stop, out var existing))
			{
				existing.Count++;
				return;
			}

			stop.Parent = this;
			_stopChangedHandler ??= OnGradientStopPropertyChanged;
			// Track only the proxy, never the dictionary: its keys are the stops, whose Parent is this brush.
			var proxy = new RefCountedNotifyPropertyChangedProxy(stop, _stopChangedHandler);
			TrackWeakEventProxy(proxy);
			subscriptions[stop] = proxy;
		}

		void UnsubscribeFromGradientStop(GradientStop stop)
		{
			if (stop is null)
			{
				return;
			}

			var subscriptions = _stopSubscriptions;
			if (subscriptions is null || !subscriptions.TryGetValue(stop, out var proxy))
			{
				return;
			}

			if (proxy.Count > 1)
			{
				proxy.Count--;
				return;
			}

			subscriptions.Remove(stop);
			stop.Parent = null;
			proxy.Unsubscribe();
			UntrackWeakEventProxy(proxy);
		}

		void UnsubscribeFromAllGradientStops()
		{
			var subscriptions = _stopSubscriptions;
			if (subscriptions is null)
			{
				return;
			}

			foreach (var subscription in subscriptions)
			{
				subscription.Key.Parent = null;
				subscription.Value.Unsubscribe();
				UntrackWeakEventProxy(subscription.Value);
			}

			subscriptions.Clear();
		}

		void ResubscribeCollection(GradientStopCollection collection)
		{
			UnsubscribeFromAllGradientStops();

			if (collection is null)
			{
				return;
			}

			foreach (var stop in collection)
			{
				SubscribeToGradientStop(stop);
			}
		}

		void OnGradientStopPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			Invalidate();
		}

		void Invalidate()
		{
			// Gradient stop changes are not visible to IsCachedPaintValid, so drop the cached Paint.
			_cachedPaint = null;
			CachedPaintStops = null;
			_invalidateGradientBrushRequested.Invoke(this, EventArgs.Empty);
		}
	}
}