using System;
using System.Linq;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ImageButtonHandlerTests
	{
		[Theory]
		[InlineData(10, true)]
		[InlineData(-1, false)]
		public Task CornerRadiusMapperDoesNotRunOnResizeWithOptOutOrUnsetRadius(int radius, bool optOut) =>
			InvokeOnMainThreadAsync(() =>
			{
				var mapCount = 0;
				var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
				mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius), (_, _) => mapCount++);

				var switchName = ButtonCornerRadiusLayout.DisableResizeMappingSwitch;
				AppContext.TryGetSwitch(switchName, out var previousValue);
				ImageButtonHandler handler;
				try
				{
					AppContext.SetSwitch(switchName, optOut);
					handler = new ImageButtonHandler(mapper);
				}
				finally
				{
					AppContext.SetSwitch(switchName, previousValue);
				}

				InitializeViewHandler(new ImageButtonStub { CornerRadius = radius, DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50) }, handler);
				var initialMapCount = mapCount;
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 80, 40));

				var wrapper = Assert.IsAssignableFrom<WrapperView>(handler.ContainerView);
				wrapper.Bounds = new CGRect(0, 0, 120, 60);
				wrapper.SetNeedsLayout();
				wrapper.LayoutIfNeeded();

				Assert.Equal(initialMapCount, mapCount);
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(initialMapCount + 1, mapCount);
			});

		[Fact]
		public Task PlatformArrangeAllowsDisconnectFromFrameCommand() => InvokeOnMainThreadAsync(() =>
		{
			var disconnectDuringFrame = false;
			var commandMapper = new CommandMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.CommandMapper);
			commandMapper.AppendToMapping(nameof(IView.Frame), (handler, _, _) =>
			{
				if (disconnectDuringFrame)
					handler.DisconnectHandler();
			});
			var handler = new ImageButtonHandler(null, commandMapper);
			InitializeViewHandler(new ImageButtonStub { DesiredSize = new Microsoft.Maui.Graphics.Size(40, 40) }, handler);
			disconnectDuringFrame = true;

			handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));

			Assert.Null(((IElementHandler)handler).PlatformView);
			Assert.Null(handler.ContainerView);
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GradientCornerRadiusUpdatesWhenResized(bool autoresize)
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			var radii = await InvokeOnMainThreadAsync(() =>
			{
				var cornerRadiusMapCount = 0;
				var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
				mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius), (_, _) => cornerRadiusMapCount++);
				var handler = new ImageButtonHandler(mapper);
				InitializeViewHandler(imageButton, handler);

				double GetGradientCornerRadius()
				{
					var backgroundLayer = handler.PlatformView.Layer.Sublayers?.FirstOrDefault(layer => layer.Name == "MauiBackgroundLayer");
					Assert.NotNull(backgroundLayer);
					return backgroundLayer.CornerRadius;
				}

				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				var initialRadius = GetGradientCornerRadius();

				var resizedBounds = new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40);
				handler.PlatformArrange(resizedBounds);
				var resizedRadius = GetGradientCornerRadius();

				var mapCountAfterResize = cornerRadiusMapCount;
				handler.PlatformArrange(resizedBounds);
				var sameSizeRadius = GetGradientCornerRadius();
				Assert.Equal(mapCountAfterResize, cornerRadiusMapCount);

				var wrapper = Assert.IsAssignableFrom<WrapperView>(handler.ContainerView);
				wrapper.SetNeedsLayout();
				wrapper.LayoutIfNeeded();
				Assert.Equal(mapCountAfterResize, cornerRadiusMapCount);

				if (autoresize)
				{
					wrapper.AutosizesSubviews = true;
					handler.PlatformView.AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
				}

				wrapper.Bounds = new CGRect(0, 0, 100, 100);
				if (autoresize && handler.PlatformView.Bounds.Size != wrapper.Bounds.Size)
				{
					// Model an already-resized child even if UIKit defers autoresizing until layout.
					handler.PlatformView.Frame = wrapper.Bounds;
				}

				wrapper.SetNeedsLayout();
				wrapper.LayoutIfNeeded();
				Assert.Equal(mapCountAfterResize + 1, cornerRadiusMapCount);

				wrapper.SetNeedsLayout();
				wrapper.LayoutIfNeeded();
				Assert.Equal(mapCountAfterResize + 1, cornerRadiusMapCount);

				return (initialRadius, resizedRadius, sameSizeRadius,
					nativeRadius: (double)handler.PlatformView.Layer.CornerRadius, nativeGradientRadius: GetGradientCornerRadius());
			});

			Assert.Equal(25, radii.initialRadius, Precision);
			Assert.Equal(20, radii.resizedRadius, Precision);
			Assert.Equal(20, radii.sameSizeRadius, Precision);
			Assert.Equal(50, radii.nativeRadius, Precision);
			Assert.Equal(50, radii.nativeGradientRadius, Precision);
		}

		[Fact]
		public Task CornerRadiusUpdatesWhenFrameCommandPresizesPlatformView() => InvokeOnMainThreadAsync(() =>
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			var commandMapper = new CommandMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.CommandMapper);
			commandMapper.AppendToMapping(nameof(IView.Frame), (handler, _, _) =>
			{
				// Synchronize the native button to the wrapper before WrapperView lays it out.
				if (handler is IPlatformViewHandler { ContainerView: { } container } platformHandler)
					platformHandler.PlatformView!.Frame = container.Bounds;
			});
			var handler = new ImageButtonHandler(null, commandMapper);
			InitializeViewHandler(imageButton, handler);

			handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
			handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 100, 100));

			var backgroundLayer = handler.PlatformView.Layer.Sublayers?.FirstOrDefault(layer => layer.Name == "MauiBackgroundLayer");
			Assert.NotNull(backgroundLayer);
			Assert.Equal(50, (double)handler.PlatformView.Layer.CornerRadius, Precision);
			Assert.Equal(50, (double)backgroundLayer.CornerRadius, Precision);
		});

		[Fact]
		public async Task GradientCornerRadiusUpdatesWhenPropertyChanges()
		{
			var imageButton = new ImageButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 10,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			var radii = await GetValueAsync(imageButton, handler =>
			{
				var backgroundLayer = handler.PlatformView.Layer.Sublayers?.FirstOrDefault(layer => layer.Name == "MauiBackgroundLayer");
				Assert.NotNull(backgroundLayer);
				var initialRadius = backgroundLayer.CornerRadius;

				imageButton.CornerRadius = 20;
				handler.UpdateValue(nameof(imageButton.CornerRadius));

				var updatedBackgroundLayer = handler.PlatformView.Layer.Sublayers?.FirstOrDefault(layer => layer.Name == "MauiBackgroundLayer");
				Assert.Same(backgroundLayer, updatedBackgroundLayer);

				return (initialRadius, updatedRadius: updatedBackgroundLayer.CornerRadius);
			});

			Assert.Equal(10, radii.initialRadius, Precision);
			Assert.Equal(20, radii.updatedRadius, Precision);
		}

		[Fact]
		public async Task CornerRadiusUpdatesWhenResized()
		{
			var imageButton = new ImageButtonStub
			{
				CornerRadius = 100,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			var radii = await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				var initialRadius = (double)handler.PlatformView.Layer.CornerRadius;

				var resizedBounds = new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40);
				handler.PlatformArrange(resizedBounds);
				var resizedRadius = (double)handler.PlatformView.Layer.CornerRadius;
				handler.PlatformArrange(resizedBounds);

				return (initialRadius, resizedRadius, sameSizeRadius: (double)handler.PlatformView.Layer.CornerRadius);
			});

			Assert.Equal(25, radii.initialRadius, Precision);
			Assert.Equal(20, radii.resizedRadius, Precision);
			Assert.Equal(20, radii.sameSizeRadius, Precision);
		}

		[Theory]
		[InlineData(50)]
		[InlineData(40)]
		public async Task OversizedCornerRadiusStillRendersBackground(int size)
		{
			var imageButton = new ImageButtonStub
			{
				Background = new SolidPaintStub(Colors.Red),
				CornerRadius = 100,
				Width = size,
				Height = size,
				DesiredSize = new Microsoft.Maui.Graphics.Size(size, size)
			};

			var actualRadius = await GetValueAsync(imageButton, handler =>
			{
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, size, size));
				return (double)handler.PlatformView.Layer.CornerRadius;
			});

			Assert.Equal(size / 2d, actualRadius, Precision);
			await ValidateHasColor(imageButton, Colors.Red);
		}

		[Fact(DisplayName = "Stroke Color Initializes Correctly")]
		public async Task StrokeColorInitializesCorrectly()
		{
			var xplatStrokeColor = Colors.CadetBlue;

			var imageButton = new ImageButtonStub
			{
				Height = 50,
				Width = 100,
				StrokeThickness = 2,
				StrokeColor = xplatStrokeColor
			};

			var expectedValue = xplatStrokeColor.ToPlatform();

			var values = await GetValueAsync(imageButton, (handler) =>
			{
				return new
				{
					ViewValue = imageButton.StrokeColor,
					PlatformViewValue = GetNativeStrokeColor(handler)
				};
			});

			Assert.Equal(xplatStrokeColor, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue);
		}

		//src/Compatibility/Core/tests/iOS/ImageButtonTests.cs
		[Fact]
		[Trait("Category", "ImageButton")]
		public async Task CreatedWithCorrectButtonType()
		{
			var imageButton = new ImageButton();
			var handler = await CreateHandlerAsync(imageButton);

			var buttonType = await InvokeOnMainThreadAsync(() =>
			{
				var uiButton = GetPlatformImageButton(handler);
				return uiButton.ButtonType;
			});

			Assert.NotEqual(UIButtonType.Custom, buttonType);
		}
		UIButton GetPlatformImageButton(ImageButtonHandler imageButtonHandler) =>
			imageButtonHandler.PlatformView;

		UIColor GetNativeStrokeColor(ImageButtonHandler imageButtonHandler)
		{
			var platformButton = GetPlatformImageButton(imageButtonHandler);

			if (platformButton.Layer != null)
				return new UIColor(platformButton.Layer.BorderColor);

			return UIColor.Clear;
		}

		Task PerformClick(IImageButton button)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				GetPlatformImageButton(CreateHandler(button)).SendActionForControlEvents(UIControlEvent.TouchUpInside);
			});
		}

#pragma warning disable CA1416, CA1422
		UIEdgeInsets GetNativePadding(ImageButtonHandler imageButtonHandler) =>
			GetPlatformImageButton(imageButtonHandler).ContentEdgeInsets;
#pragma warning restore CA1416, CA1422

		bool ImageSourceLoaded(ImageButtonHandler imageButtonHandler) =>
			imageButtonHandler.PlatformView.ImageView.Image != null;

		public partial class ImageButtonImageHandlerTests
		{
			protected override bool UsesAnimatedImages => false;
		}
	}
}