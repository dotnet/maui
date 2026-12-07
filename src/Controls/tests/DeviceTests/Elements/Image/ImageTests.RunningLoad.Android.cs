using System;
using System.Threading.Tasks;
using Android.Runtime;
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
		[Fact]
		public Task DrawableResourceIsNotReplacedByTheLoadItInterrupted() =>
			ReplacePendingGlideLoad("blue.png");

		[Fact]
		public Task NullSourceIsNotReplacedByTheLoadItInterrupted() =>
			ReplacePendingGlideLoad(null);

		async Task ReplacePendingGlideLoad(string replacement)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<Image, PendingLoadImageHandler>()));
			var image = new Image { Source = "green.png", WidthRequest = 50, HeightRequest = 50 };

			await CreateHandlerAndAddToWindow<PendingLoadImageHandler>(image, async handler =>
			{
				var view = handler.PlatformView;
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

					image.Source = replacement is null ? null : ImageSource.FromFile(replacement);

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

				if (replacement is null)
					Assert.Null(view.Drawable);
				else
					await view.AssertContainsColor(Colors.Blue, MauiContext);
			});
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
