using System;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics.Drawables;

namespace Microsoft.Maui.DeviceTests.Stubs
{
	public partial class CountedImageSourceServiceStub
	{
		public Exception LoadException { get; set; }

		public bool ReturnNullOnCancellation { get; set; }

		public CancellationToken LoadCancellationToken { get; private set; }

		public async Task<IImageSourceServiceResult> LoadDrawableAsync(IImageSource imageSource, global::Android.Widget.ImageView imageView, CancellationToken cancellationToken = default)
		{
			if (imageSource is not ICountedImageSourceStub imageSourceStub)
				return null;

			var loadException = LoadException;
			var returnNullOnCancellation = ReturnNullOnCancellation;
			LoadCancellationToken = cancellationToken;

			try
			{
				Starting.Set();

				// simulate actual work
				var drawable = await Task.Run(() =>
				{
					if (imageSourceStub.Wait)
						DoWork.WaitOne();

					// Some image services report a normal failure even after cancellation.
					if (loadException is not null)
						throw loadException;

					if (returnNullOnCancellation && cancellationToken.IsCancellationRequested)
						return null;

					var color = imageSourceStub.Color.ToPlatform();

					return new ColorDrawable(color);
				}).ConfigureAwait(false);

				if (drawable is null)
					return null;

				cancellationToken.ThrowIfCancellationRequested();
				imageView.SetImageDrawable(drawable);

				return new ImageSourceServiceLoadResult(drawable.Dispose);
			}
			finally
			{
				Finishing.Set();
			}
		}

		public async Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(IImageSource imageSource, Context context, CancellationToken cancellationToken = default)
		{
			if (imageSource is not ICountedImageSourceStub imageSourceStub)
				return null;

			try
			{
				Starting.Set();

				// simulate actual work
				var drawable = await Task.Run(() =>
				{
					if (imageSourceStub.Wait)
						DoWork.WaitOne();

					var color = imageSourceStub.Color.ToPlatform();

					return new ColorDrawable(color);
				}).ConfigureAwait(false);

				return new ImageSourceServiceResult(drawable, imageSourceStub.IsResolutionDependent, drawable.Dispose);
			}
			finally
			{
				Finishing.Set();
			}
		}
	}
}