#nullable enable
using System;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Storage;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ButtonHandlerTests
	{
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task DecodedButtonImageIsCappedAtNaturalHeight(bool useStream)
		{
			const int imageSize = 32;
			var path = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}.png");

			try
			{
				var button = new ButtonStub { Text = "Test" };
				await AttachAndRun(button, async handler =>
				{
					BaseImageSourceServiceTests.CreateBitmapFile(imageSize, imageSize, Colors.Red, path);
					button.ImageSource = useStream
						? new StreamImageSourceStub(() => File.OpenRead(path))
						: new FileImageSourceStub(path);
					handler.UpdateValue(nameof(IImage.Source));

					var image = Assert.IsType<Image>(handler.PlatformView.GetContent<Image>());
					await AssertEventually(() => image.Source is BitmapImage { PixelHeight: imageSize },
						timeout: 5000, message: "The Button image did not decode.");

					double expectedHeight = imageSize / handler.PlatformView.GetDisplayDensity();
					Assert.Equal(expectedHeight, image.MaxHeight);
				});
			}
			finally
			{
				File.Delete(path);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DecodedButtonImageAssignedBeforeAttachmentUsesCurrentSource(bool replaceWithFont) =>
			InvokeOnMainThreadAsync(async () =>
			{
				const int imageWidth = 37;
				const int imageHeight = 43;
				using var stream = BaseImageSourceServiceTests.CreateBitmapStream(imageWidth, imageHeight, Colors.Red);
				using var randomAccessStream = stream.AsRandomAccessStream();
				var bitmap = new BitmapImage();
				await bitmap.SetSourceAsync(randomAccessStream);
				Assert.Equal(imageWidth, bitmap.PixelWidth);
				Assert.Equal(imageHeight, bitmap.PixelHeight);

				var button = new MauiButton();
				var image = Assert.IsType<Image>(button.GetContent<Image>());
				Assert.Null(button.XamlRoot);
				button.UpdateImageSource(bitmap);
				Assert.Same(bitmap, image.Source);
				Assert.Equal(double.PositiveInfinity, image.MaxHeight);

				var fontService = new FontImageSourceService(new FontManager(new FontRegistrar(new EmbeddedFontLoader())));
				using var fontResult = replaceWithFont ? await fontService.GetImageSourceAsync(new FontImageSourceStub
				{
					Glyph = "\uE711",
					Font = Font.OfSize("Segoe MDL2 Assets", 24),
					Color = Colors.Red
				}) : null;

				UI.Xaml.Media.ImageSource expectedSource = bitmap;
				if (replaceWithFont)
				{
					var fontImage = Assert.IsType<CanvasImageSource>(fontResult?.Value);
					button.UpdateImageSource(fontImage);
					Assert.Same(fontImage, image.Source);
					expectedSource = fontImage;
				}

				await AttachAndRun(button, () =>
				{
					var xamlRoot = button.XamlRoot;
					Assert.NotNull(xamlRoot);
					Assert.Same(expectedSource, image.Source);
					double expectedHeight = replaceWithFont
						? double.PositiveInfinity
						: imageHeight / (float)xamlRoot.RasterizationScale;
					Assert.Equal(expectedHeight, image.MaxHeight);
				});
			});

		[Fact]
		public Task StaleButtonBitmapImageOpenedDoesNotCapFontImage() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var button = new MauiButton();
				await AttachAndRun(button, async () =>
				{
					var image = Assert.IsType<Image>(button.GetContent<Image>());
					var bitmap = new BitmapImage();
					Assert.Equal(0, bitmap.PixelHeight);
					button.UpdateImageSource(bitmap);
					Assert.Same(bitmap, image.Source);

					var fontService = new FontImageSourceService(new FontManager(new FontRegistrar(new EmbeddedFontLoader())));
					using var fontResult = await fontService.GetImageSourceAsync(new FontImageSourceStub
					{
						Glyph = "\uE711",
						Font = Font.OfSize("Segoe MDL2 Assets", 24),
						Color = Colors.Red
					});
					var fontImage = Assert.IsType<CanvasImageSource>(fontResult?.Value);
					button.UpdateImageSource(fontImage);
					Assert.Same(fontImage, image.Source);
					Assert.Equal(double.PositiveInfinity, image.MaxHeight);

					var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					void OnOpened(object sender, UI.Xaml.RoutedEventArgs args) => opened.TrySetResult();
					bitmap.ImageOpened += OnOpened;
					try
					{
						using var stream = BaseImageSourceServiceTests.CreateBitmapStream(37, 43, Colors.Red);
						using var randomAccessStream = stream.AsRandomAccessStream();
						var timeout = TimeSpan.FromSeconds(10);
						await bitmap.SetSourceAsync(randomAccessStream).AsTask().WaitAsync(timeout);
						await opened.Task.WaitAsync(timeout);

						Assert.Equal(43, bitmap.PixelHeight);
						Assert.Same(fontImage, image.Source);
						Assert.Equal(double.PositiveInfinity, image.MaxHeight);
					}
					finally
					{
						bitmap.ImageOpened -= OnOpened;
					}
				});
			});

		[Theory]
		[InlineData("#00000000", "#B2F9F9F9")]
		[InlineData("#00000000", "#B21A7F37")]
		[InlineData("#00FF0000", "#B2F9F9F9")]
		[InlineData("#00FF0000", "#B21A7F37")]
		public async Task TransparentBackgroundEndpointsPreserveTransitionRgb(string transparentColorHex, string hoverColorHex)
		{
			var button = new ButtonStub
			{
				Text = "Test",
				Background = new SolidPaintStub(Color.FromArgb(transparentColorHex))
			};

			await AttachAndRun(button, handler =>
			{
				var resources = handler.PlatformView.Resources;
				var resourceKeys = new[]
				{
					"ButtonBackground",
					"ButtonBackgroundPointerOver",
					"ButtonBackgroundPressed",
					"ButtonBackgroundDisabled"
				};

				for (var transition = 0; transition < 3; transition++)
				{
					var transparentBrush = Assert.IsType<UI.Xaml.Media.SolidColorBrush>(resources["ButtonBackground"]);
					Assert.Equal((byte)0, transparentBrush.Color.A);

					button.Background = new SolidPaintStub(Color.FromArgb(hoverColorHex));
					handler.UpdateValue(nameof(IView.Background));

					var hoverBrush = Assert.IsType<UI.Xaml.Media.SolidColorBrush>(resources["ButtonBackground"]);
					var hoverColor = hoverBrush.Color;
					Assert.Equal(Color.FromArgb(hoverColorHex).ToWindowsColor(), hoverColor);
					Assert.Equal(global::Windows.UI.Color.FromArgb(0, hoverColor.R, hoverColor.G, hoverColor.B), transparentBrush.Color);
					foreach (var key in resourceKeys)
						Assert.Equal(hoverColor, Assert.IsType<UI.Xaml.Media.SolidColorBrush>(resources[key]).Color);

					button.Background = new SolidPaintStub(Color.FromArgb(transparentColorHex));
					handler.UpdateValue(nameof(IView.Background));

					var expectedTransparentColor = global::Windows.UI.Color.FromArgb(0, hoverColor.R, hoverColor.G, hoverColor.B);
					Assert.Equal(hoverColor, hoverBrush.Color);
					foreach (var key in resourceKeys)
						Assert.Equal(expectedTransparentColor, Assert.IsType<UI.Xaml.Media.SolidColorBrush>(resources[key]).Color);
				}

				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "CharacterSpacing Initializes Correctly")]
		public async Task CharacterSpacingInitializesCorrectly()
		{
			var xplatCharacterSpacing = 4;

			var button = new ButtonStub()
			{
				CharacterSpacing = xplatCharacterSpacing,
				Text = "Test"
			};

			float expectedValue = button.CharacterSpacing.ToEm();

			var values = await GetValueAsync(button, (handler) =>
			{
				return new
				{
					ViewValue = button.CharacterSpacing,
					PlatformViewValue = GetNativeCharacterSpacing(handler)
				};
			});

			Assert.Equal(xplatCharacterSpacing, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue);
		}

		[Fact(DisplayName = "Corner radius is rounded by default")]
		public async Task RoundedCornersDefault()
		{
			var flatCornerRadius = 0;
			var button = new ButtonStub()
			{
				// assign the default value
				CornerRadius = -1
			};

			var values = await GetValueAsync(button, (handler) =>
			{
				return new
				{
					ViewValue = button.CornerRadius,
					ContainsResource = handler.PlatformView.Resources.Keys.Contains("ControlCornerRadius")
				};
			});

			Assert.False(values.ContainsResource);
			Assert.NotEqual(flatCornerRadius, values.ViewValue);
		}

		[Fact(DisplayName = "Corner Radius Set Correctly")]
		public async Task CornerRadiusSetCorrectly()
		{
			var cornerRadius = 8;
			var button = new ButtonStub()
			{
				CornerRadius = cornerRadius
			};

			var values = await GetValueAsync(button, (handler) =>
			{
				var ret = new
				{
					ViewValue = button.CornerRadius,
					ContainsResource = handler.PlatformView.Resources.Keys.Contains("ControlCornerRadius")
				};
				return ret;
			});

			Assert.True(values.ContainsResource);
			Assert.Equal(cornerRadius, values.ViewValue);
		}

		UI.Xaml.Controls.Button GetNativeButton(ButtonHandler buttonHandler) =>
			buttonHandler.PlatformView;

		string? GetNativeText(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).GetContent<TextBlock>()?.Text;

		Color GetNativeTextColor(ButtonHandler buttonHandler) =>
			((UI.Xaml.Media.SolidColorBrush)GetNativeButton(buttonHandler).Foreground).Color.ToColor();

		UI.Xaml.Thickness GetNativePadding(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).Padding;

		Task PerformClick(IButton button)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var platformButton = GetNativeButton(CreateHandler(button));
				var ap = new ButtonAutomationPeer(platformButton);
				var ip = ap.GetPattern(PatternInterface.Invoke) as IInvokeProvider;
				ip?.Invoke();
			});
		}

		double GetNativeCharacterSpacing(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).GetContent<TextBlock>()?.CharacterSpacing ?? 0;

		bool ImageSourceLoaded(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).GetContent<Image>()?.Source != null;

		UI.Xaml.TextTrimming GetNativeLineBreakMode(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).GetContent<TextBlock>()?.TextTrimming ?? UI.Xaml.TextTrimming.None;
	}
}