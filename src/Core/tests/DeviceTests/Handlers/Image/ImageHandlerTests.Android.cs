using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Android.Graphics.Drawables;
using Android.Widget;
using Google.Android.Material.ImageView;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.DeviceTests.Stubs;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ImageHandlerTests
	{
		[Theory]
		[InlineData("File")]
		[InlineData("Uri")]
		[InlineData("Stream")]
		public async Task UpdatingSourceToEmptyClearsDrawableAndCompletesSuccessfully(string sourceKind)
		{
			ImageSourceStub emptySource = sourceKind switch
			{
				"File" => new FileImageSourceStub(),
				"Uri" => new UriImageSourceStub(),
				"Stream" => new StreamImageSourceStub(),
				_ => throw new ArgumentOutOfRangeException(nameof(sourceKind))
			};
			emptySource.IsEmpty = true;

			await InvokeOnMainThreadAsync(async () =>
			{
				var image = new ImageStub();
				var handler = CreateHandler<ImageHandler>(image);
				image.Source = new FileImageSourceStub("red.png");
				await handler.SourceLoader.UpdateImageSourceAsync().WaitAsync(TimeSpan.FromSeconds(5));
				Assert.NotNull(handler.PlatformView.Drawable);

				var events = new List<string>();
				image.LoadingStarted += () => events.Add("LoadingStarted");
				image.LoadingFailed += _ => events.Add("LoadingFailed");
				image.LoadingCompleted += successful =>
					events.Add($"LoadingCompleted({successful}), HasDrawable({handler.PlatformView.Drawable is not null})");

				image.Source = emptySource;
				await handler.SourceLoader.UpdateImageSourceAsync().WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Equal(new[] { "LoadingStarted", "LoadingCompleted(True), HasDrawable(False)" }, events);
				Assert.Null(handler.PlatformView.Drawable);
			});
		}
	}

	public partial class ImageHandlerTests<TImageHandler, TStub>
	{
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task FailingLoadOnlyReportsFailureWhenNotCancelled(bool disconnectHandler)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var image = new TStub();
				var handler = CreateHandler<CountedImageHandler>(image);
				var platformView = handler.PlatformView;
				var imageEvents = handler.ImageEvents;
				using var previousDrawable = new ColorDrawable(Colors.Red.ToPlatform());
				platformView.SetImageDrawable(previousDrawable);
				imageEvents.Clear();

				var provider = handler.Services.GetRequiredService<IImageSourceServiceProvider>();
				var service = Assert.IsType<CountedImageSourceServiceStub>(
					provider.GetRequiredImageSourceService<CountedImageSourceStub>());
				var failure = new InvalidOperationException("The image service failed.");
				service.LoadException = failure;

				var events = new List<string>();
				Exception reportedFailure = null;
				image.LoadingStarted += () => events.Add("LoadingStarted");
				image.LoadingCompleted += successful => events.Add($"LoadingCompleted({successful})");
				image.LoadingFailed += exception =>
				{
					reportedFailure = exception;
					events.Add("LoadingFailed");
				};

				image.Source = new CountedImageSourceStub(Colors.Blue, true);
				var loadTask = handler.SourceLoader.UpdateImageSourceAsync();

				try
				{
					Assert.True(await Task.Run(() => service.Starting.WaitOne(TimeSpan.FromSeconds(5))),
						"The image service did not start.");
					Assert.True(service.LoadCancellationToken.CanBeCanceled);
					Assert.False(service.LoadCancellationToken.IsCancellationRequested);
					Assert.True(image.IsLoading);

					if (disconnectHandler)
						((IElementHandler)handler).DisconnectHandler();

					Assert.Equal(disconnectHandler, service.LoadCancellationToken.IsCancellationRequested);
				}
				finally
				{
					service.DoWork.Set();
					await loadTask.WaitAsync(TimeSpan.FromSeconds(5));
				}

				Assert.False(image.IsLoading);
				if (disconnectHandler)
				{
					Assert.Equal(new[] { "LoadingStarted", "LoadingCompleted(False)" }, events);
					Assert.Null(reportedFailure);
					Assert.Empty(imageEvents);
					Assert.Same(previousDrawable, platformView.Drawable);
				}
				else
				{
					Assert.Equal(new[] { "LoadingStarted", "LoadingFailed" }, events);
					Assert.Same(failure, reportedFailure);
					var imageEvent = Assert.Single(imageEvents);
					Assert.Equal("SetImageDrawable", imageEvent.Member);
					Assert.Null(imageEvent.Value);
					Assert.Null(platformView.Drawable);
				}
			});
		}

		[Fact]
		public async Task CancelledLoadThatFailsDoesNotClearReplacementImage()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var image = new TStub();
				var handler = CreateHandler<CountedImageHandler>(image);
				var provider = handler.Services.GetRequiredService<IImageSourceServiceProvider>();
				var service = Assert.IsType<CountedImageSourceServiceStub>(
					provider.GetRequiredImageSourceService<CountedImageSourceStub>());
				service.LoadException = new InvalidOperationException("The old image service failed.");

				var events = new List<string>();
				image.LoadingStarted += () => events.Add("LoadingStarted");
				image.LoadingCompleted += successful => events.Add($"LoadingCompleted({successful})");
				image.LoadingFailed += exception => events.Add($"LoadingFailed({exception.Message})");

				image.Source = new CountedImageSourceStub(Colors.Blue, true);
				var loadTask = handler.SourceLoader.UpdateImageSourceAsync();
				Drawable replacementDrawable = null;

				try
				{
					Assert.True(await Task.Run(() => service.Starting.WaitOne(TimeSpan.FromSeconds(5))),
						"The image service did not start.");
					var cancelledToken = service.LoadCancellationToken;
					Assert.True(cancelledToken.CanBeCanceled);
					Assert.False(cancelledToken.IsCancellationRequested);

					// Finish the replacement before allowing the old load to fail.
					service.LoadException = null;
					image.Source = new CountedImageSourceStub(Colors.Red);
					await handler.SourceLoader.UpdateImageSourceAsync().WaitAsync(TimeSpan.FromSeconds(5));
					Assert.True(cancelledToken.IsCancellationRequested);
					var drawable = Assert.IsType<ColorDrawable>(handler.PlatformView.Drawable);
					Assert.Equal(Colors.Red.ToPlatform(), drawable.Color);
					replacementDrawable = drawable;
					handler.ImageEvents.Clear();
				}
				finally
				{
					service.DoWork.Set();
					await loadTask.WaitAsync(TimeSpan.FromSeconds(5));
				}

				Assert.Equal(new[]
				{
					"LoadingStarted", "LoadingStarted", "LoadingCompleted(True)", "LoadingCompleted(False)"
				}, events);
				Assert.False(image.IsLoading);
				Assert.Empty(handler.ImageEvents);
				Assert.Same(replacementDrawable, handler.PlatformView.Drawable);
			});
		}

		[Fact]
		public async Task FixtureDisposalHandlesAnAlreadyDisposedNativePeer()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var disposedHandler = CreateHandler<TImageHandler>(new TStub());
				var liveView = new TStub();
				CreateHandler<TImageHandler>(liveView);
				disposedHandler.PlatformView.Dispose();
				Assert.Equal(IntPtr.Zero, disposedHandler.PlatformView.Handle);

				await DisposeAsync();

				Assert.Null(liveView.Handler);
				GC.KeepAlive(disposedHandler);
			});
		}

		[Fact]
		public async Task UpdatingSourceWorks()
		{
			var image = new TStub
			{
				Background = new SolidPaintStub(Colors.Black),
				Source = new FileImageSourceStub("red.png"),
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<CountedImageHandler>(image);
				await image.WaitUntilLoaded();
				await handler.PlatformView.AssertContainsColor(Colors.Red, MauiContext);

				image.Source = new FileImageSourceStub("blue.png");
				handler.UpdateValue(nameof(IImage.Source));
				await image.WaitUntilLoaded();
				await handler.PlatformView.AssertContainsColor(Colors.Blue, MauiContext);
			});
		}

		[Fact]
		public async Task LoadDrawableAsyncReturnsWithSameImageAndDoesNotHang()
		{
			var service = new FileImageSourceService();

			var filename = BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Azure);
			var imageSource = new FileImageSourceStub(filename);

			var image = new TStub();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<TImageHandler>(image);

				await handler.PlatformView.AttachAndRun(async () =>
				{
					// get the file to load for the first time
					var firstResult = await service.LoadDrawableAsync(imageSource, handler.PlatformView);

					// now load and make sure the task completes
					var secondResultTask = service.LoadDrawableAsync(imageSource, handler.PlatformView);

					// make sure we wait, but only for 5 seconds
					await Task.WhenAny(
						secondResultTask,
						Task.Delay(5_000));

					Assert.Equal(TaskStatus.RanToCompletion, secondResultTask.Status);

					// now try without awaiting (Glide cache should return the same drawable immediately)
					var thirdResultTask = service.LoadDrawableAsync(imageSource, handler.PlatformView);
					var fourthResultTask = service.LoadDrawableAsync(imageSource, handler.PlatformView);

					// make sure we wait, but only for 5 seconds
					await Task.WhenAny(
						Task.WhenAll(thirdResultTask, fourthResultTask),
						Task.Delay(5_000));

					Assert.Equal(TaskStatus.RanToCompletion, thirdResultTask.Status);
					Assert.Equal(TaskStatus.RanToCompletion, fourthResultTask.Status);
				});
			});
		}

		[Fact]
		public async Task LoadStartedFromLoadCallbackIsCancelledWhenTheViewIsCleared()
		{
			var service = new FileImageSourceService();
			var first = new FileImageSourceStub(BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Red));
			var second = new FileImageSourceStub(BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Blue));

			var image = new TStub();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<TImageHandler>(image);

				await handler.PlatformView.AttachAndRun(async () =>
				{
					// A load started while Glide reports the first one is deferred until after the callback;
					// clearing the view before then must cancel it rather than show its image.
					Task<IImageSourceServiceResult> deferred = null;
					await service.LoadDrawableAsync(first, handler.PlatformView).ContinueWith(
						_ =>
						{
							deferred = service.LoadDrawableAsync(second, handler.PlatformView);
							PlatformInterop.ClearImageView(handler.PlatformView);
						},
						TaskContinuationOptions.ExecuteSynchronously);

					Assert.NotNull(deferred);
					await Task.WhenAny(deferred, Task.Delay(5_000));
					Assert.Equal(TaskStatus.Canceled, deferred.Status);

					await Task.Delay(100);
					await handler.PlatformView.AssertDoesNotContainColor(Colors.Blue, MauiContext);
				});
			});
		}

		[Fact]
		public async Task UnfinishedLoadDoesNotShowItsImageAfterTheSourceChanged()
		{
			var red = new FileImageSourceStub(BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Red));
			var blueStream = new TaskCompletionSource<System.IO.Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
			var blue = new StreamImageSourceStub(_ => blueStream.Task);

			var image = new TStub();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<TImageHandler>(image);

				await handler.PlatformView.AttachAndRun(async () =>
				{
					// While Glide is paused (for example the app is in the background) the red load does not finish.
					var requestManager = Bumptech.Glide.Glide.With(handler.PlatformView);
					requestManager.OnStop();
					try
					{
						image.Source = red;
						handler.UpdateValue(nameof(IImage.Source));

						// The stream source reads its stream before it starts its own load into the view.
						image.Source = blue;
						handler.UpdateValue(nameof(IImage.Source));

						// Glide resumes before the stream arrives: the red load must not show its image.
						requestManager.OnStart();
						await Task.Delay(500);
						await handler.PlatformView.AssertDoesNotContainColor(Colors.Red, MauiContext);

						blueStream.SetResult(BaseImageSourceServiceTests.CreateBitmapStream(100, 100, Colors.Blue));
						await image.WaitUntilLoaded(5_000);
						await handler.PlatformView.AssertContainsColor(Colors.Blue, MauiContext);
						await handler.PlatformView.AssertDoesNotContainColor(Colors.Red, MauiContext);
					}
					finally
					{
						requestManager.OnStart();
						blueStream.TrySetCanceled();
					}
				});
			});
		}

		[Fact]
		public async Task FontGlyphIsNotShownWhileTheNextImageLoads()
		{
			var glyph = new FontImageSourceStub { Glyph = "\u2588", Color = Colors.Red, Font = Font.OfSize(null, 100) };
			var blueStream = new TaskCompletionSource<System.IO.Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
			var blue = new StreamImageSourceStub(_ => blueStream.Task);

			var image = new TStub();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<TImageHandler>(image);

				await handler.PlatformView.AttachAndRun(async () =>
				{
					try
					{
						image.Source = glyph;
						handler.UpdateValue(nameof(IImage.Source));
						await image.WaitUntilLoaded(5_000);
						await handler.PlatformView.AssertContainsColor(Colors.Red, MauiContext);

						// Like an image that Glide loaded, the glyph is removed as soon as the next image starts loading.
						image.Source = blue;
						handler.UpdateValue(nameof(IImage.Source));
						await Task.Delay(100);
						await handler.PlatformView.AssertDoesNotContainColor(Colors.Red, MauiContext);

						blueStream.SetResult(BaseImageSourceServiceTests.CreateBitmapStream(100, 100, Colors.Blue));
						await image.WaitUntilLoaded(5_000);
						await handler.PlatformView.AssertContainsColor(Colors.Blue, MauiContext);
					}
					finally
					{
						blueStream.TrySetCanceled();
					}
				});
			});
		}

		[Fact]
		public async Task StoppedUnfinishedLoadIsReportedAsCancelled()
		{
			var service = new FileImageSourceService();
			var red = new FileImageSourceStub(BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Red));

			var image = new TStub();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<TImageHandler>(image);

				await handler.PlatformView.AttachAndRun(async () =>
				{
					var requestManager = Bumptech.Glide.Glide.With(handler.PlatformView);
					requestManager.OnStop();
					try
					{
						var load = service.LoadDrawableAsync(red, handler.PlatformView);
						PlatformInterop.StopUnfinishedImageViewLoad(handler.PlatformView);
						requestManager.OnStart();

						await Task.WhenAny(load, Task.Delay(5_000));
						Assert.Equal(TaskStatus.Canceled, load.Status);

						await Task.Delay(100);
						await handler.PlatformView.AssertDoesNotContainColor(Colors.Red, MauiContext);
					}
					finally
					{
						requestManager.OnStart();
					}
				});
			});
		}

		[Fact]
		public async Task StoppedUnfinishedLoadOfADetachedViewIsReportedAsCancelled()
		{
			var service = new FileImageSourceService();
			var red = new FileImageSourceStub(BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Red));

			await InvokeOnMainThreadAsync(async () =>
			{
				// The view is never attached, so Glide waits for its size and the load does not finish.
				var imageView = new ImageView(MauiProgram.DefaultContext);
				var load = service.LoadDrawableAsync(red, imageView);
				PlatformInterop.StopUnfinishedImageViewLoad(imageView);

				await Task.WhenAny(load, Task.Delay(5_000));
				Assert.Equal(TaskStatus.Canceled, load.Status);
			});
		}

		[Fact]
		public async Task DeferredLoadOfADetachedViewIsCancelledWhenStopped()
		{
			var streamService = new StreamImageSourceService();
			var fileService = new FileImageSourceService();
			var first = new StreamImageSourceStub(BaseImageSourceServiceTests.CreateBitmapStream(100, 100, Colors.Red));
			var second = new FileImageSourceStub(BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Blue));

			await InvokeOnMainThreadAsync(async () =>
			{
				// The view is never attached; stream images are decoded at their original size, so it loads anyway.
				var imageView = new ImageView(MauiProgram.DefaultContext);
				Task<IImageSourceServiceResult> deferred = null;
				await streamService.LoadDrawableAsync(first, imageView).ContinueWith(
					_ =>
					{
						// Requested while Glide reports the first load, so its start is deferred.
						deferred = fileService.LoadDrawableAsync(second, imageView);
						PlatformInterop.StopUnfinishedImageViewLoad(imageView);
					},
					TaskContinuationOptions.ExecuteSynchronously).WaitAsync(TimeSpan.FromSeconds(10));

				Assert.NotNull(deferred);
				await Task.WhenAny(deferred, Task.Delay(5_000));
				Assert.Equal(TaskStatus.Canceled, deferred.Status);
			});
		}

		[Fact]
		public async Task UnfinishedLoadDoesNotShowItsImageAfterTheHandlerIsDisconnected()
		{
			var red = new FileImageSourceStub(BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Red));
			var image = new TStub();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<TImageHandler>(image);
				var platformView = handler.PlatformView;

				await platformView.AttachAndRun(async () =>
				{
					// While Glide is paused (for example the app is in the background) the red load does not finish.
					var requestManager = Bumptech.Glide.Glide.With(platformView);
					requestManager.OnStop();
					try
					{
						image.Source = red;
						handler.UpdateValue(nameof(IImage.Source));

						((IElementHandler)handler).DisconnectHandler();

						requestManager.OnStart();
						await Task.Delay(500);
						await platformView.AssertDoesNotContainColor(Colors.Red, MauiContext);
					}
					finally
					{
						requestManager.OnStart();
					}
				});
			});
		}

		[Fact]
		public async Task ClearingTheSourceOfAnUnfinishedLoadCompletesIt()
		{
			var red = new FileImageSourceStub(BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Red));
			var image = new TStub();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<TImageHandler>(image);

				await handler.PlatformView.AttachAndRun(async () =>
				{
					// While Glide is paused (for example the app is in the background) the red load does not finish.
					var requestManager = Bumptech.Glide.Glide.With(handler.PlatformView);
					requestManager.OnStop();
					try
					{
						image.Source = red;
						var load = handler.SourceLoader.UpdateImageSourceAsync();

						image.Source = null;
						await handler.SourceLoader.UpdateImageSourceAsync();

						await Task.WhenAny(load, Task.Delay(5_000));
						Assert.True(load.IsCompleted);
						Assert.False(image.IsLoading);
					}
					finally
					{
						requestManager.OnStart();
					}
				});
			});
		}

		[Fact]
		public async Task LoadStartedFromLoadCallbackDoesNotReplaceALaterLoad()
		{
			var service = new FileImageSourceService();
			var first = new FileImageSourceStub(BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Red));
			var deferredSource = new FileImageSourceStub(BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Blue));
			var laterSource = new FileImageSourceStub(BaseImageSourceServiceTests.CreateBitmapFile(100, 100, Colors.Green));

			var image = new TStub();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<TImageHandler>(image);

				await handler.PlatformView.AttachAndRun(async () =>
				{
					// A load requested while Glide reports the first one is deferred until after the callback;
					// a load started directly before then is newer, so the deferred one must not replace it.
					Task<IImageSourceServiceResult> deferred = null;
					var later = new TaskCompletionSource<Task<IImageSourceServiceResult>>();
					await service.LoadDrawableAsync(first, handler.PlatformView).ContinueWith(
						_ =>
						{
							deferred = service.LoadDrawableAsync(deferredSource, handler.PlatformView);
							new global::Android.OS.Handler(global::Android.OS.Looper.MainLooper).PostAtFrontOfQueue(
								() => later.SetResult(service.LoadDrawableAsync(laterSource, handler.PlatformView)));
						},
						TaskContinuationOptions.ExecuteSynchronously);

					var laterLoad = await later.Task;
					await Task.WhenAny(Task.WhenAll(laterLoad, deferred.ContinueWith(_ => { })), Task.Delay(5_000));
					Assert.Equal(TaskStatus.Canceled, deferred.Status);
					Assert.Equal(TaskStatus.RanToCompletion, laterLoad.Status);

					await handler.PlatformView.AssertContainsColor(Colors.Green, MauiContext);
					await handler.PlatformView.AssertDoesNotContainColor(Colors.Blue, MauiContext);
				});
			});
		}

		[Theory]
		[InlineData("#FF0000")]
		[InlineData("#00FF00")]
		[InlineData("#000000")]
		public async Task LoadDrawableAsyncWithFileLoadsFileInsteadOfResource(string colorHex)
		{
			var expectedColor = Color.FromArgb(colorHex);

			var service = new FileImageSourceService();

			var filename = BaseImageSourceServiceTests.CreateBitmapFile(100, 100, expectedColor, "blue.png");
			var imageSource = new FileImageSourceStub(filename);

			var image = new TStub();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<TImageHandler>(image);

				await handler.PlatformView.AttachAndRun(async () =>
				{
					var result = await service.LoadDrawableAsync(imageSource, handler.PlatformView);

					await handler.PlatformView.AssertColorAtCenterAsync(expectedColor.ToPlatform(), MauiContext);
				});
			});
		}

		[Fact]
		public async Task ImageHandler2PlatformViewDoesNotUseHardwareLayer()
		{
			var image = new TStub();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<ImageHandler2>(image);
				var platformView = Assert.IsType<ShapeableImageView>(handler.PlatformView);

				Assert.Equal(global::Android.Views.LayerType.None, platformView.LayerType);
			});
		}


		ImageView GetPlatformImageView(IImageHandler imageHandler) =>
			imageHandler.PlatformView;

		bool GetNativeIsAnimationPlaying(IImageHandler imageHandler) =>
			GetPlatformImageView(imageHandler).Drawable is IAnimatable animatable && animatable.IsRunning;

		Aspect GetNativeAspect(IImageHandler imageHandler)
		{
			var scaleType = GetPlatformImageView(imageHandler).GetScaleType();
			if (scaleType == ImageView.ScaleType.Center)
				return Aspect.Center;
			if (scaleType == ImageView.ScaleType.CenterCrop)
				return Aspect.AspectFill;
			if (scaleType == ImageView.ScaleType.FitCenter)
				return Aspect.AspectFit;
			if (scaleType == ImageView.ScaleType.FitXy)
				return Aspect.Fill;

			throw new ArgumentOutOfRangeException("Aspect");
		}
	}
}