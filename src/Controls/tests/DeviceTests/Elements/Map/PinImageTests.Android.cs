#nullable enable

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Gms.Maps.Model;
using Android.Graphics.Drawables;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Maps.Handlers;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using AColor = Android.Graphics.Color;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Map)]
	public class PinImageTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task InitialPinImageUsesLatestGeneration(bool changeBeforeMarkerExists) => InvokeOnMainThreadAsync(async () =>
		{
			var service = SetupBuilder();
			var map = new Map();
			var source = new FontImageSource { Glyph = "X", Color = Colors.Blue };
			var pin = CreatePin(source);

			await AttachAndRun<MapHandler>(map, async handler =>
			{
				try
				{
					await AssertEventually(() => handler.Map is not null, timeout: 10000, message: "Timed out waiting for the native GoogleMap.");
					map.Pins.Add(pin);
					await AssertEventually(() => service.Loads.Count == 1, timeout: 5000);
					Assert.Null(pin.MarkerId);
					var options = Assert.IsType<MapPinHandler>(pin.Handler).PlatformView;

					if (changeBeforeMarkerExists)
					{
						source.Color = Colors.Red;
						Assert.Same(source, pin.ImageSource);
						Assert.Single(service.Loads);
					}

					service.Complete(0, AColor.Blue);
					await AssertEventually(() => pin.MarkerId is string, timeout: 5000);

					if (changeBeforeMarkerExists)
					{
						await AssertEventually(() => service.Loads.Count == 2, timeout: 5000);
						Assert.Null(options.Icon);
						service.Complete(1, AColor.Red);
					}

					await AssertEventually(() => options.Icon is not null, timeout: 5000);
				}
				finally
				{
					service.ReleasePendingLoads();
				}
			});
		});

		[Fact]
		public Task PendingPinImageCannotOverwriteNewerImage() => InvokeOnMainThreadAsync(async () =>
		{
			var service = SetupBuilder();
			var map = new Map();
			var pin = CreatePin(null);

			await AttachAndRun<MapHandler>(map, async handler =>
			{
				try
				{
					await AssertEventually(() => handler.Map is not null, timeout: 10000, message: "Timed out waiting for the native GoogleMap.");
					map.Pins.Add(pin);
					await AssertEventually(() => pin.MarkerId is string, timeout: 5000);
					var options = Assert.IsType<MapPinHandler>(pin.Handler).PlatformView;
					var source = new FontImageSource { Glyph = "X", Color = Colors.Blue };
					pin.ImageSource = source;
					await AssertEventually(() => service.Loads.Count == 1, timeout: 5000);

					// Observe the exact stale update task. The Android cache shares the in-flight
					// load with the update triggered by the ImageSource notification above.
					var staleApply = ApplyPinImage(handler, pin);
					Assert.Single(service.Loads);
					source.Color = Colors.Red;
					Assert.Same(source, pin.ImageSource);
					await AssertEventually(() => service.Loads.Count == 2, timeout: 5000);
					service.Complete(1, AColor.Red);
					await AssertEventually(() => options.Icon is not null, timeout: 5000);
					var latestIcon = options.Icon;

					service.Complete(0, AColor.Blue);
					await staleApply.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.True(latestIcon!.Equals(options.Icon));
				}
				finally
				{
					service.ReleasePendingLoads();
				}
			});
		});

		ControlledPinImageService SetupBuilder()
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
			return service;
		}

		static Pin CreatePin(FontImageSource? source) =>
			new() { Label = "Pin", ImageSource = source, Location = new Location(47.6062, -122.3321) };

		static Task ApplyPinImage(MapHandler handler, Pin pin)
		{
			const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
			var markersField = typeof(MapHandler).GetField("_markers", Flags);
			Assert.NotNull(markersField);
			var markers = Assert.IsType<List<Marker>>(markersField.GetValue(handler));
			var marker = Assert.Single(markers);
			var method = typeof(MapHandler).GetMethod("UpdatePinImageSourceAsync", Flags);
			Assert.NotNull(method);
			return Assert.IsAssignableFrom<Task>(method.Invoke(handler, new object[] { pin, marker, CancellationToken.None }));
		}

		sealed class ControlledPinImageService : ImageSourceService, IImageSourceService<IFontImageSource>
		{
			public List<TaskCompletionSource<IImageSourceServiceResult<Drawable>?>> Loads { get; } = new();

			public override Task<IImageSourceServiceResult<Drawable>?> GetDrawableAsync(
				IImageSource imageSource, Context context, CancellationToken cancellationToken = default)
			{
				var load = new TaskCompletionSource<IImageSourceServiceResult<Drawable>?>(TaskCreationOptions.RunContinuationsAsynchronously);
				Loads.Add(load);
				return load.Task;
			}

			public void Complete(int index, AColor color)
			{
				var drawable = new ColorDrawable(color);
				Loads[index].SetResult(new ImageSourceServiceResult(drawable, drawable.Dispose));
			}

			public void ReleasePendingLoads()
			{
				foreach (var load in Loads)
					load.TrySetResult(null);
			}
		}
	}
}
