using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CoreLocation;
using MapKit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Maps.Handlers;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Maps.Platform
{
	public class MauiMKMapView : MKMapView
	{
		WeakReference<IMapHandler> _handlerRef;
		object? _lastTouchedView;
		UITapGestureRecognizer? _mapClickedGestureRecognizer;
		bool _isClusteringEnabled;
		IMKAnnotation? _suppressClickForAnnotation;

		UILongPressGestureRecognizer? _mapLongClickedGestureRecognizer;
		HashSet<IMapElement>? _trackedMapElements;
		readonly HashSet<INotifyPropertyChanged> _subscribedPins = new(ReferenceEqualityComparer.Instance);
		readonly Dictionary<IMapPin, long> _pinImageSourceVersions = new(ReferenceEqualityComparer.Instance);
		const int MaxIconCacheSize = 64;
		readonly IconCache<UIImage> _iconCache = new(MaxIconCacheSize, image => image.Dispose());
		WeakReference<IMap>? _clusterImageOwner;
		int _clusterImageVersion = int.MinValue;

		public MauiMKMapView(IMapHandler handler)
		{
			_handlerRef = new WeakReference<IMapHandler>(handler);
			OverlayRenderer = GetViewForOverlayDelegate;
			// Assign custom annotation view delegate to enable gesture recognition on annotation callouts.
			base.GetViewForAnnotation = GetViewForAnnotation;
		}

		/// <summary>
		/// Gets or sets whether pin clustering is enabled.
		/// </summary>
		public bool IsClusteringEnabled
		{
			get => _isClusteringEnabled;
			set => _isClusteringEnabled = value;
		}

		internal IMapHandler? Handler
		{
			get
			{
				_handlerRef.TryGetTarget(out var handler);
				return handler;
			}
			set
			{
				if (value is not null)
				{
					_handlerRef = new WeakReference<IMapHandler>(value);
				}
			}
		}

		public override void MovedToWindow()
		{
			base.MovedToWindow();
			if (Window != null)
				Startup();
			else
				Cleanup();
		}

		protected virtual MKOverlayRenderer GetViewForOverlayDelegate(MKMapView mapview, IMKOverlay overlay)
		{
			MKOverlayRenderer? overlayRenderer = null;
			switch (overlay)
			{
				case MKPolyline polyline:
					overlayRenderer = GetMapElement<MKPolylineRenderer>(polyline);
					break;
				case MKPolygon polygon:
					overlayRenderer = GetMapElement<MKPolygonRenderer>(polygon);
					break;
				case MKCircle circle:
					overlayRenderer = GetMapElement<MKCircleRenderer>(circle);
					break;
				default:
					break;
			}
			if (overlayRenderer == null)
				throw new InvalidOperationException($"MKOverlayRenderer not found for {overlay}.");

			return overlayRenderer;
		}

#pragma warning disable CS0108 // Member hides inherited member; missing new keyword
		MKAnnotationView GetViewForAnnotation(MKMapView mapView, IMKAnnotation annotation)
#pragma warning restore CS0108 // Member hides inherited member; missing new keyword
		{
			MKAnnotationView? mapPin;

			// Resolved once: this block runs for every annotation entering the viewport and again
			// on every pan/zoom, and both checks below need the concrete annotation type.
			var annotationPeer = ResolveAnnotationPeer(annotation);

			// https://bugzilla.xamarin.com/show_bug.cgi?id=26416
			if (annotationPeer is MKUserLocation)
				return null!;

			if (annotationPeer is MKClusterAnnotation clusterAnnotation)
			{
				return GetViewForClusterAnnotation(mapView, clusterAnnotation);
			}

			const string defaultPinId = "defaultPin";
			mapPin = mapView.DequeueReusableAnnotation(defaultPinId);

			// Find the IMapPin associated with this annotation
			IMapPin? pin = GetPinForAnnotation(annotation);

			// Determine if we need a custom image view or the default marker view
			bool hasCustomImage = pin?.ImageSource != null;
			string reuseId = hasCustomImage ? "customPin" : "defaultPin";

			mapPin = mapView.DequeueReusableAnnotation(reuseId);
			if (mapPin == null)
			{
				if (hasCustomImage)
				{
					// Use MKAnnotationView for custom images
					mapPin = new MKAnnotationView(annotation, reuseId);
				}
				else if (OperatingSystem.IsIOSVersionAtLeast(11))
				{
					mapPin = new MKMarkerAnnotationView(annotation, reuseId);
				}
				else
				{
					mapPin = new MKPinAnnotationView(annotation, reuseId);
				}

				mapPin.CanShowCallout = true;

				if (!hasCustomImage && OperatingSystem.IsIOSVersionAtLeast(11))
				{
					// Need to set this to get the callout bubble to show up
					// Without this no callout is shown, it's displayed differently
					mapPin.RightCalloutAccessoryView = new UIView();
				}
			}

			mapPin.Annotation = annotation;

			// Set clustering identifier if clustering is enabled
			if (_isClusteringEnabled && OperatingSystem.IsIOSVersionAtLeast(11))
			{
				if (pin != null)
				{
					mapPin.ClusteringIdentifier = pin.ClusteringIdentifier;
				}
			}
			else if (OperatingSystem.IsIOSVersionAtLeast(11))
			{
				// Clear clustering identifier on the view when disabled.
				// The original value is preserved in the IMapPin data and will be
				// re-applied from GetPinForAnnotation when clustering is re-enabled.
				mapPin.ClusteringIdentifier = null;
			}

			// Apply custom image if present
			if (hasCustomImage && pin?.ImageSource != null)
			{
				// Clear any existing image on a reused annotation view before loading the new one
				mapPin.Image = null;
				ApplyCustomImageAsync(mapPin, pin).FireAndForget();
			}

			AttachGestureToPin(mapPin, annotation);

			return mapPin;
		}

		// Resolves the managed peer for an annotation MapKit handed us. The GetViewForAnnotation block
		// receives its annotation as a marshalled protocol wrapper (MKAnnotationWrapper), which is an
		// INativeObject but *not* an NSObject - so neither a managed `is MKClusterAnnotation` check nor
		// an NSObject-based IsKindOfClass sees the cluster, and every cluster fell through to the
		// default marker. Going through the handle picks the managed type from the native class, and
		// works for an already-typed annotation too (the selection callbacks pass the latter).
		// A zero handle means the peer is already gone - a disposed annotation reaching a MapKit
		// callback still in flight - so callers take the no-cluster path instead of throwing on it.
		static Foundation.NSObject? ResolveAnnotationPeer(IMKAnnotation? annotation) =>
			annotation is null || annotation.Handle == IntPtr.Zero
				? null
				: Runtime.GetNSObject(annotation.Handle);

		MKAnnotationView GetViewForClusterAnnotation(MKMapView mapView, MKClusterAnnotation clusterAnnotation)
		{
			// Read the member annotations once - each read marshals a fresh array over the ObjC bridge.
			var members = clusterAnnotation.MemberAnnotations;
			int clusterCount = members?.Length ?? 0;

			// Resolve a custom cluster image from the virtual view (provider -> static).
			IImageSource? clusterImage = null;
			IMapHandler? handler = null;
			if (_handlerRef.TryGetTarget(out handler) && handler?.VirtualView is IMapClusterImageProvider imageProvider)
			{
				// Count comes from MemberAnnotations directly (not the resolved pins list) so it
				// stays accurate even on an occasional lookup miss. Pin resolution itself is deferred
				// to LazyMapPinList below - it only runs if the provider
				// actually enumerates the pins.
				var pins = new LazyMapPinList(() => ResolveMemberPins(members));

				var coordinate = clusterAnnotation.Coordinate;
				var location = new Devices.Sensors.Location(coordinate.Latitude, coordinate.Longitude);
				try
				{
					clusterImage = imageProvider.GetClusterImage(pins, clusterCount, location);
				}
				catch (Exception ex)
				{
					handler.MauiContext?.Services?.GetService<ILogger<MauiMKMapView>>()?.LogWarning(ex, "Cluster image provider threw");
				}
			}

			if (clusterImage != null)
			{
				const string customClusterId = "customClusterPin";
				var customView = mapView.DequeueReusableAnnotation(customClusterId) as MKAnnotationView
					?? new MKAnnotationView(clusterAnnotation, customClusterId);
				customView.CanShowCallout = false;
				customView.Annotation = clusterAnnotation;

				var cacheKey = MapHandler.GetIconCacheKey(clusterImage);
				if (_iconCache.TryGet(cacheKey, out var cached))
				{
					customView.Image = cached;
				}
				else
				{
					customView.Image = CreateClusterFallbackImage(clusterCount);
					ApplyCustomClusterImageAsync(customView, clusterImage, clusterCount, cacheKey).FireAndForget(handler);
				}
				return customView;
			}

			const string clusterId = "clusterPin";
			var clusterView = mapView.DequeueReusableAnnotation(clusterId) as MKMarkerAnnotationView;

			if (clusterView == null)
			{
				clusterView = new MKMarkerAnnotationView(clusterAnnotation, clusterId);
				clusterView.CanShowCallout = false; // Don't show callout for clusters
			}

			clusterView.Annotation = clusterAnnotation;

			// Display the count of pins in the cluster
			clusterView.GlyphText = clusterCount.ToString();

			return clusterView;
		}

		// Resolves member pins with one snapshot of the map pins - IMap.Pins allocates a fresh
		// copied list on every property access, so re-reading it per member would be quadratic.
		List<IMapPin> ResolveMemberPins(IMKAnnotation[]? members)
		{
			var resolved = new List<IMapPin>(members?.Length ?? 0);
			if (members == null || !_handlerRef.TryGetTarget(out var handler) || handler?.VirtualView == null)
				return resolved;

			var mapPins = handler.VirtualView.Pins; // snapshot once - the property copies on every access
			foreach (var member in members)
			{
				for (int i = 0; i < mapPins.Count; i++)
				{
					var pin = mapPins[i];
					if ((pin?.MarkerId as IMKAnnotation) == member)
					{
						resolved.Add(pin);
						break;
					}
				}
			}
			return resolved;
		}

		void OnClusterClicked(MKClusterAnnotation clusterAnnotation)
		{
			if (!_handlerRef.TryGetTarget(out var handler) || handler?.VirtualView == null)
				return;

			var memberAnnotations = clusterAnnotation.MemberAnnotations;
			if (memberAnnotations == null || memberAnnotations.Length == 0)
				return;

			// Convert member annotations to IMapPin list
			var pins = new List<IMapPin>();
			foreach (var memberAnnotation in memberAnnotations)
			{
				var pin = GetPinForAnnotation(memberAnnotation);
				if (pin != null)
				{
					pins.Add(pin);
				}
			}

			var coordinate = clusterAnnotation.Coordinate;
			var location = new Devices.Sensors.Location(coordinate.Latitude, coordinate.Longitude);

			// Call the handler's ClusterClicked method
			var handled = handler.VirtualView.ClusterClicked(pins, location);

			// If not handled, zoom to show all pins in the cluster
			if (!handled)
			{
				ZoomToShowClusterPins(memberAnnotations);
			}
		}

		void ZoomToShowClusterPins(IMKAnnotation[] annotations)
		{
			if (annotations.Length == 0)
				return;

			var rect = MKMapRect.Null;
			foreach (var annotation in annotations)
			{
				var point = MKMapPoint.FromCoordinate(annotation.Coordinate);
				rect = MKMapRect.Union(rect, new MKMapRect(point.X, point.Y, 0.1, 0.1));
			}

			// Add some padding
			var paddedRect = new MKMapRect(
				rect.MinX - rect.Width * 0.1,
				rect.MinY - rect.Height * 0.1,
				rect.Width * 1.2,
				rect.Height * 1.2);

			SetVisibleMapRect(paddedRect, true);
		}

		// Refreshes a pin already on the map after its ImageSource changed at runtime. Pins with no
		// individual view (off-screen or collapsed into a cluster) are skipped; GetViewForAnnotation
		// applies the current ImageSource when they appear.
		internal void UpdatePinImage(IMapPin pin)
		{
			if (pin.MarkerId is not IMKAnnotation annotation || ViewForAnnotation(annotation) is not MKAnnotationView view)
				return;

			bool hasCustomImage = pin.ImageSource is not null;
			bool viewShowsCustomImage = view is not MKMarkerAnnotationView && view is not MKPinAnnotationView;

			if (hasCustomImage == viewShowsCustomImage)
			{
				// The current view type still matches; refresh the image in place. Don't pre-clear the
				// custom image: ApplyCustomImageAsync only assigns on success, so a failed load keeps the
				// previous icon (matching Android) instead of blanking a visible pin.
				if (hasCustomImage)
					ApplyCustomImageAsync(view, pin).FireAndForget();
				else
					view.Image = null;
				return;
			}

			// ImageSource crossed the null/non-null boundary: custom-image pins and default pins use
			// different annotation view types, so re-add the annotation to let GetViewForAnnotation
			// recreate the view through the standard path. Restore selection without raising a
			// synthetic PinClicked.
			bool wasSelected = SelectedAnnotations?.Any(a => ReferenceEquals(a, annotation) || a.Handle == annotation.Handle) == true;
			RemoveAnnotation(annotation);
			AddAnnotation(annotation);

			if (wasSelected)
			{
				// DidSelectAnnotationView may fire after the view is (re)created rather than inside
				// SelectAnnotation, so suppression is annotation-matched rather than a flag scoped to
				// this call; it's consumed by the matching event, or dropped in Cleanup.
				_suppressClickForAnnotation = annotation;
				SelectAnnotation(annotation, false);
			}
		}

		async System.Threading.Tasks.Task ApplyCustomImageAsync(MKAnnotationView annotationView, IMapPin pin)
		{
			_handlerRef.TryGetTarget(out IMapHandler? handler);
			if (handler?.MauiContext == null || pin.ImageSource == null)
				return;

			// Capture the annotation and requested source before the async operation, to detect both
			// view reuse and a newer ImageSource change that started while this load was in flight.
			var targetAnnotation = annotationView.Annotation;
			var requestedSource = pin.ImageSource;
			var requestedVersion = GetPinImageSourceVersion(pin);

			try
			{
				using var result = await requestedSource.GetPlatformImageAsync(handler.MauiContext);

				// Drop this load if the view was disposed/released, reused, or the pin's ImageSource changed since.
				if (annotationView.Handle == IntPtr.Zero ||
					annotationView.Annotation != targetAnnotation ||
					!ReferenceEquals(pin.ImageSource, requestedSource) ||
					requestedVersion != GetPinImageSourceVersion(pin))
					return;

				if (result?.Value is UIImage image)
				{
					using var scaledImage = CreateOwnedScaledImage(image, new CoreGraphics.CGSize(32, 32));
					if (scaledImage is not null)
						annotationView.Image = scaledImage;
				}
			}
			catch (Exception ex)
			{
				if (_handlerRef.TryGetTarget(out var currentHandler))
				{
					var logger = currentHandler.MauiContext?.Services?.GetService<ILogger<MauiMKMapView>>();
					logger?.LogWarning(ex, "Failed to load custom pin icon");
				}
			}
		}

		async System.Threading.Tasks.Task ApplyCustomClusterImageAsync(MKAnnotationView annotationView, IImageSource imageSource, int count, string? cacheKey)
		{
			_handlerRef.TryGetTarget(out IMapHandler? handler);
			var mauiContext = handler?.MauiContext;
			if (mauiContext == null)
				return;

			var targetAnnotation = annotationView.Annotation;
			UIImage? scaledImage = null;
			var disposeAfterUse = cacheKey is null;
			try
			{
				scaledImage = await _iconCache.GetOrCreateAsync(
					cacheKey,
					async () =>
					{
						using var result = await imageSource.GetPlatformImageAsync(mauiContext);
						return result?.Value is UIImage image
							? CreateOwnedScaledImage(image, new CoreGraphics.CGSize(32, 32), 0)
							: null;
					},
					() => MapHandler.GetIconCacheExpiry(imageSource));

				// Verify the annotation view hasn't been reused for a different cluster.
				if (annotationView.Annotation != targetAnnotation || Window == null)
					return;

				if (scaledImage is not null)
				{
					annotationView.Image = scaledImage;
					return;
				}

				// Load produced no image: fall back to the default bubble so the cluster stays visible.
				annotationView.Image = CreateClusterFallbackImage(count);
			}
			catch (Exception ex)
			{
				if (_handlerRef.TryGetTarget(out var currentHandler))
				{
					var logger = currentHandler.MauiContext?.Services?.GetService<ILogger<MauiMKMapView>>();
					logger?.LogWarning(ex, "Failed to load custom cluster icon");
				}
				// Best-effort fallback; the view may already be disposed (that can be what threw).
				try
				{
					if (annotationView.Annotation == targetAnnotation)
						annotationView.Image = CreateClusterFallbackImage(count);
				}
				catch (ObjectDisposedException) { }
			}
			finally
			{
				if (disposeAfterUse)
					scaledImage?.Dispose();
			}
		}

		// Draws the default cluster bubble (blue circle + count) used when a requested custom cluster
		// image can't be loaded, so the cluster never renders as an invisible marker.
		static UIImage CreateClusterFallbackImage(int count)
		{
			const float size = 40f;
			var renderer = new UIGraphicsImageRenderer(new CoreGraphics.CGSize(size, size));
			return renderer.CreateImage(_ =>
			{
				var circle = UIBezierPath.FromOval(new CoreGraphics.CGRect(2, 2, size - 4, size - 4));
				UIColor.FromRGB(66, 133, 244).SetFill(); // Google blue, matching Android
				circle.Fill();

				UIColor.White.SetStroke();
				circle.LineWidth = 2;
				circle.Stroke();

				var text = count > 99 ? "99+" : count.ToString();
				var attributes = new UIStringAttributes
				{
					Font = UIFont.BoldSystemFontOfSize(count > 99 ? 12 : 15),
					ForegroundColor = UIColor.White,
				};

				using var nsText = new Foundation.NSString(text);
				var textSize = nsText.GetSizeUsingAttributes(attributes);
				var origin = new CoreGraphics.CGPoint((size - textSize.Width) / 2, (size - textSize.Height) / 2);
				nsText.DrawString(origin, attributes);
			});
		}

		static UIImage? CreateOwnedScaledImage(UIImage image, CoreGraphics.CGSize targetSize, nfloat? scale = null)
		{
			var size = image.Size;
			if (size.Width <= 0 || size.Height <= 0)
				return null;

			var widthRatio = targetSize.Width / size.Width;
			var heightRatio = targetSize.Height / size.Height;
			var ratio = (nfloat)Math.Min(widthRatio, heightRatio);

			var newSize = new CoreGraphics.CGSize(size.Width * ratio, size.Height * ratio);

			// 0 = device screen scale; URI-downloaded images decode at scale 1.0 and would render
			// blurry on Retina if we honored CurrentScale - the rendered icon is also cached, which
			// would freeze the blur.
			UIGraphics.BeginImageContextWithOptions(newSize, false, scale ?? image.CurrentScale);
			try
			{
				image.Draw(new CoreGraphics.CGRect(0, 0, newSize.Width, newSize.Height));
				return UIGraphics.GetImageFromCurrentImageContext();
			}
			finally
			{
				UIGraphics.EndImageContext();
			}
		}

		internal void AddPins(IList pins)
		{
			_handlerRef.TryGetTarget(out IMapHandler? handler);
			if (handler?.MauiContext == null)
				return;

			DisconnectPins();
			foreach (IMapPin pin in pins)
			{
				if (pin is INotifyPropertyChanged observable)
				{
					observable.PropertyChanged += PinOnPropertyChanged;
					_subscribedPins.Add(observable);
				}

				_pinImageSourceVersions.TryAdd(pin, 0);
			}

			UpdateClusterImageVersion(handler.VirtualView);

			if (Annotations?.Length > 0)
				RemoveAnnotations(Annotations);

			foreach (IMapPin pin in pins)
			{
				if (pin.ToHandler(handler.MauiContext).PlatformView is IMKAnnotation annotation)
				{
					pin.MarkerId = annotation;
					AddAnnotation(annotation);
				}
			}
		}

		internal void ClearMapElements()
		{
			// Clear MapElementId from tracked elements (not Handler.VirtualView.Elements,
			// which returns an empty snapshot after ObservableCollection.Clear())
			if (_trackedMapElements != null)
			{
				foreach (var element in _trackedMapElements)
					element.MapElementId = null;

				_trackedMapElements = null;
			}

			var elements = Overlays;
			if (elements == null)
				return;

			foreach (IMKOverlay overlay in elements)
			{
				RemoveOverlay(overlay);
			}
		}

		internal void PrepareForReuse()
		{
			DisconnectPins();
			ClearMapElements();

			if (Annotations?.Length > 0)
				RemoveAnnotations(Annotations);

			_lastTouchedView = null;
			_iconCache.Clear();
			_clusterImageOwner = null;
			_clusterImageVersion = int.MinValue;
		}

		void PinOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == nameof(IMapPin.ImageSource) && sender is IMapPin pin)
			{
				_pinImageSourceVersions.TryGetValue(pin, out var version);
				_pinImageSourceVersions[pin] = version + 1;
				InvokeOnMainThread(() => UpdatePinImage(pin));
			}
		}

		void DisconnectPins()
		{
			foreach (var pin in _subscribedPins)
				pin.PropertyChanged -= PinOnPropertyChanged;
			_subscribedPins.Clear();
			_pinImageSourceVersions.Clear();
		}

		long GetPinImageSourceVersion(IMapPin pin)
		{
			return _pinImageSourceVersions.TryGetValue(pin, out var version) ? version : 0;
		}

		internal void AddElements(IList elements)
		{
			_trackedMapElements ??= new HashSet<IMapElement>(ReferenceEqualityComparer.Instance);

			foreach (IMapElement element in elements)
			{
				_trackedMapElements.Add(element);

				IMKOverlay? overlay = null;
				switch (element)
				{
					case IGeoPathMapElement geoPathElement:
						if (geoPathElement is IFilledMapElement)
							overlay = MKPolygon.FromCoordinates(geoPathElement
							.Select(position => new CLLocationCoordinate2D(position.Latitude, position.Longitude))
							.ToArray());
						else
							overlay = MKPolyline.FromCoordinates(geoPathElement
								.Select(position => new CLLocationCoordinate2D(position.Latitude, position.Longitude))
								.ToArray());
						break;
					case ICircleMapElement circleElement:
						overlay = MKCircle.Circle(
							new CLLocationCoordinate2D(circleElement.Center.Latitude, circleElement.Center.Longitude),
							circleElement.Radius.Meters);
						break;
				}

				if (overlay != null)
				{
					element.MapElementId = overlay;
					AddOverlay(overlay);
				}
			}
		}

		internal void RemoveElements(IList elements)
		{
			foreach (IMapElement element in elements)
			{
				if (element.MapElementId is IMKOverlay overlay)
					RemoveOverlay(overlay);

				_trackedMapElements?.Remove(element);
				element.MapElementId = null;
			}
		}

		void Startup()
		{
			RegionChanged += MkMapViewOnRegionChanged;
			DidSelectAnnotationView += MkMapViewOnAnnotationViewSelected;
			DidUpdateUserLocation += MkMapViewOnUserLocationUpdated;

			AddGestureRecognizer(_mapClickedGestureRecognizer = new UITapGestureRecognizer(OnMapClicked)
			{
				ShouldReceiveTouch = OnShouldReceiveMapTouch
			});

			AddGestureRecognizer(_mapLongClickedGestureRecognizer = new UILongPressGestureRecognizer(OnMapLongClicked)
			{
				ShouldReceiveTouch = OnShouldReceiveMapTouch
			});
		}

		void Cleanup()
		{
			if (_mapClickedGestureRecognizer != null)
			{
				RemoveGestureRecognizer(_mapClickedGestureRecognizer);
				_mapClickedGestureRecognizer.Dispose();
				_mapClickedGestureRecognizer = null;
			}
			if (_mapLongClickedGestureRecognizer != null)
			{
				RemoveGestureRecognizer(_mapLongClickedGestureRecognizer);
				_mapLongClickedGestureRecognizer.Dispose();
				_mapLongClickedGestureRecognizer = null;
			}
			RegionChanged -= MkMapViewOnRegionChanged;
			DidSelectAnnotationView -= MkMapViewOnAnnotationViewSelected;
			DidUpdateUserLocation -= MkMapViewOnUserLocationUpdated;

			// Annotations survive detach/reattach, so drop any pending click suppression to prevent it
			// from swallowing the next real tap after navigation or a Shell tab switch.
			_suppressClickForAnnotation = null;
			_iconCache.Clear();
			_clusterImageOwner = null;
			_clusterImageVersion = int.MinValue;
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
			_iconCache.Clear();
		}

		void MkMapViewOnAnnotationViewSelected(object? sender, MKAnnotationViewEventArgs e)
		{
			var annotation = e.View.Annotation;

			// Selection was restored programmatically by UpdatePinImage; the user did not tap the pin.
			// Only consume (and clear) the suppressor when this event is for the matching annotation, so
			// a user tap on a different pin while the restore is pending isn't swallowed by mistake.
			if (annotation is not null && _suppressClickForAnnotation is not null &&
				(ReferenceEquals(annotation, _suppressClickForAnnotation) || annotation.Handle == _suppressClickForAnnotation.Handle))
			{
				_suppressClickForAnnotation = null;
				return;
			}

			// Handle cluster annotation selection
			if (ResolveAnnotationPeer(annotation) is MKClusterAnnotation clusterAnnotation)
			{
				OnClusterClicked(clusterAnnotation);
				// Deselect the cluster annotation to allow re-selection
				DeselectAnnotation(annotation, false);
				return;
			}

			var pin = GetPinForAnnotation(annotation!);

			if (pin == null)
				return;

			// SendMarkerClick() returns the value of PinClickedEventArgs.HideInfoWindow
			// Hide the info window by deselecting the annotation
			bool deselect = pin.SendMarkerClick();

			if (deselect)
				DeselectAnnotation(annotation, false);
		}

		void MkMapViewOnRegionChanged(object? sender, MKMapViewChangeEventArgs e)
		{
			if (_handlerRef.TryGetTarget(out IMapHandler? handler) && handler?.VirtualView != null)
				handler.VirtualView.VisibleRegion = new MapSpan(new Devices.Sensors.Location(Region.Center.Latitude, Region.Center.Longitude), Region.Span.LatitudeDelta, Region.Span.LongitudeDelta);
		}

		void MkMapViewOnUserLocationUpdated(object? sender, MKUserLocationEventArgs e)
		{
			if (e.UserLocation?.Location == null)
				return;

			if (_handlerRef.TryGetTarget(out IMapHandler? handler) && handler?.VirtualView != null)
			{
				var location = new Devices.Sensors.Location(
					e.UserLocation.Location.Coordinate.Latitude,
					e.UserLocation.Location.Coordinate.Longitude);
				handler.VirtualView.UserLocationUpdated(location);
			}
		}

		IMapPin GetPinForAnnotation(IMKAnnotation annotation)
		{
			IMapPin targetPin = null!;
			_handlerRef.TryGetTarget(out IMapHandler? handler);
			IMap map = handler?.VirtualView!;

			var pins = map.Pins; // snapshot once - the property copies on every access
			for (int i = 0; i < pins.Count; i++)
			{
				var pin = pins[i];
				if ((pin?.MarkerId as IMKAnnotation) == annotation)
				{
					targetPin = pin;
					break;
				}
			}

			return targetPin;
		}

		void AttachGestureToPin(MKAnnotationView mapPin, IMKAnnotation annotation)
		{
			var recognizers = mapPin.GestureRecognizers;

			if (recognizers != null)
			{
				foreach (var r in recognizers)
				{
					mapPin.RemoveGestureRecognizer(r);
				}
			}

			var recognizer = new UITapGestureRecognizer(g => OnCalloutClicked(annotation))
			{
				ShouldReceiveTouch = (gestureRecognizer, touch) =>
				{
					_lastTouchedView = touch.View;
					return true;
				}
			};

			mapPin.AddGestureRecognizer(recognizer);
		}

		void OnCalloutClicked(IMKAnnotation annotation)
		{
			// lookup pin
			var targetPin = GetPinForAnnotation(annotation);

			// pin not found. Must have been activated outside of forms
			if (targetPin == null)
				return;

			// if the tap happened on the annotation view itself, skip because this is what happens when the callout is showing
			// when the callout is already visible the tap comes in on a different view
			if (_lastTouchedView is MKAnnotationView)
				return;

			targetPin.SendMarkerClick();

			// SendInfoWindowClick() returns the value of PinClickedEventArgs.HideInfoWindow
			// Hide the info window by deselecting the annotation
			bool deselect = targetPin.SendInfoWindowClick();
			if (deselect)
				DeselectAnnotation(annotation, true);
		}

		T? GetMapElement<T>(IMKOverlay mkPolyline) where T : MKOverlayRenderer
		{
			_handlerRef.TryGetTarget(out IMapHandler? handler);
			var map = handler?.VirtualView;
			IMapElement mapElement = default!;
			for (int i = 0; i < map?.Elements.Count; i++)
			{
				var element = map.Elements[i];
				if (ReferenceEquals(element.MapElementId, mkPolyline))
				{
					mapElement = element;
					break;
				}
			}
			//Make sure we Disconnect old handler we don't want to reuse that one
			mapElement?.Handler?.DisconnectHandler();
			return mapElement?.ToHandler(handler?.MauiContext!).PlatformView as T;
		}

		static bool OnShouldReceiveMapTouch(UIGestureRecognizer recognizer, UITouch touch)
		{
			if (touch.View is MKAnnotationView)
				return false;

			return true;
		}

		static void OnMapClicked(UITapGestureRecognizer recognizer)
		{
			if (recognizer.View is not MauiMKMapView mauiMkMapView)
				return;

			var tapPoint = recognizer.LocationInView(mauiMkMapView);
			var tapGPS = mauiMkMapView.ConvertPoint(tapPoint, mauiMkMapView);

			if (mauiMkMapView._handlerRef.TryGetTarget(out IMapHandler? handler))
				handler?.VirtualView.Clicked(new Devices.Sensors.Location(tapGPS.Latitude, tapGPS.Longitude));

			void SendClickEvent(IMKOverlay overlay)
			{
				handler?.VirtualView.Elements
				.FirstOrDefault(x => x.MapElementId == overlay)?
				.Clicked();
			}

			// Hit-test overlays in order: Circle > Polygon > Polyline (first match wins)
			var overlays = mauiMkMapView.Overlays;
			if (overlays is null)
				return;

			foreach (var overlay in overlays)
			{
				if (overlay is MKCircle circle)
				{
					var center = new CLLocation(circle.Coordinate.Latitude, circle.Coordinate.Longitude);
					var touch = new CLLocation(tapGPS.Latitude, tapGPS.Longitude);
					var distance = center.DistanceFrom(touch);

					if (distance <= circle.Radius)
					{
						SendClickEvent(overlay);
						break;
					}
				}
				else if (overlay is MKPolygon polygon)
				{
					var tapCoord = new CLLocationCoordinate2D(tapGPS.Latitude, tapGPS.Longitude);
					var renderer = mauiMkMapView.GetViewForOverlayDelegate(mauiMkMapView, polygon) as MKPolygonRenderer;

					if (renderer?.Path is not null)
					{
						var mapPoint = MKMapPoint.FromCoordinate(tapCoord);
						var pointInRenderer = renderer.PointForMapPoint(mapPoint);

						if (renderer.Path.ContainsPoint(pointInRenderer, true))
						{
							SendClickEvent(overlay);
							break;
						}
					}
				}
				else if (overlay is MKPolyline polyline)
				{
					var renderer = mauiMkMapView.GetViewForOverlayDelegate(mauiMkMapView, polyline) as MKPolylineRenderer;

					if (renderer?.Path is not null)
					{
						var tapCoord = new CLLocationCoordinate2D(tapGPS.Latitude, tapGPS.Longitude);
						var mapPoint = MKMapPoint.FromCoordinate(tapCoord);
						var pointInRenderer = renderer.PointForMapPoint(mapPoint);

						// Use a minimum tap target width for easier polyline interaction
						var hitTestWidth = renderer.LineWidth < 44 ? (nfloat)44 : renderer.LineWidth;
						using var strokedPath = renderer.Path.CopyByStrokingPath(hitTestWidth, CoreGraphics.CGLineCap.Round, CoreGraphics.CGLineJoin.Round, 1);
						if (strokedPath?.ContainsPoint(pointInRenderer, true) == true)
						{
							SendClickEvent(overlay);
							break;
						}
					}
				}
			}
		}

		static void OnMapLongClicked(UILongPressGestureRecognizer recognizer)
		{
			// Only trigger on the began state to avoid multiple callbacks
			if (recognizer.State != UIGestureRecognizerState.Began)
				return;

			if (recognizer.View is not MauiMKMapView mauiMkMapView)
				return;

			var tapPoint = recognizer.LocationInView(mauiMkMapView);
			var tapGPS = mauiMkMapView.ConvertPoint(tapPoint, mauiMkMapView);

			if (mauiMkMapView._handlerRef.TryGetTarget(out IMapHandler? handler))
				handler?.VirtualView.LongClicked(new Devices.Sensors.Location(tapGPS.Latitude, tapGPS.Longitude));
		}

		// Materializes only when a cluster image provider actually enumerates the pins, so the
		// default/static-icon paths never pay the per-member lookup.
		sealed class LazyMapPinList : IReadOnlyList<IMapPin>
		{
			Func<List<IMapPin>>? _factory;
			List<IMapPin>? _pins;

			public LazyMapPinList(Func<List<IMapPin>> factory) => _factory = factory;

			List<IMapPin> Pins
			{
				get
				{
					if (_pins is null)
					{
						_pins = _factory!();
						_factory = null;
					}
					return _pins;
				}
			}

			public IMapPin this[int index] => Pins[index];

			// Materializes to stay consistent with the indexer/enumerator (IReadOnlyList
			// contract). Count-only consumers should use the provider's count parameter /
			// ClusterInfo.Count instead, which never touches this list.
			public int Count => Pins.Count;
			public IEnumerator<IMapPin> GetEnumerator() => Pins.GetEnumerator();
			IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
		}
	}
}
