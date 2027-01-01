using System;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class ButtonHandler : ViewHandler<IButton, UIButton>
	{
		static readonly UIControlState[] ControlStates = { UIControlState.Normal, UIControlState.Highlighted, UIControlState.Disabled };

		// This appears to be the padding that Xcode has when "Default" content insets are used
		public readonly static Thickness DefaultPadding = new Thickness(12, 7);

		// Because we can't inherit from Button we use the container to handle
		// Life cycle events and things like monitoring focus changed
		public override bool NeedsContainer => true;

		protected override UIButton CreatePlatformView()
		{
			var button = new UIButton(UIButtonType.System);
			UsesStockConfiguration = true;
			SetControlPropertiesFromProxy(button);
			return button;
		}

		internal bool UsesStockConfiguration { get; private set; }

		readonly ButtonEventProxy _proxy = new ButtonEventProxy();
		UIControlContentHorizontalAlignment _defaultHorizontalAlignment;
		UIControlContentVerticalAlignment _defaultVerticalAlignment;
		UITextAlignment _defaultTitleAlignment;
		bool _horizontalTextAlignmentSet;
		bool _verticalTextAlignmentSet;
		(NSDirectionalRectEdge Placement, nfloat Spacing)? _defaultConfiguredImageLayout;
		(nfloat Leading, nfloat Trailing)? _defaultConfiguredHorizontalInsets;
		(nfloat Top, nfloat Bottom)? _defaultConfiguredVerticalInsets;
		(UIEdgeInsets Image, UIEdgeInsets Title, UIEdgeInsets AppliedImage, UIEdgeInsets AppliedTitle)? _legacyAlignmentInsets;

		internal bool OwnsHorizontalTextAlignment => _horizontalTextAlignmentSet;
		internal bool OwnsVerticalTextAlignment => _verticalTextAlignmentSet;

		protected override void SetupContainer()
		{
			base.SetupContainer();
			if (ContainerView is WrapperView wrapperView)
			{
				wrapperView.CrossPlatformLayout = VirtualView as ICrossPlatformLayout;
			}
		}

		protected override void ConnectHandler(UIButton platformView)
		{
			// A derived handler can supply its own configuration after calling CreatePlatformView.
			UsesStockConfiguration &= platformView.Configuration is null;
			if (UsesStockConfiguration)
				platformView.Configuration = ButtonExtensions.CreateDefaultConfiguration();

			_horizontalTextAlignmentSet = _verticalTextAlignmentSet = false;
			_proxy.Connect(VirtualView, platformView);

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(UIButton platformView)
		{
			_menu?.Dispose();
			_menu = null;

			_proxy.Disconnect(platformView);
			RestoreLegacyAlignmentInsets(platformView);
			UpdateHorizontalTextAlignment(platformView, null);
			UpdateVerticalTextAlignment(platformView, null);
			UpdateConfiguredImageLayout(platformView, null);
			UpdateConfiguredContentInsets(platformView, null);

			base.DisconnectHandler(platformView);
		}

		internal void RecordLegacyAlignmentInsets(UIEdgeInsets image, UIEdgeInsets title,
			UIEdgeInsets appliedImage, UIEdgeInsets appliedTitle) =>
			_legacyAlignmentInsets = (image, title, appliedImage, appliedTitle);

		internal void ForgetLegacyAlignmentInsets() => _legacyAlignmentInsets = null;

		internal void RestoreLegacyAlignmentInsets(UIButton platformView)
		{
			if (_legacyAlignmentInsets is not { } insets)
				return;

			_legacyAlignmentInsets = null;
#pragma warning disable CA1416, CA1422
			if (platformView.ImageEdgeInsets == insets.AppliedImage)
				platformView.ImageEdgeInsets = insets.Image;
			if (platformView.TitleEdgeInsets == insets.AppliedTitle)
				platformView.TitleEdgeInsets = insets.Title;
#pragma warning restore CA1416, CA1422
		}

		internal void UpdateConfiguredImageLayout(UIButton platformView,
			(NSDirectionalRectEdge Placement, nfloat Spacing)? imageLayout)
		{
			if (platformView.Configuration is not { } config)
			{
				_defaultConfiguredImageLayout = null;
				return;
			}

			if (imageLayout.HasValue)
			{
				_defaultConfiguredImageLayout ??= (config.ImagePlacement, config.ImagePadding);
			}
			if ((imageLayout ?? _defaultConfiguredImageLayout) is { } layout &&
				(config.ImagePlacement != layout.Placement || config.ImagePadding != layout.Spacing))
			{
				config.ImagePlacement = layout.Placement;
				config.ImagePadding = layout.Spacing;
				platformView.Configuration = config;
			}
			if (!imageLayout.HasValue)
			{
				_defaultConfiguredImageLayout = null;
			}
		}

		internal bool HasConfiguredContentInsetsOverride =>
			_defaultConfiguredHorizontalInsets.HasValue || _defaultConfiguredVerticalInsets.HasValue;

		internal void UpdateConfiguredContentInsets(UIButton platformView,
			(NSDirectionalEdgeInsets Insets, bool Horizontal, bool Vertical)? requested)
		{
			if (platformView.Configuration is not { } config)
			{
				_defaultConfiguredHorizontalInsets = null;
				_defaultConfiguredVerticalInsets = null;
				return;
			}

			var current = config.ContentInsets;
			var horizontal = (current.Leading, current.Trailing);
			var vertical = (current.Top, current.Bottom);
			if (requested is { Horizontal: true } h)
			{
				_defaultConfiguredHorizontalInsets ??= horizontal;
				horizontal = (h.Insets.Leading, h.Insets.Trailing);
			}
			else if (_defaultConfiguredHorizontalInsets is { } originalHorizontal)
			{
				horizontal = originalHorizontal;
				_defaultConfiguredHorizontalInsets = null;
			}

			if (requested is { Vertical: true } v)
			{
				_defaultConfiguredVerticalInsets ??= vertical;
				vertical = (v.Insets.Top, v.Insets.Bottom);
			}
			else if (_defaultConfiguredVerticalInsets is { } originalVertical)
			{
				vertical = originalVertical;
				_defaultConfiguredVerticalInsets = null;
			}

			var contentInsets = new NSDirectionalEdgeInsets(vertical.Top, horizontal.Leading, vertical.Bottom, horizontal.Trailing);
			if (!current.Equals(contentInsets))
			{
				config.ContentInsets = contentInsets;
				platformView.Configuration = config;
			}
		}

		internal void UpdateHorizontalTextAlignment(TextAlignment? horizontal)
		{
			if (PlatformView is { } platformView)
			{
				UpdateHorizontalTextAlignment(platformView, horizontal);
			}
		}

		void UpdateHorizontalTextAlignment(UIButton platformView, TextAlignment? horizontal)
		{
			if (horizontal.HasValue && !_horizontalTextAlignmentSet)
			{
				_defaultHorizontalAlignment = platformView.HorizontalAlignment;
				_defaultTitleAlignment = platformView.TitleLabel.TextAlignment;
			}

			var horizontalAlignment = horizontal.HasValue
				? horizontal.Value switch
				{
					TextAlignment.Justify => UIControlContentHorizontalAlignment.Fill,
					TextAlignment.Start => UIControlContentHorizontalAlignment.Leading,
					TextAlignment.End => UIControlContentHorizontalAlignment.Trailing,
					_ => UIControlContentHorizontalAlignment.Center
				}
				: _horizontalTextAlignmentSet ? _defaultHorizontalAlignment : platformView.HorizontalAlignment;
			var titleAlignment = horizontal.HasValue
				? horizontal.Value.ToPlatformHorizontal(platformView.EffectiveUserInterfaceLayoutDirection)
				: _horizontalTextAlignmentSet ? _defaultTitleAlignment : platformView.TitleLabel.TextAlignment;
			_horizontalTextAlignmentSet = horizontal.HasValue;

			if (platformView.HorizontalAlignment != horizontalAlignment || platformView.TitleLabel.TextAlignment != titleAlignment)
			{
				platformView.HorizontalAlignment = horizontalAlignment;
				platformView.TitleLabel.TextAlignment = titleAlignment;
				platformView.SetNeedsLayout();
			}
		}

		internal void UpdateVerticalTextAlignment(TextAlignment? vertical)
		{
			if (PlatformView is { } platformView)
			{
				UpdateVerticalTextAlignment(platformView, vertical);
			}
		}

		void UpdateVerticalTextAlignment(UIButton platformView, TextAlignment? vertical)
		{
			if (vertical.HasValue && !_verticalTextAlignmentSet)
			{
				_defaultVerticalAlignment = platformView.VerticalAlignment;
			}

			var verticalAlignment = vertical.HasValue
				? vertical.Value.ToPlatformVertical()
				: _verticalTextAlignmentSet ? _defaultVerticalAlignment : platformView.VerticalAlignment;
			_verticalTextAlignmentSet = vertical.HasValue;

			if (platformView.VerticalAlignment != verticalAlignment)
			{
				platformView.VerticalAlignment = verticalAlignment;
				platformView.SetNeedsLayout();
			}
		}

#if MACCATALYST
		public static void MapBackground(IButtonHandler handler, IButton button)
		{
			//If this is a Mac optimized interface
			if (OperatingSystem.IsIOSVersionAtLeast(15) && UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Mac)
			{
				var config = handler.PlatformView?.Configuration ?? UIButtonConfiguration.BorderedButtonConfiguration;
				if (button?.Background is Paint paint)
				{
					if (paint is SolidPaint solidPaint)
					{
						Color backgroundColor = solidPaint.Color;

						if (backgroundColor == null)
						{
							config.BaseBackgroundColor = ColorExtensions.BackgroundColor;
						}
						else
						{
							config.BaseBackgroundColor = backgroundColor.ToPlatform();
						}

					}
				}

				if (handler.PlatformView != null)
				{
					handler.PlatformView.Configuration = config;
				}
			}
			else
			{
				handler.PlatformView?.UpdateBackground(button.Background, button);
			}
		}
#else
		public static void MapBackground(IButtonHandler handler, IButton button)
		{
			handler.PlatformView?.UpdateBackground(button.Background, button);
		}
#endif

		public static void MapStrokeColor(IButtonHandler handler, IButtonStroke buttonStroke)
		{
			handler.PlatformView?.UpdateStrokeColor(buttonStroke);
		}

		public static void MapStrokeThickness(IButtonHandler handler, IButtonStroke buttonStroke)
		{
			handler.PlatformView?.UpdateStrokeThickness(buttonStroke);
		}

		public static void MapCornerRadius(IButtonHandler handler, IButtonStroke buttonStroke)
		{
			var platformView = handler.PlatformView;
			if (platformView is null)
				return;

			// A framework gradient is shaped for the rendering mode it was created under: rounded and bordered
			// with a single layer radius, square and borderless under a corner mask.
			if (platformView.UpdateCornerRadiusAndDetectMaskChange(buttonStroke) && platformView.HasGradientBackgroundLayer())
				handler.UpdateValue(nameof(IView.Background));
		}

		public static void MapText(IButtonHandler handler, IText button)
		{
			handler.PlatformView?.UpdateText(button);

			// Any text update requires that we update any attributed string formatting
			MapFormatting(handler, button);
		}

		public static void MapTextColor(IButtonHandler handler, ITextStyle button)
		{
			//If this is a Mac optimized interface
			if (OperatingSystem.IsIOSVersionAtLeast(15) && UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Mac)
			{
				var config = handler.PlatformView?.Configuration ?? UIButtonConfiguration.BorderedButtonConfiguration;
				if (button?.TextColor != null && handler.PlatformView != null)
				{
					config.BaseForegroundColor = button?.TextColor.ToPlatform();
				}

				if (handler.PlatformView != null)
				{
					handler.PlatformView.Configuration = config;
				}
			}
			else
			{
				handler.PlatformView?.UpdateTextColor(button);
			}
		}

		public static void MapCharacterSpacing(IButtonHandler handler, ITextStyle button)
		{
			handler.PlatformView?.UpdateCharacterSpacing(button);
		}

		public static void MapPadding(IButtonHandler handler, IButton button)
		{
			handler.PlatformView?.UpdatePadding(button, DefaultPadding);
		}

		public static void MapFont(IButtonHandler handler, ITextStyle button)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();

			handler.PlatformView?.UpdateFont(button, fontManager);
		}

		public static void MapFormatting(IButtonHandler handler, IText button)
		{
			// Update all of the attributed text formatting properties
			handler.PlatformView?.UpdateCharacterSpacing(button);
		}

		public static void MapImageSource(IButtonHandler handler, IImage image) =>
			MapImageSourceAsync(handler, image).FireAndForget(handler);

		public static Task MapImageSourceAsync(IButtonHandler handler, IImage image)
		{
			return handler.ImageSourceLoader.UpdateImageSourceAsync();
		}

		static void SetControlPropertiesFromProxy(UIButton platformView)
		{
			foreach (UIControlState uiControlState in ControlStates)
			{
				platformView.SetTitleColor(UIButton.Appearance.TitleColor(uiControlState), uiControlState); // If new values are null, old values are preserved.
				platformView.SetTitleShadowColor(UIButton.Appearance.TitleShadowColor(uiControlState), uiControlState);
				platformView.SetBackgroundImage(UIButton.Appearance.BackgroundImageForState(uiControlState), uiControlState);
			}
		}

		class ButtonEventProxy
		{
			WeakReference<IButton>? _virtualView;

			IButton? VirtualView => _virtualView is not null && _virtualView.TryGetTarget(out var v) ? v : null;

			public void Connect(IButton virtualView, UIButton platformView)
			{
				_virtualView = new(virtualView);

				platformView.TouchUpInside += OnButtonTouchUpInside;
				platformView.TouchUpOutside += OnButtonTouchUpOutside;
				platformView.TouchDown += OnButtonTouchDown;
				platformView.TouchCancel += OnButtonTouchCancel;
			}

			public void Disconnect(UIButton platformView)
			{
				_virtualView = null;

				platformView.TouchUpInside -= OnButtonTouchUpInside;
				platformView.TouchUpOutside -= OnButtonTouchUpOutside;
				platformView.TouchDown -= OnButtonTouchDown;
				platformView.TouchCancel -= OnButtonTouchCancel;
			}

			void OnButtonTouchCancel(object? sender, EventArgs e)
			{
				VirtualView?.Released();
			}

			void OnButtonTouchUpInside(object? sender, EventArgs e)
			{
				VirtualView?.Released();
				if (VirtualView is { Menu: null } button)
					button.Clicked();
			}

			void OnButtonTouchUpOutside(object? sender, EventArgs e)
			{
				VirtualView?.Released();
			}

			void OnButtonTouchDown(object? sender, EventArgs e)
			{
				VirtualView?.Pressed();
			}
		}

		partial class ButtonImageSourcePartSetter
		{
			public override void SetImageSource(UIImage? platformImage)
			{
				if (Handler is not ButtonHandler handler)
					return;

				IElementHandler connection = handler;
				if (connection.PlatformView is not UIButton button || connection.VirtualView is not IButton view)
				{
					return;
				}

				platformImage = platformImage?.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);

				button.SetImage(platformImage, UIControlState.Normal);

				// UIButton.SetImage(image, forState:) does not immediately assign the image to UIButton.ImageView.Image.
				// Instead, the image is set internally and only applied to ImageView when the button is rendered.
				// To ensure SizeThatFits is correct, and avoid race conditions, we have to force a layout.
				button.LayoutIfNeeded();
				// Layout and app mappers can disconnect the handler or rebind it to a new button.
				if (ReferenceEquals(connection.VirtualView, view) && ReferenceEquals(connection.PlatformView, button))
				{
					if (handler.OwnsHorizontalTextAlignment || view is IButtonTextAlignment { HasHorizontalTextAlignment: true })
						handler.UpdateValue(nameof(ITextAlignment.HorizontalTextAlignment));
					if (ReferenceEquals(connection.VirtualView, view) && ReferenceEquals(connection.PlatformView, button) &&
						(handler.OwnsVerticalTextAlignment || view is IButtonTextAlignment { HasVerticalTextAlignment: true }))
						handler.UpdateValue(nameof(ITextAlignment.VerticalTextAlignment));
				}
			}
		}
	}
}