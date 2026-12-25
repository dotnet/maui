using System;
using System.Threading.Tasks;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Views;
using Google.Android.Material.Button;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Primitives;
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

		// Cached default Material theme text colors, captured before any MAUI property mapping.
		// Restored when TextColor is set to null (e.g. when a VisualState setter is unapplied).
		ColorStateList? _defaultTextColors;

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

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		{
			var desiredSize = base.GetDesiredSize(widthConstraint, heightConstraint);

			if (!double.IsFinite(widthConstraint) ||
				VirtualView is not { HorizontalLayoutAlignment: LayoutAlignment.Fill } button ||
				button.Parent is not IGridLayout { HorizontalLayoutAlignment: LayoutAlignment.Fill } grid ||
				PlatformView is not { MaxLines: > 1, MaxWidth: > 0 } platformButton ||
				MauiContext?.Context is not { } context)
			{
				return desiredSize;
			}

			int column = grid.GetColumn(button);
			if (grid.GetColumnSpan(button) != 1 ||
				(grid.ColumnDefinitions.Count > 0 &&
				 !grid.ColumnDefinitions[Math.Min(column, grid.ColumnDefinitions.Count - 1)].Width.IsStar))
			{
				return desiredSize;
			}

			int maxWidth = platformButton.MaxWidth;
			if (desiredSize.Width != context.FromPixels(maxWidth))
			{
				return desiredSize;
			}

			// The incoming constraint already excludes margins, but MaximumWidth includes them during arrange.
			double arrangedWidth = Math.Max(0, Math.Min(widthConstraint,
				button.MaximumWidth - button.Margin.HorizontalThickness));
			int widthSpec = context.CreateMeasureSpec(arrangedWidth, button.Width, button.MinimumWidth, button.MaximumWidth);
			int width = AView.MeasureSpec.GetSize(widthSpec);
			if (AView.MeasureSpec.GetMode(widthSpec) != MeasureSpecMode.AtMost || width <= maxWidth)
			{
				return desiredSize;
			}

			// Fill alone does not guarantee a Grid's width in a content-sized parent.
			if (grid.Handler is not IPlatformViewHandler gridHandler ||
				(gridHandler.ContainerView ?? gridHandler.PlatformView)?.Parent is not IConstrainedWidthLayoutHost)
			{
				return desiredSize;
			}

			// The Grid assigns this bounded star-column width to its fill button.
			int heightSpec = context.CreateMeasureSpec(heightConstraint, button.Height, button.MinimumHeight, button.MaximumHeight);
			platformButton.Measure(MeasureSpecMode.Exactly.MakeMeasureSpec(width), heightSpec);
			return context.FromPixels(width, platformButton.MeasuredHeight);
		}

		protected override void ConnectHandler(MaterialButton platformView)
		{
			ClickListener.Handler = this;
			platformView.SetOnClickListener(ClickListener);

			TouchListener.Handler = this;
			platformView.SetOnTouchListener(TouchListener);

			platformView.FocusChange += OnNativeViewFocusChange;
			platformView.LayoutChange += OnPlatformViewLayoutChange;

			// Capture Material theme defaults before MAUI property mapping is applied
			_defaultTextColors = platformView.TextColors;

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(MaterialButton platformView)
		{
			ClickListener.Handler = null;
			platformView.SetOnClickListener(null);

			TouchListener.Handler = null;
			platformView.SetOnTouchListener(null);

			platformView.FocusChange -= OnNativeViewFocusChange;
			platformView.LayoutChange -= OnPlatformViewLayoutChange;

			_defaultTextColors = null;

			ImageSourceLoader.Reset();

			base.DisconnectHandler(platformView);
		}

		// This is a Android-specific mapping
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
					handler.PlatformView?.SetTextColor(buttonHandler._defaultTextColors);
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

		void OnNativeViewFocusChange(object? sender, AView.FocusChangeEventArgs e)
		{
			if (VirtualView != null)
				VirtualView.IsFocused = e.HasFocus;
		}

		void OnPlatformViewLayoutChange(object? sender, AView.LayoutChangeEventArgs e)
		{
			if (sender is MaterialButton platformView && VirtualView is not null)
				platformView.UpdateBackground(VirtualView);
		}

		class ButtonClickListener : Java.Lang.Object, AView.IOnClickListener
		{
			public ButtonHandler? Handler { get; set; }

			public void OnClick(AView? v)
			{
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
			public override void SetImageSource(Drawable? platformImage)
			{
				if (Handler?.PlatformView is not MaterialButton button)
					return;

				button.Icon = platformImage is null
					? null
					: (OperatingSystem.IsAndroidVersionAtLeast(23)) ? new MauiMaterialButton.MauiResizableDrawable(platformImage) : platformImage;
			}
		}
	}
}