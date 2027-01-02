using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WImageSource = Microsoft.UI.Xaml.Media.ImageSource;
using WSwipeItem = Microsoft.UI.Xaml.Controls.SwipeItem;

namespace Microsoft.Maui.Handlers
{
	public partial class SwipeItemMenuItemHandler : ElementHandler<ISwipeItemMenuItem, WSwipeItem>
	{
		static readonly ConditionalWeakTable<ISwipeItemMenuItemHandler, HandlerState> s_externalHandlerStates = new();
		int _iconLoadGeneration;
		readonly ImageSourceServiceResultManager _iconSourceManager = new();
		IFontImageSource? _fontIconLoadSource;
		Color? _fontIconLoadColor;
		int _fontIconLoadGeneration;

		protected override WSwipeItem CreatePlatformElement()
		{
			return new WSwipeItem();
		}

		public static void MapTextColor(ISwipeItemMenuItemHandler handler, ISwipeItemMenuItem view)
		{
			handler.PlatformView.UpdateTextColor(view);
			UpdateTextColorIconDependency(handler, view);
		}

		public static void MapCharacterSpacing(ISwipeItemMenuItemHandler handler, ITextStyle view) { }

		public static void MapFont(ISwipeItemMenuItemHandler handler, ITextStyle view) { }

		public static void MapText(ISwipeItemMenuItemHandler handler, ISwipeItemMenuItem view)
		{
			handler.PlatformView.Text = view.Text;
		}

		public static void MapBackground(ISwipeItemMenuItemHandler handler, ISwipeItemMenuItem view)
		{
			handler.PlatformView.UpdateBackground(view.Background);
			UpdateBackgroundColorDependencies(handler);
		}

		public static void MapVisibility(ISwipeItemMenuItemHandler handler, ISwipeItemMenuItem view)
		{
			// WinUI SwipeItem does not support a Visibility property, so we need to
			// rebuild the parent SwipeView's swipe items to reflect the visibility change.
			var swipeView = GetParentSwipeView(view);
			if (swipeView?.Handler is ISwipeViewHandler swipeViewHandler)
			{
				if (swipeView.LeftItems?.Contains(view) == true)
				{
					swipeViewHandler.UpdateValue(nameof(ISwipeView.LeftItems));
				}
				else if (swipeView.RightItems?.Contains(view) == true)
				{
					swipeViewHandler.UpdateValue(nameof(ISwipeView.RightItems));
				}
				else if (swipeView.TopItems?.Contains(view) == true)
				{
					swipeViewHandler.UpdateValue(nameof(ISwipeView.TopItems));
				}
				else if (swipeView.BottomItems?.Contains(view) == true)
				{
					swipeViewHandler.UpdateValue(nameof(ISwipeView.BottomItems));
				}
			}
		}

		// Walk up the virtual view parent chain to find the owning ISwipeView.
		// This is more robust than assuming a fixed depth (Parent?.Parent) which
		// can silently fail if parenting is in transition.
		static ISwipeView? GetParentSwipeView(IElement? element)
		{
			var parent = element?.Parent;
			while (parent is not null)
			{
				if (parent is ISwipeView swipeView)
				{
					return swipeView;
				}
				parent = parent.Parent;
			}
			return null;
		}

		protected override void ConnectHandler(WSwipeItem platformView)
		{
			base.ConnectHandler(platformView);
			PlatformView.Invoked += OnSwipeItemInvoked;
		}

		protected override void DisconnectHandler(WSwipeItem platformView)
		{
			System.Threading.Interlocked.Increment(ref _iconLoadGeneration);
			_iconSourceManager.Reset();
			ResetFontIconLoad();
			base.DisconnectHandler(platformView);
			platformView.Invoked -= OnSwipeItemInvoked;
		}

		void OnSwipeItemInvoked(WSwipeItem sender, Microsoft.UI.Xaml.Controls.SwipeItemInvokedEventArgs args)
		{
			VirtualView.OnInvoked();
		}

		internal static async Task LoadIconAsync(ISwipeItemMenuItemHandler handler, ISwipeItemMenuItem item)
		{
			if (handler.PlatformView is not WSwipeItem swipeItem || handler.MauiContext is null)
			{
				return;
			}

			int generation = BeginIconLoad(handler);
			var sourceManager = GetIconSourceManager(handler);
			var cancellationToken = sourceManager.BeginLoad();

			var source = item.Source;
			var fontSource = source as IFontImageSource;
			var resolvedFontColor = fontSource is null ? null : item.GetIconTintColor();
			bool fontIconApplied = false;
			var platformHandler = handler as SwipeItemMenuItemHandler;
			IImageSourceServiceResult<WImageSource>? result = null;
			bool loadCompleted = false;

			try
			{
				platformHandler?.SetFontIconLoad(fontSource, resolvedFontColor, generation);

				if (source is null)
				{
					swipeItem.IconSource = null;
					CompleteLoad(null);
					return;
				}

				// ImageIconSource renders the image as-is and ignores Foreground. Built-in packaged
				// files can use BitmapIconSource's monochrome mask; font icons are rendered by their
				// registered service with the resolved tint. Other source services keep their own colors.
				var tintColor = (item as ISwipeItemMenuItemIconColor)?.IconColor;
				var imageSourceServiceProvider = handler.MauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();
				var sourceService = imageSourceServiceProvider.GetRequiredImageSourceService(source);

				if (tintColor is not null)
				{
					var tintedIconSource = CreateTintedIconSource(source, sourceService);

					if (tintedIconSource is not null)
					{
						if (IsIconLoadCurrent(handler, item, swipeItem, generation))
						{
							if (ReferenceEquals(item.Source, source))
							{
								tintedIconSource.Foreground = tintColor.ToPlatform();
								swipeItem.IconSource = tintedIconSource;
							}

							CompleteLoad(null);
						}

						return;
					}
				}

				var scale = handler.MauiContext.GetOptionalPlatformWindow()?.GetDisplayDensity() ?? 1.0f;
				IImageSource loadSource = source;
				var service = sourceService;
				if (fontSource is not null)
				{
					if (resolvedFontColor is Color fontColor && fontSource.Color != fontColor)
					{
						var tintedFontSource = new TintedFontImageSource(fontSource, fontColor);
						var tintedService = imageSourceServiceProvider.GetRequiredImageSourceService(tintedFontSource);

						// Preserve a concrete custom source registration. Interface-level services,
						// including the built-in font service, resolve both source types to the same
						// singleton and can safely receive the color-carrying wrapper.
						if (ReferenceEquals(sourceService, tintedService))
						{
							loadSource = tintedFontSource;
							service = tintedService;
						}
					}
				}

				// Do not use ConfigureAwait(false): WinUI DependencyProperty writes require the UI thread.
				result = await service.GetImageSourceAsync(loadSource, scale, cancellationToken);

				// Only apply the result if no newer load has started on THIS handler while this one was
				// in flight. Checking item.Source == source alone is not enough: the source can be
				// identical while IconColor changed, so a stale untinted result would overwrite a tinted one.
				if (!IsIconLoadCurrent(handler, item, swipeItem, generation))
					return;

				if (ReferenceEquals(item.Source, source))
				{
					var iconSource = result?.Value is WImageSource platformImage ? new ImageIconSource { ImageSource = platformImage } : null;
					swipeItem.IconSource = iconSource;
					fontIconApplied = fontSource is not null && iconSource is not null;
					CompleteLoad(result);
					result = null;
				}
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// A newer source/tint load or disconnect owns the platform view now.
			}
			catch (System.Exception ex)
			{
				if (IsIconLoadCurrent(handler, item, swipeItem, generation))
					CompleteLoad(null);

				handler.MauiContext?.CreateLogger<SwipeItemMenuItemHandler>()?.Log(LogLevel.Warning, new EventId(), "Cannot load SwipeItem Icon", ex, static (state, _) => state);
			}
			finally
			{
				result?.Dispose();
				if (!loadCompleted)
					CompleteLoad(null);

				if (fontSource is not null &&
					!fontIconApplied &&
					platformHandler is not null)
				{
					platformHandler.ClearFontIconLoad(generation);
				}
			}

			void CompleteLoad(IDisposable? completedResult)
			{
				sourceManager.CompleteLoad(completedResult, cancellationToken);
				loadCompleted = true;
			}
		}

		internal static IconSource? CreateTintedIconSource(
			IImageSource source,
			IImageSourceService imageSourceService)
		{
			if (!CanCreateTintedIconSource(source, imageSourceService) ||
				source is not IFileImageSource fileImageSource)
			{
				return null;
			}

			return new BitmapIconSource
			{
				UriSource = new Uri("ms-appx:///" + Path.GetFileName(fileImageSource.File)),
				ShowAsMonochrome = true
			};
		}

		internal static bool CanCreateTintedIconSource(
			IImageSource source,
			IImageSourceService imageSourceService) =>
			source is IFileImageSource { File: string filename } &&
			imageSourceService.GetType() == typeof(FileImageSourceService) &&
			!string.IsNullOrEmpty(filename) &&
			!Path.IsPathRooted(filename);

		static partial void UpdateIconColorPlatform(
			ISwipeItemMenuItemHandler handler,
			ISwipeItemMenuItem view,
			ref bool handled)
		{
			var source = view.Source;
			if (source is null)
			{
				handled = true;
				return;
			}

			if (source is IFontImageSource fontSource)
			{
				if (handler is SwipeItemMenuItemHandler platformHandler &&
					platformHandler.IsFontIconLoadCurrent(fontSource, view.GetIconTintColor()))
				{
					handled = true;
				}

				return;
			}

			if (source is not IFileImageSource || handler.MauiContext is null)
			{
				handled = true;
				return;
			}

			try
			{
				var provider = handler.MauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();
				var service = provider.GetRequiredImageSourceService(source);
				handled = !CanCreateTintedIconSource(source, service);
			}
			catch (InvalidOperationException)
			{
				// Let the normal source update preserve existing error logging.
			}
		}

		internal static int BeginIconLoad(ISwipeItemMenuItemHandler handler)
		{
			if (handler is SwipeItemMenuItemHandler platformHandler)
				return System.Threading.Interlocked.Increment(ref platformHandler._iconLoadGeneration);

			var state = s_externalHandlerStates.GetValue(handler, static _ => new HandlerState());
			return System.Threading.Interlocked.Increment(ref state.IconLoadGeneration);
		}

		static ImageSourceServiceResultManager GetIconSourceManager(ISwipeItemMenuItemHandler handler)
		{
			if (handler is SwipeItemMenuItemHandler platformHandler)
				return platformHandler._iconSourceManager;

			return s_externalHandlerStates.GetValue(handler, static _ => new HandlerState()).SourceManager;
		}

		internal static bool IsIconLoadCurrent(
			ISwipeItemMenuItemHandler handler,
			ISwipeItemMenuItem item,
			object platformView,
			int generation)
		{
			int currentGeneration;
			if (handler is SwipeItemMenuItemHandler platformHandler)
			{
				currentGeneration = System.Threading.Volatile.Read(ref platformHandler._iconLoadGeneration);
			}
			else if (s_externalHandlerStates.TryGetValue(handler, out var state))
			{
				currentGeneration = System.Threading.Volatile.Read(ref state.IconLoadGeneration);
			}
			else
			{
				return false;
			}

			return generation == currentGeneration &&
				ReferenceEquals(handler.VirtualView, item) &&
				ReferenceEquals(handler.PlatformView, platformView);
		}

		void SetFontIconLoad(IFontImageSource? source, Color? color, int generation)
		{
			_fontIconLoadSource = source;
			_fontIconLoadColor = color;
			_fontIconLoadGeneration = generation;
		}

		void ClearFontIconLoad(int generation)
		{
			if (_fontIconLoadGeneration != generation)
				return;

			ResetFontIconLoad();
		}

		void ResetFontIconLoad()
		{
			_fontIconLoadSource = null;
			_fontIconLoadColor = null;
			_fontIconLoadGeneration = 0;
		}

		internal bool IsFontIconLoadCurrent(IFontImageSource source, Color? color) =>
			ReferenceEquals(_fontIconLoadSource, source) &&
			Equals(_fontIconLoadColor, color);

		sealed class HandlerState
		{
			public int IconLoadGeneration;
			public ImageSourceServiceResultManager SourceManager { get; } = new();
		}

		sealed class TintedFontImageSource : IFontImageSource
		{
			readonly IFontImageSource _source;

			public TintedFontImageSource(IFontImageSource source, Color color)
			{
				_source = source;
				Color = color;
			}

			public bool IsEmpty => _source.IsEmpty;

			public Color Color { get; }

			public Font Font => _source.Font;

			public string Glyph => _source.Glyph;
		}
		partial class SwipeItemMenuItemImageSourcePartSetter
		{
			public override void SetImageSource(ImageSource? platformImage)
			{
				// The built-in Windows mapper uses LoadIconAsync for tint selection and result
				// ownership. This override remains required for subclasses/custom mappers that
				// deliberately opt into SourceLoader.
				if (Handler?.PlatformView is not WSwipeItem button)
					return;

				button.IconSource = new ImageIconSource { ImageSource = platformImage };
			}
		}
	}
}
