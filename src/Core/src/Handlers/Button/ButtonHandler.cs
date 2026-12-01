using System;
#if __IOS__ || MACCATALYST
using PlatformView = UIKit.UIButton;
#elif MONOANDROID
using PlatformView = Google.Android.Material.Button.MaterialButton;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.Button;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	public partial class ButtonHandler : IButtonHandler
	{
		ImageSourcePartLoader? _imageSourcePartLoader;
		ButtonMenu? _menu;

		public virtual ImageSourcePartLoader ImageSourceLoader =>
			_imageSourcePartLoader ??= new ImageSourcePartLoader(new ButtonImageSourcePartSetter(this));

		public static IPropertyMapper<IImage, IButtonHandler> ImageButtonMapper = new PropertyMapper<IImage, IButtonHandler>()
		{
			[nameof(IImage.Source)] = MapImageSource
		};

		public static IPropertyMapper<ITextButton, IButtonHandler> TextButtonMapper = new PropertyMapper<ITextButton, IButtonHandler>()
		{
			[nameof(ITextStyle.CharacterSpacing)] = MapCharacterSpacing,
			[nameof(ITextStyle.Font)] = MapFont,
			[nameof(ITextStyle.TextColor)] = MapTextColor,
			[nameof(IText.Text)] = MapText
		};

		public static IPropertyMapper<IButton, IButtonHandler> Mapper = new PropertyMapper<IButton, IButtonHandler>(TextButtonMapper, ImageButtonMapper, ViewHandler.ViewMapper)
		{
			[nameof(IButton.Menu)] = MapMenu,
			[nameof(IButton.Background)] = MapBackground,
			[nameof(IButton.Padding)] = MapPadding,
			[nameof(IButtonStroke.StrokeThickness)] = MapStrokeThickness,
			[nameof(IButtonStroke.StrokeColor)] = MapStrokeColor,
			[nameof(IButtonStroke.CornerRadius)] = MapCornerRadius
		}.WithFrameworkMappingsSealed();

		public static CommandMapper<IButton, IButtonHandler> CommandMapper = new(ViewCommandMapper);

		public ButtonHandler()
			: base(Mapper, CommandMapper)
		{

		}

		public ButtonHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public ButtonHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		IButton IButtonHandler.VirtualView => VirtualView;

		PlatformView IButtonHandler.PlatformView => PlatformView;

		/// <summary>Maps the button's primary-action menu.</summary>
		/// <param name="handler">The button handler.</param>
		/// <param name="button">The button.</param>
		public static void MapMenu(IButtonHandler handler, IButton button)
		{
			if (handler is ButtonHandler buttonHandler)
			{
				buttonHandler._menu?.Dispose();
				buttonHandler._menu = null;
				if (button.Menu is { } menu)
					buttonHandler._menu = new ButtonMenu(handler, menu);
			}
		}

		partial class ButtonImageSourcePartSetter : ImageSourcePartSetter<IButtonHandler>
		{
			public ButtonImageSourcePartSetter(IButtonHandler handler)
				: base(handler)
			{
			}
		}
	}
}