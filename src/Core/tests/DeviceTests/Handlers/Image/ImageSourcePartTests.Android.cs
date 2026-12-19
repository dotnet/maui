using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Widget;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Image)]
	public partial class ImageSourcePartTests : CoreHandlerTestBase
	{
		public enum NullLoadState
		{
			Cancelled,
			DisposedDestination,
			ReplacedSource,
			CurrentNonemptySource
		}

		[Theory]
		[InlineData(NullLoadState.Cancelled)]
		[InlineData(NullLoadState.DisposedDestination)]
		[InlineData(NullLoadState.ReplacedSource)]
		[InlineData(NullLoadState.CurrentNonemptySource)]
		public async Task DeferredNullResultReportsExpectedOutcome(NullLoadState state)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var source = state == NullLoadState.CurrentNonemptySource
					? new FileImageSourceStub("red.png")
					: new FileImageSourceStub { IsEmpty = true };
				var image = new ImageStub { Source = source };
				using var view = new ImageView(MauiProgram.DefaultContext);
				using var existingDrawable = new ColorDrawable(Colors.Red.ToPlatform());
				using var replacementDrawable = new ColorDrawable(Colors.Blue.ToPlatform());
				using var cancellation = new CancellationTokenSource();
				view.SetImageDrawable(existingDrawable);

				var events = new List<string>();
				Exception failure = null;
				image.LoadingStarted += () => events.Add("LoadingStarted");
				image.LoadingCompleted += successful => events.Add($"LoadingCompleted({successful})");
				image.LoadingFailed += exception =>
				{
					failure = exception;
					events.Add("LoadingFailed");
				};

				var service = new DeferredNullImageService();
				var updates = new List<Drawable>();
				var pending = image.UpdateSourceAsync(view, service, drawable =>
				{
					updates.Add(drawable);
					if (view.IsAlive())
						view.SetImageDrawable(drawable);
				}, cancellation.Token);

				try
				{
					Assert.True(service.LoadStarted);
					Assert.False(pending.IsCompleted);
					Assert.True(image.IsLoading);

					switch (state)
					{
						case NullLoadState.Cancelled:
							cancellation.Cancel();
							break;
						case NullLoadState.DisposedDestination:
							view.Dispose();
							Assert.False(view.IsAlive());
							break;
						case NullLoadState.ReplacedSource:
							image.Source = new FileImageSourceStub("blue.png");
							view.SetImageDrawable(replacementDrawable);
							break;
					}

					Assert.Equal(state == NullLoadState.Cancelled, cancellation.Token.IsCancellationRequested);
				}
				finally
				{
					service.Complete();
					await pending.WaitAsync(TimeSpan.FromSeconds(5));
				}

				if (state == NullLoadState.CurrentNonemptySource)
				{
					Assert.Equal(new[] { "LoadingStarted", "LoadingFailed" }, events);
					Assert.IsType<InvalidOperationException>(failure);
					Assert.Null(Assert.Single(updates));
					Assert.Null(view.Drawable);
				}
				else
				{
					Assert.Equal(new[] { "LoadingStarted", "LoadingCompleted(False)" }, events);
					Assert.Null(failure);
					Assert.Empty(updates);
					if (state == NullLoadState.ReplacedSource)
						Assert.Same(replacementDrawable, view.Drawable);
					else if (state == NullLoadState.Cancelled)
						Assert.Same(existingDrawable, view.Drawable);
				}
			});
		}

		sealed class DeferredNullImageService : ImageSourceService, IImageSourceServiceProvider
		{
			readonly TaskCompletionSource<IImageSourceServiceResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public bool LoadStarted { get; private set; }

			public IServiceProvider HostServiceProvider => this;

			public IImageSourceService GetImageSourceService(Type imageSource) => this;

			public object GetService(Type serviceType) => throw new NotSupportedException();

			public override Task<IImageSourceServiceResult> LoadDrawableAsync(
				IImageSource imageSource, ImageView imageView, CancellationToken cancellationToken = default)
			{
				LoadStarted = true;
				return _result.Task;
			}

			public override Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(
				IImageSource imageSource, Context context, CancellationToken cancellationToken = default) =>
				throw new NotSupportedException();

			public void Complete() => _result.SetResult(null);
		}
	}
}
