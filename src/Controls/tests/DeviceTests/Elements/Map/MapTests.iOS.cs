using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MapKit;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Maps;
using Microsoft.Maui.Maps.Handlers;
using Microsoft.Maui.Maps.Platform;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Map)]
	public partial class MapTests : ControlsHandlerTestBase
	{
		void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Map, MapHandler>();
					handlers.AddHandler<Pin, MapPinHandler>();
					handlers.AddHandler<MapElement, MapElementHandler>();
				});
			});
		}

		[Fact(DisplayName = "Tapping Map With No Overlays Does Not Throw")]
		public async Task TappingMapWithNoOverlaysDoesNotThrow()
		{
			// Regression test for https://github.com/dotnet/maui/issues/34910
			// MKMapView.Overlays returns null when no overlays exist.
			// OnMapClicked iterated Overlays without null check -> NullReferenceException
			SetupBuilder();

			var map = new Map();

			await AttachAndRun<MapHandler>(map, async handler =>
			{
				await Task.Yield();

				var platformView = handler.PlatformView;
				Assert.NotNull(platformView);

				// Verify Overlays is indeed null when no overlays have been added
				// This is the root cause of issue #34910
				var overlays = platformView.Overlays;
				// MKMapView.Overlays returns null, not empty array
				// The fix guards against this before iterating

				// Invoke OnMapClicked via reflection (it's a static private method)
				var onMapClicked = typeof(MauiMKMapView).GetMethod(
					"OnMapClicked",
					BindingFlags.Static | BindingFlags.NonPublic);

				Assert.NotNull(onMapClicked);

				// Create a tap gesture recognizer attached to the map view
				// We need to use the actual gesture recognizers on the view
				var gestureRecognizers = platformView.GestureRecognizers;
				UITapGestureRecognizer tapRecognizer = null;
				if (gestureRecognizers is not null)
				{
					foreach (var gr in gestureRecognizers)
					{
						if (gr is UITapGestureRecognizer tap)
						{
							tapRecognizer = tap;
							break;
						}
					}
				}

				// If we found the tap recognizer, invoke OnMapClicked directly
				// This should NOT throw NullReferenceException
				if (tapRecognizer is not null)
				{
					var exception = Record.Exception(() => onMapClicked.Invoke(null, new object[] { tapRecognizer }));
					Assert.Null(exception);
				}
				else
				{
					// Fallback: Create our own recognizer and call OnMapClicked
					var testRecognizer = new UITapGestureRecognizer();
					platformView.AddGestureRecognizer(testRecognizer);

					var exception = Record.Exception(() => onMapClicked.Invoke(null, new object[] { testRecognizer }));
					Assert.Null(exception);

					platformView.RemoveGestureRecognizer(testRecognizer);
				}
			});
		}

		[Fact(DisplayName = "Pin ImageSource Runtime Change Updates Annotation View")]
		public async Task PinImageSourceRuntimeChangeUpdatesAnnotationView()
		{
			// Regression test for MauiMKMapView.UpdatePinImage: a Pin's ImageSource can change at
			// runtime after the pin is already on the map. Crossing the null/non-null boundary must
			// swap the annotation view type (MKMarkerAnnotationView <-> custom MKAnnotationView),
			// and changing between two custom images must refresh the image in place.
			SetupBuilder();

			var location = new Location(47.6062, -122.3321);
			var pin = new Pin
			{
				Label = "Test Pin",
				Location = location,
			};

			var map = new Map
			{
				Pins = { pin }
			};

			await AttachAndRun<MapHandler>(map, async handler =>
			{
				await Task.Yield();

				var platformView = handler.PlatformView;
				Assert.NotNull(platformView);

				// The harness attaches the platform view without sizing it, and MapKit only creates
				// annotation views for a laid-out map, so give it a real frame first.
				platformView.Frame = new CoreGraphics.CGRect(0, 0, 320, 480);

				map.MoveToRegion(new MapSpan(location, 0.01, 0.01));

				// 1. Pin renders with the default marker view (no ImageSource set).
				MKAnnotationView GetCurrentView()
				{
					if (pin.MarkerId is not IMKAnnotation a)
						return null;

					return platformView.ViewForAnnotation(a);
				}

				await AssertEventually(
					() => GetCurrentView() is not null,
					timeout: 5000,
					message: "Timed out waiting for the pin's annotation view to be created.");

				var initialView = GetCurrentView();
				Assert.True(initialView is MKMarkerAnnotationView or MKPinAnnotationView,
					$"Expected a default marker view, got {initialView?.GetType().Name ?? "null"}.");

				// 2. null -> custom: switching to a custom image swaps in a plain MKAnnotationView
				// showing that image (the annotation is removed/re-added, so re-resolve it each poll).
				pin.ImageSource = ImageSource.FromFile("red.png");

				await AssertEventually(
					() => GetCurrentView() is MKAnnotationView v
						&& v is not MKMarkerAnnotationView
						&& v is not MKPinAnnotationView
						&& v.Image is not null,
					timeout: 5000,
					message: "Timed out waiting for the pin's annotation view to switch to a custom image view.");

				// 3. custom -> custom: changing to another custom image refreshes the image in place,
				// the view stays a custom (non-marker) view.
				var previousImage = GetCurrentView().Image;
				pin.ImageSource = ImageSource.FromFile("black.png");

				await AssertEventually(
					() =>
					{
						var view = GetCurrentView();
						return view is not null
							&& view is not MKMarkerAnnotationView
							&& view is not MKPinAnnotationView
							&& view.Image is not null
							&& !ReferenceEquals(view.Image, previousImage);
					},
					timeout: 5000,
					message: "Timed out waiting for the pin's custom image to be updated to the new image.");

				// 4. custom -> null: clearing the ImageSource reverts the pin to the default marker view.
				pin.ImageSource = null;

				await AssertEventually(
					() => GetCurrentView() is MKMarkerAnnotationView or MKPinAnnotationView,
					timeout: 5000,
					message: "Timed out waiting for the pin's annotation view to revert to the default marker view.");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task IncrementalPinsMapperSupportsCustomPinImages(bool useCustomAnnotationDelegate)
		{
			var incrementalMappingCount = 0;
			var mapper = new PropertyMapper<IMap, IMapHandler>(MapHandler.Mapper)
			{
				[nameof(IMap.Pins)] = (handler, virtualMap) =>
				{
					incrementalMappingCount++;
					MapPinsIncrementally(handler, virtualMap);
				},
			};

			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Map>(_ => new MapHandler(mapper));
					handlers.AddHandler<Pin, MapPinHandler>();
				});
			});

			var location = new Location(47.6062, -122.3321);
			var pin = new Pin
			{
				Label = "Incremental Pin",
				Location = location,
				ImageSource = ImageSource.FromFile("red.png"),
			};
			var map = new Map();

			await AttachAndRun(map, async (IPlatformViewHandler platformHandler) =>
			{
				var handler = Assert.IsType<MapHandler>(platformHandler);
				var platformView = handler.PlatformView;
				platformView.Frame = new CoreGraphics.CGRect(0, 0, 320, 480);
				map.MoveToRegion(new MapSpan(location, 0.01, 0.01));

				using var initialImage = useCustomAnnotationDelegate ? UIImage.FromBundle("red.png") : null;
				var nativeMap = (MKMapView)platformView;
				var originalDelegate = nativeMap.GetViewForAnnotation;
				try
				{
					if (useCustomAnnotationDelegate)
					{
						Assert.NotNull(initialImage);
						nativeMap.GetViewForAnnotation = (_, candidate) =>
							pin.MarkerId is IMKAnnotation pinAnnotation && candidate.Handle == pinAnnotation.Handle
								? new MKAnnotationView(candidate, "app-pin") { Image = initialImage }
								: null;
					}

					var previousMappingCount = incrementalMappingCount;
					map.Pins.Add(pin);
					Assert.Equal(previousMappingCount + 1, incrementalMappingCount);
					var annotation = Assert.IsAssignableFrom<IMKAnnotation>(pin.MarkerId);
					await AssertEventually(
						() => platformView.ViewForAnnotation(annotation)?.Image is not null,
						timeout: 5000,
						message: "Timed out waiting for the incrementally added pin's custom image.");

					var view = Assert.IsType<MKAnnotationView>(platformView.ViewForAnnotation(annotation));
					var oldImage = Assert.IsType<UIImage>(view.Image);
					if (useCustomAnnotationDelegate)
					{
						Assert.Equal("app-pin", view.ReuseIdentifier);
						Assert.Equal(initialImage.Handle, oldImage.Handle);
					}

					pin.ImageSource = ImageSource.FromFile("black.png");
					await AssertEventually(
						() => view.Image is { } image && image.Handle != oldImage.Handle,
						timeout: 5000,
						message: "Timed out waiting for the custom view's pin image to update.");
					Assert.Equal(view.Handle, platformView.ViewForAnnotation(annotation)?.Handle);
				}
				finally
				{
					if (useCustomAnnotationDelegate)
						nativeMap.GetViewForAnnotation = originalDelegate;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task PendingPinImageCannotOverwriteNewerImage(bool rebuildPins) => InvokeOnMainThreadAsync(async () =>
		{
			var service = new ControlledPinImageService();
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureImageSources(services => services.AddService<IFontImageSource>(_ => service));
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Map, MapHandler>();
					handlers.AddHandler<Pin, MapPinHandler>();
				});
			});

			var location = new Location(47.6062, -122.3321);
			var source = new FontImageSource { Glyph = "X", Color = Colors.Blue };
			var pin = new Pin { Label = "Pin", ImageSource = source, Location = location };
			var map = new Map { Pins = { pin } };
			await AttachAndRun<MapHandler>(map, async handler =>
			{
				var platformView = handler.PlatformView;
				try
				{
					platformView.Frame = new CoreGraphics.CGRect(0, 0, 320, 480);
					map.MoveToRegion(new MapSpan(location, 0.01, 0.01));
					var annotation = Assert.IsAssignableFrom<IMKAnnotation>(pin.MarkerId);
					await AssertEventually(() => platformView.ViewForAnnotation(annotation) is not null, timeout: 5000);
					var liveView = platformView.ViewForAnnotation(annotation);
					Assert.IsType<MKAnnotationView>(liveView);

					// Rebuilding can replace the live view. Keep the target fixed in that case so
					// only generation invalidation, not view replacement, can reject the old load.
					using var fixedView = rebuildPins ? new MKAnnotationView(annotation, "controlled-pin") : null;
					var view = fixedView ?? liveView;
					var controlIndex = service.Loads.Count;
					var control = ApplyPinImage(platformView, view, pin);
					Assert.Equal(controlIndex + 1, service.Loads.Count);
					service.Complete(controlIndex, UIImage.FromBundle("black.png"));
					await control.WaitAsync(TimeSpan.FromSeconds(5));
					var controlImage = Assert.IsType<UIImage>(view.Image);

					var oldLoadIndex = service.Loads.Count;
					var oldApply = ApplyPinImage(platformView, view, pin);
					Assert.Equal(oldLoadIndex + 1, service.Loads.Count);

					if (rebuildPins)
					{
						MapHandler.MapPins(handler, map);
						Assert.Equal(annotation.Handle, Assert.IsAssignableFrom<IMKAnnotation>(pin.MarkerId).Handle);
						var newLoadIndex = service.Loads.Count;
						var newApply = ApplyPinImage(platformView, view, pin);
						Assert.Equal(newLoadIndex + 1, service.Loads.Count);
						service.Complete(newLoadIndex, UIImage.FromBundle("red.png"));
						await newApply.WaitAsync(TimeSpan.FromSeconds(5));
					}
					else
					{
						var newLoadIndex = service.Loads.Count;
						source.Color = Colors.Red;
						Assert.Equal(newLoadIndex + 1, service.Loads.Count);
						service.Complete(newLoadIndex, UIImage.FromBundle("red.png"));
						await AssertEventually(() => view.Image is { } image && image.Handle != controlImage.Handle, timeout: 5000);
					}

					Assert.Same(source, pin.ImageSource);
					var latestImage = Assert.IsType<UIImage>(view.Image);
					Assert.NotEqual(controlImage.Handle, latestImage.Handle);
					service.Complete(oldLoadIndex, UIImage.FromBundle("black.png"));
					await oldApply.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(latestImage.Handle, view.Image?.Handle);
				}
				finally
				{
					service.ReleasePendingLoads();
				}
			});
		});

		static Task ApplyPinImage(MauiMKMapView mapView, MKAnnotationView view, Pin pin)
		{
			var method = typeof(MauiMKMapView).GetMethod("ApplyCustomImageAsync", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(method);
			return (Task)method.Invoke(mapView, new object[] { view, pin });
		}

		static void MapPinsIncrementally(IMapHandler handler, IMap map)
		{
			foreach (IMapPin pin in map.Pins)
			{
				if (pin.ToHandler(handler.MauiContext!).PlatformView is IMKAnnotation annotation)
				{
					pin.MarkerId = annotation;
					handler.PlatformView.AddAnnotation(annotation);
				}
			}
		}

		sealed class ControlledPinImageService : ImageSourceService, IImageSourceService<IFontImageSource>
		{
			public List<TaskCompletionSource<IImageSourceServiceResult<UIImage>>> Loads { get; } = new();

			public override Task<IImageSourceServiceResult<UIImage>> GetImageAsync(IImageSource imageSource, float scale = 1, CancellationToken cancellationToken = default)
			{
				var load = new TaskCompletionSource<IImageSourceServiceResult<UIImage>>(TaskCreationOptions.RunContinuationsAsynchronously);
				Loads.Add(load);
				return load.Task;
			}

			public void Complete(int index, UIImage image)
			{
				Assert.NotNull(image);
				Loads[index].SetResult(new ImageSourceServiceResult(image, image.Dispose));
			}

			public void ReleasePendingLoads()
			{
				foreach (var load in Loads)
					load.TrySetResult(null);
			}
		}

		[Fact(DisplayName = "Cluster Marshalled As A Protocol Wrapper Gets The Cluster View")]
		public async Task ClusterMarshalledAsProtocolWrapperGetsClusterView()
		{
			// Regression test for https://github.com/dotnet/maui/issues/37806
			// MapKit invokes the GetViewForAnnotation block with the annotation marshalled as
			// MKAnnotationWrapper - an INativeObject that is not an NSObject - so managed type
			// checks never recognised the cluster and every cluster fell through to the ordinary
			// pin path, silently ignoring ClusterImageSource/ClusterImageProvider.
			SetupBuilder();

			var map = new Map { IsClusteringEnabled = true };

			await AttachAndRun<MapHandler>(map, async handler =>
			{
				await Task.Yield();

				var platformView = handler.PlatformView;
				Assert.NotNull(platformView);

				using var member = new MKPointAnnotation
				{
					Coordinate = new CoreLocation.CLLocationCoordinate2D(47.6062, -122.3321),
				};
				using var cluster = new MKClusterAnnotation(new IMKAnnotation[] { member });

				var view = InvokeGetViewForAnnotation(platformView, WrapAsProtocolWrapper(cluster));

				Assert.NotNull(view);
				Assert.Equal("clusterPin", view.ReuseIdentifier);
			});
		}

		[Fact(DisplayName = "Disposed Cluster Annotation Is Not Treated As A Cluster")]
		public Task DisposedClusterAnnotationIsNotTreatedAsACluster() => InvokeOnMainThreadAsync(() =>
		{
			// A cluster whose managed peer was disposed while a MapKit callback was in flight has a
			// zero handle; treating it as a cluster throws ObjectDisposedException from
			// MemberAnnotations inside the callback.
			var member = new MKPointAnnotation
			{
				Coordinate = new CoreLocation.CLLocationCoordinate2D(47.6062, -122.3321),
			};
			var cluster = new MKClusterAnnotation(new IMKAnnotation[] { member });
			cluster.Dispose();
			member.Dispose();

			Assert.Null(InvokeResolveAnnotationPeer(cluster));
		});

		// MapKit marshals the annotation into the GetViewForAnnotation block as the generated
		// protocol wrapper for IMKAnnotation. It cannot be produced by the public runtime helpers
		// (Runtime.GetINativeObject resolves the typed peer instead), so build the same wrapper the
		// runtime hands us.
		static IMKAnnotation WrapAsProtocolWrapper(MKClusterAnnotation cluster)
		{
			var wrapperType = typeof(IMKAnnotation).Assembly.GetType("MapKit.MKAnnotationWrapper");
			Assert.NotNull(wrapperType);

			var wrapper = Activator.CreateInstance(wrapperType, cluster.Handle, false) as IMKAnnotation;
			Assert.NotNull(wrapper);
			Assert.IsNotType<MKClusterAnnotation>(wrapper);

			return wrapper;
		}

		static MKAnnotationView InvokeGetViewForAnnotation(MauiMKMapView mapView, IMKAnnotation annotation)
		{
			var method = typeof(MauiMKMapView).GetMethod(
				"GetViewForAnnotation",
				BindingFlags.Instance | BindingFlags.NonPublic,
				new[] { typeof(MKMapView), typeof(IMKAnnotation) });

			Assert.NotNull(method);

			return (MKAnnotationView)method.Invoke(mapView, new object[] { mapView, annotation });
		}

		static Foundation.NSObject InvokeResolveAnnotationPeer(IMKAnnotation annotation)
		{
			var method = typeof(MauiMKMapView).GetMethod(
				"ResolveAnnotationPeer",
				BindingFlags.Static | BindingFlags.NonPublic);

			Assert.NotNull(method);

			return (Foundation.NSObject)method.Invoke(null, new object[] { annotation });
		}
	}
}
