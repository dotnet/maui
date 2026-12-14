using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ImageLoadingTests
	{
		const int LargeWidth = 1200;
		const int LargeHeight = 800;

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task LargeImagesAreDecodedAtTheSizeTheyAreShownAt(bool remote)
		{
			SetupBuilder();
			var png = CreateLargePng();
			_server.Respond(_ => LargePng(png));

			var image = CreateSizedImage(remote ? new UriImageSource { Uri = RedUri } : CreateLargeFile(png), 60, 40, Aspect.AspectFit);

			await RunWithImages(async () =>
			{
				await WaitFor(() => image.LoadingState == ImageLoadingState.Loaded);
				var uiImage = GetUIImage(image);

				// Decoded for 60x40 points (at the screen's scale), not 1200x800 pixels...
				var density = image.ToPlatform().Window.GetDisplayDensity();
				Assert.InRange(uiImage.CGImage.Width, 1, (nint)Math.Ceiling(60 * density) + 1);

				// ...but the image keeps its size in points, so layout does not change.
				Assert.Equal(LargeWidth, uiImage.Size.Width, 1);
				Assert.Equal(LargeHeight, uiImage.Size.Height, 1);
				await AssertColor(image, Colors.Red);
			}, image);
		}

		[Fact]
		public async Task MissingImageFileFails()
		{
			SetupBuilder();
			var image = CreateImage(new FileImageSource { File = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.png") });
			image.ErrorSource = "green.png";
			ImageFailedEventArgs failure = null;
			image.ImageFailed += (_, e) => failure = e;

			await RunWithImages(async () =>
			{
				await WaitFor(() => image.LoadingState == ImageLoadingState.Failed);
				await AssertColor(image, Colors.Lime);
			}, image);

			Assert.NotNull(failure);
			Assert.False(image.IsLoading);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LargeErrorImagesAreDecodedAtMostAtTheSizeOfTheScreen(bool stream)
		{
			SetupBuilder();
			_server.Respond(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
			const int width = 4000, height = 3000;
			var png = CreateLargePng(width: width, height: height);
			var image = CreateSizedImage(new UriImageSource { Uri = RedUri }, 60, 40, Aspect.AspectFit);
			image.ErrorSource = stream ? ImageSource.FromStream(() => new MemoryStream(png)) : CreateLargeFile(png);

			await RunWithImages(async () =>
			{
				await WaitFor(() => image.LoadingState == ImageLoadingState.Failed);
				await AssertColor(image, Colors.Red);

				// Not decoded at 60x40 (it would stay blurry if the view grew), but not at its full size either.
				var platformView = image.ToPlatform();
				var window = platformView.Window;
				var density = window.GetDisplayDensity();
				var screenBounds = window.WindowScene?.Screen.Bounds ?? CGRect.Empty;
				var screenSize = Math.Max(screenBounds.Width, screenBounds.Height);
				// Allow for screen rotation and for a window or view that already exceeds the screen bounds.
				var maxWidth = Math.Max(screenSize, Math.Max(window.Bounds.Width, platformView.Bounds.Width));
				var maxHeight = Math.Max(screenSize, Math.Max(window.Bounds.Height, platformView.Bounds.Height));
				var maxDecodedWidth = Math.Ceiling(Math.Min(maxWidth * density, maxHeight * density * width / height));
				Assert.InRange(GetUIImage(image).CGImage.Width, (nint)Math.Ceiling(60 * density) + 2, (nint)maxDecodedWidth + 1);

				// The image keeps its size in points.
				Assert.Equal(width, GetUIImage(image).GetLayoutSize().Width, 1);
			}, image);
		}

		[Fact]
		public async Task DownsampledImagesAreLaidOutLikeTheFullImage()
		{
			SetupBuilder();
			// An aspect ratio that cannot be kept exactly with whole pixels when the image is decoded smaller.
			const int width = 4001, height = 1999;
			var image = CreateImage(CreateLargeFile(CreateLargePng(width: width, height: height)));
			image.ClearValue(Image.WidthRequestProperty);
			image.ClearValue(Image.HeightRequestProperty);
			image.Aspect = Aspect.AspectFit;
			var layout = new VerticalStackLayout { WidthRequest = 200 };
			layout.Add(image);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				await WaitFor(() => image.LoadingState == ImageLoadingState.Loaded);
				Assert.True(GetUIImage(image).CGImage.Width < width);

				await WaitFor(() => image.Width > 0 && image.Height > 0);
				Assert.Equal(200, image.Width, 3);
				Assert.Equal(200.0 * height / width, image.Height, 3);
			});
		}

		[Fact]
		public async Task ReplacingTheSourceWhenTheFailedImageIsRemovedReportsTheNewImage()
		{
			var missingUri = new Uri("https://images.test/missing.png");
			var slowUri = new Uri("https://images.test/slow.png");
			var armed = false;
			var replaced = false;
			Image image = null;
			// App code that runs when the image is set (here, removed after the failure) shows another image.
			SetupBuilder(onIsAnimationPlayingMapped: view =>
			{
				if (armed && !replaced && view == image && view.Source is UriImageSource { Uri: var uri } && uri == missingUri)
				{
					replaced = true;
					view.Source = new UriImageSource { Uri = slowUri };
				}
			});
			var fail = new TaskCompletionSource<bool>();
			var release = new TaskCompletionSource<bool>();
			_server.Respond(async request =>
			{
				if (request.RequestUri == slowUri)
				{
					await release.Task;
					return Png(Colors.Blue);
				}
				await fail.Task;
				return new HttpResponseMessage(HttpStatusCode.NotFound);
			});
			image = CreateImage(new UriImageSource { Uri = missingUri });
			var failures = 0;
			image.ImageFailed += (_, _) => failures++;

			await RunWithImages(async () =>
			{
				await WaitFor(() => _server.RequestCount == 1);
				armed = true;
				fail.SetResult(true);
				await WaitFor(() => replaced);

				// The failure of the replaced image is not reported over the new image's state.
				await Task.Delay(300);
				Assert.Equal(0, failures);
				Assert.Equal(ImageLoadingState.Loading, image.LoadingState);

				release.SetResult(true);
				await WaitFor(() => image.LoadingState == ImageLoadingState.Loaded);
				await AssertColor(image, Colors.Blue);
				Assert.Equal(0, failures);
			}, image);
		}

		[Fact]
		public async Task ErrorImageIsNotKeptWhenSettingItStartsANewLoad()
		{
			var missingUri = new Uri("https://images.test/missing.png");
			var slowUri = new Uri("https://images.test/slow.png");
			var replaced = false;
			Image image = null;
			// App code that runs when the error image is set shows another image.
			SetupBuilder(onIsAnimationPlayingMapped: view =>
			{
				if (!replaced && view == image && view.Source is UriImageSource { Uri: var uri } && uri == missingUri)
				{
					replaced = true;
					view.Source = new UriImageSource { Uri = slowUri };
				}
			});
			var release = new TaskCompletionSource<bool>();
			_server.Respond(async request =>
			{
				if (request.RequestUri == slowUri)
				{
					await release.Task;
					return Png(Colors.Yellow);
				}
				return request.RequestUri == RedUri ? Png(Colors.Red) : new HttpResponseMessage(HttpStatusCode.NotFound);
			});
			image = CreateImage(new UriImageSource { Uri = RedUri });
			image.ErrorSource = "green.png";
			image.PlaceholderSource = "blue.png";
			image.KeepPreviousImageWhileLoading = true;

			await RunWithImages(async () =>
			{
				await WaitFor(() => image.LoadingState == ImageLoadingState.Loaded);
				image.Source = new UriImageSource { Uri = missingUri };
				await WaitFor(() => replaced);

				// Only a loaded image is kept while the next one loads, not the error image: the placeholder is shown.
				await AssertColor(image, Colors.Blue);
				Assert.Equal(ImageLoadingState.Loading, image.LoadingState);

				release.SetResult(true);
				await WaitFor(() => image.LoadingState == ImageLoadingState.Loaded);
				await AssertColor(image, Colors.Yellow);
			}, image);
		}

		[Fact]
		public async Task ImagesShownAtTheirOwnSizeAreNotDecodedSmaller()
		{
			SetupBuilder();
			var image = CreateSizedImage(CreateLargeFile(CreateLargePng()), 60, 40, Aspect.Center);

			await RunWithImages(async () =>
			{
				await WaitFor(() => image.LoadingState == ImageLoadingState.Loaded);
				Assert.Equal(LargeWidth, GetUIImage(image).CGImage.Width);
			}, image);
		}

		[Fact]
		public async Task ImageIsDecodedAgainWhenTheViewGrows()
		{
			SetupBuilder();
			var png = CreateLargePng();
			_server.Respond(_ => LargePng(png));
			var image = CreateSizedImage(new UriImageSource { Uri = RedUri }, 30, 20, Aspect.AspectFit);
			var loaded = 0;
			image.ImageLoaded += (_, _) => loaded++;

			await RunWithImages(async () =>
			{
				await WaitFor(() => image.LoadingState == ImageLoadingState.Loaded);
				var smallWidth = GetUIImage(image).CGImage.Width;

				image.WidthRequest = 300;
				image.HeightRequest = 200;

				// Replaced by a sharper image without reloading it.
				await WaitFor(() => GetUIImage(image).CGImage.Width > smallWidth * 4);
				Assert.Equal(LargeWidth, GetUIImage(image).Size.Width, 1);
				Assert.Equal(1, loaded);
				Assert.Equal(ImageLoadingState.Loaded, image.LoadingState);
				Assert.Equal(1, _server.RequestCount);
			}, image);
		}

		[Fact]
		public async Task StreamImagesAreOnlyDecodedSmallerWhenTheirSizeDoesNotDependOnTheImage()
		{
			SetupBuilder();
			var png = CreateLargePng();
			var autoSized = CreateImage(ImageSource.FromStream(() => new MemoryStream(png)));
			autoSized.WidthRequest = -1;
			autoSized.HeightRequest = -1;
			autoSized.Aspect = Aspect.AspectFit;
			var fixedSize = CreateSizedImage(ImageSource.FromStream(() => new MemoryStream(png)), 60, 40, Aspect.AspectFit);

			await RunWithImages(async () =>
			{
				await WaitFor(() => autoSized.LoadingState == ImageLoadingState.Loaded && fixedSize.LoadingState == ImageLoadingState.Loaded);

				// A stream cannot be decoded again when the view turns out larger, so it is only decoded smaller at a fixed size.
				Assert.Equal(LargeWidth, GetUIImage(autoSized).CGImage.Width);
				Assert.True(GetUIImage(fixedSize).CGImage.Width < LargeWidth);
			}, autoSized, fixedSize);
		}

		[Fact]
		public async Task ImagesThatAreNotCachedAreNotDownloadedAgainWhenTheViewGrows()
		{
			SetupBuilder();
			var png = CreateLargePng();
			_server.Respond(_ => LargePng(png));
			var image = CreateSizedImage(new UriImageSource { Uri = RedUri, CachingEnabled = false }, 30, 20, Aspect.AspectFit);

			await RunWithImages(async () =>
			{
				await WaitFor(() => image.LoadingState == ImageLoadingState.Loaded);

				image.WidthRequest = 300;
				image.HeightRequest = 200;
				await WaitFor(() => image.Width == 300);
				await Task.Delay(500);

				// Downloading it again could return another image.
				Assert.Equal(1, _server.RequestCount);
				await AssertColor(image, Colors.Red);
			}, image);
		}

		[Fact]
		public async Task ImageIsNotDecodedAgainFromANewerVersionOfIt()
		{
			SetupBuilder();
			var red = CreateLargePng();
			var blue = CreateLargePng(blue: true);
			var serveBlue = false;
			_server.Respond(_ => LargePng(serveBlue ? blue : red));
			var image = CreateSizedImage(new UriImageSource { Uri = RedUri }, 30, 20, Aspect.AspectFit);
			var other = CreateSizedImage(null, 30, 20, Aspect.AspectFit);

			await RunWithImages(async () =>
			{
				await WaitFor(() => image.LoadingState == ImageLoadingState.Loaded);

				// Another image of the same URI replaces the cached image with a newer version.
				serveBlue = true;
				other.Source = new UriImageSource { Uri = RedUri, CacheValidity = TimeSpan.Zero };
				await WaitFor(() => other.LoadingState == ImageLoadingState.Loaded);
				await AssertColor(other, Colors.Blue);

				image.WidthRequest = 300;
				image.HeightRequest = 200;
				await WaitFor(() => image.Width == 300);
				await Task.Delay(500);

				// The image that is shown does not change when the view grows.
				await image.ToPlatform().AssertContainsColor(Colors.Red, image.Handler.MauiContext);
			}, image, other);
		}

		[Fact]
		public async Task DerivedImageSourceServicesLoadTheImageThemselves()
		{
			var service = default(DerivedUriImageSourceService);
			SetupBuilder(svcs => service = new DerivedUriImageSourceService(ImageSourcesMauiAppBuilderExtensions.GetUriImageLoader(svcs)));
			var png = CreateLargePng();
			_server.Respond(_ => LargePng(png));
			var image = CreateSizedImage(new UriImageSource { Uri = RedUri }, 60, 40, Aspect.AspectFit);

			await RunWithImages(async () =>
			{
				await WaitFor(() => image.LoadingState == ImageLoadingState.Loaded);
				Assert.Equal(1, service.Calls);
			}, image);
		}

		class DerivedUriImageSourceService : UriImageSourceService
		{
			internal DerivedUriImageSourceService(UriImageLoader loader)
				: base(null, loader)
			{
			}

			public int Calls { get; private set; }

			public override Task<IImageSourceServiceResult<UIImage>> GetImageAsync(IImageSource imageSource, float scale = 1, System.Threading.CancellationToken cancellationToken = default)
			{
				Calls++;
				return base.GetImageAsync(imageSource, scale, cancellationToken);
			}
		}

		Image CreateSizedImage(ImageSource source, double width, double height, Aspect aspect)
		{
			var image = CreateImage(source);
			image.WidthRequest = width;
			image.HeightRequest = height;
			image.Aspect = aspect;
			return image;
		}

		static UIImage GetUIImage(Image image) =>
			((UIImageView)image.Handler.PlatformView).Image;

		static HttpResponseMessage LargePng(byte[] png)
		{
			var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(png) };
			response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
			return response;
		}

		static FileImageSource CreateLargeFile(byte[] png)
		{
			var path = Path.Combine(Path.GetTempPath(), $"large-{Guid.NewGuid():N}.png");
			File.WriteAllBytes(path, png);
			return new FileImageSource { File = path };
		}

		/// <summary>Creates a PNG of 1200x800 pixels by default (red by default).</summary>
		/// <remarks>Uses Core Graphics and Image I/O, which (unlike UIKit) can be used on any thread.</remarks>
		static byte[] CreateLargePng(bool blue = false, int width = LargeWidth, int height = LargeHeight)
		{
			using var colorSpace = CGColorSpace.CreateDeviceRGB();
			using var context = new CGBitmapContext(null, width, height, 8, width * 4, colorSpace, CGImageAlphaInfo.PremultipliedLast);
			context.SetFillColor(blue ? 0 : 1, 0, blue ? 1 : 0, 1);
			context.FillRect(new CGRect(0, 0, width, height));
			using var cgImage = context.ToImage();

			var data = new Foundation.NSMutableData();
			using (var destination = ImageIO.CGImageDestination.Create(data, "public.png", 1))
			{
				destination.AddImage(cgImage);
				destination.Close();
			}
			return data.ToArray();
		}
	}
}
