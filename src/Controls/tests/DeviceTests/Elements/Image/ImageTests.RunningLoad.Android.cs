using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ImageTests
	{
		[Fact]
		public async Task DrawableResourceIsNotReplacedByTheLoadItInterrupted()
		{
			SetupBuilder();

			using var stream = new HeldStream(ReadRedPng());
			var image = new Image { Source = ImageSource.FromStream(() => stream), WidthRequest = 50, HeightRequest = 50 };

			await CreateHandlerAndAddToWindow<ImageHandler>(image, async handler =>
			{
				try
				{
					await stream.ReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

					image.Source = "blue.png";
					await image.WaitUntilLoaded();
				}
				finally
				{
					stream.Release();
				}

				await Task.Delay(1000);

				await handler.PlatformView.AssertContainsColor(Colors.Blue, MauiContext);
				await handler.PlatformView.AssertDoesNotContainColor(Colors.Red, MauiContext);
			});
		}

		[Fact]
		public async Task NullSourceIsNotReplacedByTheLoadItInterrupted()
		{
			SetupBuilder();

			using var stream = new HeldStream(ReadRedPng());
			var image = new Image { Source = ImageSource.FromStream(() => stream), WidthRequest = 50, HeightRequest = 50 };

			await CreateHandlerAndAddToWindow<ImageHandler>(image, async handler =>
			{
				try
				{
					await stream.ReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

					image.Source = null;
				}
				finally
				{
					stream.Release();
				}

				await Task.Delay(1000);

				Assert.Null(handler.PlatformView.Drawable);
			});
		}

		static byte[] ReadRedPng()
		{
			using var resource = typeof(ImageTests).Assembly.GetManifestResourceStream("red-embedded.png")!;
			using var bytes = new MemoryStream();
			resource.CopyTo(bytes);
			return bytes.ToArray();
		}

		// Glide reads the stream on its own thread; the first read waits for Release, so the load is still running
		// while the test changes the source.
		sealed class HeldStream : MemoryStream
		{
			readonly ManualResetEventSlim _released = new();

			public HeldStream(byte[] bytes) : base(bytes) { }

			public TaskCompletionSource ReadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public void Release() => _released.Set();

			public override int Read(byte[] buffer, int offset, int count)
			{
				Hold();
				return base.Read(buffer, offset, count);
			}

			public override int ReadByte()
			{
				Hold();
				return base.ReadByte();
			}

			void Hold()
			{
				ReadStarted.TrySetResult();
				_released.Wait(TimeSpan.FromSeconds(10));
			}
		}
	}
}
