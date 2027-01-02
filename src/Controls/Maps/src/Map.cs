using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Maps;
using Microsoft.Maui.Maps.Handlers;

namespace Microsoft.Maui.Controls.Maps
{
	/// <summary>
	/// The Map control is a cross-platform view for displaying and annotating maps.
	/// </summary>
	public partial class Map : View
	{
		/// <summary>Bindable property for <see cref="MapType"/>.</summary>
		[BindableProperty<MapType>]
		public static readonly BindableProperty MapTypeProperty = BindableProperty<MapType>.CreateCompatible(nameof(MapType), typeof(Map), default(MapType));

		/// <summary>Bindable property for <see cref="IsShowingUser"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsShowingUserProperty = BindableProperty<bool>.CreateCompatible(nameof(IsShowingUser), typeof(Map), default(bool));

		/// <summary>Bindable property for <see cref="IsTrafficEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsTrafficEnabledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsTrafficEnabled), typeof(Map), default(bool));

		/// <summary>Bindable property for <see cref="IsScrollEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsScrollEnabledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsScrollEnabled), typeof(Map), true);

		/// <summary>Bindable property for <see cref="IsZoomEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsZoomEnabledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsZoomEnabled), typeof(Map), true);

		/// <summary>Bindable property for <see cref="IsClusteringEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsClusteringEnabledProperty = BindableProperty<bool>.CreateCompatible(nameof(IsClusteringEnabled), typeof(Map), default(bool));

		/// <summary>Bindable property for <see cref="ClusterImageSource"/>.</summary>
		[BindableProperty<ImageSource>]
		public static readonly BindableProperty ClusterImageSourceProperty = BindableProperty<ImageSource?>.CreateCompatible(nameof(ClusterImageSource), typeof(Map), default(ImageSource),
			propertyChanging: (b, o, n) => ((Map)b).OnClusterImageSourceChanging(o),
			propertyChanged: (b, o, n) => ((Map)b).OnClusterImageSourceChanged(n));

		/// <summary>Bindable property for <see cref="MapStyle"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty MapStyleProperty = BindableProperty<string?>.CreateCompatible(nameof(MapStyle), typeof(Map), default(string));

		/// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
		[BindableProperty<IEnumerable>]
		public static readonly BindableProperty ItemsSourceProperty = BindableProperty<IEnumerable?>.CreateCompatible(nameof(ItemsSource), typeof(Map), default(IEnumerable),
			propertyChanged: (b, o, n) => ((Map)b).OnItemsSourcePropertyChanged(o, n));

		/// <summary>Bindable property for <see cref="ItemTemplate"/>.</summary>
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty ItemTemplateProperty = BindableProperty<DataTemplate?>.CreateCompatible(nameof(ItemTemplate), typeof(Map), default(DataTemplate),
			propertyChanged: (b, o, n) => ((Map)b).OnItemTemplatePropertyChanged(o, n));

		/// <summary>Bindable property for <see cref="ItemTemplateSelector"/>.</summary>
		[BindableProperty<DataTemplateSelector>]
		public static readonly BindableProperty ItemTemplateSelectorProperty = BindableProperty<DataTemplateSelector?>.CreateCompatible(nameof(ItemTemplateSelector), typeof(Map), default(DataTemplateSelector),
			propertyChanged: (b, o, n) => ((Map)b).OnItemTemplateSelectorPropertyChanged());

		/// <summary>Bindable property for <see cref="Region"/>.</summary>
		[BindableProperty<MapSpan>]
		public static readonly BindableProperty RegionProperty = BindableProperty<MapSpan?>.CreateCompatible(nameof(Region), typeof(Map), null,
			propertyChanged: (b, o, n) => ((Map)b).OnRegionPropertyChanged(n));

		readonly ObservableCollection<Pin> _pins = new();
		readonly Dictionary<Pin, int> _trackedPins = new(PinReferenceComparer.Instance);
		int _pinsBatchDepth;
		readonly ObservableCollection<MapElement> _mapElements;
		MapSpan? _visibleRegion;
		MapSpan? _lastMoveToRegion;
		Location? _lastUserLocation;
		Func<ClusterInfo, ImageSource?>? _clusterImageProvider;
		int _clusterImageVersion;
		WeakNotifyCollectionChangedProxy? _itemsSourceProxy;
		NotifyCollectionChangedEventHandler? _itemsSourceChanged;

		/// <summary>
		/// Initializes a new instance of the <see cref="Map"/> class with a region.
		/// </summary>
		/// <param name="region">The region that should be initially shown by the map.</param>
		public Map(MapSpan region)
		{
			_mapElements = new MapElementCollection(this);
			MoveToRegion(region);
#pragma warning disable CS0618 // Type or member is obsolete
			VerticalOptions = HorizontalOptions = LayoutOptions.FillAndExpand;
#pragma warning restore CS0618 // Type or member is obsolete

			_pins.CollectionChanged += PinsOnCollectionChanged;
			_mapElements.CollectionChanged += MapElementsCollectionChanged;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Map"/> class with a region.
		/// </summary>
		// <remarks>The selected region will default to Maui, Hawaii.</remarks>
		public Map() : this(new MapSpan(new Devices.Sensors.Location(20.793062527, -156.336394697), 0.5, 0.5))
		{
		}

		protected override void OnBindingContextChanged()
		{
			if (ClusterImageSource is not null)
				SetInheritedBindingContext(ClusterImageSource, BindingContext);

			base.OnBindingContextChanged();
		}

		/// <summary>
		/// Gets or sets a value that indicates if scrolling by user input is enabled. Default value is <see langword="true"/>.
		/// This is a bindable property.
		/// </summary>
		public bool IsScrollEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsScrollEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsScrollEnabledProperty, value); }
		}

		/// <summary>
		/// Gets or sets a value that indicates if zooming by user input is enabled. Default value is <see langword="true"/>.
		/// This is a bindable property.
		/// </summary>
		public bool IsZoomEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsZoomEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsZoomEnabledProperty, value); }
		}

		/// <summary>
		/// Gets or sets a value that indicates if the map shows an indicator of the current position of this device. Default value is <see langword="false"/>
		/// This is a bindable property.
		/// </summary>
		/// <remarks>Depending on the platform it is likely that runtime permission(s) need to be requested to determine the current location of the device.</remarks>
		public bool IsShowingUser
		{
			get { return GetValue((BindableProperty<bool>)IsShowingUserProperty); }
			set { SetValue((BindableProperty<bool>)IsShowingUserProperty, value); }
		}

		/// <summary>
		/// Gets or sets a value that indicates if the map shows current traffic information. Default value is <see langword="false"/>.
		/// This is a bindable property.
		/// </summary>
		public bool IsTrafficEnabled
		{
			get => GetValue((BindableProperty<bool>)IsTrafficEnabledProperty);
			set => SetValue((BindableProperty<bool>)IsTrafficEnabledProperty, value);
		}

		/// <summary>
		/// Gets or sets a value that indicates if pin clustering is enabled. Default value is <see langword="false"/>.
		/// This is a bindable property.
		/// </summary>
		/// <remarks>
		/// When enabled, pins that are close together will be grouped into clusters.
		/// As the user zooms in, clusters will expand to show individual pins.
		/// Use <see cref="Pin.ClusteringIdentifier"/> to control which pins cluster together.
		/// </remarks>
		public bool IsClusteringEnabled
		{
			get => GetValue((BindableProperty<bool>)IsClusteringEnabledProperty);
			set => SetValue((BindableProperty<bool>)IsClusteringEnabledProperty, value);
		}

		/// <summary>
		/// Gets or sets a static custom icon used for every cluster marker when clustering is enabled.
		/// Ignored if <see cref="ClusterImageProvider"/> returns a non-null image for a cluster.
		/// When <see langword="null"/> (and no provider image is returned) the default cluster marker is used.
		/// This is a bindable property.
		/// </summary>
		/// <remarks>
		/// No pin count is drawn over the image. Each platform scales it to a marker-sized icon
		/// (Android fits within 100 pixels, iOS within 32 points), matching <see cref="Pin.ImageSource"/>.
		/// Changing this value rebuilds existing cluster markers immediately.
		/// </remarks>
		public ImageSource? ClusterImageSource
		{
			get => GetValue((BindableProperty<ImageSource?>)ClusterImageSourceProperty);
			set => SetValue((BindableProperty<ImageSource?>)ClusterImageSourceProperty, value);
		}

		/// <summary>
		/// Gets or sets a callback that returns a custom icon for a cluster marker, computed from the
		/// supplied <see cref="ClusterInfo"/> (count, clustering identifier, pins, location).
		/// Return <see langword="null"/> to fall back to <see cref="ClusterImageSource"/>, then to the
		/// default cluster marker. Only used when clustering is enabled.
		/// </summary>
		/// <remarks>
		/// The callback returns the complete icon (draw the count yourself if desired). The returned
		/// <see cref="ImageSource"/> is loaded asynchronously by the platform handler, like
		/// <see cref="Pin.ImageSource"/>. Setting this value rebuilds existing cluster markers immediately.
		/// </remarks>
		public Func<ClusterInfo, ImageSource?>? ClusterImageProvider
		{
			get => _clusterImageProvider;
			set
			{
				// Delegate.Equals compares target+method, so re-assigning the same method group
				// (e.g. from OnAppearing on every navigation) short-circuits instead of rebuilding
				// every cluster marker.
				if (Equals(_clusterImageProvider, value))
					return;
				_clusterImageProvider = value;
				OnClusterImageChanged();
			}
		}

		/// <summary>
		/// Gets or sets the style of the map. Default value is <see cref="MapType.Street"/>.
		/// This is a bindable property.
		/// </summary>
		public MapType MapType
		{
			get { return GetValue((BindableProperty<MapType>)MapTypeProperty); }
			set { SetValue((BindableProperty<MapType>)MapTypeProperty, value); }
		}

		/// <summary>
		/// Gets or sets the custom map style as a JSON string.
		/// This is a bindable property.
		/// </summary>
		/// <remarks>
		/// This property is only supported on Android where it accepts a Google Maps style JSON string
		/// generated from the Google Maps Styling Wizard (https://mapstyle.withgoogle.com/).
		/// On iOS, MacCatalyst, and Windows this property has no effect as the native map controls
		/// do not support custom JSON styling.
		/// Set to <see langword="null"/> to revert to the default map style.
		/// </remarks>
		[System.Runtime.Versioning.UnsupportedOSPlatform("ios")]
		[System.Runtime.Versioning.UnsupportedOSPlatform("maccatalyst")]
		[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
		public string? MapStyle
		{
			get { return GetValue((BindableProperty<string?>)MapStyleProperty); }
			set { SetValue((BindableProperty<string?>)MapStyleProperty, value); }
		}

		/// <summary>
		/// Gets the pins currently added to this map.
		/// </summary>
		public IList<Pin> Pins
		{
			get { return _pins; }
		}

		/// <summary>
		/// Gets or sets the object that represents the collection of pins that should be shown on the map.
		/// This is a bindable property.
		/// </summary>
		public IEnumerable ItemsSource
		{
			get { return GetValue((BindableProperty<IEnumerable>)ItemsSourceProperty); }
			set { SetValue((BindableProperty<IEnumerable?>)ItemsSourceProperty, value); }
		}

		/// <summary>
		/// Gets or sets the template that is to be applied to each object in <see cref="ItemsSource"/>.
		/// This is a bindable property.
		/// </summary>
		public DataTemplate ItemTemplate
		{
			get { return GetValue((BindableProperty<DataTemplate>)ItemTemplateProperty); }
			set { SetValue((BindableProperty<DataTemplate?>)ItemTemplateProperty, value); }
		}

		/// <summary>
		/// Gets or sets the object that selects the template that is to be applied to each object in <see cref="ItemsSource"/>.
		/// This is a bindable property.
		/// </summary>
		public DataTemplateSelector ItemTemplateSelector
		{
			get { return GetValue((BindableProperty<DataTemplateSelector>)ItemTemplateSelectorProperty); }
			set { SetValue((BindableProperty<DataTemplateSelector?>)ItemTemplateSelectorProperty, value); }
		}

		/// <summary>
		/// Gets or sets the region displayed by the map. Setting this property moves the map to the specified region.
		/// This is a bindable property.
		/// </summary>
		public MapSpan? Region
		{
			get { return GetValue((BindableProperty<MapSpan?>)RegionProperty); }
			set { SetValue((BindableProperty<MapSpan?>)RegionProperty, value); }
		}

		/// <summary>
		/// Gets the elements (pins, polygons, polylines, etc.) currently added to this map.
		/// </summary>
		public IList<MapElement> MapElements => _mapElements;

		/// <summary>
		/// Occurs when the user clicks/taps on the map control.
		/// </summary>
		public event EventHandler<MapClickedEventArgs>? MapClicked;

		/// <summary>
		/// Occurs when a pin cluster is clicked/tapped.
		/// </summary>
		/// <remarks>
		/// This event only fires when <see cref="IsClusteringEnabled"/> is set to true.
		/// The event provides information about the cluster including the pins it contains.
		/// </remarks>
		public event EventHandler<ClusterClickedEventArgs>? ClusterClicked;

		/// <summary>
		/// Occurs when the user long-presses/holds on the map control.
		/// </summary>
		public event EventHandler<MapClickedEventArgs>? MapLongClicked;

		/// <summary>
		/// Occurs when the user's location is updated on the map.
		/// </summary>
		/// <remarks>
		/// This event fires when the platform map handler reports a location update.
		/// The handler only sends updates when <see cref="IsShowingUser"/> is set to true
		/// and location permissions have been granted.
		/// </remarks>
		public event EventHandler<UserLocationChangedEventArgs>? UserLocationChanged;

		/// <summary>
		/// Gets the last known user location from the map, or null if not available.
		/// </summary>
		/// <remarks>
		/// This property requires <see cref="IsShowingUser"/> to be set to true
		/// and location permissions to be granted. The location is updated as the
		/// user moves and the map receives location updates.
		/// </remarks>
		public Location? LastUserLocation => _lastUserLocation;

		/// <summary>
		/// Gets the currently visible region of the map.
		/// </summary>
		public MapSpan? VisibleRegion
		{
			get { return _visibleRegion; }
		}

		/// <summary>
		/// Returns an enumarator of all the pins that are currently added to the map.
		/// </summary>
		/// <returns>An instance of <see cref="IEnumerator{IMapPin}"/>.</returns>
		public IEnumerator<IMapPin> GetEnumerator()
		{
			return _pins.GetEnumerator();
		}

		/// <summary>
		/// Adjusts the viewport of the map control to view the specified region.
		/// </summary>
		/// <param name="mapSpan">A <see cref="MapSpan"/> object containing details on what region should be shown.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="mapSpan"/> is <see langword="null"/>.</exception>
		public void MoveToRegion(MapSpan mapSpan) => MoveToRegion(mapSpan, true);

		/// <summary>
		/// Adjusts the viewport of the map control to view the specified region, with control over animation.
		/// </summary>
		/// <param name="mapSpan">A <see cref="MapSpan"/> object containing details on what region should be shown.</param>
		/// <param name="animated">Whether the transition should be animated.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="mapSpan"/> is <see langword="null"/>.</exception>
		public void MoveToRegion(MapSpan mapSpan, bool animated)
		{
			if (mapSpan is null)
			{
				throw new ArgumentNullException(nameof(mapSpan));
			}

			_lastMoveToRegion = mapSpan;
			Handler?.Invoke(nameof(IMap.MoveToRegion), new MoveToRegionRequest(_lastMoveToRegion, animated));
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}

		void SetVisibleRegion(MapSpan? visibleRegion)
		{
			if (visibleRegion is null)
			{
				throw new ArgumentNullException(nameof(visibleRegion));
			}

			if (_visibleRegion == visibleRegion)
			{
				return;
			}

			OnPropertyChanging(nameof(VisibleRegion));
			_visibleRegion = visibleRegion;
			OnPropertyChanged(nameof(VisibleRegion));
		}

		void OnRegionPropertyChanged(MapSpan? newRegion)
		{
			if (newRegion is not null)
			{
				MoveToRegion(newRegion);
			}
		}

		void OnClusterImageSourceChanging(ImageSource? oldSource)
		{
			if (oldSource is null)
				return;

			CancelOldClusterImageSource(oldSource);
			oldSource.SourceChanged -= OnClusterImageSourceSourceChanged;
			oldSource.Parent = null;
			SetInheritedBindingContext(oldSource, null);
		}

		void OnClusterImageSourceChanged(ImageSource? newSource)
		{
			if (newSource is not null)
			{
				newSource.SourceChanged += OnClusterImageSourceSourceChanged;
				newSource.Parent = this;
				SetInheritedBindingContext(newSource, BindingContext);
			}

			OnClusterImageChanged();
		}

		void OnClusterImageSourceSourceChanged(object? sender, EventArgs e) => OnClusterImageChanged();

		async void CancelOldClusterImageSource(ImageSource oldSource)
		{
			try
			{
				await oldSource.Cancel();
			}
			catch (ObjectDisposedException)
			{
			}
		}

		// Rebuild pins/clusters so a changed ClusterImageSource/ClusterImageProvider is reflected
		// immediately, instead of waiting for the next unrelated recluster (e.g. a zoom).
		void OnClusterImageChanged()
		{
			unchecked
			{
				_clusterImageVersion++;
			}

			// Cluster images are only consumed while clustering is on; enabling clustering later
			// re-runs the pins mapper anyway (MapIsClusteringEnabled calls MapPins on both
			// platforms), so nothing is lost by skipping the rebuild here.
			if (!IsClusteringEnabled)
				return;

			Handler?.UpdateValue(nameof(IMap.Pins));
		}

		void PinsOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			if (e.NewItems is not null && e.NewItems.Cast<Pin>().Any(pin => pin.Label is null))
			{
				throw new ArgumentException("Pin must have a Label to be added to a map");
			}

			if (e.NewItems is not null)
			{
				foreach (Pin pin in e.NewItems)
				{
					_trackedPins.TryGetValue(pin, out int count);
					_trackedPins[pin] = count + 1;
					pin.Parent = this;
				}
			}

			if (e.OldItems is not null)
			{
				foreach (Pin pin in e.OldItems)
				{
					if (_trackedPins.TryGetValue(pin, out int count))
					{
						if (count == 1)
						{
							_trackedPins.Remove(pin);
							if (ReferenceEquals(pin.Parent, this))
							{
								pin.Parent = null;
							}
						}
						else
						{
							_trackedPins[pin] = count - 1;
						}
					}
				}
			}

			if (e.Action == NotifyCollectionChangedAction.Reset)
			{
				var trackedPins = _trackedPins.Keys.ToArray();
				_trackedPins.Clear();

				foreach (Pin pin in trackedPins)
				{
					if (!_trackedPins.ContainsKey(pin) && ReferenceEquals(pin.Parent, this))
					{
						pin.Parent = null;
					}
				}
			}

			if (_pinsBatchDepth == 0)
			{
				Handler?.UpdateValue(nameof(IMap.Pins));
			}
		}

		sealed class PinReferenceComparer : IEqualityComparer<Pin>
		{
			public static readonly PinReferenceComparer Instance = new();

			public bool Equals(Pin? x, Pin? y) => ReferenceEquals(x, y);

			public int GetHashCode(Pin pin) => RuntimeHelpers.GetHashCode(pin);
		}

		// The pins mapper rebuilds every native marker, so a bulk change that updated it once per pin
		// was quadratic: building pins from an ItemsSource of 1000 items froze the UI for about a minute.
		// The pins collection still raises its events; the handler is updated once, at the end.
		void BatchPinChanges(Action change)
		{
			_pinsBatchDepth++;
			try
			{
				change();
			}
			finally
			{
				_pinsBatchDepth--;
				if (_pinsBatchDepth == 0)
				{
					Handler?.UpdateValue(nameof(IMap.Pins));
				}
			}
		}

		void MapElementsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			// Append only the new overlays; other changes rebuild to preserve native drawing order.
			if (e.Action == NotifyCollectionChangedAction.Add &&
				e.NewItems is { } newItems &&
				e.NewStartingIndex == _mapElements.Count - newItems.Count &&
				Handler is MapHandler mapHandler)
			{
				mapHandler.UpdateMapElements(newItems);
			}
			else
			{
				Handler?.UpdateValue(nameof(IMap.Elements));
			}
			if (e.NewItems is not null)
			{
				foreach (MapElement item in e.NewItems)
				{
					item.PropertyChanged += MapElementPropertyChanged;
				}
			}

			if (e.OldItems is not null)
			{
				foreach (MapElement item in e.OldItems)
				{
					item.PropertyChanged -= MapElementPropertyChanged;
				}
			}
		}

		sealed class MapElementCollection(Map owner) : ObservableCollection<MapElement>
		{
			protected override void ClearItems()
			{
				CheckReentrancy();
				// Reset does not include OldItems, so detach while the elements are still available.
				foreach (var item in this)
					item.PropertyChanged -= owner.MapElementPropertyChanged;

				base.ClearItems();
			}
		}

		void MapElementPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (sender is MapElement mapElement)
			{
				var index = MapElements.IndexOf(mapElement);
				// Reset notifications have no OldItems, so cleared elements may still raise events.
				if (index < 0)
					return;

				var args = new Maui.Maps.Handlers.MapElementHandlerUpdate(index, mapElement);
				Handler?.Invoke(nameof(Maui.Maps.Handlers.IMapHandler.UpdateMapElement), args);
			}
		}

		void OnItemsSourcePropertyChanged(IEnumerable? oldItemsSource, IEnumerable? newItemsSource)
		{
			_itemsSourceProxy?.Unsubscribe();

			if (newItemsSource is INotifyCollectionChanged observable)
			{
				if (_itemsSourceProxy is null)
				{
					_itemsSourceProxy = new WeakNotifyCollectionChangedProxy();
					TrackWeakEventProxy(_itemsSourceProxy);
				}
				_itemsSourceChanged ??= OnItemsSourceCollectionChanged;
				_itemsSourceProxy.Subscribe(observable, _itemsSourceChanged);
			}

			RecreatePinItems();
		}

		void OnItemTemplatePropertyChanged(DataTemplate? oldItemTemplate, DataTemplate? newItemTemplate)
		{
			if (newItemTemplate is DataTemplateSelector)
			{
				throw new NotSupportedException(
					$"The {nameof(Map)}.{ItemTemplateProperty.PropertyName} property only supports {nameof(DataTemplate)}." +
					$" Set the {nameof(Map)}.{ItemTemplateSelectorProperty.PropertyName} property instead to use a {nameof(DataTemplateSelector)}");
			}

			RecreatePinItems();
		}

		void OnItemTemplateSelectorPropertyChanged()
		{
			RecreatePinItems();
		}

		void OnItemsSourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			BatchPinChanges(() => e.Apply(
				insert: (item, _, __) => CreatePin(item),
				removeAt: (item, _) => RemovePin(item),
				reset: () => _pins.Clear()));
		}

		void RecreatePinItems()
		{
			BatchPinChanges(() =>
			{
				_pins.Clear();

				if (ItemsSource is null || (ItemTemplate is null && ItemTemplateSelector is null))
				{
					return;
				}

				foreach (object item in ItemsSource)
				{
					CreatePin(item);
				}
			});
		}

		void CreatePin(object newItem)
		{
			DataTemplate? itemTemplate = ItemTemplate;
			if (itemTemplate is null)
			{
				itemTemplate = ItemTemplateSelector?.SelectTemplate(newItem, this);
			}

			if (itemTemplate is null)
			{
				return;
			}

			var pin = (Pin)itemTemplate.CreateContent();
			pin.BindingContext = newItem;
			_pins.Add(pin);
		}

		void RemovePin(object itemToRemove)
		{
			//// Instead of just removing by item (i.e. _pins.Remove(pinToRemove))
			////  we need to remove by index because of how Pin.Equals() works
			for (int i = 0; i < _pins.Count; ++i)
			{
				Pin? pin = _pins[i] as Pin;
				if (pin is not null)
				{
					if (pin.BindingContext?.Equals(itemToRemove) == true)
					{
						_pins.RemoveAt(i);
					}
				}
			}
		}
	}
}