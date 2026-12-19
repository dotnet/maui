using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Handlers;

#if IOS || MACCATALYST
using PlatformImage = UIKit.UIImage;
using PlatformView = UIKit.UIView;
#elif ANDROID
using PlatformImage = Android.Graphics.Drawables.Drawable;
using PlatformView = Android.Views.View;
#elif WINDOWS
using PlatformImage = Microsoft.UI.Xaml.Media.ImageSource;
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;
#elif (NETSTANDARD || !PLATFORM) || (NET6_0_OR_GREATER && !IOS && !ANDROID)
using PlatformImage = System.Object;
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Platform
{
	public partial class ImageSourcePartLoader
	{
#if IOS || ANDROID || WINDOWS
		IImageSourceServiceProvider? _imageSourceServiceProvider;
#endif

#if ANDROID
		IImageSourcePart? _loadingImage;
		CancellationToken _resetToken;

		// This is a temporary workaround for Android so that images don't just keep vanishing
		// We will have a better fix in the next release that's better integrated with Glide
		internal bool CheckForImageLoadedOnAttached { get; set; }
#endif

		readonly IImageSourcePartSetter _setter;

		internal ImageSourceServiceResultManager SourceManager { get; } = new ImageSourceServiceResultManager();

		[EditorBrowsable(EditorBrowsableState.Never)]
		[Obsolete("Use ImageSourcePartLoader(IImageSourcePartSetter setter) instead.", true)]
		public ImageSourcePartLoader(IElementHandler handler, Func<IImageSourcePart?> imageSourcePart, Action<PlatformImage?> setImage)
			: this((IImageSourcePartSetter)handler)
		{
		}

		public ImageSourcePartLoader(IImageSourcePartSetter setter) =>
			_setter = setter;

		internal IImageSourcePartSetter Setter => _setter;

		public void Reset()
		{
#if ANDROID
			if (_loadingImage is not null)
				_resetToken = SourceManager.Token;
			_loadingImage = null;
#endif
			SourceManager.Reset();
		}

		public async Task UpdateImageSourceAsync()
		{
			if (Setter.Handler is not IElementHandler handler || handler.PlatformView is not PlatformView platformView)
			{
				return;
			}

#if ANDROID
			_resetToken = default;
#endif
			var token = SourceManager.BeginLoad();
			var imageSource = Setter.ImageSourcePart;

#if ANDROID
			if (token.IsCancellationRequested)
				return;

			var previousImage = _loadingImage;
			_loadingImage = imageSource;
			if (previousImage != imageSource)
			{
				previousImage?.UpdateIsLoading(false);
				if (token.IsCancellationRequested)
					return;
			}
#endif

			if (imageSource?.Source is { } source)
			{
#if IOS || ANDROID || WINDOWS
				_imageSourceServiceProvider ??= handler.GetRequiredService<IImageSourceServiceProvider>();
#endif

#if IOS || WINDOWS
				var scale = handler.MauiContext?.GetOptionalPlatformWindow()?.GetDisplayDensity() ?? 1.0f;
				var result = await imageSource.UpdateSourceAsync(platformView, _imageSourceServiceProvider, Setter.SetImageSource, scale, token)
					.ConfigureAwait(false);

				SourceManager.CompleteLoad(result);
#elif ANDROID
				// Keep completion on the UI thread, where new Android loads start.
				var result = await imageSource.UpdateSourceAsync(platformView, _imageSourceServiceProvider, Setter.SetImageSource, token, SourceManager);

				if (token.IsCancellationRequested || SourceManager.Token != token)
				{
					result?.Dispose();

					// Cancellation can complete inline during disconnect, before HandlerChanged.
					if (_resetToken == token && Setter.Handler is { PlatformView: null, VirtualView: not null })
						await Task.Yield();

					if (_resetToken == token)
					{
						_resetToken = default;
						if (imageSource.Source == source &&
							(imageSource is not IElement { Handler: { } attachedHandler } ||
								(attachedHandler == Setter.Handler && attachedHandler.PlatformView == platformView)))
						{
							imageSource.UpdateIsLoading(false);
						}
					}

					return;
				}

				SourceManager.CompleteLoad(result);
				_loadingImage = null;
#else
				await Task.CompletedTask;
#endif

#if ANDROID
				CheckForImageLoadedOnAttached = true;
#endif
			}
			else
			{
#if ANDROID
				if (platformView is global::Android.Widget.ImageView imageView)
					PlatformGlide.ClearImageView(imageView);

				if (token.IsCancellationRequested)
					return;
#endif
				Setter.SetImageSource(null);
#if ANDROID
				if (!token.IsCancellationRequested && SourceManager.Token == token)
				{
					CheckForImageLoadedOnAttached = false;
					SourceManager.CompleteLoad(null);
					_loadingImage = null;
					imageSource?.UpdateIsLoading(false);
				}
#endif
			}
		}
	}
}
