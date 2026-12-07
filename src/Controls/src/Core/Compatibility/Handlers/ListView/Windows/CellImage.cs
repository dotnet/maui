#nullable enable
using System;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using WImage = Microsoft.UI.Xaml.Controls.Image;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	/// <summary>
	/// Loads a MAUI <see cref="ImageSource"/> into a WinUI <see cref="WImage"/> without binding to a reflected property path.
	/// </summary>
	internal sealed partial class CellImage : DependencyObject
	{
		public static readonly DependencyProperty SourceProperty =
			DependencyProperty.RegisterAttached("Source", typeof(object), typeof(CellImage), new PropertyMetadata(null, OnSourceChanged));

		public static ImageSource? GetSource(DependencyObject target) => target.GetValue(SourceProperty) as ImageSource;

		public static void SetSource(DependencyObject target, ImageSource? value) => target.SetValue(SourceProperty, value);

		static async void OnSourceChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
		{
			var image = (WImage)target;
			image.Source = null;

			if (args.NewValue is not ImageSource source)
				return;

			// A replacement source can be converted before it has been attached to its parent.
			var context = source.FindMauiContext(true);
			if (context is null)
				return;

			Microsoft.UI.Xaml.Media.ImageSource? platformImage;
			try
			{
				platformImage = (await source.GetPlatformImageAsync(context))?.Value;
			}
			catch (Exception ex)
			{
				context.CreateLogger<CellImage>()?.LogWarning(ex, "Failed to load the cell image.");
				return;
			}

			// Ignore results for a source that was replaced while it was loading.
			if (ReferenceEquals(GetSource(image), source))
				image.Source = platformImage;
		}
	}
}
