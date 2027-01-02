using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Android.Gms.Common.Apis;
using Android.Gms.Maps;
using Android.Gms.Maps.Model;
using Android.OS;
using Android.Views;
using Java.Lang;
using Java.Util.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Maps.Platform;
using Microsoft.Maui.Platform;
using ABitmap = Android.Graphics.Bitmap;
using ABitmapDrawable = Android.Graphics.Drawables.BitmapDrawable;
using ACanvas = Android.Graphics.Canvas;
using ACircle = Android.Gms.Maps.Model.Circle;
using ADrawable = Android.Graphics.Drawables.Drawable;
using APaint = Android.Graphics.Paint;
using APolygon = Android.Gms.Maps.Model.Polygon;
using APolyline = Android.Gms.Maps.Model.Polyline;
using ARect = Android.Graphics.Rect;
using Math = System.Math;

namespace Microsoft.Maui.Maps.Handlers
{
	public partial class MapHandler : ViewHandler<IMap, MapView>
	{
		bool _init = true;

		MapCallbackHandler? _mapReady;
		MapSpan? _lastMoveToRegion;
		List<Marker>? _markers;
		IList? _pins;
		List<APolyline>? _polylines;
		List<APolygon>? _polygons;
		List<ACircle>? _circles;
		Dictionary<string, IMapElement>? _trackedMapElements;
		bool _isClusteringEnabled;
		List<MapCluster>? _clusters;
		Dictionary<string, MapCluster>? _clusterMarkers;
		const int IconSize = 100;
		const int MaxIconCacheSize = 64;

		// Two caches, not one: a ClusterImageVersion bump must not drop the pin icons, and pin
		// traffic past the capacity must not evict the cluster entries on every pass. The cost is
		// that a pin and a cluster naming the same image decode twice.
		readonly IconCache<BitmapDescriptor> _pinIconCache = new(MaxIconCacheSize);
		readonly IconCache<BitmapDescriptor> _clusterIconCache = new(MaxIconCacheSize);
		WeakReference<IMap>? _clusterImageOwner;
		int _clusterImageVersion = int.MinValue;

		CancellationTokenSource? _addPinsCts;

		// Pins subscribed to PropertyChanged; tracked so DisconnectPins can unsubscribe pins already
		// removed from VirtualView.Pins (the live collection no longer lists them). Uses reference
		// equality because Pin.Equals/GetHashCode are value-based over mutable properties, which would
		// otherwise collapse distinct-but-equal pins into a single tracked entry.
		readonly HashSet<INotifyPropertyChanged> _subscribedPins = new(ReferenceEqualityComparer.Instance);
		readonly Dictionary<IMapPin, long> _pinImageSourceVersions = new(ReferenceEqualityComparer.Instance);

		public GoogleMap? Map { get; private set; }

		static Bundle? s_bundle;

		public static Bundle? Bundle
		{
			set { s_bundle = value; }
		}

		protected override void ConnectHandler(MapView platformView)
		{
			base.ConnectHandler(platformView);
			_mapReady = new MapCallbackHandler(this);
			platformView.GetMapAsync(_mapReady);
			platformView.LayoutChange += MapViewLayoutChange;
		}

		protected override void DisconnectHandler(MapView platformView)
		{
			_addPinsCts?.Cancel();
			_addPinsCts?.Dispose();
			_addPinsCts = null;

			DisconnectPins();

			base.DisconnectHandler(platformView);
			platformView.LayoutChange -= MapViewLayoutChange;

			var map = Map;
			Map = null;

			if (map != null)
			{
				try
				{
					map.MyLocationEnabled = false;
				}
				catch (Java.Lang.SecurityException)
				{
					// Location permission may have been revoked after the layer was enabled.
				}

				map.TrafficEnabled = false;
				map.SetOnCameraMoveListener(null);
				map.SetOnCameraIdleListener(null);
				map.SetOnPolygonClickListener(null);
				map.SetOnCircleClickListener(null);
				map.SetOnPolylineClickListener(null);
				map.MarkerClick -= OnMarkerClick;
				map.InfoWindowClick -= OnInfoWindowClick;
				map.MapClick -= OnMapClick;
				map.MapLongClick -= OnMapLongClick;
				map.MyLocationChange -= OnMyLocationChange;
			}

			_mapReady?.Dispose();
			_mapReady = null;

			if (_trackedMapElements != null)
			{
				foreach (var element in _trackedMapElements.Values)
					element.MapElementId = null;

				_trackedMapElements = null;
			}

			_markers = null;
			_pins = null;
			_polylines = null;
			_polygons = null;
			_circles = null;
			_clusters?.Clear();
			_clusterMarkers?.Clear();
			_pinIconCache.Clear();
			_clusterIconCache.Clear();
			_clusterImageOwner = null;
			_clusterImageVersion = int.MinValue;
			_init = true;

			platformView.OnPause();
			platformView.OnStop();
			platformView.OnDestroy();
		}

		protected override MapView CreatePlatformView()
		{
			MapView mapView = new MapView(Context);
			mapView.OnCreate(s_bundle);
			mapView.OnStart();
			mapView.OnResume();
			return mapView;
		}

		public static void MapMapType(IMapHandler handler, IMap map)
		{
			GoogleMap? googleMap = handler?.Map;
			googleMap?.UpdateMapType(map);
		}

		public static void MapIsShowingUser(IMapHandler handler, IMap map)
		{
			GoogleMap? googleMap = handler?.Map;
			googleMap?.UpdateIsShowingUser(map, handler?.MauiContext);
		}

		public static void MapIsScrollEnabled(IMapHandler handler, IMap map)
		{
			GoogleMap? googleMap = handler?.Map;
			googleMap?.UpdateIsScrollEnabled(map);
		}

		public static void MapIsTrafficEnabled(IMapHandler handler, IMap map)
		{
			GoogleMap? googleMap = handler?.Map;
			googleMap?.UpdateIsTrafficEnabled(map);
		}

		public static void MapIsZoomEnabled(IMapHandler handler, IMap map)
		{
			GoogleMap? googleMap = handler?.Map;
			googleMap?.UpdateIsZoomEnabled(map);
		}

		public static void MapIsClusteringEnabled(IMapHandler handler, IMap map)
		{
			if (handler is MapHandler mapHandler)
			{
				mapHandler._isClusteringEnabled = map.IsClusteringEnabled;
				if (!map.IsClusteringEnabled)
				{
					mapHandler._clusters?.Clear();
					mapHandler._clusterMarkers?.Clear();
				}
				// Re-add pins to apply clustering changes
				MapPins(handler, map);
			}
		}

		public static void MapMapStyle(IMapHandler handler, IMap map)
		{
			GoogleMap? googleMap = handler?.Map;
			googleMap?.UpdateMapStyle(map);
		}

		public static void MapMoveToRegion(IMapHandler handler, IMap map, object? arg)
		{
			if (arg is MoveToRegionRequest request && request.Region != null)
			{
				(handler as MapHandler)?.MoveToRegion(request.Region, request.Animated);
			}
			else if (arg is MapSpan newRegion)
			{
				(handler as MapHandler)?.MoveToRegion(newRegion, true);
			}
		}

		public void UpdateMapElement(IMapElement element)
		{
			switch (element)
			{
				case IGeoPathMapElement polyline:
					{
						if (element is IFilledMapElement polygon)
						{
							PolygonOnPropertyChanged(polyline);
						}
						else
						{
							PolylineOnPropertyChanged(polyline);
						}
						break;
					}
				case ICircleMapElement circle:
					{
						CircleOnPropertyChanged(circle);
						break;
					}
			}
		}

		void PolygonOnPropertyChanged(IGeoPathMapElement mauiPolygon)
		{
			var nativePolygon = GetNativePolygon(mauiPolygon);

			if (nativePolygon == null)
				return;

			if (mauiPolygon.Stroke is SolidPaint solidPaint)
				nativePolygon.StrokeColor = solidPaint.Color.AsColor();

			if ((mauiPolygon as IFilledMapElement)?.Fill is SolidPaint solidFillPaint)
				nativePolygon.FillColor = solidFillPaint.Color.AsColor();

			nativePolygon.StrokeWidth = (float)mauiPolygon.StrokeThickness;
			nativePolygon.Points = ToLatLngList(mauiPolygon);

			if (mauiPolygon is IMapElement mapElement)
			{
				nativePolygon.Visible = mapElement.IsVisible;
				nativePolygon.ZIndex = mapElement.ZIndex;
			}
		}

		static List<LatLng> ToLatLngList(IGeoPathMapElement geoPath)
		{
			var points = new List<LatLng>(geoPath.Count);
			for (int i = 0; i < geoPath.Count; i++)
			{
				var position = geoPath[i];
				points.Add(new LatLng(position.Latitude, position.Longitude));
			}

			return points;
		}

		void PolylineOnPropertyChanged(IGeoPathMapElement mauiPolyline)
		{
			var nativePolyline = GetNativePolyline(mauiPolyline);

			if (nativePolyline == null)
				return;

			if (mauiPolyline.Stroke is SolidPaint solidPaint)
				nativePolyline.Color = solidPaint.Color.AsColor();

			nativePolyline.Width = (float)mauiPolyline.StrokeThickness;
			nativePolyline.Points = ToLatLngList(mauiPolyline);

			if (mauiPolyline is IMapElement mapElement)
			{
				nativePolyline.Visible = mapElement.IsVisible;
				nativePolyline.ZIndex = mapElement.ZIndex;
			}
		}


		void CircleOnPropertyChanged(ICircleMapElement mauiCircle)
		{
			var nativeCircle = GetNativeCircle(mauiCircle);

			if (nativeCircle == null)
			{
				return;
			}

			if (mauiCircle.Stroke is SolidPaint solidPaint)
			{
				nativeCircle.StrokeColor = solidPaint.Color.AsColor();
			}

			if (mauiCircle.Fill is SolidPaint solidFillPaint)
			{
				nativeCircle.FillColor = solidFillPaint.Color.AsColor();
			}

			nativeCircle.Center = new LatLng(mauiCircle.Center.Latitude, mauiCircle.Center.Longitude);
			nativeCircle.Radius = mauiCircle.Radius.Meters;
			nativeCircle.StrokeWidth = (float)mauiCircle.StrokeThickness;

			if (mauiCircle is IMapElement mapElement)
			{
				nativeCircle.Visible = mapElement.IsVisible;
				nativeCircle.ZIndex = mapElement.ZIndex;
			}
		}

		protected APolyline? GetNativePolyline(IGeoPathMapElement polyline)
		{
			APolyline? targetPolyline = null;

			if (_polylines != null && polyline.MapElementId is string)
			{
				for (int i = 0; i < _polylines.Count; i++)
				{
					var native = _polylines[i];
					if (native.Id == (string)polyline.MapElementId)
					{
						targetPolyline = native;
						break;
					}
				}
			}

			return targetPolyline;
		}

		protected ACircle? GetNativeCircle(ICircleMapElement circle)
		{
			ACircle? targetCircle = null;

			if (_circles != null && circle.MapElementId is string)
			{
				for (int i = 0; i < _circles.Count; i++)
				{
					var native = _circles[i];
					if (native.Id == (string)circle.MapElementId)
					{
						targetCircle = native;
						break;
					}
				}
			}

			return targetCircle;
		}

		protected APolygon? GetNativePolygon(IGeoPathMapElement polygon)
		{
			APolygon? targetPolygon = null;

			if (_polygons != null && polygon.MapElementId is string)
			{
				for (int i = 0; i < _polygons.Count; i++)
				{
					var native = _polygons[i];
					if (native.Id == (string)polygon.MapElementId)
					{
						targetPolygon = native;
						break;
					}
				}
			}

			return targetPolygon;
		}

		public static void MapPins(IMapHandler handler, IMap map)
		{
			if (handler is MapHandler mapHandler)
			{
				mapHandler.UpdateClusterImageVersion(map);
				mapHandler.DisconnectPins();

				if (mapHandler._markers != null)
				{
					for (int i = 0; i < mapHandler._markers.Count; i++)
					{
						mapHandler._markers[i].Remove();
					}

					mapHandler._markers = null;
				}

				mapHandler.AddPins((IList)map.Pins);
			}
		}

		public static void MapElements(IMapHandler handler, IMap map)
		{
			(handler as MapHandler)?.ClearMapElements();
			(handler as MapHandler)?.AddMapElements((IList)map.Elements);
		}

		void UpdateClusterImageVersion(IMap map)
		{
			var version = map is IMapClusterImageProvider imageProvider
				? imageProvider.ClusterImageVersion
				: int.MinValue;
			var sameOwner = _clusterImageOwner?.TryGetTarget(out var owner) == true && ReferenceEquals(owner, map);

			if (sameOwner && _clusterImageVersion == version)
				return;

			_clusterImageOwner = new WeakReference<IMap>(map);
			_clusterImageVersion = version;
			// Cluster entries only: a version bump says nothing about the pins' own ImageSources.
			_clusterIconCache.Clear();
		}

		/// <summary>
		/// Clusters pins based on their proximity using a simple grid-based algorithm.
		/// </summary>
		List<MapCluster> CreateClusters(IList<IMapPin> pins, float zoom)
		{
			var clusters = new List<MapCluster>();
			if (pins == null || pins.Count == 0)
				return clusters;

			// Cluster radius in degrees, adjusted based on zoom level
			// At zoom 0 (world view), cluster radius is large
			// At zoom 21 (street level), cluster radius is tiny
			// The divisor controls how aggressively pins cluster - smaller = less clustering
			// 50 pixels on screen ≈ cluster if pins would overlap at this zoom
			// Base cluster radius in approximate screen pixels at zoom 0.
			// Pins whose projected positions fall within this radius are clustered.
			const double clusterRadiusBasePixels = 50.0;
			double clusterRadius = clusterRadiusBasePixels / Math.Pow(2, zoom);

			// Group pins by their clustering identifier
			var pinsByIdentifier = new Dictionary<string, List<IMapPin>>();
			foreach (var pin in pins)
			{
				var identifier = pin.ClusteringIdentifier ?? "maui_default_cluster";
				if (!pinsByIdentifier.ContainsKey(identifier))
					pinsByIdentifier[identifier] = new List<IMapPin>();
				pinsByIdentifier[identifier].Add(pin);
			}

			// Create clusters for each group
			foreach (var group in pinsByIdentifier.Values)
			{
				var remaining = new List<IMapPin>(group);

				while (remaining.Count > 0)
				{
					var seed = remaining[0];
					remaining.RemoveAt(0);

					var cluster = new MapCluster(seed.Location.Latitude, seed.Location.Longitude);
					cluster.Pins.Add(seed);

					// Find all pins within radius
					for (int i = remaining.Count - 1; i >= 0; i--)
					{
						var pin = remaining[i];
						var deltaLat = pin.Location.Latitude - cluster.CenterLatitude;
						var deltaLng = pin.Location.Longitude - cluster.CenterLongitude;
						var centerLatRad = cluster.CenterLatitude * (Math.PI / 180.0);
						var adjustedDeltaLng = deltaLng * Math.Cos(centerLatRad);
						var distance = Math.Sqrt(
							deltaLat * deltaLat +
							adjustedDeltaLng * adjustedDeltaLng);

						if (distance <= clusterRadius)
						{
							cluster.Pins.Add(pin);
							remaining.RemoveAt(i);

							// Update cluster center to be the centroid
							double sumLat = 0, sumLng = 0;
							foreach (var p in cluster.Pins)
							{
								sumLat += p.Location.Latitude;
								sumLng += p.Location.Longitude;
							}
							cluster.CenterLatitude = sumLat / cluster.Pins.Count;
							cluster.CenterLongitude = sumLng / cluster.Pins.Count;
						}
					}

					clusters.Add(cluster);
				}
			}

			return clusters;
		}

		internal void OnMapReady(GoogleMap map)
		{
			if (map == null)
			{
				return;
			}

			if (((IElementHandler)this).VirtualView is not IMap virtualView || _mapReady == null)
			{
				map.SetOnCameraMoveListener(null);
				return;
			}

			Map = map;

			map.SetOnCameraMoveListener(_mapReady);
			map.SetOnPolygonClickListener(_mapReady);
			map.SetOnCircleClickListener(_mapReady);
			map.SetOnPolylineClickListener(_mapReady);
			map.SetOnCameraIdleListener(_mapReady);

			map.MarkerClick += OnMarkerClick;
			map.InfoWindowClick += OnInfoWindowClick;
			map.MapClick += OnMapClick;
			map.MapLongClick += OnMapLongClick;

			map.MyLocationChange += OnMyLocationChange;

			map.UpdateMapType(virtualView);
			map.UpdateIsShowingUser(virtualView, MauiContext);
			map.UpdateIsScrollEnabled(virtualView);
			map.UpdateIsTrafficEnabled(virtualView);
			map.UpdateIsZoomEnabled(virtualView);
			map.UpdateMapStyle(virtualView);

			InitialUpdate();
			UpdateValue(nameof(IMap.Elements));
		}

		/// <summary>
		/// Recalculates clusters based on current zoom level.
		/// Called when camera becomes idle after zooming.
		/// </summary>
		internal void ReclusterPins()
		{
			if (!_isClusteringEnabled || Map == null || VirtualView == null)
				return;

			// Clear existing markers
			if (_markers != null)
			{
				for (int i = 0; i < _markers.Count; i++)
					_markers[i].Remove();
				_markers = null;
			}
			_clusterMarkers?.Clear();

			// Re-add pins to trigger reclustering at new zoom level
			AddPins((IList)VirtualView.Pins);
		}

		internal void UpdateVisibleRegion()
		{
			var map = Map;
			if (map == null ||
				((IElementHandler)this).VirtualView is not IMap virtualView ||
				((IElementHandler)this).PlatformView is not MapView platformView)
				return;

			using var cameraPosition = map.CameraPosition;
			using var pos = cameraPosition.Target;
			using var projection = map.Projection;
			int width = platformView.Width;
			int height = platformView.Height;
			using var point = new global::Android.Graphics.Point(0, 0);
			using var ul = projection.FromScreenLocation(point);
			point.Set(width, 0);
			using var ur = projection.FromScreenLocation(point);
			point.Set(0, height);
			using var ll = projection.FromScreenLocation(point);
			point.Set(width, height);
			using var lr = projection.FromScreenLocation(point);
			double dlat = Math.Max(Math.Abs(ul.Latitude - lr.Latitude), Math.Abs(ur.Latitude - ll.Latitude));
			double dlong = Math.Max(Math.Abs(ul.Longitude - lr.Longitude), Math.Abs(ur.Longitude - ll.Longitude));
			virtualView.VisibleRegion = new MapSpan(new Devices.Sensors.Location(pos.Latitude, pos.Longitude), dlat, dlong);
		}

		void MapViewLayoutChange(object? sender, View.LayoutChangeEventArgs e)
		{
			InitialUpdate();
		}

		void InitialUpdate()
		{
			if (Map == null || ((IElementHandler)this).VirtualView is not IMap virtualView)
				return;

			if (_init && _lastMoveToRegion != null)
			{
				MoveToRegion(_lastMoveToRegion, false);
				if (_pins != null)
					AddPins(_pins);
				_init = false;
			}

			UpdateVisibleRegion();
		}

		void MoveToRegion(MapSpan span, bool animate)
		{
			_lastMoveToRegion = span;
			if (Map == null)
				return;

			var ne = new LatLng(span.Center.Latitude + span.LatitudeDegrees / 2,
				span.Center.Longitude + span.LongitudeDegrees / 2);
			var sw = new LatLng(span.Center.Latitude - span.LatitudeDegrees / 2,
				span.Center.Longitude - span.LongitudeDegrees / 2);
			CameraUpdate update = CameraUpdateFactory.NewLatLngBounds(new LatLngBounds(sw, ne), 0);

			try
			{
				if (animate)
				{
					Map.AnimateCamera(update);
				}
				else
				{
					Map.MoveCamera(update);
				}
			}
			catch (IllegalStateException exc)
			{
				MauiContext?.Services.GetService<ILogger<MapHandler>>()?.LogWarning(exc, $"MoveToRegion exception");
			}
		}

		void OnMarkerClick(object? sender, GoogleMap.MarkerClickEventArgs e)
		{
			// Check if this is a cluster marker
			if (_clusterMarkers != null && _clusterMarkers.TryGetValue(e.Marker.Id, out var cluster))
			{
				var location = new Devices.Sensors.Location(cluster.CenterLatitude, cluster.CenterLongitude);
				bool handled = VirtualView?.ClusterClicked(cluster.Pins, location) ?? false;

				if (!handled && Map != null)
				{
					// Default behavior: zoom in to show cluster pins
					var builder = new LatLngBounds.Builder();
					foreach (var clusterPin in cluster.Pins)
					{
						builder.Include(new LatLng(clusterPin.Location.Latitude, clusterPin.Location.Longitude));
					}

					try
					{
						var bounds = builder.Build();
						var update = CameraUpdateFactory.NewLatLngBounds(bounds, 100);
						Map.AnimateCamera(update);
					}
					catch (IllegalStateException)
					{
						// Bounds couldn't be built
					}
				}

				e.Handled = true;
				return;
			}

			var pin = GetPinForMarker(e.Marker);

			if (pin == null)
			{
				return;
			}

			// Setting e.Handled = true will prevent the info window from being presented
			// SendMarkerClick() returns the value of PinClickedEventArgs.HideInfoWindow
			bool markerHandled = pin.SendMarkerClick();
			e.Handled = markerHandled;
		}

		void OnInfoWindowClick(object? sender, GoogleMap.InfoWindowClickEventArgs e)
		{
			var marker = e.Marker;

			// Cluster markers don't have info windows
			if (_clusterMarkers != null && _clusterMarkers.ContainsKey(marker.Id))
				return;

			var pin = GetPinForMarker(marker);

			if (pin == null)
			{
				return;
			}

			pin.SendMarkerClick();

			// SendInfoWindowClick() returns the value of PinClickedEventArgs.HideInfoWindow
			bool hideInfoWindow = pin.SendInfoWindowClick();
			if (hideInfoWindow)
			{
				marker.HideInfoWindow();
			}
		}

		void OnMapClick(object? sender, GoogleMap.MapClickEventArgs e)
		{
			if (((IElementHandler)this).VirtualView is IMap virtualView)
				virtualView.Clicked(new Devices.Sensors.Location(e.Point.Latitude, e.Point.Longitude));
		}

		void OnMapLongClick(object? sender, GoogleMap.MapLongClickEventArgs e) =>
			VirtualView.LongClicked(new Devices.Sensors.Location(e.Point.Latitude, e.Point.Longitude));

		void OnMyLocationChange(object? sender, GoogleMap.MyLocationChangeEventArgs e)
		{
			if (e.Location != null && VirtualView != null)
			{
				VirtualView.UserLocationUpdated(new Devices.Sensors.Location(e.Location.Latitude, e.Location.Longitude));
			}
		}

		void AddPins(IList pins)
		{
			//Mapper could be called before we have a Map ready
			_pins = pins;
			if (Map == null || MauiContext == null)
				return;

			// Cancel any previously running pin additions to avoid stale markers
			_addPinsCts?.Cancel();
			_addPinsCts?.Dispose();
			_addPinsCts = new CancellationTokenSource();
			var ct = _addPinsCts.Token;

			if (_markers == null)
				_markers = new List<Marker>();

			if (_clusterMarkers == null)
				_clusterMarkers = new Dictionary<string, MapCluster>();
			else
				_clusterMarkers.Clear();

			// Convert to IMapPin list
			var mapPins = new List<IMapPin>();
			foreach (var p in pins)
			{
				mapPins.Add((IMapPin)p);
			}

			// When clustering is enabled, create clusters
			if (_isClusteringEnabled && mapPins.Count > 0)
			{
				float zoom = Map.CameraPosition?.Zoom ?? 10f;
				_clusters = CreateClusters(mapPins, zoom);

				foreach (var cluster in _clusters)
				{
					if (cluster.Pins.Count == 1)
					{
						// Single pin - add as regular marker
						AddRegularPin(cluster.Pins[0], ct);
					}
					else
					{
						// Multiple pins - create a cluster marker (custom image if provided, else default bubble).
						AddClusterMarkerAsync(cluster, ct).FireAndForget(this);
					}
				}

				_pins = null;
				return;
			}

			// Normal non-clustered pins
			foreach (var p in pins)
			{
				AddRegularPin((IMapPin)p, ct);
			}
			_pins = null;
		}

		void AddRegularPin(IMapPin pin, CancellationToken ct)
		{
			if (pin is INotifyPropertyChanged observable)
			{
				// -= before += because ReclusterPins re-runs AddPins on zoom without DisconnectPins.
				observable.PropertyChanged -= PinOnPropertyChanged;
				observable.PropertyChanged += PinOnPropertyChanged;
				_subscribedPins.Add(observable);
			}

			AddPinAsync(pin, ct).FireAndForget(this);
		}

		void PinOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (sender is not IMapPin pin)
			{
				return;
			}

			if (e.PropertyName == nameof(IMapPin.ImageSource))
			{
				_pinImageSourceVersions.TryGetValue(pin, out var version);
				_pinImageSourceVersions[pin] = version + 1;
			}

			if (_markers == null)
			{
				return;
			}

			Marker? marker = null;
			if (pin.MarkerId is string markerId)
			{
				for (int i = 0; i < _markers.Count; i++)
				{
					if (_markers[i].Id == markerId)
					{
						marker = _markers[i];
						break;
					}
				}
			}

			if (marker is null)
			{
				return;
			}

			switch (e.PropertyName)
			{
				case nameof(IMapPin.Location):
					if (pin.Location != null)
					{
						marker.Position = new LatLng(pin.Location.Latitude, pin.Location.Longitude);
					}

					break;
				case nameof(IMapPin.Label):
					marker.Title = pin.Label;
					break;
				case nameof(IMapPin.Address):
					marker.Snippet = pin.Address;
					break;
				case nameof(IMapPin.ImageSource):
					UpdatePinImageSourceAsync(pin, marker, _addPinsCts?.Token ?? CancellationToken.None).FireAndForget(this);
					break;
			}
		}

		void DisconnectPins()
		{
			// Unsubscribe every pin we actually subscribed to, including ones already removed from
			// VirtualView.Pins, so a removed-but-subscribed pin can no longer keep this handler alive.
			foreach (var observable in _subscribedPins)
				observable.PropertyChanged -= PinOnPropertyChanged;
			_subscribedPins.Clear();
			_pinImageSourceVersions.Clear();

			if (VirtualView == null)
				return;

			for (int i = 0; i < VirtualView.Pins.Count; i++)
			{
				VirtualView.Pins[i]?.Handler?.DisconnectHandler();
			}
		}

		BitmapDescriptor? CreateClusterIcon(int count)
		{
			try
			{
				int size = IconSize;
				var bitmap = ABitmap.CreateBitmap(size, size, ABitmap.Config.Argb8888!);
				if (bitmap == null)
					return null;

				using var canvas = new ACanvas(bitmap);
				using var paint = new APaint();

				// Draw circle background
				paint.AntiAlias = true;
				paint.SetARGB(255, 66, 133, 244); // Google blue
				canvas.DrawCircle(size / 2f, size / 2f, size / 2f - 2, paint);

				// Draw border
				paint.SetStyle(APaint.Style.Stroke);
				paint.StrokeWidth = 4;
				paint.SetARGB(255, 255, 255, 255); // White border
				canvas.DrawCircle(size / 2f, size / 2f, size / 2f - 4, paint);

				// Draw text
				paint.SetStyle(APaint.Style.Fill);
				paint.SetARGB(255, 255, 255, 255); // White text
				paint.TextSize = count > 99 ? 28 : 36;
				paint.TextAlign = APaint.Align.Center;

				var text = count > 99 ? "99+" : count.ToString();
				var textBounds = new ARect();
				paint.GetTextBounds(text, 0, text.Length, textBounds);

				float x = size / 2f;
				float y = size / 2f + textBounds.Height() / 2f;
				canvas.DrawText(text, x, y, paint);

				return BitmapDescriptorFactory.FromBitmap(bitmap);
			}
			catch
			{
				return null;
			}
		}

		async Task AddPinAsync(IMapPin pin, CancellationToken ct)
		{
			if (Map == null || MauiContext == null)
				return;

			var pinHandler = pin.ToHandler(MauiContext);
			if (pinHandler is not IMapPinHandler iMapPinHandler)
				return;

			var markerOptions = iMapPinHandler.PlatformView;

			// Captured before the await: if ImageSource changes while the load is running, the write
			// below has to be dropped rather than publish a marker with the older icon.
			var requestedSource = pin.ImageSource;
			var requestedVersion = GetPinImageSourceVersion(pin);

			if (requestedSource is null)
			{
				// The MarkerOptions are reused, so a cleared ImageSource has to take the previous
				// icon off them - null is Android's "use the default marker".
				markerOptions.SetIcon(null);
			}
			else
			{
				// Clustering re-runs AddPins on every zoom change, so without the cache the icon of
				// every un-clustered pin is decoded and rescaled again on each pass.
				var icon = await GetIconAsync(_pinIconCache, requestedSource, MauiContext, ct);

				// Re-checked after the await: UpdatePinImageSourceAsync can have applied a newer
				// source in the meantime, and it guards its own write the same way. Without this
				// the two writers race and the marker can be published with the older icon while
				// the change notification that would fix it has already been consumed.
				if (icon != null &&
					ReferenceEquals(pin.ImageSource, requestedSource) &&
					requestedVersion == GetPinImageSourceVersion(pin))
				{
					markerOptions.SetIcon(icon);
				}
			}

			// Re-check after async operation since handler may have been disconnected
			if (ct.IsCancellationRequested || Map == null || MauiContext == null)
				return;

			var marker = Map.AddMarker(markerOptions);
			if (marker == null)
			{
				throw new System.Exception("Map.AddMarker returned null");
			}
			// associate pin with marker for later lookup in event handlers
			pin.MarkerId = marker.Id;

			_markers ??= new List<Marker>();
			_markers.Add(marker);

			// A source can change while its first icon is loading, before MarkerId exists and the
			// property-change callback can find the native marker. Catch up after creation.
			if (!ReferenceEquals(pin.ImageSource, requestedSource) ||
				requestedVersion != GetPinImageSourceVersion(pin))
			{
				UpdatePinImageSourceAsync(pin, marker, ct).FireAndForget();
			}
		}

		async Task UpdatePinImageSourceAsync(IMapPin pin, Marker marker, CancellationToken ct)
		{
			var mauiContext = MauiContext;

			if (mauiContext == null || ct.IsCancellationRequested || (pin.MarkerId as string) != marker.Id)
				return;

			// Captured before the await; if ImageSource changes meanwhile, this stale load is dropped.
			var requestedSource = pin.ImageSource;
			var requestedVersion = GetPinImageSourceVersion(pin);

			BitmapDescriptor? icon = null;

			if (requestedSource != null)
			{
				// Through the cache like AddPinAsync: switching many pins to one image coalesces
				// into a single load, and the next recluster pass finds the entry. Note GetIconAsync
				// drops ct for a keyable load, so this can outlive a pins reset - the guards below
				// still discard the result.
				icon = await GetIconAsync(_pinIconCache, requestedSource, mauiContext, ct);
				// null means load failed/cancelled - leave the marker's current icon untouched.
				if (icon == null)
					return;
			}

			// icon is null here only when ImageSource was cleared, so SetIcon(null) resets to the default.
			if (!ct.IsCancellationRequested &&
				ReferenceEquals(pin.ImageSource, requestedSource) &&
				requestedVersion == GetPinImageSourceVersion(pin) &&
				(pin.MarkerId as string) == marker.Id)
			{
				marker.SetIcon(icon);

				// The MarkerOptions are reused the next time this pin is added, so update them too -
				// otherwise the next cluster pass would restore the previous icon. Reached through
				// the non-throwing accessor: this resumes after an await, and the typed PlatformView
				// throws once the handler has been disconnected.
				if (pin.Handler is MapPinHandler mapPinHandler &&
					((IElementHandler)mapPinHandler).PlatformView is MarkerOptions handlerOptions)
				{
					handlerOptions.SetIcon(icon);
				}
			}
		}

		// One decoded descriptor backs every marker naming the same image, so a recluster pass reuses
		// it instead of decoding per marker. GetIconCacheKey returns null for a source that can't be
		// keyed stably, or that opted out of caching - those load fresh every time, which is also why
		// they keep this caller's ct: nobody else is waiting on them. A keyable load is shared, so it
		// must not be cancelled by whichever caller happened to start it.
		static Task<BitmapDescriptor?> GetIconAsync(IconCache<BitmapDescriptor> cache, IImageSource imageSource, IMauiContext mauiContext, CancellationToken ct)
		{
			var cacheKey = GetIconCacheKey(imageSource);
			var loadToken = cacheKey is null ? ct : CancellationToken.None;

			return cache.GetOrCreateAsync(
				cacheKey,
				() => LoadPinIconAsync(imageSource, mauiContext, loadToken),
				() => GetIconCacheExpiry(imageSource));
		}

		long GetPinImageSourceVersion(IMapPin pin)
		{
			return _pinImageSourceVersions.TryGetValue(pin, out var version) ? version : 0;
		}

		// Loads imageSource into a BitmapDescriptor
		// Returns null on cancel/failure/no drawable.
		static async Task<BitmapDescriptor?> LoadPinIconAsync(IImageSource imageSource, IMauiContext mauiContext, CancellationToken ct)
		{
			IImageSourceServiceResult<ADrawable>? result = null;

			try
			{
				result = await imageSource.GetPlatformImageAsync(mauiContext);
				if (ct.IsCancellationRequested || result?.Value is not ADrawable drawable)
					return null;

				// Every DrawableToBitmap path returns a bitmap this handler owns, so nothing else
				// reads it once the descriptor exists. Disposed rather than recycled: this drops
				// the JNI peer and leaves the pixels to the Java GC, which stays correct even if
				// FromBitmap retained the source rather than copying it. Recycling would not.
				using var bitmap = DrawableToBitmap(drawable);
				if (bitmap is null)
					return null;

				return BitmapDescriptorFactory.FromBitmap(bitmap);
			}
			catch (System.Exception ex)
			{
				TryLogWarning(mauiContext, ex, "Failed to load custom pin icon");
				return null;
			}
			finally
			{
				// Guarded: the descriptor is already built by the time this runs, so a failing
				// release must never be able to replace it with the default marker.
				try
				{
					result?.Dispose();
				}
				catch (System.Exception ex)
				{
					TryLogWarning(mauiContext, ex, "Failed to release a custom pin icon image result");
				}
			}
		}

		// Resolving a logger throws once the scoped service provider has been disposed - the window
		// closing while a pin image load is in flight is enough - and this runs on a path where the
		// descriptor has often already been built. An exception escaping the catch faults the task,
		// so AddPinAsync never reaches Map.AddMarker and the pin is missing rather than un-iconed;
		// under FireAndForget that failure is silent. Failing to log must never cost more than the log.
		static void TryLogWarning(IMauiContext mauiContext, System.Exception exception, string message)
		{
			try
			{
				mauiContext.Services.GetService<ILogger<MapHandler>>()?.LogWarning(exception, message);
			}
			catch
			{
			}
		}

		async Task AddClusterMarkerAsync(MapCluster cluster, CancellationToken ct)
		{
			var map = Map;
			var mauiContext = MauiContext;
			var virtualView = VirtualView;
			if (map == null || mauiContext == null || virtualView == null)
				return;

			var center = new Devices.Sensors.Location(cluster.CenterLatitude, cluster.CenterLongitude);

			var options = new MarkerOptions();
			options.SetPosition(new LatLng(cluster.CenterLatitude, cluster.CenterLongitude));
			options.SetTitle($"{cluster.Pins.Count} items");
			options.Anchor(0.5f, 0.5f);

			// Resolve a custom cluster image (provider -> static), falling back to the default bubble.
			IImageSource? image = null;
			if (virtualView is IMapClusterImageProvider imageProvider)
			{
				try
				{
					image = imageProvider.GetClusterImage(cluster.Pins, cluster.Pins.Count, center);
				}
				catch (System.Exception ex)
				{
					TryLogWarning(mauiContext, ex, "Cluster image provider threw");
				}
			}

			BitmapDescriptor? icon = null;
			if (image != null)
				icon = await GetIconAsync(_clusterIconCache, image, mauiContext, ct);

			if (ct.IsCancellationRequested || !ReferenceEquals(Map, map))
				return;

			icon ??= CreateClusterIcon(cluster.Pins.Count);
			if (icon != null)
				options.SetIcon(icon);

			var marker = map.AddMarker(options);
			if (marker != null)
			{
				_markers ??= new List<Marker>();
				_markers.Add(marker);
				_clusterMarkers?[marker.Id] = cluster;
			}
		}

		static ABitmap? DrawableToBitmap(ADrawable drawable)
		{
			if (drawable is ABitmapDrawable bitmapDrawable && bitmapDrawable.Bitmap is ABitmap source)
			{
				var sized = ScaleBitmap(source, IconSize, IconSize);
				if (!ReferenceEquals(sized, source))
					return sized;

				// Bitmap.createScaledBitmap hands an immutable source straight back when the image
				// already fits, so the descriptor
				// would be built over pixels the image result owns, and releasing that result lets
				// them go. Copy instead, and never fall back to the source: a failed copy has to
				// mean the default marker, not a descriptor over foreign pixels.
				//
				// Always Argb8888 rather than preserving source.GetConfig(): a narrower config saves
				// only a few KB, which is not worth comparing Bitmap.Config values for.
				// Those compare as JNI peers of a Java enum, and peer identity is not something the
				// binding guarantees - a comparison that silently went false for a hardware bitmap
				// would copy it as hardware, and BitmapDescriptorFactory cannot read those pixels
				// back, which lands on the default marker this PR exists to prevent.
				return source.Copy(ABitmap.Config.Argb8888!, false);
			}

			int width = drawable.IntrinsicWidth;
			int height = drawable.IntrinsicHeight;

			if (width <= 0 || height <= 0)
			{
				width = IconSize;
				height = IconSize;
			}

			var bitmap = ABitmap.CreateBitmap(width, height, ABitmap.Config.Argb8888!);
			if (bitmap == null)
				return null;

			var canvas = new ACanvas(bitmap);
			drawable.SetBounds(0, 0, canvas.Width, canvas.Height);
			drawable.Draw(canvas);
			canvas.Dispose();

			var scaled = ScaleBitmap(bitmap, IconSize, IconSize);
			if (scaled != bitmap)
				bitmap.Dispose();
			return scaled;
		}

		static ABitmap ScaleBitmap(ABitmap source, int targetWidth, int targetHeight)
		{
			int width = source.Width;
			int height = source.Height;

			float widthRatio = (float)targetWidth / width;
			float heightRatio = (float)targetHeight / height;
			float ratio = Math.Min(widthRatio, heightRatio);

			int newWidth = (int)(width * ratio);
			int newHeight = (int)(height * ratio);

			return ABitmap.CreateScaledBitmap(source, newWidth, newHeight, true)!;
		}

		protected IMapPin? GetPinForMarker(Marker marker)
		{
			IMapPin? targetPin = null;

			if (((IElementHandler)this).VirtualView is not IMap virtualView)
				return null;

			for (int i = 0; i < virtualView.Pins.Count; i++)
			{
				var pin = virtualView.Pins[i];
				if (pin?.MarkerId is string markerId)
				{
					if (markerId == marker.Id)
					{
						targetPin = pin;
						break;
					}
				}
			}

			return targetPin;
		}

		Marker? GetMarkerForPin(IMapPin pin)
		{
			if (_markers == null || pin.MarkerId is not string pinMarkerId)
				return null;

			for (int i = 0; i < _markers.Count; i++)
			{
				if (_markers[i].Id == pinMarkerId)
					return _markers[i];
			}

			return null;
		}

		void ShowInfoWindow(IMapPin pin)
		{
			var marker = GetMarkerForPin(pin);
			marker?.ShowInfoWindow();
		}

		void HideInfoWindow(IMapPin pin)
		{
			var marker = GetMarkerForPin(pin);
			marker?.HideInfoWindow();
		}

		void ClearMapElements()
		{
			if (_polylines != null)
			{
				for (int i = 0; i < _polylines.Count; i++)
				{
					var polyline = _polylines[i];
					ClearTrackedMapElementId(polyline.Id);
					polyline.Remove();
				}

				_polylines = null;
			}

			if (_polygons != null)
			{
				for (int i = 0; i < _polygons.Count; i++)
				{
					var polygon = _polygons[i];
					ClearTrackedMapElementId(polygon.Id);
					polygon.Remove();
				}

				_polygons = null;
			}

			if (_circles != null)
			{
				for (int i = 0; i < _circles.Count; i++)
				{
					var circle = _circles[i];
					ClearTrackedMapElementId(circle.Id);
					circle.Remove();
				}

				_circles = null;
			}
		}

		void AppendMapElements(IList elements) => AddMapElements(elements);

		void AddMapElements(IList mapElements)
		{
			if (Map == null || MauiContext == null)
				return;

			foreach (var element in mapElements)
			{
				if (element is IGeoPathMapElement geoPath)
				{
					if (element is IFilledMapElement)
					{
						AddPolygon(geoPath);
					}
					else
					{
						AddPolyline(geoPath);
					}
				}
				if (element is ICircleMapElement circle)
				{
					AddCircle(circle);
				}
			}
		}

		void AddPolyline(IGeoPathMapElement polyline)
		{
			var map = Map;
			if (map == null)
				return;

			if (_polylines == null)
				_polylines = new List<APolyline>();

			var nativePolyline = MapElementPlatformOptions.InvokeWithOptions<PolylineOptions, APolyline>(
				polyline,
				MauiContext!,
				options => map.AddPolyline(options));

			if (nativePolyline != null)
			{
				polyline.MapElementId = nativePolyline.Id;
				TrackMapElement(nativePolyline.Id, polyline);
				nativePolyline.Clickable = true;

				if (polyline is IMapElement mapElement)
				{
					nativePolyline.Visible = mapElement.IsVisible;
					nativePolyline.ZIndex = mapElement.ZIndex;
				}

				_polylines.Add(nativePolyline);
			}
		}

		void AddPolygon(IGeoPathMapElement polygon)
		{
			var map = Map;
			if (map == null)
				return;

			if (_polygons == null)
				_polygons = new List<APolygon>();

			var nativePolygon = MapElementPlatformOptions.InvokeWithOptions<PolygonOptions, APolygon>(
				polygon,
				MauiContext!,
				options => map.AddPolygon(options));

			if (nativePolygon is null)
			{
				throw new System.Exception("PolygonOptions is null");
			}

			polygon.MapElementId = nativePolygon.Id;
			TrackMapElement(nativePolygon.Id, polygon);
			nativePolygon.Clickable = true;

			if (polygon is IMapElement mapElement)
			{
				nativePolygon.Visible = mapElement.IsVisible;
				nativePolygon.ZIndex = mapElement.ZIndex;
			}

			_polygons.Add(nativePolygon);
		}

		void AddCircle(ICircleMapElement circle)
		{
			var map = Map;
			if (map == null)
				return;

			if (_circles == null)
				_circles = new List<ACircle>();

			var nativeCircle = MapElementPlatformOptions.InvokeWithOptions<CircleOptions, ACircle>(
				circle,
				MauiContext!,
				options => map.AddCircle(options));

			if (nativeCircle is null)
			{
				throw new System.Exception("CircleOptions is null");
			}

			circle.MapElementId = nativeCircle.Id;
			TrackMapElement(nativeCircle.Id, circle);
			nativeCircle.Clickable = true;

			if (circle is IMapElement mapElement)
			{
				nativeCircle.Visible = mapElement.IsVisible;
				nativeCircle.ZIndex = mapElement.ZIndex;
			}

			_circles.Add(nativeCircle);
		}

		void TrackMapElement(string nativeId, IMapElement element)
		{
			_trackedMapElements ??= new Dictionary<string, IMapElement>();
			_trackedMapElements[nativeId] = element;
		}

		void ClearTrackedMapElementId(string nativeId)
		{
			if (_trackedMapElements != null && _trackedMapElements.Remove(nativeId, out var element))
			{
				element.MapElementId = null;
			}
		}
	}

	class MapCallbackHandler : Java.Lang.Object, GoogleMap.IOnCameraMoveListener, GoogleMap.IOnCameraIdleListener, IOnMapReadyCallback, GoogleMap.IOnPolygonClickListener, GoogleMap.IOnCircleClickListener, GoogleMap.IOnPolylineClickListener
	{
		MapHandler? _handler;
		GoogleMap? _googleMap;
		float _lastClusterZoom = -1;

		public MapCallbackHandler(MapHandler mapHandler)
		{
			_handler = mapHandler;
		}

		public void OnMapReady(GoogleMap googleMap)
		{
			if (_handler == null)
			{
				googleMap.SetOnCameraMoveListener(null);
				return;
			}

			_googleMap = googleMap;
			_handler.OnMapReady(googleMap);
		}

		void GoogleMap.IOnCameraMoveListener.OnCameraMove()
		{
			if (_googleMap == null)
				return;

			_handler?.UpdateVisibleRegion();
		}

		void GoogleMap.IOnCameraIdleListener.OnCameraIdle()
		{
			if (_googleMap == null || _handler == null)
				return;

			var currentZoom = _googleMap.CameraPosition.Zoom;
			if (MapHandler.ShouldRecluster(currentZoom, _lastClusterZoom))
			{
				_lastClusterZoom = currentZoom;
				_handler.ReclusterPins();
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_handler = null;
				_googleMap = null;
			}

			base.Dispose(disposing);
		}

		public void OnCircleClick(ACircle circle) => SendElementClickEvent(circle.Id);

		public void OnPolygonClick(APolygon polygon) => SendElementClickEvent(polygon.Id);

		public void OnPolylineClick(APolyline polyline) => SendElementClickEvent(polyline.Id);

		void SendElementClickEvent(string elementId)
		{
			var element = _handler?.VirtualView.Elements.FirstOrDefault(x => x.MapElementId?.ToString() == elementId);
			element?.Clicked();
		}
	}

	/// <summary>
	/// Represents a cluster of map pins.
	/// </summary>
	class MapCluster
	{
		public MapCluster(double lat, double lng)
		{
			CenterLatitude = lat;
			CenterLongitude = lng;
			Pins = new List<IMapPin>();
		}

		public double CenterLatitude { get; set; }
		public double CenterLongitude { get; set; }
		public List<IMapPin> Pins { get; }
	}

}