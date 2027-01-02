namespace Microsoft.Maui.Controls
{
	[ContentProperty(nameof(ImageSource))]
	class ImageBrush : Brush
	{
		public ImageBrush()
		{
		}

		public ImageBrush(ImageSource imageSource)
		{
			ImageSource = imageSource;
		}

		public override bool IsEmpty =>
			ImageSource?.IsEmpty ?? true;

		/// <summary>Bindable property for <see cref="ImageSource"/>.</summary>
		[BindableProperty<ImageSource>]
		public static readonly BindableProperty ImageSourceProperty = BindableProperty<ImageSource?>.CreateCompatible(
			nameof(ImageSource), typeof(ImageBrush), default(ImageSource));

		public virtual ImageSource? ImageSource
		{
			get => GetValue((BindableProperty<ImageSource?>)ImageSourceProperty);
			set => SetValue((BindableProperty<ImageSource?>)ImageSourceProperty, value);
		}

		private protected override bool IsCachedPaintValid(Microsoft.Maui.Graphics.Paint paint) =>
			paint is ImageSourcePaint imageSourcePaint && ReferenceEquals(imageSourcePaint.ImageSource, ImageSource);

		public override bool Equals(object? obj) =>
			obj is ImageBrush dest && ImageSource == dest.ImageSource;

		public override int GetHashCode() => base.GetHashCode();
	}
}