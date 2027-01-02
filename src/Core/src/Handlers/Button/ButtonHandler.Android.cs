using System;
using System.Threading.Tasks;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Views;
using Google.Android.Material.Button;
using Microsoft.Maui.Graphics;
using AView = Android.Views.View;

namespace Microsoft.Maui.Handlers
{
	public partial class ButtonHandler : ViewHandler<IButton, MaterialButton>
	{
		// The padding value has to be done here because in the Material Components,
		// there is a minimum size of the buttons: 88dp x 48dp
		// So, this is calculated:
		//   - Vertical: 6dp*2 (inset) + 8.5dp*2 (padding) + 2.5dp*2 (text magic) + 14dp (text size) = 48dp
		//   - Horizontal: 16dp (from the styles)
		public readonly static Thickness DefaultPadding = new Thickness(16, 8.5);

		static ColorStateList TransparentColorStateList = Colors.Transparent.ToDefaultColorStateList();

		ButtonClickListener ClickListener { get; } = new ButtonClickListener();
		ButtonTouchListener TouchListener { get; } = new ButtonTouchListener();
		ButtonLayoutChangeListener LayoutChangeListener { get; } = new ButtonLayoutChangeListener();

		// Cached default Material theme text colors, captured before any MAUI property mapping.
		// Restored when TextColor is set to null (e.g. when a VisualState setter is unapplied).
		ColorStateList? _defaultTextColors;
		GravityFlags _defaultHorizontalGravity;
		GravityFlags _defaultVerticalGravity;
		global::Android.Views.TextAlignment _defaultTextAlignment;
		global::Android.Text.JustificationMode _defaultJustificationMode;
		bool _horizontalTextAlignmentSet;
		bool _verticalTextAlignmentSet;

		internal bool OwnsHorizontalTextAlignment => _horizontalTextAlignmentSet;
		internal bool OwnsVerticalTextAlignment => _verticalTextAlignmentSet;

		protected override MaterialButton CreatePlatformView()
		{
			MaterialButton platformButton = new MauiMaterialButton(Context)
			{
				IconGravity = MaterialButton.IconGravityTextStart,
				IconTintMode = global::Android.Graphics.PorterDuff.Mode.Add,
				IconTint = TransparentColorStateList,
				SoundEffectsEnabled = false
			};

			return platformButton;
		}

		protected override void ConnectHandler(MaterialButton platformView)
		{
			ClickListener.Handler = this;
			platformView.SetOnClickListener(ClickListener);

			TouchListener.Handler = this;
			platformView.SetOnTouchListener(TouchListener);

			LayoutChangeListener.Handler = this;
			platformView.AddOnLayoutChangeListener(LayoutChangeListener);

			// Capture Material theme defaults before MAUI property mapping is applied
			_defaultTextColors = platformView.TextColors;
			_horizontalTextAlignmentSet = _verticalTextAlignmentSet = false;

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(MaterialButton platformView)
		{
			_menu?.Dispose();
			_menu = null;

			ClickListener.Handler = null;
			platformView.SetOnClickListener(null);

			TouchListener.Handler = null;
			platformView.SetOnTouchListener(null);

			LayoutChangeListener.Handler = null;
			platformView.RemoveOnLayoutChangeListener(LayoutChangeListener);

			_defaultTextColors = null;
			UpdateHorizontalTextAlignment(platformView, null);
			UpdateVerticalTextAlignment(platformView, null);

			ImageSourceLoader.Reset();

			base.DisconnectHandler(platformView);
		}

		internal void UpdateHorizontalTextAlignment(TextAlignment? horizontal)
		{
			if (PlatformView is { } platformView)
			{
				UpdateHorizontalTextAlignment(platformView, horizontal);
			}
		}

		void UpdateHorizontalTextAlignment(MaterialButton platformView, TextAlignment? horizontal)
		{
			const GravityFlags horizontalMask = GravityFlags.HorizontalGravityMask | GravityFlags.RelativeLayoutDirection;
			if (horizontal.HasValue && !_horizontalTextAlignmentSet)
			{
				_defaultHorizontalGravity = platformView.Gravity & horizontalMask;
				_defaultTextAlignment = platformView.TextAlignment;
				if (OperatingSystem.IsAndroidVersionAtLeast(26))
				{
					_defaultJustificationMode = platformView.JustificationMode;
				}
			}

			if (horizontal.HasValue || _horizontalTextAlignmentSet)
			{
				var gravityWithoutHorizontalAlignment = platformView.Gravity & ~horizontalMask;
				var horizontalGravity = horizontal?.ToHorizontalGravityFlags() ?? _defaultHorizontalGravity;
				platformView.Gravity = gravityWithoutHorizontalAlignment | horizontalGravity;
				platformView.TextAlignment = horizontal?.ToTextAlignment() ?? _defaultTextAlignment;

				if (OperatingSystem.IsAndroidVersionAtLeast(26))
				{
					platformView.JustificationMode = horizontal.HasValue
						? horizontal == TextAlignment.Justify ? global::Android.Text.JustificationMode.InterWord : global::Android.Text.JustificationMode.None
						: _defaultJustificationMode;
				}
			}

			_horizontalTextAlignmentSet = horizontal.HasValue;
			UpdateImageAndTextAlignment(platformView);
		}

		internal void UpdateVerticalTextAlignment(TextAlignment? vertical)
		{
			if (PlatformView is { } platformView)
			{
				UpdateVerticalTextAlignment(platformView, vertical);
			}
		}

		void UpdateVerticalTextAlignment(MaterialButton platformView, TextAlignment? vertical)
		{
			if (vertical.HasValue && !_verticalTextAlignmentSet)
			{
				_defaultVerticalGravity = platformView.Gravity & GravityFlags.VerticalGravityMask;
			}

			if (vertical.HasValue || _verticalTextAlignmentSet)
			{
				var gravityWithoutVerticalAlignment = platformView.Gravity & ~GravityFlags.VerticalGravityMask;
				var verticalGravity = vertical?.ToVerticalGravityFlags() ?? _defaultVerticalGravity;
				platformView.Gravity = gravityWithoutVerticalAlignment | verticalGravity;
			}

			_verticalTextAlignmentSet = vertical.HasValue;
			UpdateImageAndTextAlignment(platformView);
		}

		void UpdateImageAndTextAlignment(MaterialButton platformView)
		{
			if (platformView is MauiMaterialButton mauiButton)
			{
				mauiButton.AlignTextAndImageHorizontally = _horizontalTextAlignmentSet;
				mauiButton.AlignTextAndImageVertically = _verticalTextAlignmentSet;
			}

			platformView.Invalidate();
		}

		public static void MapBackground(IButtonHandler handler, IButton button)
		{
			handler.PlatformView?.UpdateBackground(button);
		}

		public static void MapStrokeColor(IButtonHandler handler, IButton button)
		{
			handler.PlatformView?.UpdateStrokeColor(button);
		}

		public static void MapStrokeThickness(IButtonHandler handler, IButton button)
		{
			handler.PlatformView?.UpdateStrokeThickness(button);
		}

		public static void MapCornerRadius(IButtonHandler handler, IButton button)
		{
			handler.PlatformView?.UpdateCornerRadius(button);

			if (button.Shadow is not null)
			{
				handler.UpdateValue(nameof(IButton.Shadow));
			}
		}

		public static void MapText(IButtonHandler handler, IText button)
		{
			handler.PlatformView?.UpdateTextPlainText(button);
		}

		public static void MapTextColor(IButtonHandler handler, ITextStyle button)
		{
			if (button.TextColor is null)
			{
				// Restore the Material theme default colors captured before any MAUI mapping
				if (handler is ButtonHandler buttonHandler && buttonHandler._defaultTextColors is not null)
				{
					handler.PlatformView?.SetTextColor(buttonHandler._defaultTextColors);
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

		public static void MapFont(IButtonHandler handler, ITextStyle button)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();

			handler.PlatformView?.UpdateFont(button, fontManager);
		}

		public static void MapPadding(IButtonHandler handler, IButton button)
		{
			handler.PlatformView?.UpdatePadding(button, DefaultPadding);
		}

		public static void MapImageSource(IButtonHandler handler, IImage image) =>
			MapImageSourceAsync(handler, image).FireAndForget(handler);

		public static Task MapImageSourceAsync(IButtonHandler handler, IImage image)
		{
			return handler.ImageSourceLoader.UpdateImageSourceAsync();
		}

		public override void PlatformArrange(Rect frame)
		{
			// The TextView might need an additional measurement pass at the final size
			this.PrepareForTextViewArrange(frame);

			base.PlatformArrange(frame);
		}

		static bool OnTouch(IButton? button, AView? v, MotionEvent? e)
		{
			switch (e?.ActionMasked)
			{
				case MotionEventActions.Down:
					button?.Pressed();
					break;
				case MotionEventActions.Cancel:
				case MotionEventActions.Up:
					button?.Released();
					break;
			}

			return false;
		}

		static void OnClick(IButton? button, AView? v)
		{
			button?.Clicked();
		}

		class ButtonLayoutChangeListener : Java.Lang.Object, AView.IOnLayoutChangeListener
		{
			public ButtonHandler? Handler { get; set; }

			public void OnLayoutChange(AView? view, int left, int top, int right, int bottom, int oldLeft, int oldTop, int oldRight, int oldBottom)
			{
				if (right - left == oldRight - oldLeft && bottom - top == oldBottom - oldTop)
					return;

				if (view is MaterialButton platformView && Handler?.VirtualView is { Background: GradientPaint background } button)
					platformView.UpdateButtonBackground(button, background);
			}
		}

		class ButtonClickListener : Java.Lang.Object, AView.IOnClickListener
		{
			public ButtonHandler? Handler { get; set; }

			public void OnClick(AView? v)
			{
				if (Handler?._menu is { } menu)
					menu.Show();
				else
					ButtonHandler.OnClick(Handler?.VirtualView, v);
			}
		}

		class ButtonTouchListener : Java.Lang.Object, AView.IOnTouchListener
		{
			public ButtonHandler? Handler { get; set; }

			public bool OnTouch(AView? v, global::Android.Views.MotionEvent? e) =>
				ButtonHandler.OnTouch(Handler?.VirtualView, v, e);
		}

		partial class ButtonImageSourcePartSetter
		{
			MauiMaterialButton.MauiResizableDrawable? _icon;

			public override void SetImageSource(Drawable? platformImage)
			{
				if (Handler?.PlatformView is not MaterialButton button)
				{
					return;
				}

				if (platformImage is null || !OperatingSystem.IsAndroidVersionAtLeast(23))
				{
					_icon = null;
					button.Icon = platformImage;
					return;
				}

				// Reuse the icon wrapper, so that changing the image does not create Java objects and their .NET peers.
				if (_icon is { } icon && ReferenceEquals(button.Icon, icon))
				{
					icon.ReplaceDrawable(platformImage);

					// The button ignores setting the icon it already shows, and would not size the new image.
					button.Icon = null;
					button.Icon = icon;
				}
				else
				{
					button.Icon = _icon = new MauiMaterialButton.MauiResizableDrawable(platformImage);
				}
			}
		}
	}
}