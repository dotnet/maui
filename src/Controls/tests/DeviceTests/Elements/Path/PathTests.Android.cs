using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using AColor = Android.Graphics.Color;
using ARect = Android.Graphics.Rect;
using JavaClass = Java.Lang.Class;

namespace Microsoft.Maui.DeviceTests
{
	public partial class PathTests
	{
		static async Task AssertOverflowPixel(LayoutHandler layoutHandler, PathHandler pathHandler, Color color, int x, int y)
		{
			var native = layoutHandler.PlatformView;
			var wrapper = (WrapperView)pathHandler.ContainerView;
			var density = native.Context.GetDisplayDensity();
			await AssertEventually(() => native.Width > 0 &&
				pathHandler.PlatformView.Width > 0 && pathHandler.PlatformView.Height > 0 &&
				(pathHandler.PlatformView.RenderingBounds is not { } bounds ||
					(pathHandler.PlatformView.Width == (int)Math.Ceiling(bounds.Right * density) - (int)Math.Floor(bounds.Left * density) &&
					pathHandler.PlatformView.Height == (int)Math.Ceiling(bounds.Bottom * density) - (int)Math.Floor(bounds.Top * density))));

			using var bitmap = ABitmap.CreateBitmap(native.Width, native.Height, ABitmap.Config.Argb8888!);
			using var canvas = new ACanvas(bitmap);
			native.Draw(canvas);
			bitmap.AssertColorAtPoint(color.ToPlatform(),
				wrapper.Left + (int)Math.Round(x * density), wrapper.Top + (int)Math.Round(y * density));
		}

		[Theory]
		[InlineData(-50, false, false)]
		[InlineData(50, false, false)]
		[InlineData(50, true, false)]
		[InlineData(-50, false, true)]
		public Task RenderTransformShadowDrawsOutsideLayoutBounds(int translationX, bool rightToLeft, bool clip) => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				Fill = Brush.Red,
				Stroke = null,
				FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
				Clip = clip ? new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) } : null,
				RenderTransform = new TranslateTransform { X = translationX },
				Shadow = new Shadow { Brush = Brush.Black, Opacity = 1, Radius = 0, Offset = new Point(0, 20) },
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(CreateOverflowLayout(path), async handler =>
			{
				await AssertEventually(() => path.Handler?.PlatformView is MauiShapeView { Width: > 0 });
				var pathHandler = Assert.IsType<PathHandler>(path.Handler);
				var overflowsToLeft = rightToLeft || translationX < 0;
				var overflowX = overflowsToLeft ? -25 : 125;
				await AssertOverflowPixel(handler, pathHandler, clip ? Colors.White : Colors.Red, overflowX, 50);
				await AssertOverflowPixel(handler, pathHandler, Colors.Black, overflowsToLeft ? 25 : 75, 110);
				await AssertOverflowPixel(handler, pathHandler, clip ? Colors.White : Colors.Black, overflowX, 110);
				await AssertOverflowPixel(handler, pathHandler, Colors.White, overflowX, 130);
				Assert.Equal(OverflowLayoutBounds, ((IView)path).Frame);
			});
		});

		[Fact]
		public Task RenderTransformShadowCaptureIsBoundedByClip() => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				Fill = Brush.Red,
				Stroke = null,
				Clip = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				RenderTransform = new TranslateTransform { X = -400, Y = -400 },
				Shadow = new Shadow { Brush = Brush.Black, Opacity = 1, Radius = 0, Offset = new Point(0, 20) },
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(CreateOverflowLayout(path), async handler =>
			{
				await AssertEventually(() => path.Handler?.PlatformView is MauiShapeView { Width: > 0 });
				var pathHandler = Assert.IsType<PathHandler>(path.Handler);
				await AssertOverflowPixel(handler, pathHandler, Colors.White, 25, 110);

				using var type = JavaClass.FromType(typeof(PlatformWrapperView));
				using var field = type.GetDeclaredField("shadowBitmap");
				field.Accessible = true;
				Assert.Null(field.Get(pathHandler.ContainerView));
			});
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RenderTransformShadowDoesNotCaptureGapBeforeTranslatedPath(bool hasBackground) => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				Fill = Brush.Red,
				Background = hasBackground ? Brush.Yellow : null,
				Stroke = null,
				RenderTransform = new TranslateTransform { X = 400, Y = 400 },
				Shadow = new Shadow { Brush = Brush.Black, Opacity = 1, Radius = 0, Offset = new Point(-400, -380) },
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(CreateOverflowLayout(path), async handler =>
			{
				await AssertEventually(() => path.Handler?.PlatformView is MauiShapeView { Width: > 0 });
				var pathHandler = Assert.IsType<PathHandler>(path.Handler);
				await AssertOverflowPixel(handler, pathHandler, Colors.Black, 25, 110);

				using var type = JavaClass.FromType(typeof(PlatformWrapperView));
				using var field = type.GetDeclaredField("shadowBitmap");
				field.Accessible = true;
				var shadowBitmap = Assert.IsType<ABitmap>(field.Get(pathHandler.ContainerView));
				var wrapper = (WrapperView)pathHandler.ContainerView;
				Assert.InRange(shadowBitmap.Width, 1, wrapper.Width + 52);
				Assert.InRange(shadowBitmap.Height, 1, wrapper.Height + 52);
			});
		});

		[Fact]
		public Task RenderTransformShadowCaptureFollowsCanvasClip() => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				Fill = Brush.Red,
				Stroke = null,
				RenderTransform = new ScaleTransform { ScaleX = 8, ScaleY = 8 },
				Shadow = new Shadow { Brush = Brush.Black, Opacity = 1, Radius = 4, Offset = new Point(-100, 0) },
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(CreateOverflowLayout(path), async handler =>
			{
				await AssertEventually(() => path.Handler?.PlatformView is MauiShapeView { RenderingBounds: { Right: 800 }, Width: > 0 });
				var pathHandler = Assert.IsType<PathHandler>(path.Handler);
				var native = handler.PlatformView;
				var wrapper = (WrapperView)pathHandler.ContainerView;
				var density = native.Context.GetDisplayDensity();
				using var bitmap = ABitmap.CreateBitmap(native.Width, native.Height, ABitmap.Config.Argb8888!);
				using var canvas = new ACanvas(bitmap);
				using var type = JavaClass.FromType(typeof(PlatformWrapperView));
				using var field = type.GetDeclaredField("shadowBitmap");
				field.Accessible = true;
				var x = wrapper.Left - (int)Math.Round(25 * density);
				var clipSize = (int)Math.Ceiling(30 * density);

				foreach (var yOffset in new[] { 15, 75 })
				{
					var y = wrapper.Top + (int)Math.Round(yOffset * density);
					int save = canvas.Save();
					canvas.ClipRect(x - 1, y - 1, x - 1 + clipSize, y - 1 + clipSize);
					native.Draw(canvas);
					canvas.RestoreToCount(save);
					bitmap.AssertColorAtPoint(AColor.Black, x, y);
					var shadowBitmap = Assert.IsType<ABitmap>(field.Get(wrapper));
					var padding = (int)Math.Ceiling(36 * density) + 52;
					Assert.InRange(shadowBitmap.Width, 1, clipSize + padding);
					Assert.InRange(shadowBitmap.Height, 1, clipSize + padding);
				}
			});
		});

		[Fact]
		public Task RenderTransformShadowCaptureUsesAncestorClipForHardwareRecording() => WithOverflowSwitch(true, async () =>
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(29))
				return;

			SetupBuilder();
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				Fill = Brush.Red,
				Stroke = null,
				RenderTransform = new ScaleTransform { ScaleX = 8, ScaleY = 8 },
				Shadow = new Shadow { Brush = Brush.Black, Opacity = 1, Radius = 0, Offset = new Point(-50, 0) },
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(CreateOverflowLayout(path), async handler =>
			{
				await AssertEventually(() => path.Handler?.PlatformView is MauiShapeView { RenderingBounds: { Right: 800 }, Width: > 0 });
				var pathHandler = Assert.IsType<PathHandler>(path.Handler);
				var native = handler.PlatformView;
				var wrapper = (WrapperView)pathHandler.ContainerView;
				var density = native.Context.GetDisplayDensity();
				int clipLeft = wrapper.Left + (int)Math.Ceiling(150 * density);
				int clipSize = (int)Math.Ceiling(30 * density);
				using var clip = new ARect(clipLeft, wrapper.Top, clipLeft + clipSize, wrapper.Top + clipSize);
				using var type = JavaClass.FromType(typeof(PlatformWrapperView));
				using var invalidatedField = type.GetDeclaredField("shadowInvalidated");
				invalidatedField.Accessible = true;
				using var node = new global::Android.Graphics.RenderNode(nameof(PathTests));
				RecordWrapper(node, wrapper);
				Assert.False(invalidatedField.GetBoolean(wrapper));

				native.ClipBounds = clip;
				native.ViewTreeObserver.DispatchOnPreDraw();
				Assert.True(invalidatedField.GetBoolean(wrapper));
				RecordWrapper(node, wrapper);

				using var bitmapField = type.GetDeclaredField("shadowBitmap");
				bitmapField.Accessible = true;
				var shadowBitmap = Assert.IsType<ABitmap>(bitmapField.Get(wrapper));
				Assert.InRange(shadowBitmap.Width, 1, clipSize + 52);
				Assert.InRange(shadowBitmap.Height, 1, clipSize + 52);
				using var originXField = type.GetDeclaredField("shadowBitmapX");
				using var originYField = type.GetDeclaredField("shadowBitmapY");
				originXField.Accessible = originYField.Accessible = true;
				float clipXInBitmap = clip.Left - wrapper.Left - originXField.GetFloat(wrapper);
				float clipYInBitmap = clip.Top - wrapper.Top - originYField.GetFloat(wrapper);
				Assert.InRange(clipXInBitmap, 0, shadowBitmap.Width - clipSize);
				Assert.InRange(clipYInBitmap, 0, shadowBitmap.Height - clipSize);
				Assert.Equal(AColor.Black, shadowBitmap.ColorAtPoint(
					(int)(clipXInBitmap + clipSize / 2f), (int)(clipYInBitmap + clipSize / 2f), includeAlpha: true));
			});

			static void RecordWrapper(global::Android.Graphics.RenderNode node, WrapperView wrapper)
			{
				var canvas = node.BeginRecording(wrapper.Width, wrapper.Height);
				try
				{
					wrapper.Draw(canvas);
				}
				finally
				{
					node.EndRecording();
				}
			}
		});

		[Fact]
		public Task RenderTransformShadowIncludesNativeDrawingBackground() => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				Fill = Brush.Red,
				Stroke = null,
				FlowDirection = FlowDirection.LeftToRight,
				RenderTransform = new TranslateTransform
				{
					X = 50,
					Y = 50,
				},
				Shadow = new Shadow
				{
					Brush = Brush.Black,
					Opacity = 1,
					Radius = 0,
					Offset = new Point(-50, -30),
				},
			};
			await CreateHandlerAndAddToWindow<LayoutHandler>(CreateOverflowLayout(path), async handler =>
			{
				await AssertEventually(() => path.Handler?.PlatformView is MauiShapeView { Width: > 0 });
				var pathHandler = Assert.IsType<PathHandler>(path.Handler);
				await AssertOverflowPixel(handler, pathHandler, Colors.White, 25, -15);
				pathHandler.PlatformView.BackgroundColor = Colors.Yellow;
				await AssertOverflowPixel(handler, pathHandler, Colors.Yellow, 25, 25);
				// The shadow here comes from the expanded surface at (75, 15), above the translated geometry.
				await AssertOverflowPixel(handler, pathHandler, Colors.Black, 25, -15);
				pathHandler.PlatformView.BackgroundColor = null;
				await AssertOverflowPixel(handler, pathHandler, Colors.White, 25, -15);
			});
		});

		[Fact]
		public Task ClippedShadowGradientStaysInWrapperCoordinatesWithoutOverflow() => WithOverflowSwitch(false, async () =>
		{
			SetupBuilder();
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				Clip = new RectangleGeometry { Rect = new Rect(50, 0, 50, 100) },
				Fill = Brush.Red,
				Stroke = null,
				Shadow = new Shadow
				{
					Brush = new LinearGradientBrush
					{
						StartPoint = new Point(0, 0),
						EndPoint = new Point(1, 0),
						GradientStops =
						{
							new GradientStop(Colors.Blue, 0.30f),
							new GradientStop(Colors.Lime, 0.31f),
						},
					},
					Opacity = 1,
					Radius = 0,
					Offset = new Point(0, 20),
				},
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(CreateOverflowLayout(path), async handler =>
			{
				var pathHandler = Assert.IsType<PathHandler>(path.Handler);
				await AssertOverflowPixel(handler, pathHandler, Colors.White, 25, 110);
				await AssertOverflowPixel(handler, pathHandler, Colors.Lime, 75, 110);
			});
		});

		[Fact]
		public Task RenderTransformShadowGradientStaysInWrapperCoordinates() => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				Fill = Brush.Red,
				Stroke = null,
				RenderTransform = new TranslateTransform { X = -60 },
				Shadow = new Shadow
				{
					Brush = new LinearGradientBrush
					{
						StartPoint = new Point(0, 0),
						EndPoint = new Point(1, 0),
						GradientStops =
						{
							new GradientStop(Colors.Blue, 0.15f),
							new GradientStop(Colors.Lime, 0.27f),
						},
					},
					Opacity = 1,
					Radius = 0,
					Offset = new Point(0, 20),
				},
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(CreateOverflowLayout(path), async handler =>
			{
				await AssertEventually(() => path.Handler?.PlatformView is MauiShapeView { Width: > 0 });
				var pathHandler = Assert.IsType<PathHandler>(path.Handler);
				await AssertOverflowPixel(handler, pathHandler, Colors.Blue, -25, 110);
				await AssertOverflowPixel(handler, pathHandler, Colors.Lime, 30, 110);
			});
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RenderTransformShadowCaptureIsBoundedWithNativeDownscaling(bool useBlurredGradient) => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				Fill = Brush.Red,
				Stroke = null,
				AnchorX = 0,
				AnchorY = 0,
				RenderTransform = new ScaleTransform { ScaleX = 2, ScaleY = 2 },
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(CreateOverflowLayout(path), async handler =>
			{
				var pathHandler = Assert.IsType<PathHandler>(path.Handler);
				var density = handler.PlatformView.Context.GetDisplayDensity();
				path.Scale = density / 30d;
				path.ScaleY = 0.25 / path.Scale;
				path.RenderTransform = new ScaleTransform { ScaleX = 30d / density, ScaleY = 2 };
				path.Shadow = new Shadow
				{
					Brush = useBlurredGradient ? new LinearGradientBrush
					{
						StartPoint = new Point(0, 0),
						EndPoint = new Point(0, 1),
						GradientStops =
						{
							new GradientStop(Colors.Blue, 0.44f),
							new GradientStop(Colors.Lime, 0.62f),
						},
					} : Brush.Black,
					Opacity = 1,
					Radius = useBlurredGradient ? 8 : 0,
					Offset = new Point(-30 / path.Scale, 0),
				};
				var wrapper = Assert.IsType<WrapperView>(pathHandler.ContainerView);
				Assert.Equal((float)path.Scale, wrapper.ScaleX);

				if (useBlurredGradient)
				{
					await AssertOverflowPixel(handler, pathHandler, Colors.Blue, -15, 8);
					await AssertOverflowPixel(handler, pathHandler, Colors.Lime, -15, 36);
				}
				else
				{
					await AssertOverflowPixel(handler, pathHandler, Colors.Black, -15, 10);
				}
				await AssertOverflowPixel(handler, pathHandler, Colors.Red, 15, 10);
				await AssertOverflowPixel(handler, pathHandler, Colors.White, -40, 10);

				using var type = JavaClass.FromType(typeof(PlatformWrapperView));
				using var field = type.GetDeclaredField("shadowBitmap");
				field.Accessible = true;
				AssertCaptureSize();

				if (OperatingSystem.IsAndroidVersionAtLeast(29))
				{
					wrapper.Invalidate();
					using var node = new global::Android.Graphics.RenderNode(nameof(PathTests));
					var canvas = node.BeginRecording(wrapper.Width, wrapper.Height);
					try
					{
						wrapper.Draw(canvas);
					}
					finally
					{
						node.EndRecording();
					}

					AssertCaptureSize();
				}

				void AssertCaptureSize()
				{
					var shadowBitmap = Assert.IsType<ABitmap>(field.Get(wrapper));
					Assert.InRange(shadowBitmap.Width, 1, 2016);
					Assert.InRange(shadowBitmap.Height, 1, 2016);
				}
			});
		});

		[Theory]
		[InlineData(false, false, false, false)]
		[InlineData(true, false, false, false)]
		[InlineData(false, true, false, false)]
		[InlineData(true, true, false, true)]
		[InlineData(false, false, false, true)]
		[InlineData(false, false, true, false)]
		[InlineData(true, false, true, false)]
		public Task RenderTransformDrawsOutsideLayoutBounds(bool rotate, bool rightToLeft, bool clip, bool parentRightToLeft) => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var path = new Path
			{
				Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString("M0,0 L100,0 100,100 0,100 Z"),
				Fill = Brush.Red,
				Stroke = null,
				FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
				Clip = clip ? new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) } : null,
				RenderTransform = rotate
					? new RotateTransform { Angle = 45, CenterX = 50, CenterY = 50 }
					: new TranslateTransform { X = 50 },
			};
			var layout = new AbsoluteLayout
			{
				WidthRequest = 300, HeightRequest = 300, BackgroundColor = Colors.White,
				FlowDirection = parentRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
			};
			layout.Add(path);
			AbsoluteLayout.SetLayoutBounds(path, new Rect(100, 100, 100, 100));

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.Width > 0 && path.Handler?.PlatformView is MauiShapeView { Width: > 0 });
				var pathHandler = (PathHandler)path.Handler;
				var native = handler.PlatformView;
				var density = native.Context.GetDisplayDensity();
				using var bitmap = ABitmap.CreateBitmap(native.Width, native.Height, ABitmap.Config.Argb8888!);
				using var canvas = new ACanvas(bitmap);
				native.Draw(canvas);
				var wrapper = (global::Android.Views.View)pathHandler.ContainerView ?? pathHandler.PlatformView;
				var originalLeft = wrapper.Left;
				var localX = rotate ? 110 : 125;
				var x = wrapper.Left + (int)Math.Round((rightToLeft ? 100 - localX : localX) * density);
				var y = wrapper.Top + (int)Math.Round(50 * density);
				var actualColor = new AColor(bitmap.GetPixel(x, y));
				Assert.Equal(clip ? AColor.White : AColor.Red, actualColor);
				if (clip)
				{
					Assert.Equal(AColor.Red, new AColor(bitmap.GetPixel(
						originalLeft + (int)Math.Round(90 * density), y)));
					if (rotate)
						Assert.Equal(AColor.White, new AColor(bitmap.GetPixel(
							originalLeft - (int)Math.Round(10 * density), y)));
				}
				Assert.Equal(100, ((IView)path).Frame.Width);
				Assert.Equal(100, ((IView)path).Frame.Height);

				path.RenderTransform = null;
				await AssertEventually(() => pathHandler.PlatformView.Width <= (int)Math.Ceiling(100 * density));
				canvas.DrawColor(AColor.White);
				native.Draw(canvas);
				Assert.Equal(AColor.White, new AColor(bitmap.GetPixel(x, y)));
				Assert.Equal(AColor.Red, new AColor(bitmap.GetPixel(
					originalLeft + (int)Math.Round(25 * density), y)));
			});
		});
	}
}
