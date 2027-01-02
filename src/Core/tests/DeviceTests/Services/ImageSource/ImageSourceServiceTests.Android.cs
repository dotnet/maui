using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Widget;
using Bumptech.Glide;
using Bumptech.Glide.Load.Engine;
using Bumptech.Glide.Request.Transition;
using Java.Util.Concurrent;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ImageSourceServiceTests : BaseImageSourceServiceTests
	{
		const int GCCollectRetries = 100;

		[Fact]
		public async Task TheSameImageSourceReturnsTheSameBitmap()
		{
			var bitmapFile = CreateBitmapFile(100, 100, Colors.Red);
			var imageSource = new FileImageSourceStub(bitmapFile);

			var service = new FileImageSourceService();

			// get an image
			var result1 = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);
			var drawable1 = result1.Value;
			var bitmapDrawable1 = Assert.IsType<BitmapDrawable>(drawable1.UnwrapDrawable());
			var bitmap1 = bitmapDrawable1.Bitmap;

			// try collect it
			var collected = await TryCollectFile(bitmapFile);
			Assert.False(collected);

			// get the image again
			var result2 = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);
			var drawable2 = result2.Value;
			var bitmapDrawable2 = Assert.IsType<BitmapDrawable>(drawable2.UnwrapDrawable());
			var bitmap2 = bitmapDrawable2.Bitmap;

			// make sure it was NOT collected and we got the same image
			Assert.Equal(bitmap1, bitmap2);

			result1.Dispose();
			result2.Dispose();
		}

		[Fact]
		public async Task ReleasingImageSourceReturnsDifferentBitmap()
		{
			var bitmapFile = CreateBitmapFile(100, 100, Colors.Red);
			var imageSource = new FileImageSourceStub(bitmapFile);

			var service = new FileImageSourceService();

			// Load + dispose inside a non-inlined helper so the result/drawable/bitmap
			// locals leave the active stack frame before TryCollectFile runs its GC loop.
			// Trim/AOT codegen can keep locals rooted longer than IL position implies, which
			// would cause Glide's MemoryCache to retain the bitmap after Dispose() and make
			// the TryCollectFile probe report the bitmap is still cached. See PR #34573.
			Bitmap bitmap1 = await LoadAndDisposeBitmapAsync(service, imageSource);

			// try collect it - dispose should have released Glide's strong refs
			var collected = await TryCollectFile(bitmapFile);
			Assert.True(collected);

			Bitmap bitmap2 = await LoadAndDisposeBitmapAsync(service, imageSource);

			// make sure it WAS collected and we got a new image
			Assert.NotEqual(bitmap1, bitmap2);
		}

		// The [MethodImpl(NoInlining)] hint together with isolating the result/drawable
		// locals to a separate frame ensures the IImageSourceServiceResult goes out of
		// scope before the caller's TryCollectFile probe runs its GC loop.
		[MethodImpl(MethodImplOptions.NoInlining)]
		static async Task<Bitmap> LoadAndDisposeBitmapAsync(FileImageSourceService service, FileImageSourceStub imageSource)
		{
			var result = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);
			var bitmapDrawable = Assert.IsType<BitmapDrawable>(result.Value.UnwrapDrawable());
			var bitmap = bitmapDrawable.Bitmap;
			result.Dispose();
			return bitmap;
		}

		[Fact]
		[DynamicDependency("Glide", typeof(RequestManager))]
		public void GlideStaticEqualsGlideGet()
		{
			var fromGet = Glide.Get(MauiProgram.DefaultContext);

			var manager = Glide.With(MauiProgram.DefaultContext);
			var glideProperty = typeof(RequestManager).GetProperty("Glide", BindingFlags.NonPublic | BindingFlags.Instance);
			Assert.NotNull(glideProperty);
			var fromField = glideProperty.GetValue(manager);

			Assert.Equal(fromGet, fromField);
		}

		[Fact]
		public async Task CustomTheSameImageSourceReturnsTheSameBitmap()
		{
			var imageSource = new CustomImageSourceStub(Colors.Red);

			var cache = new CustomImageCacheStub();
			var service = new CustomImageSourceServiceStub(cache);

			// get an image
			var result1 = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);
			Assert.Single(cache.Cache);
			Assert.Equal(1, cache.Cache[imageSource.Color].Count);

			// get the image again
			var result2 = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);
			Assert.Single(cache.Cache);
			Assert.Equal(2, cache.Cache[imageSource.Color].Count);

			// make sure it was NOT collected and we got the same image
			Assert.Equal(result1.Value, result2.Value);

			result1.Dispose();
			result2.Dispose();
		}

		[Fact]
		public async Task CustomReleasingImageSourceReturnsDifferentBitmap()
		{
			var imageSource = new CustomImageSourceStub(Colors.Red);

			var cache = new CustomImageCacheStub();
			var service = new CustomImageSourceServiceStub(cache);

			// get an image
			var result1 = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);
			var drawable1 = result1.Value;
			Assert.Single(cache.Cache);
			Assert.Equal(1, cache.Cache[imageSource.Color].Count);

			// release
			result1.Dispose();

			// get the image again
			var result2 = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);
			var drawable2 = result2.Value;
			Assert.Single(cache.Cache);
			Assert.Equal(1, cache.Cache[imageSource.Color].Count);

			// make sure it WAS collected and we got a new image
			Assert.NotEqual(drawable1, drawable2);

			result2.Dispose();
		}

		[Fact]
		public async Task LoadDrawableAsyncCorrectlyFetchesDrawable()
		{
			var imageSource = new CustomImageSourceStub(Colors.Red);

			var cache = new CustomImageCacheStub();
			var service = new LoadDrawableAsyncImageSourceServiceStub(cache);

			var imageView = new ImageView(MauiProgram.DefaultContext);

			// get an image
			var result1 = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);
			Assert.Single(cache.Cache);
			Assert.Equal(1, cache.Cache[imageSource.Color].Count);

			// get the image again as a load
			var result2 = await service.LoadDrawableAsync(imageSource, imageView);
			Assert.Single(cache.Cache);
			Assert.Equal(2, cache.Cache[imageSource.Color].Count);

			// make sure it was NOT collected and we got the same image
			Assert.Equal(result1.Value, imageView.Drawable);

			result1.Dispose();
			result2.Dispose();
		}

		[Fact]
		public async Task DisposingLoadDrawableAsyncDoesNotDisposeRealBitmap()
		{
			var imageSource = new CustomImageSourceStub(Colors.Red);

			var cache = new CustomImageCacheStub();
			var service = new LoadDrawableAsyncImageSourceServiceStub(cache);

			var imageView = new ImageView(MauiProgram.DefaultContext);

			var result1 = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);
			var result2 = await service.LoadDrawableAsync(imageSource, imageView);

			// dispose proxy
			result2.Dispose();

			// ensure the count went down
			Assert.Single(cache.Cache);
			Assert.Equal(1, cache.Cache[imageSource.Color].Count);

			result1.Dispose();
		}

		[Fact]
		public async Task DisposingLoadDrawableAsyncBaseDoesNotDisposeRealBitmap()
		{
			var imageSource = new CustomImageSourceStub(Colors.Red);

			var cache = new CustomImageCacheStub();
			var service = new LoadDrawableAsyncImageSourceServiceStub(cache);

			var imageView = new ImageView(MauiProgram.DefaultContext);

			var result1 = await service.GetDrawableAsync(imageSource, MauiProgram.DefaultContext);
			var result2 = await service.LoadDrawableAsync(imageSource, imageView);

			// dispose drawable
			result1.Dispose();

			// ensure the count went down
			Assert.Single(cache.Cache);
			Assert.Equal(1, cache.Cache[imageSource.Color].Count);

			result2.Dispose();
		}

		[Fact]
		public async Task DisposingTheResultFromInsideTheLoadCallbackDoesNotThrow()
		{
			// The dispose Runnable handed to the callback is MauiCustomTarget.clear(), and the
			// callback itself runs on Glide's own onResourceReady stack. Glide rejects a clear()
			// issued from inside one of its target callbacks (SingleRequest.assertNotCallingCallbacks),
			// so running it there threw. That is not an exotic position to be in: ImageLoaderCallbackBase
			// completes its TaskCompletionSource synchronously, so every consumer that disposes the
			// result in its await continuation lands on exactly this stack. clear() posts to the main
			// looper now, so the call has to come back clean.
			var bitmapFile = CreateBitmapFile(100, 100, Colors.Red);
			var callback = new DisposeInsideCallbackStub();

			PlatformInterop.LoadImageFromFile(MauiProgram.DefaultContext, bitmapFile, callback);

			var (loaded, disposeError) = await callback.Result;

			// Asserted so a load that quietly failed cannot pass this as "dispose did not throw".
			Assert.True(loaded);
			Assert.Null(disposeError);
		}

		class DisposeInsideCallbackStub : Java.Lang.Object, IImageLoaderCallback
		{
			// Asynchronous continuations so awaiting the result does not resume the test body
			// inside the very callback the test is measuring.
			readonly TaskCompletionSource<(bool Loaded, Exception DisposeError)> _tcs =
				new(TaskCreationOptions.RunContinuationsAsynchronously);

			public Task<(bool Loaded, Exception DisposeError)> Result => _tcs.Task;

			public void OnComplete(Java.Lang.Boolean success, Drawable drawable, Java.Lang.IRunnable dispose)
			{
				var loaded = success?.BooleanValue() == true;

				try
				{
					dispose?.Run();
					_tcs.TrySetResult((loaded, null));
				}
				catch (Exception ex)
				{
					_tcs.TrySetResult((loaded, ex));
				}
			}
		}

		async Task<bool> TryCollectFile(string bitmapFile)
		{
			var collected = false;

			for (var i = 0; i < GCCollectRetries && !collected; i++)
			{
				await WaitForGC();

				var target = new CacheCheckTarget();

				try
				{
					// the OnlyRetrieveFromCache means that if it is not already loaded, then throw
					Glide
						.With(MauiProgram.DefaultContext)
						.Load(bitmapFile)
						.SetOnlyRetrieveFromCache(true)
						.SetDiskCacheStrategy(DiskCacheStrategy.None)
						.Into(target);

					var loadedFromCache = await target.DidLoadFromCache.ConfigureAwait(false);
					collected = !loadedFromCache;
				}
				catch (ExecutionException ex) when (ex.Cause is GlideException)
				{
					// no-op becasue we are waiting for this
					collected = true;
				}
				catch (GlideException)
				{
					// no-op becasue we are waiting for this
					collected = true;
				}
			}

			return collected;
		}

		class CacheCheckTarget : Bumptech.Glide.Request.Target.CustomTarget
		{
			public Task<bool> DidLoadFromCache
				=> tcsResult.Task;

			TaskCompletionSource<bool> tcsResult = new();

			public override void OnLoadFailed(Drawable errorDrawable)
			{
				base.OnLoadFailed(errorDrawable);

				tcsResult.SetResult(false);
			}
			public override void OnLoadCleared(Drawable p0)
			{
			}

			public override void OnResourceReady(Java.Lang.Object resource, ITransition transition)
			{
				tcsResult.TrySetResult(true);
			}
		}

		class LoadDrawableAsyncImageSourceServiceStub : ImageSourceService
		{
			readonly CustomImageCacheStub _cache;

			public LoadDrawableAsyncImageSourceServiceStub(CustomImageCacheStub cache)
			{
				_cache = cache;
			}

			public override Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(IImageSource imageSource, Context context, CancellationToken cancellationToken = default)
			{
				if (imageSource is not ICustomImageSourceStub imageSourceStub)
					return Task.FromResult<IImageSourceServiceResult<Drawable>>(null);

				var color = imageSourceStub.Color;

				var drawable = _cache.Get(color);

				var result = new ImageSourceServiceResult(drawable, () => _cache.Return(color));

				return Task.FromResult<IImageSourceServiceResult<Drawable>>(result);
			}
		}
	}
}