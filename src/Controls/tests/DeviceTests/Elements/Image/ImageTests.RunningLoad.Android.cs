using System;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Widget;
using Bumptech.Glide;
using Bumptech.Glide.Request;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ImageTests
	{
		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, false, true)]
		public Task DisconnectKeepsImageLoadingUntilRequestCompletes(bool reconnect, bool completeOnCancellation, bool clearSourceOnDisconnect) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var service = new DisconnectImageSourceService(completeOnCancellation);
				EnsureHandlerCreated(builder => builder.ConfigureImageSources(
					services => services.AddService<UriImageSource>(_ => service)));

				var image = new Image { Source = new UriImageSource { Uri = new Uri("https://example.com/image.png") } };
				var handler = CreateHandler<PendingLoadImageHandler>(image);
				var pending = handler.SourceLoad;
				bool? loadingAtDisconnect = null;
				int loadingEnded = 0;
				image.HandlerChanged += (_, _) =>
				{
					if (image.Handler is null)
					{
						loadingAtDisconnect = image.IsLoading;
						if (clearSourceOnDisconnect)
							image.Source = null;
					}
				};
				image.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == nameof(Image.IsLoading) && !image.IsLoading)
					{
						loadingEnded++;
						image.IsAnimationPlaying = true;
					}
				};

				try
				{
					Assert.True(image.IsLoading);
					Assert.False(pending.IsCompleted);

					((IElementHandler)handler).DisconnectHandler();

					Assert.Null(image.Handler);
					Assert.Equal(!completeOnCancellation, loadingAtDisconnect);
					Assert.Equal(!completeOnCancellation, image.IsLoading);
					Assert.Equal(completeOnCancellation ? 1 : 0, loadingEnded);
					if (clearSourceOnDisconnect)
						Assert.Null(image.Source);

					var replacement = reconnect ? CreateHandler<PendingLoadImageHandler>(image) : null;
					var notificationsBeforeCompletion = loadingEnded;

					if (!completeOnCancellation)
						service.First.SetResult(null);
					await pending.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.Equal(reconnect, image.IsLoading);
					Assert.Equal(notificationsBeforeCompletion + (reconnect || completeOnCancellation ? 0 : 1), loadingEnded);
					if (replacement is not null)
					{
						Assert.False(replacement.SourceLoad.IsCompleted);
						service.Second.SetCanceled();
						await replacement.SourceLoad.WaitAsync(TimeSpan.FromSeconds(5));
						Assert.False(image.IsLoading);
					}
				}
				finally
				{
					service.First.TrySetCanceled();
					service.Second.TrySetCanceled();
				}
			});

		[Fact]
		public Task DrawableResourceIsNotReplacedByTheLoadItInterrupted() =>
			ReplacePendingGlideLoad(GlideReplacement.DrawableResource);

		[Fact]
		public Task NullSourceIsNotReplacedByTheLoadItInterrupted() =>
			ReplacePendingGlideLoad(GlideReplacement.Null);

		[Theory]
		[InlineData(GlideReplacement.EmptyFile)]
		[InlineData(GlideReplacement.EmptyUri)]
		public Task EmptySourceIsNotReplacedByTheLoadItInterrupted(GlideReplacement replacement) =>
			ReplacePendingGlideLoad(replacement);

		[Fact]
		public Task EmptyFileSourceUsesCustomFallbackBeforeAndAfterGlideLoad() =>
			ReplacePendingGlideLoad(GlideReplacement.EmptyFile, useEmptyFileFallback: true);

		[Theory]
		[InlineData(GlideReplacement.DrawableResource, false)]
		[InlineData(GlideReplacement.Null, false)]
		[InlineData(GlideReplacement.DrawableResource, true)]
		[InlineData(GlideReplacement.Null, true)]
		[InlineData(GlideReplacement.EmptyFile, true)]
		[InlineData(GlideReplacement.EmptyUri, true)]
		public async Task SourceCanBeReplacedFromGlideCompletion(GlideReplacement replacement, bool queueGlideLoad)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Image, PendingLoadImageHandler>());
				AddControlsUriImageSourceService(builder);
			});
			var image = new Image { Source = "green.png", WidthRequest = 50, HeightRequest = 50 };

			await CreateHandlerAndAddToWindow<PendingLoadImageHandler>(image, async handler =>
			{
				var view = handler.PlatformView;
				var context = view.Context;
				var callbackTagId = context.Resources.GetIdentifier("maui_custom_view_target_running_callbacks_tag", "id", context.PackageName);
				Assert.NotEqual(0, callbackTagId);
				var glide = Glide.With(view);
				var service = new UriImageSourceService();
				var source = new UriImageSource { Uri = new Uri($"android.resource://{context.PackageName}/drawable/red") };
				Task replacementLoad;

				glide.OnStop();
				try
				{
					var load = service.LoadDrawableAsync(source, view);
					Assert.False(load.IsCompleted);

					// Do not let the UI synchronization context post the replacement after the callback.
					replacementLoad = load.ContinueWith(async completed =>
					{
						using var result = completed.GetAwaiter().GetResult();
						Assert.NotNull(result);
						var callbackTag = view.GetTag(callbackTagId);
						Assert.NotNull(callbackTag);
						Assert.True(callbackTag.JavaCast<Java.Lang.Boolean>().BooleanValue());

						Task deferredLoad = Task.CompletedTask;
						if (queueGlideLoad)
						{
							image.Source = new UriImageSource { Uri = new Uri($"android.resource://{context.PackageName}/drawable/green") };
							deferredLoad = handler.SourceLoad;
							Assert.False(deferredLoad.IsCompleted);
						}

						image.Source = CreateReplacementSource(replacement);
						await handler.SourceLoad;
						await deferredLoad;
					}, default, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).Unwrap();
				}
				finally
				{
					glide.OnStart();
				}

				await replacementLoad.WaitAsync(TimeSpan.FromSeconds(5));

				if (replacement != GlideReplacement.DrawableResource)
					Assert.Null(view.Drawable);
				else
					await view.AssertContainsColor(Colors.Blue, MauiContext);
			});
		}

		[Fact]
		public async Task ClearedGlideLoadDoesNotTakeOwnershipOfNewerLoad()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Image, PendingLoadImageHandler>());
				AddControlsUriImageSourceService(builder);
			});
			var image = new Image { Source = "green.png" };

			await CreateHandlerAndAddToWindow<PendingLoadImageHandler>(image, async handler =>
			{
				var view = handler.PlatformView;
				var context = view.Context;
				var tagId = context.Resources.GetIdentifier("glide_custom_view_target_tag", "id", context.PackageName);
				Assert.NotEqual(0, tagId);
				var glide = Glide.With(view);
				var manager = handler.SourceLoader.SourceManager;

				glide.OnStop();
				try
				{
					image.Source = new UriImageSource { Uri = new Uri($"android.resource://{context.PackageName}/drawable/red") };
					var oldLoad = handler.SourceLoad;
					var oldRequestTag = view.GetTag(tagId);
					Assert.NotNull(oldRequestTag);
					var oldRequest = oldRequestTag.JavaCast<IRequest>();
					Assert.False(oldRequest.IsRunning);
					Assert.False(oldLoad.IsCompleted);

					image.Source = null;
					Assert.True(oldRequest.IsCleared);
					Assert.Null(view.GetTag(tagId));
					image.Source = new UriImageSource { Uri = new Uri($"android.resource://{context.PackageName}/drawable/blue") };
					var newLoad = handler.SourceLoad;
					var newToken = manager.Token;
					var newRequestTag = view.GetTag(tagId);
					Assert.NotNull(newRequestTag);
					var newRequest = newRequestTag.JavaCast<IRequest>();
					Assert.False(newRequest.IsRunning);
					Assert.True(newToken.CanBeCanceled);
					Assert.False(oldLoad.IsCompleted);
					Assert.False(newLoad.IsCompleted);

					await oldLoad.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.False(newLoad.IsCompleted);
					Assert.False(newToken.IsCancellationRequested);

					image.Source = null;
					Assert.True(newToken.IsCancellationRequested);
					Assert.True(newRequest.IsCleared);
					await newLoad.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Null(view.Drawable);
				}
				finally
				{
					if (view.GetTag(tagId) is not null)
						glide.Clear(view);
					glide.OnStart();
				}
			});
		}

		async Task ReplacePendingGlideLoad(GlideReplacement replacement, bool useEmptyFileFallback = false)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Image, PendingLoadImageHandler>());
				AddControlsUriImageSourceService(builder);
				if (useEmptyFileFallback)
					builder.ConfigureImageSources(services => services.AddService<IFileImageSource>(static _ => new EmptyFileFallbackService()));
			});
			var image = new Image
			{
				Source = useEmptyFileFallback ? CreateReplacementSource(replacement) : ImageSource.FromFile("green.png"),
				WidthRequest = 50,
				HeightRequest = 50
			};

			await CreateHandlerAndAddToWindow<PendingLoadImageHandler>(image, async handler =>
			{
				var view = handler.PlatformView;
				if (useEmptyFileFallback)
				{
					await handler.SourceLoad.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(global::Android.Graphics.Color.Blue, Assert.IsType<ColorDrawable>(view.Drawable).Color);
				}

				var context = view.Context;
				var tagId = context.Resources.GetIdentifier("glide_custom_view_target_tag", "id", context.PackageName);
				Assert.NotEqual(0, tagId);
				Assert.Null(view.GetTag(tagId));
				var glide = Glide.With(view);

				// Hold the request in Glide's queue, not in managed stream buffering.
				glide.OnStop();
				try
				{
					image.Source = new UriImageSource { Uri = new Uri($"android.resource://{context.PackageName}/drawable/red") };
					var load = handler.SourceLoad;
					var requestTag = view.GetTag(tagId);
					Assert.NotNull(requestTag);
					var request = requestTag.JavaCast<IRequest>();
					Assert.False(request.IsRunning);
					Assert.False(load.IsCompleted);

					image.Source = CreateReplacementSource(replacement);

					Assert.Null(view.GetTag(tagId));
					Assert.True(request.IsCleared);
					await load.WaitAsync(TimeSpan.FromSeconds(5));
					await handler.SourceLoad.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.False(image.IsLoading);
				}
				finally
				{
					if (view.GetTag(tagId) is not null)
						glide.Clear(view);
					glide.OnStart();
				}

				if (useEmptyFileFallback)
					Assert.Equal(global::Android.Graphics.Color.Blue, Assert.IsType<ColorDrawable>(view.Drawable).Color);
				else if (replacement != GlideReplacement.DrawableResource)
					Assert.Null(view.Drawable);
				else
					await view.AssertContainsColor(Colors.Blue, MauiContext);
			});
		}

		// The device test host does not apply the UseMauiApp defaults that map the Controls image source types
		// to their services. With IStreamImageSource and IUriImageSource both registered, a Controls UriImageSource
		// is an ambiguous match, so the concrete Controls type gets its own registration here.
		static void AddControlsUriImageSourceService(MauiAppBuilder builder) =>
			builder.ConfigureImageSources(services => services.AddService<UriImageSource>(static _ => new UriImageSourceService()));

		public enum GlideReplacement
		{
			DrawableResource,
			Null,
			EmptyFile,
			EmptyUri
		}

		static ImageSource CreateReplacementSource(GlideReplacement replacement) => replacement switch
		{
			GlideReplacement.DrawableResource => ImageSource.FromFile("blue.png"),
			GlideReplacement.Null => null,
			GlideReplacement.EmptyFile => new FileImageSource { File = "" },
			GlideReplacement.EmptyUri => new UriImageSource(),
			_ => throw new ArgumentOutOfRangeException(nameof(replacement))
		};

		sealed class EmptyFileFallbackService : ImageSourceService, IImageSourceService<IFileImageSource>
		{
			public override Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(
				IImageSource imageSource, Context context, CancellationToken cancellationToken = default)
			{
				Assert.Equal("", Assert.IsAssignableFrom<IFileImageSource>(imageSource).File);
				var drawable = new ColorDrawable(global::Android.Graphics.Color.Blue);
				return Task.FromResult<IImageSourceServiceResult<Drawable>>(
					new ImageSourceServiceResult(drawable, drawable.Dispose));
			}
		}

		sealed class DisconnectImageSourceService(bool completeOnCancellation) : ImageSourceService, IImageSourceService<UriImageSource>
		{
			public TaskCompletionSource<IImageSourceServiceResult> First { get; } = new(
				completeOnCancellation ? TaskCreationOptions.None : TaskCreationOptions.RunContinuationsAsynchronously);
			public TaskCompletionSource<IImageSourceServiceResult> Second { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
			bool _started;

			public override Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(
				IImageSource imageSource, Context context, CancellationToken cancellationToken = default) =>
				throw new NotSupportedException();

			public override Task<IImageSourceServiceResult> LoadDrawableAsync(
				IImageSource imageSource, ImageView imageView, CancellationToken cancellationToken = default)
			{
				if (_started)
					return Second.Task;

				_started = true;
				if (completeOnCancellation)
					cancellationToken.Register(static state => ((TaskCompletionSource<IImageSourceServiceResult>)state).TrySetResult(null), First);
				return First.Task;
			}
		}

		sealed class PendingLoadImageHandler : ImageHandler
		{
			static readonly IPropertyMapper<IImage, IImageHandler> PendingLoadMapper =
				new PropertyMapper<IImage, IImageHandler>(Mapper)
				{
					[nameof(IImage.Source)] = static (handler, image) =>
						((PendingLoadImageHandler)handler).SourceLoad = MapSourceAsync(handler, image)
				};

			public PendingLoadImageHandler() : base(PendingLoadMapper)
			{
			}

			public Task SourceLoad { get; private set; } = Task.CompletedTask;
		}
	}
}
