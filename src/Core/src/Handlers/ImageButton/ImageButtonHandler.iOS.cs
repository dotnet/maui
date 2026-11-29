using System;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class ImageButtonHandler : ViewHandler<IImageButton, UIButton>, IWrapperViewLayoutListener
	{
		// Because we can't inherit from Button we use the container to handle
		// Life cycle events and things like monitoring focus changed
		public override bool NeedsContainer => true;

		readonly ImageButtonProxy _proxy = new();
		readonly bool _mapCornerRadiusOnResize = ButtonCornerRadiusLayout.IsResizeMappingEnabled;
		ButtonCornerRadiusLayout _cornerRadiusLayout;

		protected override void SetupContainer()
		{
			base.SetupContainer();
			if (ContainerView is WrapperView wrapperView)
			{
				wrapperView.CrossPlatformLayout = VirtualView as ICrossPlatformLayout;
				if (_mapCornerRadiusOnResize)
					wrapperView.LayoutListener = this;
			}
		}

		void IWrapperViewLayoutListener.OnWrappedViewSizeChanged(WrapperView wrapper, UIView child)
		{
			if (ReferenceEquals(ContainerView, wrapper) &&
				ReferenceEquals(((IPlatformViewHandler)this).PlatformView, child) &&
				((IViewHandler)this).VirtualView is not null)
				UpdateCornerRadiusOnLayout(child);
		}

		void UpdateCornerRadiusOnLayout(UIView platformView)
		{
			if (_cornerRadiusLayout.SizeChanged(platformView.Bounds.Size) &&
				((IViewHandler)this).VirtualView is IButtonStroke { CornerRadius: >= 0 })
				UpdateValue(nameof(IButtonStroke.CornerRadius));
		}

		protected override UIButton CreatePlatformView()
		{
			var platformView = new UIButton(UIButtonType.System)
			{
				ClipsToBounds = true
			};

			return platformView;
		}

		protected override void ConnectHandler(UIButton platformView)
		{
			_cornerRadiusLayout = new(platformView.Bounds.Size);
			_proxy.Connect(VirtualView, platformView);

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(UIButton platformView)
		{
			_proxy.Disconnect(platformView);

			base.DisconnectHandler(platformView);

			SourceLoader.Reset();
		}

		public override void PlatformArrange(Rect rect)
		{
			if (!_mapCornerRadiusOnResize)
			{
				base.PlatformArrange(rect);
				return;
			}

			var platformView = ((IPlatformViewHandler)this).PlatformView;
			var virtualView = ((IViewHandler)this).VirtualView;
			base.PlatformArrange(rect);

			// The Frame command can disconnect or replace the views during arrange.
			if (platformView is null || virtualView is null ||
				!ReferenceEquals(((IPlatformViewHandler)this).PlatformView, platformView) ||
				!ReferenceEquals(((IViewHandler)this).VirtualView, virtualView))
				return;

			ContainerView?.LayoutIfNeeded();
			if (ReferenceEquals(((IPlatformViewHandler)this).PlatformView, platformView) &&
				ReferenceEquals(((IViewHandler)this).VirtualView, virtualView))
				UpdateCornerRadiusOnLayout(platformView);
		}

		//TODO : Make it public in NET 11.
		internal static void MapBackground(IImageButtonHandler handler, IImageButton imageButton)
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

		public static void MapCornerRadius(IImageButtonHandler handler, IButtonStroke buttonStroke)
		{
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
				platformView.TouchDown += OnButtonTouchDown;
			}

			public void Disconnect(UIButton platformView)
			{
				platformView.TouchUpInside -= OnButtonTouchUpInside;
				platformView.TouchUpOutside -= OnButtonTouchUpOutside;
				platformView.TouchDown -= OnButtonTouchDown;
			}

			void OnButtonTouchUpInside(object? sender, EventArgs e)
			{
				if (VirtualView is IImageButton imageButton)
				{
					imageButton.Released();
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
