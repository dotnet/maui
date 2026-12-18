#nullable disable
using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using WImageSource = Microsoft.UI.Xaml.Media.ImageSource;

namespace Microsoft.Maui.Platform
{
	public partial class MauiSlider : Slider
	{
		Thumb _thumb;
		Style _originalThumbStyle;

		static Style ImageThumbStyle => (Style)Application.Current.Resources["MauiSliderImageThumbStyle"];

		public static readonly DependencyProperty ThumbImageSourceProperty =
			DependencyProperty.Register(nameof(ThumbImageSource), typeof(WImageSource),
				typeof(MauiSlider), new PropertyMetadata(null, ThumbImageSourceChanged));

		static void ThumbImageSourceChanged(DependencyObject dependencyObject,
			DependencyPropertyChangedEventArgs dependencyPropertyChangedEventArgs)
		{
			var slider = (MauiSlider)dependencyObject;
			slider.UpdateThumbStyle();
		}

		void UpdateThumbStyle()
		{
			if (_thumb == null)
			{
				return;
			}

			WImageSource imageSource = ThumbImageSource;
			if (imageSource != null)
			{
				_thumb.Style = ImageThumbStyle;
				_thumb.Tag = imageSource;
			}
			else
			{
				_thumb.Style = _originalThumbStyle;
				_thumb.Tag = null;
			}
		}

		public WImageSource ThumbImageSource
		{
			get { return (WImageSource)GetValue(ThumbImageSourceProperty); }
			set { SetValue(ThumbImageSourceProperty, value); }
		}

		protected override void OnApplyTemplate()
		{
			base.OnApplyTemplate();
			_thumb = (Thumb)GetTemplateChild("HorizontalThumb");
			_originalThumbStyle = _thumb.Style;

			UpdateThumbStyle();
		}
	}

	internal sealed partial class SliderThumbImage : DependencyObject
	{
		public static readonly DependencyProperty BindSourceProperty =
			DependencyProperty.RegisterAttached("BindSource", typeof(bool), typeof(SliderThumbImage),
				new PropertyMetadata(false, OnBindSourceChanged));

		public static bool GetBindSource(DependencyObject target) => (bool)target.GetValue(BindSourceProperty);

		public static void SetBindSource(DependencyObject target, bool value) => target.SetValue(BindSourceProperty, value);

		static void OnBindSourceChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
		{
			if (target is not Image image)
				return;

			if (args.NewValue is true)
			{
				// Tag is a native WinUI dependency property. Binding keeps WinUI's object-to-image conversion.
				image.SetBinding(Image.SourceProperty, new Binding
				{
					Path = new PropertyPath(nameof(FrameworkElement.Tag)),
					RelativeSource = new RelativeSource { Mode = RelativeSourceMode.TemplatedParent },
				});
			}
			else
			{
				image.ClearValue(Image.SourceProperty);
			}
		}
	}
}