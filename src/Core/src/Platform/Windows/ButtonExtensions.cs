#nullable enable
using System.Runtime.CompilerServices;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media.Imaging;
using WBrush = Microsoft.UI.Xaml.Media.Brush;
using WImage = Microsoft.UI.Xaml.Controls.Image;
using WImageSource = Microsoft.UI.Xaml.Media.ImageSource;

namespace Microsoft.Maui.Platform
{
	public static class ButtonExtensions
	{
		public static void UpdateStrokeColor(this Button platformButton, IButtonStroke buttonStroke)
		{
			var brush = buttonStroke.StrokeColor?.ToPlatform();

			if (brush is null)
				platformButton.Resources.RemoveKeys(StrokeColorResourceKeys);
			else
				platformButton.Resources.SetValueForAllKey(StrokeColorResourceKeys, brush);

			platformButton.RefreshThemeResources();
		}

		static readonly string[] StrokeColorResourceKeys =
		{
			"ButtonBorderBrush",
			"ButtonBorderBrushPointerOver",
			"ButtonBorderBrushPressed",
			"ButtonBorderBrushDisabled",
		};

		public static void UpdateStrokeThickness(this Button platformButton, IButtonStroke buttonStroke)
		{
			var thickness = buttonStroke.StrokeThickness;

			if (thickness >= 0)
				platformButton.Resources.SetValueForAllKey(StrokeThicknessResourceKeys, WinUIHelpers.CreateThickness(buttonStroke.StrokeThickness));
			else
				platformButton.Resources.RemoveKeys(StrokeThicknessResourceKeys);

			platformButton.RefreshThemeResources();
		}

		static readonly string[] StrokeThicknessResourceKeys =
		{
			"ButtonBorderThemeThickness",
		};

		public static void UpdateCornerRadius(this Button platformButton, IButtonStroke buttonStroke)
		{
			var radius = buttonStroke.CornerRadius;
			var nativeRadius = GetNativeCornerRadius(platformButton);

			if (radius.IsPlatformDefault())
				platformButton.Resources.RemoveKeys(CornerRadiusResourceKeys);
			else if (radius.IsUniform())
				platformButton.Resources.SetValueForAllKey(CornerRadiusResourceKeys, WinUIHelpers.CreateCornerRadius(radius.TopLeft));
			else
				platformButton.Resources.SetValueForAllKey(CornerRadiusResourceKeys, WinUIHelpers.CreateCornerRadius(radius, nativeRadius.Value ?? GetThemeCornerRadius()));

			platformButton.RefreshThemeResources();
		}

		// The radius each button had before MAUI first wrote one: a local ControlCornerRadius that a handler
		// customization supplied, or null when the button inherits it from the theme.
		static readonly ConditionalWeakTable<Button, StrongBox<Microsoft.UI.Xaml.CornerRadius?>> s_nativeCornerRadii = new();

		static StrongBox<Microsoft.UI.Xaml.CornerRadius?> GetNativeCornerRadius(Button platformButton) =>
			s_nativeCornerRadii.GetValue(platformButton, static button =>
			{
				var resources = button.Resources;
				var key = CornerRadiusResourceKeys[0];
				Microsoft.UI.Xaml.CornerRadius? local = resources.Keys.Contains(key) && resources.TryGetValue(key, out var value) && value is Microsoft.UI.Xaml.CornerRadius radius
					? radius
					: null;
				return new StrongBox<Microsoft.UI.Xaml.CornerRadius?>(local);
			});

		// The app-wide ControlCornerRadius is what an unset corner shows when the button has no local radius.
		static Microsoft.UI.Xaml.CornerRadius GetThemeCornerRadius()
		{
			var resources = Microsoft.UI.Xaml.Application.Current?.Resources;
			if (resources is not null && resources.TryGetValue("ControlCornerRadius", out var value) && value is Microsoft.UI.Xaml.CornerRadius themeRadius)
				return themeRadius;

			return WinUIHelpers.CreateCornerRadius(DefaultThemeCornerRadius);
		}

		// WinUI's default ControlCornerRadius.
		const double DefaultThemeCornerRadius = 4;

		static readonly string[] CornerRadiusResourceKeys =
		{
			"ControlCornerRadius",
		};

		public static void UpdateText(this Button platformButton, IText text)
		{
			platformButton.UpdateText(text.Text);
		}

		public static void UpdateText(this Button platformButton, string text)
		{
			if (platformButton.GetContent<TextBlock>() is not TextBlock textBlock)
				return;

			textBlock.Text = text;

			textBlock.Visibility = string.IsNullOrEmpty(text)
				? UI.Xaml.Visibility.Collapsed
				: UI.Xaml.Visibility.Visible;
		}

		public static void UpdateBackground(this Button platformButton, IButton button)
		{
			ControlExtensions.BackgroundImageRequests.Begin(platformButton);
			platformButton.UpdateBackgroundBrush(button.Background?.ToPlatform());
		}

		internal static void UpdateBackgroundBrush(this Button platformButton, WBrush? brush)
		{
			if (brush is UI.Xaml.Media.SolidColorBrush newBrush &&
				BackgroundResourceKeys.Length > 0 &&
				platformButton.Resources.Keys.Contains(BackgroundResourceKeys[0]) &&
				platformButton.Resources.TryGetValue(BackgroundResourceKeys[0], out var value) &&
				value is UI.Xaml.Media.SolidColorBrush currentBrush)
			{
				// Keep transparent endpoints the same hue so WinUI's brush transition only fades alpha.
				if (currentBrush.Color.A == 0)
				{
					var color = newBrush.Color;
					currentBrush.Color = global::Windows.UI.Color.FromArgb(0, color.R, color.G, color.B);
				}
				else if (newBrush.Color.A == 0)
				{
					var color = currentBrush.Color;
					newBrush.Color = global::Windows.UI.Color.FromArgb(0, color.R, color.G, color.B);
				}
			}

			if (brush is null)
				platformButton.Resources.RemoveKeys(BackgroundResourceKeys);
			else
				platformButton.Resources.SetValueForAllKey(BackgroundResourceKeys, brush);

			platformButton.RefreshThemeResources();
		}

		static readonly string[] BackgroundResourceKeys =
		{
			"ButtonBackground",
			"ButtonBackgroundPointerOver",
			"ButtonBackgroundPressed",
			"ButtonBackgroundDisabled",
		};

		public static void UpdateTextColor(this ButtonBase platformButton, ITextStyle button)
		{
			UpdateTextColor(platformButton, button.TextColor);
		}

		public static void UpdateTextColor(this ButtonBase platformButton, Color textColor)
		{
			platformButton.UpdateTextColor(textColor, TextColorResourceKeys);
		}

		internal static void UpdateTextColor(this ButtonBase platformButton, Color textColor, string[] resourceKeys)
		{
			var brush = textColor?.ToPlatform();

			if (brush is null)
			{
				// Windows.Foundation.UniversalApiContract < 5
				platformButton.Resources.RemoveKeys(resourceKeys);
				// Windows.Foundation.UniversalApiContract >= 5
				platformButton.ClearValue(Button.ForegroundProperty);
			}
			else
			{
				// Windows.Foundation.UniversalApiContract < 5
				platformButton.Resources.SetValueForAllKey(resourceKeys, brush);
				// Windows.Foundation.UniversalApiContract >= 5
				platformButton.Foreground = brush;
			}

			platformButton.RefreshThemeResources();
		}

		static readonly string[] TextColorResourceKeys =
		{
			"ButtonForeground",
			"ButtonForegroundPointerOver",
			"ButtonForegroundPressed",
			"ButtonForegroundDisabled",
		};

		public static void UpdatePadding(this Button platformButton, IPadding padding) =>
			platformButton.UpdatePadding(padding, platformButton.GetResource<UI.Xaml.Thickness>("ButtonPadding"));

		public static void UpdateCharacterSpacing(this ButtonBase platformButton, ITextStyle button)
		{
			var characterSpacing = button.CharacterSpacing.ToEm();

			platformButton.CharacterSpacing = characterSpacing;

			if (platformButton.GetContent<TextBlock>() is TextBlock textBlock)
				textBlock.CharacterSpacing = characterSpacing;
		}

		public static void UpdateImageSource(this Button platformButton, WImageSource? nativeImageSource)
		{
			if (platformButton.GetContent<WImage>() is WImage nativeImage)
			{
				// If we're a CanvasImageSource (font image source), we need to explicitly set the image height
				// to the desired size of the font, otherwise it will be stretched to the available space
				if (nativeImageSource is CanvasImageSource canvas)
				{
					var size = canvas.GetImageSourceSize(platformButton);
					nativeImage.Width = size.Width;
					nativeImage.Height = size.Height;
					nativeImage.MaxHeight = double.PositiveInfinity;
				}

				// Bitmaps decoded before assignment do not raise ImageOpened again.
				if (nativeImageSource is BitmapImage { PixelWidth: > 0, PixelHeight: > 0 } decodedBitmap)
				{
					if (platformButton.XamlRoot is not null)
					{
						nativeImage.MaxHeight = decodedBitmap.GetImageSourceSize(platformButton).Height;
					}
					else
					{
						// Wait for attachment so the cap uses the window's display scale.
						platformButton.Loaded += OnButtonLoaded;
						void OnButtonLoaded(object sender, RoutedEventArgs e)
						{
							platformButton.Loaded -= OnButtonLoaded;
							if (ReferenceEquals(nativeImage.Source, decodedBitmap))
							{
								nativeImage.MaxHeight = decodedBitmap.GetImageSourceSize(platformButton).Height;
							}
						}
					}
				}
				else if (nativeImageSource is BitmapImage bitmapImage)
				{
					bitmapImage.ImageOpened += OnImageOpened;
					void OnImageOpened(object sender, RoutedEventArgs e)
					{
						bitmapImage.ImageOpened -= OnImageOpened;

						if (ReferenceEquals(nativeImage.Source, bitmapImage))
						{
							nativeImage.MaxHeight = bitmapImage.GetImageSourceSize(platformButton).Height;
						}
					}
				}

				nativeImage.Source = nativeImageSource;
				nativeImage.Visibility = nativeImageSource == null
					? UI.Xaml.Visibility.Collapsed
					: UI.Xaml.Visibility.Visible;
			}
		}

		public static T? GetContent<T>(this ButtonBase platformButton)
			where T : FrameworkElement
		{
			if (platformButton.Content is null)
			{
				return null;
			}

			if (platformButton.Content is T t)
			{
				return t;
			}

			if (platformButton.Content is Panel panel)
			{
#pragma warning disable RS0030 // Do not use banned APIs; Panel.Children is banned for performance reasons. MauiPanel might not be used everywhere though.
				var children = panel is MauiPanel mauiPanel
					? mauiPanel.CachedChildren
					: panel.Children;
#pragma warning restore RS0030 // Do not use banned APIs

				foreach (var child in children)
				{
					if (child is T c)
					{
						return c;
					}
				}
			}

			return null;
		}
	}
}