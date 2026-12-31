using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Google.Android.Material.BottomNavigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;
using ABitmap = Android.Graphics.Bitmap;
using AColor = Android.Graphics.Color;
using ATypeface = Android.Graphics.Typeface;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class TabbedPageTests
	{
		[Fact]
		public async Task BottomMenuBuildsEachItemViewOnceAndKeepsUnchangedIcons()
		{
			SetupBuilder();

			var tabbedPage = CreateBasicTabbedPage(bottomTabs: true);

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var mauiContext = handler.MauiContext;
				using var bottomView = new BottomNavigationView(mauiContext.Context);

				// The menu view re-creates all of its item views each time the number of menu items changes
				var menuView = (ViewGroup)bottomView.GetChildAt(0);
				var addedItemViews = 0;
				menuView.ChildViewAdded += (sender, e) => addedItemViews++;

				var items = new List<(string title, ImageSource icon, bool tabEnabled)>();
				for (int i = 0; i < 4; i++)
					items.Add(($"Tab {i + 1}", new FontImageSource { Glyph = "●", Size = 24, Color = Colors.Black }, true));

				await BottomNavigationViewUtils.SetupMenuAsync(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);

				Assert.Equal(4, bottomView.Menu.Size());
				Assert.Equal(4, addedItemViews);
				var itemViews = new global::Android.Views.View[menuView.ChildCount];
				for (int i = 0; i < itemViews.Length; i++)
					itemViews[i] = menuView.GetChildAt(i);

				var firstIcon = Assert.IsAssignableFrom<Drawable>(bottomView.Menu.GetItem(0).Icon);
				var firstIconUpdates = 0;
				void OnIconLoaded(IMenuItem item)
				{
					if (item.ItemId == 0)
						firstIconUpdates++;
				}

				await BottomNavigationViewUtils.SetupMenuAsync(bottomView.Menu, bottomView.MaxItemCount, items, 1, bottomView, mauiContext, onIconLoaded: OnIconLoaded);

				Assert.Equal(4, addedItemViews);
				Assert.Equal(itemViews.Length, menuView.ChildCount);
				for (int i = 0; i < itemViews.Length; i++)
					Assert.Same(itemViews[i], menuView.GetChildAt(i));
				Assert.True(bottomView.Menu.GetItem(1).IsChecked);
				Assert.Same(firstIcon, bottomView.Menu.GetItem(0).Icon);
				Assert.Equal(1, firstIconUpdates); // Retint only; no load completion.

				items.Add(("Fifth", null, true));
				firstIconUpdates = 0;
				await BottomNavigationViewUtils.SetupMenuAsync(bottomView.Menu, bottomView.MaxItemCount, items, 1, bottomView, mauiContext, onIconLoaded: OnIconLoaded);

				Assert.Equal(5, bottomView.Menu.Size());
				Assert.Equal(5, menuView.ChildCount);
				Assert.Equal(9, addedItemViews);
				Assert.Same(firstIcon, bottomView.Menu.GetItem(0).Icon);
				Assert.Equal(1, firstIconUpdates);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task BottomMenuReloadsBuiltInFontIconWhenEffectiveTextSizeChanges(bool autoScaling)
		{
			SetupBuilder();

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(CreateBasicTabbedPage(bottomTabs: true), async handler =>
			{
				var mauiContext = handler.MauiContext;
				var context = mauiContext.Context;
				var densityDpi = context.Resources.Configuration.DensityDpi;
				using var originalConfig = new Configuration { FontScale = 1f, DensityDpi = densityDpi };
				using var updatedConfig = new Configuration
				{
					FontScale = autoScaling ? 2f : 1f,
					DensityDpi = autoScaling ? densityDpi : densityDpi * 2
				};
				using var originalContext = context.CreateConfigurationContext(originalConfig);
				using var updatedContext = context.CreateConfigurationContext(updatedConfig);
				using var bottomView = new BottomNavigationView(context);
				var source = new FontImageSource { Glyph = "M", Size = 24, FontAutoScalingEnabled = autoScaling };
				var items = new List<(string title, ImageSource icon, bool tabEnabled)> { ("First", source, true) };

				await BottomNavigationViewUtils.SetupMenuAsync(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, new MauiContext(mauiContext.Services, originalContext));
				var originalWidth = Assert.IsAssignableFrom<BitmapDrawable>(bottomView.Menu.GetItem(0).Icon.UnwrapDrawable()).Bitmap.Width;

				items.Add(("Second", null, true));
				await BottomNavigationViewUtils.SetupMenuAsync(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, new MauiContext(mauiContext.Services, updatedContext));
				var updatedWidth = Assert.IsAssignableFrom<BitmapDrawable>(bottomView.Menu.GetItem(0).Icon.UnwrapDrawable()).Bitmap.Width;

				Assert.True(updatedWidth > originalWidth, $"Expected a wider bitmap, got {originalWidth} -> {updatedWidth}.");
			});
		}

		[Fact]
		public async Task BottomMenuReloadsUnchangedFontSourceWithCustomService()
		{
			var color = AColor.Red;
			var service = new MenuFontIconService(() =>
				Task.FromResult<IImageSourceServiceResult<Drawable>>(new ImageSourceServiceResult(new ColorDrawable(color))));
			SetupBuilder(builder => builder.ConfigureImageSources(services => services.AddService<IFontImageSource>(_ => service)));

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(CreateBasicTabbedPage(bottomTabs: true), handler =>
			{
				var mauiContext = handler.MauiContext;
				using var bottomView = new BottomNavigationView(mauiContext.Context);
				var items = new List<(string title, ImageSource icon, bool tabEnabled)>
				{
					("First", new FontImageSource { Glyph = "A", Color = Colors.Black }, true),
					("Second", null, true)
				};

				BottomNavigationViewUtils.SetupMenu(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);
				Assert.Equal(AColor.Red, Assert.IsType<ColorDrawable>(bottomView.Menu.GetItem(0).Icon).Color);

				color = AColor.Blue;
				items.Add(("Third", null, true));
				BottomNavigationViewUtils.SetupMenu(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);

				Assert.Equal(AColor.Blue, Assert.IsType<ColorDrawable>(bottomView.Menu.GetItem(0).Icon).Color);
			});
		}

		[Fact]
		public async Task BottomMenuReloadsUnchangedFontSourceWhenCustomTypefaceChanges()
		{
			var fontManager = new MenuFontManager();
			SetupBuilder(builder => builder.Services.AddSingleton<IFontManager>(fontManager));

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(CreateBasicTabbedPage(bottomTabs: true), async handler =>
			{
				var mauiContext = handler.MauiContext;
				using var bottomView = new BottomNavigationView(mauiContext.Context);
				var icon = new FontImageSource { Glyph = "M", Color = Colors.Black };
				var items = new List<(string title, ImageSource icon, bool tabEnabled)>
				{
					("First", icon, true),
					("Second", null, true)
				};

				var provider = mauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();
				var service = Assert.IsType<FontImageSourceService>(provider.GetRequiredImageSourceService(icon));
				Assert.Same(fontManager, service.FontManager);

				await BottomNavigationViewUtils.SetupMenuAsync(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);
				var originalIcon = Assert.IsAssignableFrom<BitmapDrawable>(bottomView.Menu.GetItem(0).Icon.UnwrapDrawable());
				var originalTypefaceRequests = fontManager.TypefaceRequests;

				fontManager.Typeface = ATypeface.Serif;
				items.Add(("Third", null, true));
				await BottomNavigationViewUtils.SetupMenuAsync(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);

				Assert.True(fontManager.TypefaceRequests > originalTypefaceRequests);
				var updatedIcon = Assert.IsAssignableFrom<BitmapDrawable>(bottomView.Menu.GetItem(0).Icon.UnwrapDrawable());
				Assert.NotSame(originalIcon, updatedIcon);
			});
		}

		[Fact]
		public async Task BottomMenuReloadsMutatedFontIconWithoutChangingItemCount()
		{
			SetupBuilder();

			var tabbedPage = CreateBasicTabbedPage(bottomTabs: true);

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var mauiContext = handler.MauiContext;
				using var bottomView = new BottomNavigationView(mauiContext.Context);
				var icon = new FontImageSource { Glyph = "A", Size = 24, Color = Colors.Black };
				var items = new List<(string title, ImageSource icon, bool tabEnabled)>
				{
					("First", icon, true),
					("Second", null, true)
				};

				BottomNavigationViewUtils.SetupMenu(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);
				await AssertEventually(() => bottomView.Menu.GetItem(0).Icon is not null);
				var originalIcon = bottomView.Menu.GetItem(0).Icon;

				icon.Glyph = "B";
				BottomNavigationViewUtils.SetupMenu(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);

				await AssertEventually(() => bottomView.Menu.GetItem(0).Icon is { } updatedIcon && !ReferenceEquals(originalIcon, updatedIcon));
			});
		}

		[Fact]
		public async Task BottomMenuReloadsStreamIconWhenFactoryContentChanges()
		{
			SetupBuilder();

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(CreateBasicTabbedPage(bottomTabs: true), async handler =>
			{
				var mauiContext = handler.MauiContext;
				using var bottomView = new BottomNavigationView(mauiContext.Context);
				var bytes = CreatePng(AColor.Red);
				var icon = ImageSource.FromStream(() => new MemoryStream(bytes));
				var items = new List<(string title, ImageSource icon, bool tabEnabled)>
				{
					("First", icon, true),
					("Second", null, true)
				};

				BottomNavigationViewUtils.SetupMenu(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);
				await AssertEventually(() => HasPixelColor(AColor.Red));

				bytes = CreatePng(AColor.Blue);
				items.Add(("Third", null, true));
				BottomNavigationViewUtils.SetupMenu(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);

				await AssertEventually(() => HasPixelColor(AColor.Blue));

				bool HasPixelColor(AColor expected) =>
					bottomView.Menu.GetItem(0).Icon.UnwrapDrawable() is BitmapDrawable drawable &&
					drawable.Bitmap.GetPixel(0, 0) == expected.ToArgb();
			});

			static byte[] CreatePng(AColor color)
			{
				using var bitmap = ABitmap.CreateBitmap(24, 24, ABitmap.Config.Argb8888);
				bitmap.EraseColor(color);
				using var stream = new MemoryStream();
				bitmap.Compress(ABitmap.CompressFormat.Png, 100, stream);
				return stream.ToArray();
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OlderBottomMenuIconRequestDoesNotOverwriteNewerRequestForSameSource(bool clearIconBetweenRequests)
		{
			var firstResult = new TaskCompletionSource<IImageSourceServiceResult<Drawable>>(TaskCreationOptions.RunContinuationsAsynchronously);
			var secondResult = new TaskCompletionSource<IImageSourceServiceResult<Drawable>>(TaskCreationOptions.RunContinuationsAsynchronously);
			var requestCount = 0;
			var service = new MenuFontIconService(() => (++requestCount == 1 ? firstResult : secondResult).Task);
			SetupBuilder(builder => builder.ConfigureImageSources(services => services.AddService<IFontImageSource>(_ => service)));

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(CreateBasicTabbedPage(bottomTabs: true), async handler =>
			{
				var mauiContext = handler.MauiContext;
				using var bottomView = new BottomNavigationView(mauiContext.Context);
				var item = bottomView.Menu.Add("First");
				var icon = new FontImageSource { Glyph = "A" };
				var callbacks = new List<int>();
				var older = BottomNavigationViewUtils.SetMenuItemIcon(item, icon, mauiContext, onIconLoaded: _ => callbacks.Add(1));
				if (clearIconBetweenRequests)
					await BottomNavigationViewUtils.SetMenuItemIcon(item, null, mauiContext);

				var newer = BottomNavigationViewUtils.SetMenuItemIcon(item, icon, mauiContext, onIconLoaded: _ => callbacks.Add(2));
				Assert.Equal(2, requestCount);

				using var newerDrawable = new ColorDrawable(AColor.Blue);
				using var olderDrawable = new ColorDrawable(AColor.Red);
				secondResult.SetResult(new ImageSourceServiceResult(newerDrawable));
				await newer;
				Assert.Same(newerDrawable, item.Icon);

				firstResult.SetResult(new ImageSourceServiceResult(olderDrawable));
				await older;
				Assert.Same(newerDrawable, item.Icon);
				Assert.Equal(new[] { 2 }, callbacks);
			});
		}

		sealed class MenuFontManager : IFontManager
		{
			const float Size = 16;

			public ATypeface Typeface { get; set; } = ATypeface.SansSerif;
			public int TypefaceRequests { get; private set; }
			public double DefaultFontSize => Size;
			public ATypeface DefaultTypeface => Typeface;
			public ATypeface GetTypeface(Font font)
			{
				TypefaceRequests++;
				return Typeface;
			}

			public FontSize GetFontSize(Font font, float defaultFontSize = 0) => new(Size, ComplexUnitType.Dip);
		}

		sealed class MenuFontIconService(Func<Task<IImageSourceServiceResult<Drawable>>> load) : ImageSourceService, IImageSourceService<IFontImageSource>
		{
			public override Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(
				IImageSource imageSource, Context context, CancellationToken cancellationToken = default) => load();
		}
	}
}
