using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Maps;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	// Android requires a Google Maps API key to instantiate MapView,
	// which is not available in the test environment.
#if IOS || MACCATALYST
	[Category(TestCategory.Map)]
	public partial class MapTests : ControlsHandlerTestBase
	{
		static Polygon CreatePolygon() => new()
		{
			Geopath =
			{
				new Location(47.6458, -122.1419),
				new Location(47.6458, -122.1119),
				new Location(47.6558, -122.1119),
				new Location(47.6558, -122.1419)
			}
		};

		[Fact]
		public async Task AppendingElementsPreservesExistingNativeOverlays()
		{
			var map = new Map();
			var first = CreatePolygon();
			map.MapElements.Add(first);
			var handler = await CreateHandlerAsync<Microsoft.Maui.Maps.Handlers.MapHandler>(map);

			await InvokeOnMainThreadAsync(() =>
			{
				var firstOverlay = first.MapElementId;
				Assert.NotNull(firstOverlay);

				for (int i = 0; i < 100; i++)
				{
					map.MapElements.Add(CreatePolygon());
					Assert.Same(firstOverlay, first.MapElementId);
				}

				Assert.Equal(101, handler.PlatformView.Overlays.Length);
				Assert.All(map.MapElements, element => Assert.NotNull(element.MapElementId));

				map.MapElements.Clear();

				Assert.Null(first.MapElementId);
				Assert.Empty(handler.PlatformView.Overlays);
			});
		}

		// Regression test for https://github.com/dotnet/maui/issues/30097
		[Fact]
		public async Task ClearMapElementsResetsMapElementId()
		{
			var map = new Map();
			await CreateHandlerAsync<Microsoft.Maui.Maps.Handlers.MapHandler>(map);

			var polygon1 = CreatePolygon();
			var polygon2 = CreatePolygon();

			// Multiple add/clear cycles reproduce the original issue
			for (int cycle = 0; cycle < 3; cycle++)
			{
				await InvokeOnMainThreadAsync(() =>
				{
					map.MapElements.Add(polygon1);
					map.MapElements.Add(polygon2);
				});

				Assert.Equal(2, map.MapElements.Count);

				await InvokeOnMainThreadAsync(() => map.MapElements.Clear());

				Assert.Empty(map.MapElements);
				Assert.Null(polygon1.MapElementId);
				Assert.Null(polygon2.MapElementId);
			}
		}

		[Fact]
		public async Task ClearResetsMapElementIdForAllElementTypes()
		{
			var map = new Map();
			await CreateHandlerAsync<Microsoft.Maui.Maps.Handlers.MapHandler>(map);

			var polygon = CreatePolygon();

			var polyline = new Polyline
			{
				Geopath =
				{
					new Location(47.6358, -122.1319),
					new Location(47.6378, -122.1299),
					new Location(47.6398, -122.1279)
				}
			};

			var circle = new Circle
			{
				Center = new Location(47.6400, -122.1300),
				Radius = Distance.FromMeters(500)
			};

			await InvokeOnMainThreadAsync(() =>
			{
				map.MapElements.Add(polygon);
				map.MapElements.Add(polyline);
				map.MapElements.Add(circle);
			});

			Assert.Equal(3, map.MapElements.Count);

			await InvokeOnMainThreadAsync(() => map.MapElements.Clear());

			Assert.Empty(map.MapElements);
			Assert.Null(polygon.MapElementId);
			Assert.Null(polyline.MapElementId);
			Assert.Null(circle.MapElementId);
		}

		[Fact]
		public async Task RemoveSingleElementPreservesOtherMapElementIds()
		{
			var map = new Map();
			await CreateHandlerAsync<Microsoft.Maui.Maps.Handlers.MapHandler>(map);

			var polygon1 = CreatePolygon();
			var polygon2 = CreatePolygon();

			await InvokeOnMainThreadAsync(() =>
			{
				map.MapElements.Add(polygon1);
				map.MapElements.Add(polygon2);
			});

			await InvokeOnMainThreadAsync(() => map.MapElements.Remove(polygon1));

			Assert.Single(map.MapElements);
			Assert.Contains(polygon2, map.MapElements);
			Assert.NotNull(polygon2.MapElementId);
		}

		[Fact]
		public async Task UpdatingSingleElementPreservesTrackingForOtherElements()
		{
			var map = new Map();
			var handler = await CreateHandlerAsync<Microsoft.Maui.Maps.Handlers.MapHandler>(map);
			var platformView = handler.PlatformView;

			var polyline1 = new Polyline
			{
				Geopath =
				{
					new Location(47.60, -122.33),
					new Location(47.61, -122.33)
				}
			};
			var polyline2 = new Polyline
			{
				Geopath =
				{
					new Location(47.62, -122.34),
					new Location(47.63, -122.34)
				}
			};

			await InvokeOnMainThreadAsync(() =>
			{
				map.MapElements.Add(polyline1);
				map.MapElements.Add(polyline2);
			});

			Assert.NotNull(polyline1.MapElementId);
			Assert.NotNull(polyline2.MapElementId);

			var overlaysBefore = await InvokeOnMainThreadAsync(() => platformView.Overlays?.Length);
			var polyline2IdBefore = polyline2.MapElementId;

			await InvokeOnMainThreadAsync(() => polyline1.Geopath.Add(new Location(47.62, -122.33)));

			// Updating polyline1 must not leak/drop native overlays or disturb polyline2's overlay.
			var overlaysAfter = await InvokeOnMainThreadAsync(() => platformView.Overlays?.Length);
			Assert.Equal(overlaysBefore, overlaysAfter);
			Assert.Same(polyline2IdBefore, polyline2.MapElementId);

			await InvokeOnMainThreadAsync(() => map.MapElements.Clear());

			Assert.Null(polyline1.MapElementId);
			Assert.Null(polyline2.MapElementId);
		}

		// Regression test for https://github.com/dotnet/maui/issues/35479
		[Fact]
		public Task DisconnectClearsNativeMapStateBeforePooling() => InvokeOnMainThreadAsync(async () =>
		{
			var map = new Map();
			var handler = await CreateHandlerAsync<Microsoft.Maui.Maps.Handlers.MapHandler>(map);
			var platformView = handler.PlatformView;

			var polygon = CreatePolygon();
			var pin = new Pin
			{
				Label = "Pin",
				Location = new Location(47.6458, -122.1419)
			};

			await InvokeOnMainThreadAsync(() =>
			{
				map.Pins.Add(pin);
				map.MapElements.Add(polygon);
			});

			Assert.NotNull(polygon.MapElementId);
			Assert.True(platformView.Annotations?.Length > 0);
			Assert.True(platformView.Overlays?.Length > 0);

			await InvokeOnMainThreadAsync(() => ((IElementHandler)handler).DisconnectHandler());

			Assert.Single(map.Pins);
			Assert.Single(map.MapElements);
			Assert.Null(polygon.MapElementId);
			Assert.True(platformView.Annotations is null || platformView.Annotations.Length == 0);
			Assert.True(platformView.Overlays is null || platformView.Overlays.Length == 0);
		});
	}
#endif
}
