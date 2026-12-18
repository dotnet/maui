using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics.Drawables;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class ImageSourcePartTests
{
	public enum DeferredResultState { Current, Cancelled, DisposedDestination, ReplacedSource }

	[Theory]
	[InlineData(DeferredResultState.Current, false)]
	[InlineData(DeferredResultState.Current, true)]
	[InlineData(DeferredResultState.Cancelled, false)]
	[InlineData(DeferredResultState.Cancelled, true)]
	[InlineData(DeferredResultState.DisposedDestination, false)]
	[InlineData(DeferredResultState.DisposedDestination, true)]
	[InlineData(DeferredResultState.ReplacedSource, false)]
	[InlineData(DeferredResultState.ReplacedSource, true)]
	public Task DeferredDrawableRespectsCurrentRequest(DeferredResultState state, bool fail) => InvokeOnMainThreadAsync(async () =>
	{
		var image = new ImageStub { Source = new FileImageSourceStub("red.png") };
		using var view = new global::Android.Widget.Button(MauiProgram.DefaultContext);
		using var drawable = new ColorDrawable(Colors.Red.ToPlatform());
		using var cancellation = new CancellationTokenSource();
		var disposals = 0;
		var result = new ImageSourceServiceResult(drawable, () => disposals++);
		var service = new DeferredDrawableService();
		var updates = new List<Drawable>();
		var completions = new List<bool>();
		Exception failure = null;
		image.LoadingCompleted += value => completions.Add(value);
		image.LoadingFailed += value => failure = value;
		var pending = image.UpdateSourceAsync(view, service, value => updates.Add(value), cancellation.Token);
		Assert.True(service.Started);
		Assert.False(pending.IsCompleted);

		if (state == DeferredResultState.Cancelled)
			cancellation.Cancel();
		else if (state == DeferredResultState.DisposedDestination)
			view.Dispose();
		else if (state == DeferredResultState.ReplacedSource)
			image.Source = new FileImageSourceStub("blue.png");

		service.Complete(result, fail);
		var returned = await pending.WaitAsync(TimeSpan.FromSeconds(5));
		if (state == DeferredResultState.Current)
		{
			Assert.Equal(fail ? null : drawable, Assert.Single(updates));
			if (fail)
			{
				Assert.IsType<InvalidOperationException>(failure);
				Assert.Empty(completions);
				Assert.Null(returned);
			}
			else
			{
				Assert.Equal(new[] { true }, completions);
				Assert.Null(failure);
				Assert.Same(result, returned);
				Assert.Equal(0, disposals);
				returned.Dispose();
			}
		}
		else
		{
			Assert.Empty(updates);
			Assert.Equal(new[] { false }, completions);
			Assert.Null(failure);
			Assert.Null(returned);
			Assert.Equal(fail ? 0 : 1, disposals);
		}
		Assert.False(image.IsLoading);
	});

	sealed class DeferredDrawableService : ImageSourceService, IImageSourceServiceProvider
	{
		readonly TaskCompletionSource<IImageSourceServiceResult<Drawable>> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public bool Started { get; private set; }
		public IServiceProvider HostServiceProvider => this;
		public IImageSourceService GetImageSourceService(Type imageSource) => this;
		public object GetService(Type type) => throw new NotSupportedException();
		public override Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(IImageSource imageSource, Context context, CancellationToken token = default)
		{
			Started = true;
			return _completion.Task;
		}
		public void Complete(IImageSourceServiceResult<Drawable> result, bool fail)
		{
			if (fail)
				_completion.SetException(new InvalidOperationException("Decode failed"));
			else
				_completion.SetResult(result);
		}
	}
}
