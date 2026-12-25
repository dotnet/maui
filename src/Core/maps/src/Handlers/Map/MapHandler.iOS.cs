using System;
using System.Collections;
using CoreLocation;
using MapKit;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Maps.Platform;

namespace Microsoft.Maui.Maps.Handlers
{

	public partial class MapHandler : ViewHandler<IMap, MauiMKMapView>
	{
		CLLocationManager? _locationManager;

		protected override MauiMKMapView CreatePlatformView()
		{
			return MapPool.Get(this) ?? new MauiMKMapView(this);
		}

		protected override void ConnectHandler(MauiMKMapView platformView)
		{
			base.ConnectHandler(platformView);
			_locationManager = new CLLocationManager();
		}

		protected override void DisconnectHandler(MauiMKMapView platformView)
		{
			base.DisconnectHandler(platformView);

			// This handler is done with the MKMapView; we can put it in the pool
			// for other rendererers to use in the future
			platformView.PrepareForReuse();
			MapPool.Add(platformView);
		}

		public static void MapMapType(IMapHandler handler, IMap map)
		{
			switch (map.MapType)
			{
				case MapType.Street:
					handler.PlatformView.MapType = MKMapType.Standard;
					break;
				case MapType.Satellite:
					handler.PlatformView.MapType = MKMapType.Satellite;
					break;
				case MapType.Hybrid:
					handler.PlatformView.MapType = MKMapType.Hybrid;
					break;
			}
		}

		public static void MapIsShowingUser(IMapHandler handler, IMap map)
		{
#if !MACCATALYST
			if (map.IsShowingUser)
			{
				MapHandler? mapHandler = handler as MapHandler;
				mapHandler?._locationManager?.RequestWhenInUseAuthorization();
			}
#endif
			handler.PlatformView.ShowsUserLocation = map.IsShowingUser;
		}

		public static void MapIsScrollEnabled(IMapHandler handler, IMap map)
		{
			handler.PlatformView.ScrollEnabled = map.IsScrollEnabled;
		}

		public static void MapIsTrafficEnabled(IMapHandler handler, IMap map)
		{
			handler.PlatformView.ShowsTraffic = map.IsTrafficEnabled;
		}

		public static void MapIsZoomEnabled(IMapHandler handler, IMap map)
		{
			handler.PlatformView.ZoomEnabled = map.IsZoomEnabled;
		}

		public static void MapIsClusteringEnabled(IMapHandler handler, IMap map)
		{
			handler.PlatformView.IsClusteringEnabled = map.IsClusteringEnabled;
			// Re-add pins so they pick up the new clustering state
			handler.PlatformView.AddPins((IList)map.Pins);
		}

		public static void MapMapStyle(IMapHandler handler, IMap map)
		{
			// MapKit does not support custom JSON map styling.
			// This property is marked with [UnsupportedOSPlatform] for iOS/MacCatalyst.
		}

		public static void MapPins(IMapHandler handler, IMap map)
		{
			handler.PlatformView.AddPins((IList)map.Pins);
		}

		public static void MapElements(IMapHandler handler, IMap map)
		{
			handler.PlatformView.ClearMapElements();
			handler.PlatformView.AddElements((IList)map.Elements);
		}

		void AppendMapElements(IList elements) => PlatformView.AddElements(elements);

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
			// Reinsert at the same level and per-level index; Overlays does not reflect drawing order.
			var level = MKOverlayLevel.AboveRoads;
			var index = -1;
			if (element.MapElementId is IMKOverlay overlay)
			{
				index = Array.IndexOf(PlatformView.OverlaysInLevel(level), overlay);
				if (index < 0)
				{
					level = MKOverlayLevel.AboveLabels;
					index = Array.IndexOf(PlatformView.OverlaysInLevel(level), overlay);
					if (index < 0)
						level = MKOverlayLevel.AboveRoads;
				}
			}
			PlatformView.RemoveElements(new[] { element });
			PlatformView.AddElements(new[] { element }, index, level);
		}

		void MoveToRegion(MapSpan mapSpan, bool animated = true)
		{
			var center = mapSpan.Center;
			var mapRegion = new MKCoordinateRegion(new CLLocationCoordinate2D(center.Latitude, center.Longitude), new MKCoordinateSpan(mapSpan.LatitudeDegrees, mapSpan.LongitudeDegrees));
			PlatformView.SetRegion(mapRegion, animated);
		}

		void ShowInfoWindow(IMapPin pin)
		{
			if (pin.MarkerId is IMKAnnotation annotation)
				PlatformView.SelectAnnotation(annotation, true);
		}

		void HideInfoWindow(IMapPin pin)
		{
			if (pin.MarkerId is IMKAnnotation annotation)
				PlatformView.DeselectAnnotation(annotation, true);
		}
	}
}
