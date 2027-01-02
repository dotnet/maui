using System;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class ImageButtonHandler : ViewHandler<IImageButton, UIButton>
	{
		// Because we can't inherit from Button we use the container to handle
		// Life cycle events and things like monitoring focus changed
		public override bool NeedsContainer => true;

		readonly ImageButtonProxy _proxy = new();

		protected override void SetupContainer()
		{
			base.SetupContainer();
			if (ContainerView is WrapperView wrapperView)
			{
				wrapperView.CrossPlatformLayout = VirtualView as ICrossPlatformLayout;
			}
		}

		protected override UIButton CreatePlatformView()
		{
			var platformView = MauiImageButton.Create();
			platformView.ClipsToBounds = true;

			return platformView;
		}

		protected override void ConnectHandler(UIButton platformView)
		{
			_proxy.Connect(VirtualView, platformView);

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(UIButton platformView)
		{
			_menu?.Dispose();
			_menu = null;

			_proxy.Disconnect(platformView);

			base.DisconnectHandler(platformView);

			SourceLoader.Reset();
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.Background"/> property to the platform-specific implementation.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="imageButton">The associated <see cref="IImageButton"/> instance.</param>
		public static void MapBackground(IImageButtonHandler handler, IImageButton imageButton)
		{
			var platformView = handler.PlatformView;

			if (platformView is null)
				return;

			if (imageButton.Background is ImageSourcePaint imagePaint)
			{
				var provider = handler.GetRequiredService<IImageSourceServiceProvider>();
				platformView.UpdateBackgroundImageSourceAsync(imagePaint.ImageSource, provider)
					.FireAndForget(handler);
			}
			else if (imageButton.Background.IsNullOrEmpty())
			{
				platformView.RemoveBackgroundLayer();
				platformView.BackgroundColor = UIColor.Clear;
			}
			else
			{
				platformView.UpdateBackground(imageButton);
			}
		}

		public static void MapStrokeColor(IImageButtonHandler handler, IButtonStroke buttonStroke)
		{
			handler.PlatformView?.UpdateStrokeColor(buttonStroke);
		}

		public static void MapStrokeThickness(IImageButtonHandler handler, IButtonStroke buttonStroke)
		{
			handler.PlatformView?.UpdateStrokeThickness(buttonStroke);
			handler.UpdateValue(nameof(IImageButton.Padding));
		}

		/// <summary>Maps the corner radius and updates the ImageButton's padding.</summary>
		/// <remarks>
		/// A standalone call sets the native radius without enabling automatic clamping.
		/// The registered corner radius mapping, invoked through <see cref="IElementHandler.UpdateValue"/>,
		/// manages clamping as the button resizes.
		/// Invoking a mapping returned by a custom <see cref="PropertyMapper.GetProperty"/> override
		/// directly preserves native assignment behavior so the override can customize the radius.
		/// <para>
		/// Behavior change on iOS and Mac Catalyst: a later <see cref="IButtonStroke.CornerRadius"/>
		/// mapping now updates a framework-managed gradient without rerunning the Background mapping,
		/// even when both radii fit the bounds. For example, a Background append may conditionally set
		/// the native gradient radius to 10 only when it differs from 10. Because the gradient already
		/// has radius 10, that append writes nothing. Changing the requested radius to 3 then updates
		/// the gradient to 3 instead of preserving 10.
		/// </para>
		/// <para>
		/// The existing <c>Microsoft.Maui.ImageButton.KeepMappedGradientRadius</c> AppContext switch is
		/// off by default. Enable it before constructing the ImageButton to preserve the
		/// Background-mapped gradient radius when the Background mapping is not rerun. The gradient
		/// still clamps to fit its bounds.
		/// </para>
		/// </remarks>
		public static void MapCornerRadius(IImageButtonHandler handler, IButtonStroke buttonStroke)
		{
			if (handler.PlatformView is MauiImageButton imageButton)
			{
				var exposeStockRadius = PropertyMapper.EnlistCornerRadiusMapping(handler, imageButton, out var mapping);
				var cornerRadius = buttonStroke.CornerRadius;
				var hadMask = imageButton.HasCornerMask();
				if (cornerRadius.IsUniformOrPlatformDefault())
				{
					// Remove any corner mask first: restoring the layer it replaced is a native radius write,
					// which the managed radius below then takes ownership of again.
					imageButton.UpdateUniformCornerRadius(buttonStroke);
					imageButton.SetCornerRadius(cornerRadius.TopLeft, exposeStockRadius, mapping);
				}
				else
				{
					// A corner mask draws differing radii, so the single-radius clamping stands down.
					imageButton.SetCornerRadius(-1, exposeStockRadius, mapping);
					imageButton.UpdateCornerMask(buttonStroke);
				}

				// A framework gradient is shaped for the rendering mode it was created under.
				if (hadMask != imageButton.HasCornerMask() &&
					buttonStroke is IImageButton { Background: GradientPaint } &&
					imageButton.HasGradientBackgroundLayer())
					handler.UpdateValue(nameof(IView.Background));
			}
			else
				handler.PlatformView?.UpdateCornerRadius(buttonStroke);

			handler.UpdateValue(nameof(IImageButton.Padding));
		}

		public static void MapPadding(IImageButtonHandler handler, IImageButton imageButton)
		{
			(handler.PlatformView as UIButton)?.UpdatePadding(imageButton);
		}

		partial class ImageButtonImageSourcePartSetter
		{
			public override void SetImageSource(UIImage? platformImage)
			{
				if (Handler?.PlatformView is not UIButton button)
					return;

				if (platformImage?.Images is not null && platformImage.Images.Length > 0)
					platformImage = platformImage.Images[0];

				platformImage = platformImage?.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);

				button.SetImage(platformImage, UIControlState.Normal);
				button.HorizontalAlignment = UIControlContentHorizontalAlignment.Fill;
				button.VerticalAlignment = UIControlContentVerticalAlignment.Fill;

				// UIButton.SetImage(image, forState:) does not immediately assign the image to UIButton.ImageView.Image.
				// Instead, the image is set internally and only applied to ImageView when the button is rendered.
				// To ensure SizeThatFits is correct, and avoid race conditions, we have to force a layout.
				button.LayoutIfNeeded();
			}
		}

		class ImageButtonProxy
		{
			WeakReference<IImageButton>? _virtualView;

			IImageButton? VirtualView => _virtualView is not null && _virtualView.TryGetTarget(out var v) ? v : null;

			public void Connect(IImageButton virtualView, UIButton platformView)
			{
				_virtualView = new(virtualView);

				platformView.TouchUpInside += OnButtonTouchUpInside;
				platformView.TouchUpOutside += OnButtonTouchUpOutside;
				platformView.TouchCancel += OnButtonTouchUpOutside;
				platformView.TouchDown += OnButtonTouchDown;
			}

			public void Disconnect(UIButton platformView)
			{
				platformView.TouchUpInside -= OnButtonTouchUpInside;
				platformView.TouchUpOutside -= OnButtonTouchUpOutside;
				platformView.TouchCancel -= OnButtonTouchUpOutside;
				platformView.TouchDown -= OnButtonTouchDown;
			}

			void OnButtonTouchUpInside(object? sender, EventArgs e)
			{
				if (VirtualView is IImageButton imageButton)
				{
					imageButton.Released();
					if (imageButton.Menu is null)
						imageButton.Clicked();
				}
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
	}
}
