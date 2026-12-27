#nullable disable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls
{
	/// <summary>An <see cref="ImageSource"/> that loads an image from a <see cref="System.IO.Stream"/>.</summary>
	public partial class StreamImageSource : ImageSource, IStreamImageSource
	{
		/// <summary>Bindable property for <see cref="Stream"/>.</summary>
		[BindableProperty<Func<CancellationToken, Task<Stream>>>]
		public static readonly BindableProperty StreamProperty = BindableProperty<Func<CancellationToken, Task<Stream>>>.CreateCompatible(nameof(Stream), typeof(StreamImageSource),
			default(Func<CancellationToken, Task<Stream>>));

		/// <summary>Gets a value indicating whether this image source is empty.</summary>
		public override bool IsEmpty => Stream == null;

		/// <summary>Gets or sets a cancellable async function that returns a stream containing the image data. This is a bindable property.</summary>
		public virtual Func<CancellationToken, Task<Stream>> Stream
		{
			get { return GetValue((BindableProperty<Func<CancellationToken, Task<Stream>>>)StreamProperty); }
			set { SetValue((BindableProperty<Func<CancellationToken, Task<Stream>>>)StreamProperty, value); }
		}

		protected override void OnPropertyChanged(string propertyName)
		{
			if (propertyName == StreamProperty.PropertyName)
				OnSourceChanged();
			base.OnPropertyChanged(propertyName);
		}

		async Task<Stream> IStreamImageSource.GetStreamAsync(CancellationToken userToken)
		{
			if (IsEmpty)
				return null;

			var load = await OnLoadingStarted();
			using var registration = userToken.Register(load.Cancel);
			Stream stream = null;
			bool cancelled = false;
			try
			{
				stream = await Stream(load.Token);
			}
			catch (OperationCanceledException)
			{
				cancelled = true;
				throw;
			}
			finally
			{
				await OnLoadingCompleted(load, cancelled);
			}
			return stream;
		}
	}
}