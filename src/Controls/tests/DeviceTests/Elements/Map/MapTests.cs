using System.Linq;
using System.Threading.Tasks;
#if IOS || MACCATALYST
using System.Reflection;
using MapKit;
#endif
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Maps;
using Microsoft.Maui.Maps.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	// Android requires a Google Maps API key to instantiate MapView,
	// which is not available in the test environment.
#if IOS || MACCATALYST
	[CollectionDefinition(nameof(MapTests), DisableParallelization = true)]
	public class MapTestCollection { }

	[Collection(nameof(MapTests))]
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

		[Fact]
		public async Task InsertingMapElementAtStartPreservesNativeOverlayOrder()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var map = new Map();
				map.MapElements.Add(CreatePolygon());
				map.MapElements.Add(CreatePolygon());
				var handler = CreateHandler<MapHandler>(map);

				map.MapElements.Insert(0, CreatePolygon());

				Assert.Equal(
					map.MapElements.Select(element => Assert.IsAssignableFrom<IMKOverlay>(element.MapElementId).Handle),
					handler.PlatformView.OverlaysInLevel(MKOverlayLevel.AboveRoads).Select(overlay => overlay.Handle));
				Assert.Empty(handler.PlatformView.OverlaysInLevel(MKOverlayLevel.AboveLabels));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AppendingElementsHonorsCustomPropertyMapping(bool useViewMapper)
		{
			var mapper = new PropertyMapper<IMap, IMapHandler>(MapHandler.Mapper);
			var map = useViewMapper ? new MapWithElementsMapper(mapper) : new Map();
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<Map>(_ => new MapHandler(useViewMapper ? null : mapper))));
			var handler = Assert.IsType<MapHandler>(await CreateHandlerAsync(map));

			await InvokeOnMainThreadAsync(() =>
			{
				var updates = 0;
				// Customizations made after attachment must also disable the append fast path.
				mapper[nameof(IMap.Elements)] = (h, m) =>
				{
					updates++;
					MapHandler.MapElements(h, m);
				};

				map.MapElements.Add(CreatePolygon());

				Assert.Equal(1, updates);
				Assert.Single(handler.PlatformView.Overlays);
			});
		}

		[Fact]
		public async Task AppendingElementsHonorsGlobalPropertyMapping()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var originalMapper = MapHandler.Mapper;
				var updates = 0;
				try
				{
					MapHandler.Mapper = new PropertyMapper<IMap, IMapHandler>(originalMapper)
					{
						[nameof(IMap.Elements)] = (h, m) =>
						{
							updates++;
							MapHandler.MapElements(h, m);
						}
					};
					var map = new Map();
					var handler = CreateHandler<MapHandler>(map);
					updates = 0;

					map.MapElements.Add(CreatePolygon());

					Assert.Equal(1, updates);
					Assert.Single(handler.PlatformView.Overlays);
				}
				finally
				{
					MapHandler.Mapper = originalMapper;
				}
			});
		}

		[Fact]
		public async Task AppendingElementsHonorsInPlaceGlobalPropertyMapping()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				const string key = nameof(IMap.Elements);
				var mapper = MapHandler.Mapper;
				var map = new Map();
				var handler = CreateHandler<MapHandler>(map);
				var originalMapping = mapper.GetProperty(key);
				Assert.NotNull(originalMapping);

				// The typed indexer wraps delegates, so use the core setter to restore the exact mapping.
				var setProperty = typeof(PropertyMapper).GetMethod("SetPropertyCore", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(setProperty);
				var updates = 0;
				try
				{
					mapper.AppendToMapping(key, (_, _) => updates++);

					map.MapElements.Add(CreatePolygon());

					Assert.Equal(1, updates);
					Assert.Single(handler.PlatformView.Overlays);
				}
				finally
				{
					setProperty.Invoke(mapper, new object[] { key, originalMapping });
				}
			});
		}

		[Theory]
		[InlineData("Handler")]
		[InlineData("View")]
		[InlineData("Global")]
		public async Task AppendingElementsHonorsCustomMapperUpdateProperty(string mapperSource)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var originalMapper = MapHandler.Mapper;
				var mapper = new ElementsUpdatePropertyMapper(originalMapper);
				try
				{
					if (mapperSource == "Global")
						MapHandler.Mapper = mapper;

					EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
						handlers.AddHandler<Map>(_ => new MapHandler(mapperSource == "Handler" ? mapper : null))));
					var map = mapperSource == "View" ? new MapWithElementsMapper(mapper) : new Map();
					var handler = Assert.IsType<MapHandler>(CreateHandler(map));
					mapper.ElementsUpdates = 0;

					map.MapElements.Add(CreatePolygon());

					Assert.Equal(1, mapper.ElementsUpdates);
					Assert.Single(handler.PlatformView.Overlays);
				}
				finally
				{
					MapHandler.Mapper = originalMapper;
				}
			});
		}

		[Fact]
		public async Task AppendingElementsWorksWithoutAnElementsCommand()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<Map>(_ => new MapHandler(commandMapper: new CommandMapper<IMap, IMapHandler>()))));
			var map = new Map();
			var handler = Assert.IsType<MapHandler>(await CreateHandlerAsync(map));

			await InvokeOnMainThreadAsync(() =>
			{
				var polygon = CreatePolygon();
				map.MapElements.Add(polygon);

				Assert.NotNull(polygon.MapElementId);
				Assert.Single(handler.PlatformView.Overlays);
			});
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		public async Task EditingThenAppendingElementsPreservesDrawingOrder(int editedIndex)
		{
			var map = new Map();
			map.MapElements.Add(CreatePolygon());
			map.MapElements.Add(new Polyline
			{
				Geopath = { new Location(47.64, -122.14), new Location(47.65, -122.11) }
			});
			map.MapElements.Add(new Circle
			{
				Center = new Location(47.64, -122.14),
				Radius = Distance.FromMeters(500)
			});
			var handler = await CreateHandlerAsync<MapHandler>(map);

			await InvokeOnMainThreadAsync(() =>
			{
				map.MapElements[editedIndex].StrokeColor = Colors.Red;
				AssertDrawingOrder();

				var overlaysAfterEdit = handler.PlatformView.OverlaysInLevel(MKOverlayLevel.AboveRoads);
				map.MapElements.Add(CreatePolygon());

				AssertDrawingOrder();
				for (int i = 0; i < overlaysAfterEdit.Length; i++)
					Assert.Same(overlaysAfterEdit[i], map.MapElements[i].MapElementId);

				void AssertDrawingOrder()
				{
					Assert.Equal(
						map.MapElements.Select(element => Assert.IsAssignableFrom<IMKOverlay>(element.MapElementId).Handle),
						handler.PlatformView.OverlaysInLevel(MKOverlayLevel.AboveRoads).Select(overlay => overlay.Handle));
					Assert.Empty(handler.PlatformView.OverlaysInLevel(MKOverlayLevel.AboveLabels));
				}
			});
		}

		[Theory]
		[InlineData(MKOverlayLevel.AboveLabels)]
		[InlineData(MKOverlayLevel.AboveRoads)]
		public async Task EditingElementsPreservesOverlayLevelAndOrder(MKOverlayLevel level)
		{
			var map = new Map();
			for (int i = 0; i < 4; i++)
				map.MapElements.Add(CreatePolygon());
			var handler = await CreateHandlerAsync<MapHandler>(map);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformView = handler.PlatformView;
				foreach (var element in map.MapElements.Take(3))
				{
					var overlay = Assert.IsAssignableFrom<IMKOverlay>(element.MapElementId);
					platformView.RemoveOverlay(overlay);
					platformView.AddOverlay(overlay, level);
				}

				var otherLevel = level == MKOverlayLevel.AboveLabels
					? MKOverlayLevel.AboveRoads : MKOverlayLevel.AboveLabels;
				var otherOverlay = Assert.IsAssignableFrom<IMKOverlay>(map.MapElements[3].MapElementId);
				platformView.RemoveOverlay(otherOverlay);
				platformView.AddOverlay(otherOverlay, otherLevel);

				map.MapElements[1].StrokeColor = Colors.Red;

				Assert.Equal(
					map.MapElements.Take(3).Select(element => Assert.IsAssignableFrom<IMKOverlay>(element.MapElementId).Handle),
					platformView.OverlaysInLevel(level).Select(overlay => overlay.Handle));
				Assert.Equal(otherOverlay.Handle, Assert.Single(platformView.OverlaysInLevel(otherLevel)).Handle);
			});
		}

		[Fact]
		public async Task EditingClearedElementThenAppendingDoesNotRestoreRemovedOverlay()
		{
			var map = new Map();
			var removed = CreatePolygon();
			map.MapElements.Add(removed);
			var handler = await CreateHandlerAsync<MapHandler>(map);

			await InvokeOnMainThreadAsync(() =>
			{
				map.MapElements.Clear();
				removed.StrokeColor = Colors.Red;

				Assert.Null(removed.MapElementId);
				Assert.Empty(handler.PlatformView.Overlays);

				var appended = CreatePolygon();
				map.MapElements.Add(appended);

				Assert.Equal(appended.MapElementId, Assert.Single(handler.PlatformView.Overlays));
			});
		}

		class ElementsUpdatePropertyMapper : PropertyMapper<IMap, IMapHandler>, IPropertyMapper
		{
			public ElementsUpdatePropertyMapper(IPropertyMapper chained) : base(chained) { }

			public int ElementsUpdates { get; set; }

			void IPropertyMapper.UpdateProperty(IElementHandler handler, IElement view, string property)
			{
				if (property == nameof(IMap.Elements))
					ElementsUpdates++;

				UpdateProperty(handler, view, property);
			}
		}

		class MapWithElementsMapper : Map
		{
			public MapWithElementsMapper(PropertyMapper mapper) => propertyMapper = mapper;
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
