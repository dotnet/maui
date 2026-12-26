#nullable enable
using System;
using System.ComponentModel;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ButtonTests
	{
		UIButton GetPlatformButton(ButtonHandler buttonHandler) =>
			(UIButton)buttonHandler.PlatformView;

		Task<string?> GetPlatformText(ButtonHandler buttonHandler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformButton(buttonHandler).CurrentTitle);
		}

		Task<(string? Value, double CharacterSpacing)> GetPlatformAttributedText(ButtonHandler buttonHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var attributedTitle = GetPlatformButton(buttonHandler).CurrentAttributedTitle;

				return (attributedTitle?.Value, attributedTitle?.GetCharacterSpacing() ?? 0);
			});
		}

		UILineBreakMode GetPlatformLineBreakMode(ButtonHandler buttonHandler) =>
			GetPlatformButton(buttonHandler).TitleLabel.LineBreakMode;

		Task<bool> GetPlatformIsVisible(ButtonHandler buttonHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformButton(buttonHandler);
				return !nativeView.Hidden;
			});
		}

		[Fact("Clicked works after GC")]
		public async Task ClickedWorksAfterGC()
		{
			bool fired = false;
			var button = new Button();
			button.Clicked += (sender, e) => fired = true;
			var handler = await CreateHandlerAsync<ButtonHandler>(button);

			await Task.Yield();
			GC.Collect();
			GC.WaitForPendingFinalizers();

			await InvokeOnMainThreadAsync(() => handler.PlatformView.SendActionForControlEvents(UIControlEvent.TouchUpInside));
			Assert.True(fired, "Button.Clicked did not fire!");
		}

		[Fact]
		public async Task ImageButtonAspectFitMeasuresHeightFromRequestedWidth()
		{
			var imageButton = new ImageButton
			{
				Aspect = Aspect.AspectFit,
				Padding = 0,
				WidthRequest = 80,
				MaximumWidthRequest = 40
			};

			var handler = await CreateHandlerAsync<ImageButtonHandler>(imageButton);
			await InvokeOnMainThreadAsync(() =>
			{
				var nativeButton = handler.PlatformView;
				using var renderer = new UIGraphicsImageRenderer(new CGSize(120, 60));
				using var image = renderer.CreateImage(context => context.CGContext.FillRect(new CGRect(0, 0, 120, 60)));
				nativeButton.SetImage(image, UIControlState.Normal);
				nativeButton.LayoutIfNeeded();
				Assert.NotNull(nativeButton.ImageView.Image);
				Assert.Equal(UIViewContentMode.ScaleAspectFit, nativeButton.ImageView.ContentMode);

				Assert.Equal(new Size(40, 40), ((IView)imageButton).Measure(40, double.PositiveInfinity));
			});
		}

		[Theory("Button with image lays out correctly")]
		[InlineData(true)]
		[InlineData(false)]
		public async Task ButtonWithImage(bool includeText)
		{
			var gridHeight = 300;
			var gridWidth = 300;

			var button = new Button { BackgroundColor = Colors.Yellow, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center };
			if (includeText)
			{
				button.Text = "Hello world!";
			}

			var layout = new Grid() { HeightRequest = gridHeight, WidthRequest = gridWidth, BackgroundColor = Colors.Blue };
			layout.Add(button);

			var buttonHandler = await CreateHandlerAsync<ButtonHandler>(button);
			var handler = await CreateHandlerAsync<LayoutHandler>(layout);

			await InvokeOnMainThreadAsync(async () =>
			{
				button.ImageSource = ImageSource.FromFile("red.png");

				// Wait for image to load and force the grid to measure itself again
				await Task.Delay(1000);

				// The layout and buttons are not connected to a window, so the measure invalidation won't propagate.
				// Therefore, we have to invalidate and measure the layout manually.
				layout.InvalidateMeasure();
				layout.Measure(double.PositiveInfinity, double.PositiveInfinity);

				await handler.ToPlatform().AssertContainsColor(Colors.Blue, MauiContext); // Grid renders
				await handler.ToPlatform().AssertContainsColor(Colors.Red, MauiContext); // Image within button renders
				await handler.ToPlatform().AssertContainsColor(Colors.Yellow, MauiContext); // Button renders
			});

			// red.png is 100x100
			Assert.True(button.Width > 100, $"Button should have larger width than its image. Exepected: 100>, was {button.Width}");
			Assert.True(button.Height > 100, $"Button should have larger height than its image. Exepected: 100>, was {button.Height}");

			Assert.True(button.Width < gridWidth, $"Button shouldn't occupy entire layout width. Expected: {gridWidth}<, was {button.Width}");
			Assert.True(button.Height < gridHeight, $"Button shouldn't occupy entire layout height. Expected: {gridHeight}<, was {button.Height}");
		}

		[Theory]
		[InlineData(32, 44, 32, null)]
		[InlineData(-1, 20, 8, null)]
		[InlineData(-1, 20, 8, "Delete")]
		public async Task FontImageFitsButtonAfterMeasureAndArrange(double requestedSize, double arrangedSize, double expectedImageSize, string? text)
		{
			var button = new Button
			{
				WidthRequest = requestedSize,
				HeightRequest = requestedSize,
				MinimumWidthRequest = 44,
				MinimumHeightRequest = 44,
				Padding = 6,
				Text = text,
				ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 0),
				ImageSource = new FontImageSource { Glyph = "M", Size = 40 }
			};

			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(async () =>
			{
				var nativeButton = GetPlatformButton(handler);
				await AssertEventually(() => nativeButton.CurrentImage is not null);

				var view = (IView)button;
				var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
				var bounds = new Rect(0, 0, arrangedSize, arrangedSize);

				for (var pass = 0; pass < 2; pass++)
				{
					var imageHandle = nativeButton.CurrentImage!.Handle;
					Assert.Equal(new Size(44, 44), view.Measure(arrangedSize, arrangedSize));
					Assert.Equal(imageHandle, nativeButton.CurrentImage!.Handle);

					view.Arrange(bounds);
					wrapper.LayoutIfNeeded();

					Assert.Equal(arrangedSize, (double)nativeButton.Bounds.Width);
					Assert.Equal(arrangedSize, (double)nativeButton.Bounds.Height);
					AssertImageSize(expectedImageSize);
					if (pass != 0)
						Assert.Equal(imageHandle, nativeButton.CurrentImage!.Handle);
				}

				if (arrangedSize == 20)
				{
					view.Arrange(new Rect(0, 0, 44, 44));
					wrapper.LayoutIfNeeded();
					AssertImageSize(32);
				}

				void AssertImageSize(double expectedSize)
				{
					var image = nativeButton.CurrentImage;
					Assert.NotNull(image);
					var largestSide = Math.Max((double)image.Size.Width, (double)image.Size.Height);
					Assert.InRange(largestSide, expectedSize - 0.1, expectedSize + 0.1);
				}
			});
		}

		[Theory]
		[InlineData(-1)]
		[InlineData(44)]
		public async Task BitmapButtonKeepsMeasuredImageWhenArrangedAtDifferentBounds(double minimumWidth)
		{
			var button = new Button
			{
				Text = "Caption",
				Padding = 6,
				MinimumWidthRequest = minimumWidth,
				ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Top, 4)
			};
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var nativeButton = GetPlatformButton(handler);
				using var renderer = new UIGraphicsImageRenderer(new CGSize(100, 50));
				using var image = renderer.CreateImage(context => context.CGContext.FillRect(new CGRect(0, 0, 100, 50)));
				nativeButton.SetImage(image, UIControlState.Normal);
				Assert.Equal("Caption", nativeButton.CurrentTitle);

				var layout = (ICrossPlatformLayout)button;
				layout.CrossPlatformMeasure(120, 100);
				var measuredImage = nativeButton.CurrentImage!.Handle;
				layout.CrossPlatformArrange(new Rect(0, 0, 120, 45));

				Assert.Equal(measuredImage, nativeButton.CurrentImage!.Handle);
			});
		}

		[Fact]
		public async Task BitmapButtonPreservesTemplateImageWhenMeasuredBeforeNativeLayout()
		{
			var button = new Button { Padding = 0 };
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var nativeButton = GetPlatformButton(handler);
				using var renderer = new UIGraphicsImageRenderer(new CGSize(100, 50));
				using var image = renderer.CreateImage(context => context.CGContext.FillRect(new CGRect(0, 0, 100, 50)));
				using var original = image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
				using var template = image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
				nativeButton.Frame = new CGRect(0, 0, 120, 70);
				nativeButton.SetImage(original, UIControlState.Normal);
				nativeButton.LayoutIfNeeded();
				Assert.Equal(UIImageRenderingMode.AlwaysOriginal, nativeButton.ImageView.Image?.RenderingMode);

				nativeButton.SetImage(template, UIControlState.Normal);
				((ICrossPlatformLayout)button).CrossPlatformMeasure(60, 60);

				var resized = nativeButton.ImageView.Image;
				Assert.NotNull(resized);
				Assert.InRange((double)resized.Size.Width, 59.9, 60.1);
				Assert.Equal(UIImageRenderingMode.AlwaysTemplate, resized.RenderingMode);
			});
		}

		[Fact]
		public async Task ButtonDoesNotDrawAnImageWhenArrangedAtZeroSize()
		{
			var button = new Button { Padding = 0 };
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				const int hostSize = 160;
				var nativeButton = GetPlatformButton(handler);
				nativeButton.ClipsToBounds = false;
				var layout = (ICrossPlatformLayout)button;
				using var host = new UIView(new CGRect(0, 0, hostSize, hostSize)) { BackgroundColor = UIColor.White };
				using var renderer = new UIGraphicsImageRenderer(new CGSize(40, 40));
				using var image = renderer.CreateImage(context =>
				{
					context.CGContext.SetFillColor(UIColor.Red.CGColor);
					context.CGContext.FillRect(new CGRect(0, 0, 40, 40));
				});
				using var original = image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
				nativeButton.SetImage(original, UIControlState.Normal);
				host.AddSubview(nativeButton);

				var visibleFrame = new CGRect(40, 40, 80, 80);
				Arrange(visibleFrame);
				Assert.True(ContainsRed());

				foreach (var collapsedFrame in new[] { new CGRect(80, 80, 0, 0), new CGRect(80, 40, 0, 80), new CGRect(40, 80, 80, 0) })
				{
					Arrange(collapsedFrame);
					Assert.True(nativeButton.ClipsToBounds);
					Assert.False(ContainsRed(), $"The image is visible at {collapsedFrame}.");

					Arrange(visibleFrame);
					Assert.False(nativeButton.ClipsToBounds);
					Assert.True(ContainsRed());
				}

				bool ContainsRed()
				{
					const int bytesPerPixel = 4;
					var pixels = new byte[hostSize * hostSize * bytesPerPixel];
					using var colorSpace = CGColorSpace.CreateDeviceRGB();
					using var context = new CGBitmapContext(pixels, hostSize, hostSize, 8, hostSize * bytesPerPixel,
						colorSpace, CGBitmapFlags.ByteOrder32Big | CGBitmapFlags.PremultipliedLast);
					host.Layer.RenderInContext(context);

					for (int i = 0; i < pixels.Length; i += bytesPerPixel)
					{
						if (pixels[i] == 255 && pixels[i + 1] == 0 && pixels[i + 2] == 0 && pixels[i + 3] == 255)
							return true;
					}

					return false;
				}

				void Arrange(CGRect frame)
				{
					nativeButton.Frame = frame;
					layout.CrossPlatformArrange(new Rect(frame.X, frame.Y, frame.Width, frame.Height));
					nativeButton.LayoutIfNeeded();
				}
			});
		}

		[Theory]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Top)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Bottom)]
		public async Task StackedButtonTitleWrapsWithinHorizontalPadding(Button.ButtonContentLayout.ImagePosition imagePosition)
		{
			var button = new Button
			{
				Text = "Alpha Bravo",
				FontSize = 16,
				FontAutoScalingEnabled = false,
				LineBreakMode = LineBreakMode.WordWrap,
				Padding = 0,
				ContentLayout = new Button.ButtonContentLayout(imagePosition, 4)
			};
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var nativeButton = GetPlatformButton(handler);
				using var renderer = new UIGraphicsImageRenderer(new CGSize(12, 12));
				using var image = renderer.CreateImage(context => context.CGContext.FillRect(new CGRect(0, 0, 12, 12)));
				nativeButton.SetImage(image, UIControlState.Normal);

				var layout = (ICrossPlatformLayout)button;
				var wide = layout.CrossPlatformMeasure(120, 100);
				var narrow = layout.CrossPlatformMeasure(70, 100);
				Assert.True(narrow.Height > wide.Height);

				button.Padding = new Thickness(25, 0);
				Assert.Equal(narrow.Height, layout.CrossPlatformMeasure(120, 100).Height);
			});
		}

		[Theory]
		[InlineData(-1, 16)]
		[InlineData(28, 20)]
		public async Task BitmapButtonMeasuresHeightUsingWidthBeforeApplyingMinimum(double widthRequest, double expectedHeight)
		{
			var button = new Button { WidthRequest = widthRequest, MinimumWidthRequest = 44, Padding = 6 };
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var nativeButton = GetPlatformButton(handler);
				using var renderer = new UIGraphicsImageRenderer(new CGSize(128, 64));
				using var image = renderer.CreateImage(context => context.CGContext.FillRect(new CGRect(0, 0, 128, 64)));
				nativeButton.SetImage(image, UIControlState.Normal);

				Assert.Equal(new Size(44, expectedHeight), ((IView)button).Measure(20, double.PositiveInfinity));
			});
		}

		[Theory]
		[InlineData(true, 64, -1, 32, 32, 32)]
		[InlineData(false, 64, -1, 32, 32, 32)]
		[InlineData(true, 32, 44, double.PositiveInfinity, 44, 16)]
		[InlineData(false, 32, 44, double.PositiveInfinity, 44, 16)]
		public async Task ButtonMeasuresAutomaticDimensionFromRequestedSize(bool requestWidth, double request, double minimum, double maximum, double expectedExplicit, double expectedAutomatic)
		{
			var button = new Button { Padding = 0 };
			if (requestWidth)
			{
				button.WidthRequest = request;
				button.MinimumWidthRequest = minimum;
				button.MaximumWidthRequest = maximum;
			}
			else
			{
				button.HeightRequest = request;
				button.MinimumHeightRequest = minimum;
				button.MaximumHeightRequest = maximum;
			}

			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var nativeButton = GetPlatformButton(handler);
				var imageSize = requestWidth ? new CGSize(128, 64) : new CGSize(64, 128);
				using var renderer = new UIGraphicsImageRenderer(imageSize);
				using var image = renderer.CreateImage(context => context.CGContext.FillRect(new CGRect(0, 0, imageSize.Width, imageSize.Height)));
				nativeButton.SetImage(image, UIControlState.Normal);

				var view = (IView)button;
				var measured = requestWidth ? view.Measure(maximum, double.PositiveInfinity) : view.Measure(double.PositiveInfinity, maximum);
				var expected = requestWidth ? new Size(expectedExplicit, expectedAutomatic) : new Size(expectedAutomatic, expectedExplicit);
				Assert.Equal(expected, measured);
			});
		}

		[Theory]
		[InlineData(false, TextTransform.Default, "Initial", "Updated")]
		[InlineData(true, TextTransform.Default, "Initial", "Updated")]
		[InlineData(false, TextTransform.Uppercase, "INITIAL", "UPDATED")]
		[Description("The Text property of a Button should update the native attributed title when CharacterSpacing is applied")]
		public async Task TextUpdatesAttributedTitleWhenCharacterSpacingApplied(bool useContentLayout, TextTransform textTransform, string initialText, string updatedText)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Button, ButtonHandler>();
				});
			});

			var button = new Button
			{
				Text = "Initial",
				CharacterSpacing = 15,
				TextTransform = textTransform
			};

			if (useContentLayout)
				button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Right, 8);

			await CreateHandlerAndAddToWindow(button, async () =>
			{
				var handler = Assert.IsType<ButtonHandler>(button.Handler);
				var initialAttributedText = await GetPlatformAttributedText(handler);

				Assert.Equal(initialText, initialAttributedText.Value);
				Assert.Equal(button.CharacterSpacing, initialAttributedText.CharacterSpacing);

				button.Text = "Updated";
				var updatedAttributedText = await GetPlatformAttributedText(handler);

				Assert.Equal(updatedText, updatedAttributedText.Value);
				Assert.Equal(button.CharacterSpacing, updatedAttributedText.CharacterSpacing);
			});
		}

		[Fact]
		[Description("Changing the Text of a Button in a window should not fade its title label out")]
		public async Task TextChangeKeepsTitleLabelVisible()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Button, ButtonHandler>();
				});
			});

			var button = new Button { Text = "Initial" };

			await CreateHandlerAndAddToWindow<ButtonHandler>(button, async handler =>
			{
				var titleLabel = GetPlatformButton(handler).TitleLabel;
				await AssertEventually(() => titleLabel.Bounds.Width > 0);

				button.Text = "Updated with a much longer title";

				// A system UIButton cross-fades its title on change. The fade-out sets the label's
				// alpha to 0 and only the animation's completion restores it.
				Assert.Equal(1, (double)titleLabel.Alpha);
				Assert.Null(titleLabel.Layer.AnimationForKey("opacity"));
			});
		}

		[Fact]
		[Description("The CornerRadius of a Button should match with native CornerRadius")]
		public async Task ButtonCornerRadius()
		{
			var button = new Button
			{
				CornerRadius = 15,
			};
			var expectedValue = button.CornerRadius;

			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			var nativeView = GetPlatformButton(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				var platformCornerRadius = nativeView.Layer.CornerRadius;
				Assert.Equal(expectedValue, platformCornerRadius);
			});
		}
	}
}
