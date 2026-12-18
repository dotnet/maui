#if __IOS__ || MACCATALYST
using PlatformImage = UIKit.UIImage;
using PlatformImageView = UIKit.UIImageView;
using PlatformView = UIKit.UIButton;
#elif MONOANDROID
using PlatformImage = Android.Graphics.Drawables.Drawable;
using PlatformImageView = Android.Widget.ImageView;
using PlatformView = Google.Android.Material.ImageView.ShapeableImageView;
#elif WINDOWS
using System;
using PlatformImage = Microsoft.UI.Xaml.Media.ImageSource;
using PlatformImageView = Microsoft.UI.Xaml.Controls.Image;
using PlatformView = Microsoft.UI.Xaml.Controls.Button;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformImage = System.Object;
using PlatformImageView = System.Object;
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	public partial class ImageButtonHandler : IImageButtonHandler
	{
		public static IPropertyMapper<IImage, IImageHandler> ImageMapper = new PropertyMapper<IImage, IImageHandler>(ImageHandler.Mapper);

		public static IPropertyMapper<IImageButton, IImageButtonHandler> Mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageMapper)
		{
			[nameof(IButton.Menu)] = MapMenu,
			[nameof(IButtonStroke.StrokeThickness)] = MapStrokeThickness,
			[nameof(IButtonStroke.StrokeColor)] = MapStrokeColor,
			[nameof(IButtonStroke.CornerRadius)] = MapCornerRadius,
			[nameof(IImageButton.Padding)] = MapPadding,
#if ANDROID || WINDOWS || __IOS__ || MACCATALYST
			[nameof(IImageButton.Background)] = MapBackground,
#endif
		}.WithFrameworkMappingsSealed();

#if IOS || MACCATALYST
		internal static readonly System.Action<IElementHandler, IElement> StockCornerRadiusMapping =
			PropertyMapper.UnwrapFrameworkMapping(PropertyMapper.GetPropertyDirect(Mapper, nameof(IButtonStroke.CornerRadius))!);
#endif

		public static CommandMapper<IImageButton, IImageButtonHandler> CommandMapper = new(ViewHandler.ViewCommandMapper)
		{
		};

		ImageSourcePartLoader? _imageSourcePartLoader;
		ButtonMenu? _menu;

		public virtual ImageSourcePartLoader SourceLoader =>
			_imageSourcePartLoader ??= new ImageSourcePartLoader(new ImageButtonImageSourcePartSetter(this));

		public ImageButtonHandler() : base(Mapper, CommandMapper)
		{
		}

		public ImageButtonHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public ImageButtonHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		IImageButton IImageButtonHandler.VirtualView => VirtualView;

		IImage IImageHandler.VirtualView => VirtualView;

		PlatformImageView IImageHandler.PlatformView =>
#if __IOS__
			PlatformView.ImageView;
#elif WINDOWS
			PlatformView.GetContent<PlatformImageView>() ?? throw new InvalidOperationException("ImageButton did not contain an Image element.");
#else
			PlatformView;
#endif

		PlatformView IImageButtonHandler.PlatformView => PlatformView;

		ImageSourcePartLoader IImageHandler.SourceLoader => SourceLoader;

		/// <summary>Maps the image button's primary-action menu.</summary>
		/// <param name="handler">The image button handler.</param>
		/// <param name="button">The image button.</param>
		public static void MapMenu(IImageButtonHandler handler, IImageButton button)
		{
			if (handler is ImageButtonHandler buttonHandler)
				ButtonMenu.Map(handler, button, ref buttonHandler._menu);
		}

		partial class ImageButtonImageSourcePartSetter : ImageSourcePartSetter<IImageButtonHandler>
		{
			public ImageButtonImageSourcePartSetter(IImageButtonHandler handler)
				: base(handler)
			{
			}
		}
	}
}
