using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.AnimatedVisuals;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using WBrush = Microsoft.UI.Xaml.Media.Brush;
using WScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;

namespace Microsoft.Maui.Platform
{
	public static class NavigationViewExtensions
	{
		static readonly ImageSourceRequestManager FlyoutIconRequests = new();

		public static void UpdateTopNavAreaBackground(this MauiNavigationView navigationView, Paint? paint)
		{
			// Background property is set via {ThemeResource NavigationViewTopPaneBackground} in the Control Template
			// AFAICT you can't modify properties set by ThemeResource at runtime so we have to just update this value directly
			if (paint != null)
				navigationView.TopNavArea?.UpdateBackground(paint, null);
			else if (Application.Current.Resources.TryGetValue("NavigationViewTopPaneBackground", out object value) && value is WBrush brush)
				navigationView.TopNavArea?.UpdateBackground(null, brush);
		}

		public static void UpdateTopNavigationViewItemTextColor(this MauiNavigationView navigationView, Paint? paint)
		{
			navigationView.UpdateTopNavigationViewItemTextColor(paint, null);
		}

		internal static void UpdateTopNavigationViewItemTextColor(this MauiNavigationView navigationView, Paint? paint, Paint? disabledPaint, bool resourcesOnly = false)
		{
			var brush = paint?.ToPlatform();

			if (navigationView.TopNavArea is not null)
			{
				if (brush is null)
				{
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemForeground");
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemForegroundPointerOver");
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemForegroundPressed");

					navigationView.TopNavArea.Resources.Remove("NavigationViewItemForeground");
					navigationView.TopNavArea.Resources.Remove("NavigationViewItemForegroundPointerOver");
					navigationView.TopNavArea.Resources.Remove("NavigationViewItemForegroundPressed");
				}
				else
				{
					// WinUI replaces or removes a resource by finding the first entry with the same value, so
					// sharing one brush between keys makes later single-key updates hit the wrong entry.
					navigationView.TopNavArea.Resources["TopNavigationViewItemForeground"] = brush;
					navigationView.TopNavArea.Resources["TopNavigationViewItemForegroundPointerOver"] = paint!.ToPlatform();
					navigationView.TopNavArea.Resources["TopNavigationViewItemForegroundPressed"] = paint!.ToPlatform();

					//The NavigationViewItemForeground color is applied to the Expand/Collapse Chevron icon
					navigationView.TopNavArea.Resources["NavigationViewItemForeground"] = paint!.ToPlatform();
					navigationView.TopNavArea.Resources["NavigationViewItemForegroundPointerOver"] = paint!.ToPlatform();
					navigationView.TopNavArea.Resources["NavigationViewItemForegroundPressed"] = paint!.ToPlatform();
				}

				if ((disabledPaint?.ToPlatform() ?? paint?.ToPlatform()) is not { } disabledBrush)
				{
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemForegroundDisabled");
				}
				else
				{
					navigationView.TopNavArea.Resources["TopNavigationViewItemForegroundDisabled"] = disabledBrush;
				}

				if (!resourcesOnly)
					navigationView.TopNavArea.RefreshThemeResources();
			}

			if (!resourcesOnly && navigationView.MenuItemsSource is IList<NavigationViewItemViewModel> items)
			{
				foreach (var item in items)
				{
					item.UnselectedTitleColor = brush;
				}
			}
		}

		public static void UpdateTopNavigationViewItemTextSelectedColor(this MauiNavigationView navigationView, Paint? paint)
		{
			navigationView.UpdateTopNavigationViewItemTextSelectedColor(paint, null);
		}

		internal static void UpdateTopNavigationViewItemTextSelectedColor(this MauiNavigationView navigationView, Paint? paint, Paint? disabledPaint, bool resourcesOnly = false)
		{
			var brush = paint?.ToPlatform();

			if (navigationView.TopNavArea is not null)
			{
				if (brush is null)
				{
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemForegroundSelected");
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemForegroundSelectedPointerOver");
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemForegroundSelectedPressed");
				}
				else
				{
					navigationView.TopNavArea.Resources["TopNavigationViewItemForegroundSelected"] = brush;
					navigationView.TopNavArea.Resources["TopNavigationViewItemForegroundSelectedPointerOver"] = paint!.ToPlatform();
					navigationView.TopNavArea.Resources["TopNavigationViewItemForegroundSelectedPressed"] = paint!.ToPlatform();
				}

				if ((disabledPaint?.ToPlatform() ?? paint?.ToPlatform()) is not { } disabledBrush)
				{
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemForegroundSelectedDisabled");
				}
				else
				{
					navigationView.TopNavArea.Resources["TopNavigationViewItemForegroundSelectedDisabled"] = disabledBrush;
				}

				if (!resourcesOnly)
					navigationView.TopNavArea.RefreshThemeResources();
			}

			if (!resourcesOnly && navigationView.MenuItemsSource is IList<NavigationViewItemViewModel> items)
			{
				foreach (var item in items)
				{
					item.SelectedTitleColor = brush;
				}
			}
		}

		public static void UpdateTopNavigationViewItemSelectedColor(this MauiNavigationView navigationView, Paint? paint)
		{
			var brush = paint?.ToPlatform();

			if (navigationView.TopNavArea is not null)
			{
				if (brush is null)
				{
					navigationView.TopNavArea.Resources.Remove("NavigationViewSelectionIndicatorForeground");
				}
				else
				{
					// Use the TabBarForegroundColor to update the Indicator Brush
					navigationView.TopNavArea.Resources["NavigationViewSelectionIndicatorForeground"] = brush;
				}

				navigationView.TopNavArea.RefreshThemeResources();
			}

			if (navigationView.MenuItemsSource is IList<NavigationViewItemViewModel> items)
			{
				foreach (var item in items)
				{
					item.SelectedForeground = brush;
				}
			}
		}

		public static void UpdateTopNavigationViewItemUnselectedColor(this MauiNavigationView navigationView, Paint? paint)
		{
			var brush = paint?.ToPlatform();

			if (navigationView.MenuItemsSource is IList<NavigationViewItemViewModel> items)
			{
				foreach (var item in items)
				{
					item.UnselectedForeground = brush;
				}
			}
		}

		internal static void UpdateTopNavigationViewItemDisabledColor(this MauiNavigationView navigationView, Paint? paint)
		{
			var brush = paint?.ToPlatform();

			// Theme resources are updated by the text-color methods. Updating them again
			// here replaces brushes after WinUI has already refreshed its theme resources.
			if (navigationView.MenuItemsSource is IList<NavigationViewItemViewModel> items)
			{
				foreach (var item in items)
				{
					item.DisabledForeground = brush;

					if (item.MenuItemsSource is { } subItems)
					{
						foreach (var subItem in subItems)
						{
							subItem.DisabledForeground = brush;
						}
					}
				}
			}
		}

		public static void UpdateTopNavigationViewItemBackgroundUnselectedColor(this MauiNavigationView navigationView, Paint? paint)
		{
			var brush = paint?.ToPlatform();
			if (navigationView.TopNavArea is not null)
			{
				if (brush is null)
				{
					navigationView.TopNavArea.Resources.Remove("NavigationViewItemBackground");
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemBackgroundPointerOver");
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemBackgroundPressed");
				}
				else
				{
					navigationView.TopNavArea.Resources["NavigationViewItemBackground"] = brush;
					navigationView.TopNavArea.Resources["TopNavigationViewItemBackgroundPointerOver"] = paint!.ToPlatform();
					navigationView.TopNavArea.Resources["TopNavigationViewItemBackgroundPressed"] = paint!.ToPlatform();
				}

				navigationView.TopNavArea.RefreshThemeResources();
			}

			if (navigationView.MenuItemsSource is IList<NavigationViewItemViewModel> items)
			{
				foreach (var item in items)
				{
					item.UnselectedBackground = brush;
				}
			}
		}

		public static void UpdateTopNavigationViewItemBackgroundSelectedColor(this MauiNavigationView navigationView, Paint? paint)
		{
			var brush = paint?.ToPlatform();
			if (navigationView.TopNavArea is not null)
			{
				if (brush is null)
				{
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemBackgroundSelected");
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemBackgroundSelectedPointerOver");
					navigationView.TopNavArea.Resources.Remove("TopNavigationViewItemBackgroundSelectedPressed");
				}
				else
				{
					navigationView.TopNavArea.Resources["TopNavigationViewItemBackgroundSelected"] = brush;
					navigationView.TopNavArea.Resources["TopNavigationViewItemBackgroundSelectedPointerOver"] = paint!.ToPlatform();
					navigationView.TopNavArea.Resources["TopNavigationViewItemBackgroundSelectedPressed"] = paint!.ToPlatform();
				}

				navigationView.TopNavArea.RefreshThemeResources();
			}

			if (navigationView.MenuItemsSource is IList<NavigationViewItemViewModel> items)
			{
				foreach (var item in items)
				{
					item.SelectedBackground = brush;
				}
			}
		}

		public static void UpdatePaneBackground(this MauiNavigationView navigationView, Paint? paint)
		{
			var paneContentGrid = navigationView.PaneContentGrid;

			if (paneContentGrid is null)
				return;

			ControlExtensions.BackgroundImageRequests.Begin(paneContentGrid);
			var brush = paint?.ToPlatform();

			if (brush is null)
			{
				object? color;
				if (navigationView.IsPaneOpen)
					color = navigationView.Resources["NavigationViewExpandedPaneBackground"];
				else
					color = navigationView.Resources["NavigationViewDefaultPaneBackground"];

				if (color is WBrush colorBrush)
					paneContentGrid.Background = colorBrush;
				else if (color is global::Windows.UI.Color uiColor)
					paneContentGrid.Background = new WSolidColorBrush(uiColor);
			}
			else
				paneContentGrid.Background = brush;
		}

		public static void UpdateFlyoutVerticalScrollMode(this MauiNavigationView navigationView, ScrollMode scrollMode)
		{
			var scrollViewer = navigationView.MenuItemsScrollViewer;
			if (scrollViewer is not null)
			{
				switch (scrollMode)
				{
					case ScrollMode.Disabled:
						scrollViewer.VerticalScrollMode = WScrollMode.Disabled;
						scrollViewer.VerticalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Hidden;
						break;
					case ScrollMode.Enabled:
						scrollViewer.VerticalScrollMode = WScrollMode.Enabled;
						scrollViewer.VerticalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Visible;
						break;
					default:
						scrollViewer.VerticalScrollMode = WScrollMode.Auto;
						scrollViewer.VerticalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Auto;
						break;
				}
			}
		}

		public static void UpdateFlyoutBehavior(this MauiNavigationView navigationView, IFlyoutView flyoutView)
		{
			navigationView.UpdatePaneDisplayModeFromFlyoutBehavior(flyoutView.FlyoutBehavior);
		}

		public static void UpdateFlyoutWidth(this MauiNavigationView navigationView, IFlyoutView flyoutView)
		{
			if (flyoutView.FlyoutWidth >= 0)
			{
				navigationView.OpenPaneLength = flyoutView.FlyoutWidth;
			}
			else
			{
				navigationView.OpenPaneLength = 320;
			}

			if (navigationView.PaneContentGrid is not null)
			{
				navigationView.PaneContentGrid.Width = navigationView.OpenPaneLength;
			}

			// At some point this Template Setting is going to show up with a bump to winui
			//handler.PlatformView.OpenPaneLength = handler.PlatformView.TemplateSettings.OpenPaneWidth;
		}

		internal static async Task UpdateBackgroundImageSourceAsync(this MauiNavigationView navigationView, IImageSource? imageSource, IImageSourceServiceProvider? provider, Aspect aspect)
		{
			var paneContentGrid = navigationView.PaneContentGrid;
			if (paneContentGrid is null)
			{
				return;
			}

			var request = ControlExtensions.BackgroundImageRequests.Begin(paneContentGrid);
			if (imageSource is null)
				return;
			if (provider is null)
				return;

			var service = provider.GetRequiredImageSourceService(imageSource);
			var nativeImageSource = await service.GetImageSourceAsync(imageSource);
			if (!ControlExtensions.BackgroundImageRequests.IsCurrent(paneContentGrid, request) ||
				navigationView.PaneContentGrid != paneContentGrid)
			{
				nativeImageSource?.Dispose();
				return;
			}

			if (nativeImageSource is null)
				return;

			var background = paneContentGrid.Background;
			var backgroundImage = new ImageBrush
			{
				ImageSource = nativeImageSource.Value,
				Stretch = aspect switch
				{
					Aspect.AspectFit => Stretch.Uniform,
					Aspect.AspectFill => Stretch.UniformToFill,
					Aspect.Fill => Stretch.Fill,
					_ => Stretch.None
				}
			};

			paneContentGrid.Background = backgroundImage;
			ControlExtensions.BackgroundImageRequests.SetCleanup(paneContentGrid, request, () =>
			{
				if (paneContentGrid.Background == backgroundImage)
					paneContentGrid.Background = background;
				nativeImageSource.Dispose();
			});
		}

		public static Task UpdateFlyoutIconAsync(this MauiNavigationView navigationView, IImageSource? imageSource, IImageSourceServiceProvider? provider) =>
			navigationView.UpdateFlyoutIconAsync(imageSource, provider, null, cancelSupersededLoads: false);

		internal static async Task UpdateFlyoutIconAsync(this MauiNavigationView navigationView, IImageSource? imageSource, IImageSourceServiceProvider? provider, Color? foregroundColor, bool cancelSupersededLoads)
		{
			var togglePaneButton = navigationView.TogglePaneButton;

			if (togglePaneButton is null)
				return;

			var animatedIcon = togglePaneButton.GetFirstDescendant<AnimatedIcon>();

			if (animatedIcon is null)
				return;

			await animatedIcon.UpdateFlyoutIconAsync(imageSource, provider, foregroundColor, cancelSupersededLoads);
		}

		public static Task UpdateFlyoutIconAsync(this AnimatedIcon platformView, IImageSource? imageSource, IImageSourceServiceProvider? provider) =>
			platformView.UpdateFlyoutIconAsync(imageSource, provider, null, cancelSupersededLoads: false);

		internal static async Task UpdateFlyoutIconAsync(this AnimatedIcon platformView, IImageSource? imageSource, IImageSourceServiceProvider? provider, Color? foregroundColor, bool cancelSupersededLoads)
		{
			if (platformView is null)
				return;

			var request = FlyoutIconRequests.Begin(platformView);
			if (!FlyoutIconRequests.IsCurrent(platformView, request))
				return;

			if (provider is not null && imageSource is not null)
			{
				// Custom Icon
				var service = provider.GetRequiredImageSourceService(imageSource);
				IImageSourceServiceResult<Microsoft.UI.Xaml.Media.ImageSource>? nativeImageSource = null;
				WriteableBitmap? tintedImage = null;
				IconSource fallbackIconSource;
				bool usesNativeImageSource;
				var usesBuiltInStreamService = cancelSupersededLoads && imageSource is IStreamImageSource && !imageSource.IsEmpty &&
					(service.GetType() == typeof(UriImageSourceService) || service.GetType() == typeof(StreamImageSourceService));
				using var cancellation = usesBuiltInStreamService ? new CancellationTokenSource() : null;
				if (cancellation is not null)
					FlyoutIconRequests.SetCleanup(platformView, request, cancellation.Cancel);

				try
				{
					// Only built-in URI and stream services allow bypassing the service to decode a tinted bitmap.
					if (foregroundColor is not null && cancellation is not null && imageSource is IStreamImageSource streamSource)
					{
						using var stream = await streamSource.GetStreamAsync(cancellation.Token);
						if (!FlyoutIconRequests.IsCurrent(platformView, request))
							return;
						if (stream is null)
							throw new InvalidOperationException("Unable to load flyout icon stream for tinting.");

						try
						{
							tintedImage = await TintFlyoutImageAsync(stream, foregroundColor);
						}
						catch (Exception ex) when (cancellation.IsCancellationRequested &&
							ex is COMException or IOException or ArgumentException or InvalidOperationException)
						{
							return;
						}
					}
					else
					{
						nativeImageSource = foregroundColor is not null && imageSource is IFontImageSource fontSource &&
							service is FontImageSourceService fontService && service.GetType() == typeof(FontImageSourceService)
							? await fontService.GetImageSourceAsync(fontSource, colorOverride: foregroundColor)
							: await service.GetImageSourceAsync(imageSource, cancellationToken: cancellation?.Token ?? default);
					}
				}
				catch (OperationCanceledException) when (!FlyoutIconRequests.IsCurrent(platformView, request))
				{
					return;
				}
				finally
				{
					if (cancellation is not null)
						FlyoutIconRequests.SetCleanup(platformView, request, null);
				}

				if (!FlyoutIconRequests.IsCurrent(platformView, request))
				{
					nativeImageSource?.Dispose();
					return;
				}

				if (tintedImage is not null)
				{
					fallbackIconSource = new ImageIconSource { ImageSource = tintedImage };
					usesNativeImageSource = false;
				}
				else
				{
					if (foregroundColor is not null && nativeImageSource?.Value is BitmapImage { UriSource: { } uri })
					{
						fallbackIconSource = new BitmapIconSource { UriSource = uri, ShowAsMonochrome = true, Foreground = foregroundColor.ToPlatform() };
						usesNativeImageSource = false;
					}
					else if (foregroundColor is not null && nativeImageSource is not null &&
					 imageSource is IFileImageSource file && service.GetType() == typeof(FileImageSourceService) &&
					 Path.IsPathRooted(file.File) && File.Exists(file.File))
					{
						try
						{
							using var fileStream = File.OpenRead(file.File);
							fallbackIconSource = new ImageIconSource { ImageSource = await TintFlyoutImageAsync(fileStream, foregroundColor) };
							usesNativeImageSource = false;
						}
						catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or InvalidOperationException or ArgumentException)
						{
							System.Diagnostics.Trace.TraceWarning($"Unable to tint local flyout icon '{file.File}': {ex}");
							fallbackIconSource = new ImageIconSource { ImageSource = nativeImageSource.Value };
							usesNativeImageSource = true;
						}
					}
					else
					{
						fallbackIconSource = new ImageIconSource { ImageSource = nativeImageSource?.Value };
						usesNativeImageSource = true;
					}
				}

				if (!FlyoutIconRequests.IsCurrent(platformView, request))
				{
					nativeImageSource?.Dispose();
					return;
				}

				platformView.Source = null;
				platformView.Height = platformView.Width = double.NaN;
				platformView.FallbackIconSource = fallbackIconSource;
				if (!usesNativeImageSource)
					nativeImageSource?.Dispose();
			}
			else
			{
				// Fallback to the default hamburger icon
				// https://github.com/microsoft/microsoft-ui-xaml/blob/a7183df20367bc0e2b8c825430597a5c1e6871b6/dev/NavigationView/NavigationView_rs1_themeresources.xaml#L389-L391
				var fallbackIconSource = new FontIconSource { Glyph = "&#xE700;" };
				platformView.Height = platformView.Width = 16d;
				platformView.Source = new AnimatedGlobalNavigationButtonVisualSource();
				platformView.FallbackIconSource = fallbackIconSource;
			}
		}

		static async Task<WriteableBitmap> TintFlyoutImageAsync(Stream stream, Color foregroundColor)
		{
			using var randomAccessStream = stream.AsRandomAccessStream();
			var decoder = await BitmapDecoder.CreateAsync(randomAccessStream);
			var pixels = (await decoder.GetPixelDataAsync(
			 BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, new BitmapTransform(),
			 ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage)).DetachPixelData();
			var color = foregroundColor.ToWindowsColor();

			// Each BGRA pixel keeps its transparency while the foreground color is premultiplied by alpha.
			for (int pixelOffset = 0; pixelOffset < pixels.Length; pixelOffset += 4)
			{
				var alpha = pixels[pixelOffset + 3] * color.A / 255;
				pixels[pixelOffset] = (byte)(color.B * alpha / 255);
				pixels[pixelOffset + 1] = (byte)(color.G * alpha / 255);
				pixels[pixelOffset + 2] = (byte)(color.R * alpha / 255);
				pixels[pixelOffset + 3] = (byte)alpha;
			}

			var tinted = new WriteableBitmap(checked((int)decoder.OrientedPixelWidth), checked((int)decoder.OrientedPixelHeight));
			using (var pixelStream = tinted.PixelBuffer.AsStream())
				pixelStream.Write(pixels, 0, pixels.Length);
			tinted.Invalidate();
			return tinted;
		}

	}
}
