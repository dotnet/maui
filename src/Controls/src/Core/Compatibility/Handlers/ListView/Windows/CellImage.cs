#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using WImage = Microsoft.UI.Xaml.Controls.Image;
using WImageSource = Microsoft.UI.Xaml.Media.ImageSource;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	/// <summary>
	/// Loads a MAUI <see cref="ImageSource"/> into a WinUI <see cref="WImage"/> without binding to a reflected property path.
	/// </summary>
	internal sealed partial class CellImage : DependencyObject
	{
		public static readonly DependencyProperty SourceProperty =
			DependencyProperty.RegisterAttached("Source", typeof(object), typeof(CellImage), new PropertyMetadata(null, OnSourceChanged));

		static readonly ConditionalWeakTable<WImage, ImageObserver> s_observers = new();

		public static ImageSource? GetSource(DependencyObject target) => target.GetValue(SourceProperty) as ImageSource;

		public static void SetSource(DependencyObject target, ImageSource? value) => target.SetValue(SourceProperty, value);

		static void OnSourceChanged(DependencyObject target, DependencyPropertyChangedEventArgs args) =>
			s_observers.GetValue((WImage)target, static image => new ImageObserver(image)).UpdateSource();

		sealed class ImageObserver
		{
			readonly WImage _image;
			ImageSource? _source;
			CancellationTokenSource? _pending;
			IImageSourceServiceResult<WImageSource>? _result;

			public ImageObserver(WImage image)
			{
				_image = image;
				image.Loaded += OnLoaded;
				image.Unloaded += OnUnloaded;
			}

			public void UpdateSource()
			{
				Unsubscribe();
				CancelLoad();
				if (_image.IsLoaded)
				{
					Subscribe();
					Load();
				}
			}

			void Subscribe()
			{
				if (_source is null && GetSource(_image) is ImageSource source)
				{
					_source = source;
					source.SourceChanged += OnImageSourceChanged;
				}
			}

			void Unsubscribe()
			{
				if (_source is not null)
				{
					_source.SourceChanged -= OnImageSourceChanged;
					_source = null;
				}
			}

			void OnLoaded(object sender, RoutedEventArgs args)
			{
				Subscribe();
				Load();
			}

			void OnUnloaded(object sender, RoutedEventArgs args)
			{
				Unsubscribe();
				CancelLoad();
			}

			void OnImageSourceChanged(object? sender, EventArgs args)
			{
				if (_image.DispatcherQueue.HasThreadAccess)
					Load();
				else
				{
					// TryEnqueue fails only when the dispatcher is shutting down; there is nothing left to update.
					_image.DispatcherQueue.TryEnqueue(() =>
					{
						if (ReferenceEquals(sender, _source))
							Load();
					});
				}
			}

			void CancelLoad()
			{
				var pending = _pending;
				_pending = null;
				pending?.Cancel();
				_image.Source = null;
				_result?.Dispose();
				_result = null;
			}

			void Load()
			{
				CancelLoad();
				if (_source is not ImageSource source)
					return;

				// The cell can be loaded before its element is attached to a MAUI context; it reloads on the next change or Loaded.
				if (source.FindMauiContext(true) is not IMauiContext context)
					return;

				var pending = new CancellationTokenSource();
				_pending = pending;
				LoadAsync(source, context, pending).FireAndForget(context.CreateLogger<CellImage>());
			}

			async Task LoadAsync(ImageSource source, IMauiContext context, CancellationTokenSource pending)
			{
				try
				{
					var provider = context.Services.GetRequiredService<IImageSourceServiceProvider>();
					var service = provider.GetRequiredImageSourceService(source);
					var scale = context.GetOptionalPlatformWindow()?.GetDisplayDensity() ?? 1f;
					var result = await service.GetImageSourceAsync(source, scale, pending.Token);
					// A source can mutate or be assigned again while an earlier load is still completing.
					if (!ReferenceEquals(_pending, pending) || pending.IsCancellationRequested)
					{
						result?.Dispose();
						return;
					}

					_result = result;
					_image.Source = result?.Value;
				}
				catch (OperationCanceledException) when (pending.IsCancellationRequested)
				{
				}
				finally
				{
					if (ReferenceEquals(_pending, pending))
						_pending = null;
					pending.Dispose();
				}
			}
		}
	}
}
