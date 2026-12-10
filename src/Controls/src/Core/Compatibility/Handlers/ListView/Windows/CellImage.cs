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
			readonly ImageSourceServiceResultManager _loads = new();
			ImageSource? _source;

			public ImageObserver(WImage image)
			{
				_image = image;
				image.Loaded += OnLoaded;
				image.Unloaded += OnUnloaded;
			}

			public void UpdateSource()
			{
				Unsubscribe();
				if (_image.IsLoaded)
					Subscribe();
				Load();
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
				if (_image.IsLoaded)
					return;

				Unsubscribe();
				Load();
			}

			void OnImageSourceChanged(object? sender, EventArgs args)
			{
				if (_image.DispatcherQueue.HasThreadAccess)
					LoadCurrentSource();
				else
					// TryEnqueue fails only when the dispatcher is shutting down; there is nothing left to update.
					_image.DispatcherQueue.TryEnqueue(LoadCurrentSource);

				void LoadCurrentSource()
				{
					if (_image.IsLoaded && ReferenceEquals(sender, _source))
						Load();
				}
			}

			void Load()
			{
				var token = _loads.BeginLoad();
				try
				{
					// Releasing the previous result can synchronously start another load.
					if (_loads.Token == token)
					{
						TemplatePropertyValues.Set(_image, WImage.SourceProperty, null);
						// The cell can load before it has a MAUI context; the next change or Loaded tries again.
						if (_loads.Token == token && _source is { } source &&
							TemplatePropertyValues.CanSet(_image, WImage.SourceProperty) && source.FindMauiContext(true) is { } context)
						{
							LoadAsync(source, context, token).FireAndForget(context.CreateLogger<CellImage>());
							return;
						}
					}
				}
				catch
				{
					_loads.CompleteLoad(null, token);
					throw;
				}

				_loads.CompleteLoad(null, token);
			}

			async Task LoadAsync(ImageSource source, IMauiContext context, CancellationToken token)
			{
				IImageSourceServiceResult<WImageSource>? result = null;
				try
				{
					var provider = context.Services.GetRequiredService<IImageSourceServiceProvider>();
					var service = provider.GetRequiredImageSourceService(source);
					var scale = context.GetOptionalPlatformWindow()?.GetDisplayDensity() ?? 1f;
					result = await service.GetImageSourceAsync(source, scale, token);
					if (result is not null && _loads.Token == token && TemplatePropertyValues.CanSet(_image, WImage.SourceProperty))
					{
						var image = result.Value;
						if (_loads.TrySetResult(result, token))
						{
							result = null;
							TemplatePropertyValues.Set(_image, WImage.SourceProperty, image);
						}
					}
				}
				catch (OperationCanceledException) when (token.IsCancellationRequested)
				{
				}
				finally
				{
					_loads.CompleteLoad(null, token);
					result?.Dispose();
				}
			}
		}
	}
}
