using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Java.Interop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Hosting;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Graphics)]
public partial class GraphicsTests : TestBase
{
	[Theory]
	[InlineData("DrawStringPoint")]
	[InlineData("DrawStringRectangle")]
	[InlineData("GetStringSize")]
	[InlineData("GetStringSizeWithAlignment")]
	public async Task TextOperationsDisposeTemporaryJavaPeers(string operation)
	{
		await InvokeOnMainThreadAsync(() =>
		{
			using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(200, 80, global::Android.Graphics.Bitmap.Config.Argb8888!);
			using var nativeCanvas = new global::Android.Graphics.Canvas(bitmap);
			using var canvas = new PlatformCanvas { Canvas = nativeCanvas, FontSize = 18 };
			var sizeService = new PlatformStringSizeService();
			var font = Microsoft.Maui.Graphics.Font.Default;

			Action run = operation switch
			{
				"DrawStringPoint" => () => canvas.DrawString("Hello MAUI", 0, 20, HorizontalAlignment.Left),
				"DrawStringRectangle" => () => canvas.DrawString("Hello MAUI", 0, 0, 200, 80, HorizontalAlignment.Left, VerticalAlignment.Top),
				"GetStringSize" => () => sizeService.GetStringSize("Hello MAUI", font, 18),
				"GetStringSizeWithAlignment" => () => sizeService.GetStringSize("Hello MAUI", font, 18, HorizontalAlignment.Center, VerticalAlignment.Center),
				_ => throw new ArgumentOutOfRangeException(nameof(operation))
			};

			// Warm up first so shared, lazily created paints (e.g. the cached measuring paint) are not counted as leaks or disposed below.
			run();
			var existingPeers = GetTextPeers();
			for (int i = 0; i < 20; i++)
				run();

			var remainingPeers = GetTextPeers();
			remainingPeers.ExceptWith(existingPeers);
			try
			{
				Assert.Empty(remainingPeers);
			}
			finally
			{
				foreach (var peer in remainingPeers)
					peer.Dispose();
			}
		});

		static HashSet<IJavaPeerable> GetTextPeers()
		{
			var peers = new HashSet<IJavaPeerable>(ReferenceEqualityComparer.Instance);
			foreach (var entry in JniEnvironment.Runtime.ValueManager.GetSurfacedPeers())
			{
				if (entry.SurfacedPeer.TryGetTarget(out var peer) &&
					peer.PeerReference.IsValid &&
					peer is global::Android.Text.StaticLayout or global::Android.Text.TextPaint or global::Android.Text.StaticLayout.Builder)
				{
					peers.Add(peer);
				}
			}
			return peers;
		}
	}

	[Fact]
	public async Task AttachingCanvasDoesNotCreateAnIdentityBaseMatrixPeer()
	{
		await InvokeOnMainThreadAsync(() =>
		{
			using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(40, 40, global::Android.Graphics.Bitmap.Config.Argb8888!);
			using var nativeCanvas = new global::Android.Graphics.Canvas(bitmap);
			nativeCanvas.Translate(10, 10);
			using var canvas = new PlatformCanvas();

			var matrices = SurfacedPeers.CreatedBy<global::Android.Graphics.Matrix>(() => canvas.Canvas = nativeCanvas);
			Assert.Single(matrices);
			canvas.FillColor = Colors.Red;
			canvas.FillRectangle(0, 0, 10, 10);
			Assert.Equal(Colors.Red.ToPlatform().ToArgb(), bitmap.GetPixel(15, 15));
		});
	}

	[Theory]
	[InlineData("clip-polygon")]
	[InlineData("clip-arcs")]
	[InlineData("fill-arcs")]
	[InlineData("draw-arcs")]
	[InlineData("segment-arc")]
	[InlineData("rotated-arcs")]
	public async Task PathOperationsDisposeTemporaryJavaPeers(string scenario)
	{
		await InvokeOnMainThreadAsync(() =>
		{
			using var context = new PlatformBitmapExportContext(240, 240);
			using var polygon = new PathF();
			using var arcs = new PathF();

			polygon.MoveTo(20, 20).LineTo(200, 20).LineTo(200, 200).LineTo(20, 200).Close();
			arcs.AddArc(20, 20, 200, 200, 0, 180, true);
			arcs.AddArc(20, 20, 200, 200, 180, 360, true);
			arcs.Close();

			var arcSegmentIndex = FindFirstArcSegmentIndex(arcs);
			Action run = scenario switch
			{
				"clip-polygon" => () => ClipPath(context.Canvas, polygon),
				"clip-arcs" => () => ClipPath(context.Canvas, arcs),
				"fill-arcs" => () => context.Canvas.FillPath(arcs, WindingMode.NonZero),
				"draw-arcs" => () => context.Canvas.DrawPath(arcs),
				"segment-arc" => () =>
				{
					using var path = arcs.AsAndroidPathFromSegment(arcSegmentIndex, 1, 1);
				},
				"rotated-arcs" => () =>
				{
					using var path = arcs.AsRotatedAndroidPath(new PointF(110, 110), 1, 1, 45);
				},
				_ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Unknown drawing scenario.")
			};

			run();
			var existingPeers = GetPathPeers();
			for (var i = 0; i < 20; i++)
				run();

			var additionalPeers = GetPathPeers();
			additionalPeers.ExceptWith(existingPeers);
			try
			{
				Assert.Empty(additionalPeers);
			}
			finally
			{
				foreach (var peer in additionalPeers)
					peer.Dispose();
			}
		});
	}

	static void ClipPath(ICanvas canvas, PathF path)
	{
		canvas.SaveState();
		try
		{
			canvas.ClipPath(path);
			canvas.FillRectangle(20, 20, 180, 180);
		}
		finally
		{
			canvas.RestoreState();
		}
	}

	static int FindFirstArcSegmentIndex(PathF path)
	{
		var index = 0;
		foreach (var segmentType in path.SegmentTypes)
		{
			if (segmentType == PathOperation.Arc)
				return index;

			index++;
		}

		throw new InvalidOperationException("The test path does not contain an arc segment.");
	}

	static HashSet<IJavaPeerable> GetPathPeers()
	{
		var peers = new HashSet<IJavaPeerable>(ReferenceEqualityComparer.Instance);
		foreach (var entry in JniEnvironment.Runtime.ValueManager.GetSurfacedPeers())
		{
			if (entry.SurfacedPeer.TryGetTarget(out var peer) &&
				peer.PeerReference.IsValid &&
				peer is global::Android.Graphics.Path or global::Android.Graphics.RectF)
			{
				peers.Add(peer);
			}
		}

		return peers;
	}

	[Fact]
	public async Task CanvasFontResolvesRegisteredEmbeddedFont()
	{
		// https://github.com/dotnet/maui/issues/9252
		var registrar = new FontRegistrar(new EmbeddedFontLoader());
		registrar.Register("dokdo_regular.ttf", "graphics-dokdo", GetType().Assembly);
		var manager = new FontManager(registrar);
		var previous = FontExtensions.TypefaceResolver;

		try
		{
			GraphicsFontResolver.Install(registrar, manager);

			await InvokeOnMainThreadAsync(() =>
			{
				var font = new Microsoft.Maui.Graphics.Font("graphics-dokdo");
				var expected = manager.GetTypeface(GraphicsFontResolver.ToFont(font));

				Assert.NotEqual(global::Android.Graphics.Typeface.Default, expected);
				Assert.True(expected.Equals(font.ToTypeface()));

				// The typeface must reach the text the canvas actually draws, not just the lookup.
				using var withFont = DrawText(font);
				using var withDefault = DrawText(Microsoft.Maui.Graphics.Font.Default);

				Assert.False(withFont.SameAs(withDefault));
			});
		}
		finally
		{
			FontExtensions.TypefaceResolver = previous;
		}

		static global::Android.Graphics.Bitmap DrawText(IFont font)
		{
			var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(200, 80, global::Android.Graphics.Bitmap.Config.Argb8888!)!;
			using var nativeCanvas = new global::Android.Graphics.Canvas(bitmap);
			using var canvas = new PlatformCanvas { Canvas = nativeCanvas, Font = font, FontSize = 40, FontColor = Colors.Black };

			canvas.DrawString("Maui", 0, 0, 200, 80, HorizontalAlignment.Left, VerticalAlignment.Top);

			return bitmap;
		}
	}

	[Fact]
	public void ConfigureFontsMakesRegisteredFontsAvailableToCanvas()
	{
		var previous = FontExtensions.TypefaceResolver;

		try
		{
			var builder = MauiApp.CreateBuilder(useDefaults: false);
			builder.ConfigureFonts(fonts => fonts.AddEmbeddedResourceFont(GetType().Assembly, "dokdo_regular.ttf", "configured-dokdo"));
			using var app = builder.Build();

			var expected = app.Services.GetRequiredService<IFontManager>().GetTypeface(Font.OfSize("configured-dokdo", 0, enableScaling: false));
			var actual = new Microsoft.Maui.Graphics.Font("configured-dokdo").ToTypeface();

			Assert.NotEqual(global::Android.Graphics.Typeface.Default, expected);
			Assert.True(expected.Equals(actual));
		}
		finally
		{
			FontExtensions.TypefaceResolver = previous;
		}
	}

	[Theory]
	[InlineData("serif")]
	[InlineData("dokdo_regular.ttf")]
	public Task UnregisteredCanvasFontKeepsNativeLookup(string name) =>
		InvokeOnMainThreadAsync(() =>
		{
			var previous = FontExtensions.TypefaceResolver;

			try
			{
				var font = new Microsoft.Maui.Graphics.Font(name);
				FontExtensions.TypefaceResolver = null;
				var expected = Measure(font);
				if (name == "dokdo_regular.ttf")
					Assert.NotEqual(Measure(Microsoft.Maui.Graphics.Font.Default), expected);

				var managerRequests = 0;
				GraphicsFontResolver.Install(new FontRegistrar(new EmbeddedFontLoader()), () =>
				{
					managerRequests++;
					return null;
				});
				Assert.NotNull(FontExtensions.TypefaceResolver);

				Assert.Equal(expected, Measure(font));
				Assert.Equal(0, managerRequests);
			}
			finally
			{
				FontExtensions.TypefaceResolver = previous;
			}
		});

	[Fact]
	public Task NativeAndroidFontNamesSwitchPreservesCollidingFamily() =>
		InvokeOnMainThreadAsync(() =>
		{
			const string switchName = "Microsoft.Maui.Graphics.UseNativeAndroidFontNames";
			const string nativeFamily = "cursive";
			AppContext.TryGetSwitch(switchName, out var previousSwitch);
			var previousResolver = FontExtensions.TypefaceResolver;

			try
			{
				var registrar = new FontRegistrar(new EmbeddedFontLoader());
				registrar.Register("dokdo_regular.ttf", nativeFamily);
				var manager = new FontManager(registrar);
				var font = new Microsoft.Maui.Graphics.Font(nativeFamily);
				var dokdo = manager.GetTypeface(Font.OfSize(nativeFamily, 0, enableScaling: false));
				var native = global::Android.Graphics.Typeface.Create(nativeFamily, global::Android.Graphics.TypefaceStyle.Normal);
				Assert.NotEqual(native, dokdo);

				AppContext.SetSwitch(switchName, false);
				GraphicsFontResolver.Install(registrar, manager);
				Assert.Equal(dokdo, font.ToTypeface());

				AppContext.SetSwitch(switchName, true);
				GraphicsFontResolver.Install(registrar, manager);
				Assert.Equal(native, font.ToTypeface());
				Assert.Equal(dokdo, manager.GetTypeface(Font.OfSize(nativeFamily, 0, enableScaling: false)));
			}
			finally
			{
				FontExtensions.TypefaceResolver = previousResolver;
				AppContext.SetSwitch(switchName, previousSwitch);
			}
		});

	[Fact]
	public Task RegisteredAndroidResourceFontKeepsNativeLookup() =>
		InvokeOnMainThreadAsync(() =>
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(26))
				return;

			const string name = "graphics_resource_only";
			var context = global::Android.App.Application.Context;
			var resources = context.Resources!;
			var id = resources.GetIdentifier(name, "font", context.PackageName);
			Assert.NotEqual(0, id);
			var expected = resources.GetFont(id);

			var previous = FontExtensions.TypefaceResolver;
			try
			{
				var registrar = new FontRegistrar(new EmbeddedFontLoader());
				registrar.Register(name + ".ttf", name);
				var manager = new FontManager(registrar);
				Assert.NotEqual(expected, manager.GetTypeface(Font.OfSize(name, 0, enableScaling: false)));

				GraphicsFontResolver.Install(registrar, manager);
				Assert.NotNull(FontExtensions.TypefaceResolver);
				Assert.Equal(expected, new Microsoft.Maui.Graphics.Font(name).ToTypeface());
			}
			finally
			{
				FontExtensions.TypefaceResolver = previous;
			}
		});

	[Fact]
	public Task RegisteredCanvasFontClampsAndroidWeight() =>
		InvokeOnMainThreadAsync(() =>
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(28))
				return;

			const string name = "weighted-dokdo";
			var previous = FontExtensions.TypefaceResolver;
			try
			{
				var registrar = new FontRegistrar(new EmbeddedFontLoader());
				registrar.Register("dokdo_regular.ttf", name);
				GraphicsFontResolver.Install(registrar, new FontManager(registrar));
				var maxWeight = new Microsoft.Maui.Graphics.Font(name, weight: 1000).ToTypeface();
				var overMaxWeight = new Microsoft.Maui.Graphics.Font(name, weight: 1001).ToTypeface();

				Assert.Equal(1000, overMaxWeight.Weight);
				Assert.Equal(maxWeight, overMaxWeight);
			}
			finally
			{
				FontExtensions.TypefaceResolver = previous;
			}
		});

	static float Measure(IFont font)
	{
		using var paint = new global::Android.Graphics.Paint { TextSize = 40 };
		paint.SetTypeface(font.ToTypeface());
		return paint.MeasureText("Maui WWW iii");
	}

	[Fact]
	public void RadialGradientWithZeroSizeDoesNotThrow()
	{
		var paint = new RadialGradientPaintStub(Colors.Red, Colors.Blue)
		{
			Center = new Point(0.5, 0.5),
			Radius = 0.5
		};

		var context = global::Android.App.Application.Context;
		using var drawable = new Microsoft.Maui.Graphics.MauiDrawable(context);

		drawable.SetBounds(0, 0, 0, 0);
		drawable.SetBackground(paint);

		using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(1, 1, global::Android.Graphics.Bitmap.Config.Argb8888!);
		using var canvas = new global::Android.Graphics.Canvas(bitmap);

		var ex = Record.Exception(() => drawable.Draw(canvas));
		Assert.Null(ex);
	}

	[Theory]
	[InlineData(0, 0, 0, 0)]
	[InlineData(10, 10, 100, 100)]
	[InlineData(0, 0, 10, 100)]
	[InlineData(0, 0, 100, 10)]
	[InlineData(50, 100, 100, 50)]
	[InlineData(15, 15, 50, 50)]
	public void RectFImplicitConversionTest(float x, float y, float width, float height)
	{
		var rectF = new Microsoft.Maui.Graphics.RectF(x, y, width, height);
		global::Android.Graphics.RectF aRectF = rectF;

		Assert.Equal(rectF.X, aRectF.Left);
		Assert.Equal(rectF.Y, aRectF.Top);
		Assert.Equal(rectF.Width, aRectF.Width());
		Assert.Equal(rectF.Height, aRectF.Height());
	}

	[Theory]
	[InlineData(0, 0, 0, 0)]
	[InlineData(10, 10, 100, 100)]
	[InlineData(0, 0, 10, 100)]
	[InlineData(0, 0, 100, 10)]
	[InlineData(50, 100, 100, 50)]
	[InlineData(15, 15, 50, 50)]
	public void RectFExplicitConversionTest(float x, float y, float width, float height)
	{
		var rectF = new Microsoft.Maui.Graphics.RectF(x, y, width, height);
		var aRectF = (global::Android.Graphics.RectF)rectF;

		Assert.Equal(rectF.X, aRectF.Left);
		Assert.Equal(rectF.Y, aRectF.Top);
		Assert.Equal(rectF.Width, aRectF.Width());
		Assert.Equal(rectF.Height, aRectF.Height());
	}

	[Theory]
	[InlineData(0, 0, 0, 0)]
	[InlineData(10, 10, 100, 100)]
	[InlineData(0, 0, 10, 100)]
	[InlineData(0, 0, 100, 10)]
	[InlineData(50, 100, 100, 50)]
	[InlineData(15, 15, 50, 50)]
	public void RectImplicitConversionTest(double x, double y, double width, double height)
	{
		var rect = new Microsoft.Maui.Graphics.Rect(x, y, width, height);
		global::Android.Graphics.Rect aRect = rect;

		Assert.Equal(rect.X, aRect.Left);
		Assert.Equal(rect.Y, aRect.Top);
		Assert.Equal(rect.Width, aRect.Width());
		Assert.Equal(rect.Height, aRect.Height());
	}

	[Theory]
	[InlineData(0, 0, 0, 0)]
	[InlineData(10, 10, 100, 100)]
	[InlineData(0, 0, 10, 100)]
	[InlineData(0, 0, 100, 10)]
	[InlineData(50, 100, 100, 50)]
	[InlineData(15, 15, 50, 50)]
	public void RectExplicitConversionTest(float x, float y, float width, float height)
	{
		var rect = new Microsoft.Maui.Graphics.Rect(x, y, width, height);
		var aRect = (global::Android.Graphics.Rect)rect;

		Assert.Equal(rect.X, aRect.Left);
		Assert.Equal(rect.Y, aRect.Top);
		Assert.Equal(rect.Width, aRect.Width());
		Assert.Equal(rect.Height, aRect.Height());
	}

	[Theory]
	[InlineData(0, 0)]
	[InlineData(100, 100)]
	[InlineData(10, 100)]
	[InlineData(100, 10)]
	[InlineData(50, 100)]
	[InlineData(15, 15)]
	public void PointFImplicitConversionTest(float x, float y)
	{
		var pointF = new Microsoft.Maui.Graphics.PointF(x, y);
		global::Android.Graphics.PointF aPointF = pointF;

		Assert.Equal(pointF.X, aPointF.X);
		Assert.Equal(pointF.Y, aPointF.Y);
	}

	[Theory]
	[InlineData(0, 0)]
	[InlineData(100, 100)]
	[InlineData(10, 100)]
	[InlineData(100, 10)]
	[InlineData(50, 100)]
	[InlineData(15, 15)]
	public void PointFExplicitConversionTest(float x, float y)
	{
		var pointF = new Microsoft.Maui.Graphics.PointF(x, y);
		var aPointF = (global::Android.Graphics.PointF)pointF;

		Assert.Equal(pointF.X, aPointF.X);
		Assert.Equal(pointF.Y, aPointF.Y);
	}

	[Theory]
	[InlineData(0, 0)]
	[InlineData(100, 100)]
	[InlineData(10, 100)]
	[InlineData(100, 10)]
	[InlineData(50, 100)]
	[InlineData(15, 15)]
	public void PointImplicitConversionTest(float x, float y)
	{
		var point = new Microsoft.Maui.Graphics.Point(x, y);
		global::Android.Graphics.Point aPoint = point;

		Assert.Equal(point.X, aPoint.X);
		Assert.Equal(point.Y, aPoint.Y);
	}

	[Theory]
	[InlineData(0, 0)]
	[InlineData(100, 100)]
	[InlineData(10, 100)]
	[InlineData(100, 10)]
	[InlineData(50, 100)]
	[InlineData(15, 15)]
	public void PointExplicitConversionTest(float x, float y)
	{
		var point = new Microsoft.Maui.Graphics.Point(x, y);
		var aPoint = (global::Android.Graphics.Point)point;

		Assert.Equal(point.X, aPoint.X);
		Assert.Equal(point.Y, aPoint.Y);
	}
}