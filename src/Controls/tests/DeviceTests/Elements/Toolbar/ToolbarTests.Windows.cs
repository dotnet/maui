using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.DeviceTests.TestCases;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Storage;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Xunit;
using Xunit.Sdk;

namespace Microsoft.Maui.DeviceTests
{
	[CollectionDefinition(nameof(ToolbarTests), DisableParallelization = true)]
	public class ToolbarTestsCollection
	{
	}

	[Collection(nameof(ToolbarTests))]
	[Category(TestCategory.Toolbar)]
	public partial class ToolbarTests : ControlsHandlerTestBase
	{
		const string TestPng = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAANSURBVBhXY/jPwPAfAAUAAf+mXJtdAAAAAElFTkSuQmCC";

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task PendingNavigationTitleFontDoesNotOverwriteClearedOrDisconnectedToolbar(bool disconnect)
		{
			SetupBuilder();
			var page = new ContentPage();
			var navigationPage = new NavigationPage(page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigationPage), async handler =>
			{
				await OnLoadedAsync(page);
				var toolbar = (Toolbar)((IToolbarElement)navigationPage.Window).Toolbar;
				var nativeToolbar = (MauiToolbar)toolbar.Handler.PlatformView;
				var context = toolbar.Handler.MauiContext;
				context.Services.GetRequiredService<IFontRegistrar>().Register("dokdo_regular.ttf", "Dokdo");
				var font = new FontImageSource { FontFamily = "Dokdo", Glyph = "X", Size = 24 };
				NavigationPage.SetTitleIconImageSource(page, font);
				Assert.Same(font, toolbar.TitleIcon);
				using var initial = await ((IImageSource)font).GetPlatformImageAsync(context);
				Assert.NotNull(initial);
				Assert.Same(nativeToolbar, toolbar.Handler.PlatformView);
				Assert.NotNull(nativeToolbar.TitleIconImageSource);

				var pendingFont = new FontImageSource { FontFamily = "Dokdo", Glyph = "Y", Size = 24 };
				NavigationPage.SetTitleIconImageSource(page, pendingFont);
				if (disconnect)
					toolbar.Handler = null;
				else
					NavigationPage.SetTitleIconImageSource(page, null);

				var expected = nativeToolbar.TitleIconImageSource;
				if (!disconnect)
					Assert.Null(expected);
				using var completed = await ((IImageSource)pendingFont).GetPlatformImageAsync(context);
				Assert.Same(expected, nativeToolbar.TitleIconImageSource);
			});
		}

		[Theory]
		[InlineData("Clear")]
		[InlineData("Replace")]
		[InlineData("Disconnect")]
		[InlineData("Reassign")]
		public async Task ObsoleteTitleIconResultIsDisposed(string update)
		{
			var completion = new TaskCompletionSource<IImageSourceServiceResult<UI.Xaml.Media.ImageSource>>();
			var service = new WindowsTitleIconService { Result = completion.Task };
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureImageSources(services => services.AddService<IFontImageSource>(_ => service));
				builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Toolbar, ToolbarHandler>());
			});

			await InvokeOnMainThreadAsync(async () =>
			{
				var toolbar = new Toolbar(new ContentPage()) { ToolbarItems = Array.Empty<ToolbarItem>() };
				var handler = CreateHandler<ToolbarHandler>(toolbar);
				var nativeToolbar = handler.PlatformView;
				toolbar.TitleIcon = new FontImageSource { Glyph = "X" };
				Assert.Equal(1, service.LoadCount);
				var current = new ImageSourceServiceResult(new UI.Xaml.Media.Imaging.WriteableBitmap(12, 18));
				service.Result = Task.FromResult<IImageSourceServiceResult<UI.Xaml.Media.ImageSource>>(current);
				if (update == "Disconnect")
					toolbar.Handler = null;
				else if (update == "Reassign")
					handler.SetVirtualView(new Toolbar(new ContentPage())
					{
						ToolbarItems = Array.Empty<ToolbarItem>(),
						TitleIcon = new FontImageSource { Glyph = "Y" }
					});
				else
					toolbar.TitleIcon = update == "Clear" ? null : new FontImageSource { Glyph = "Y" };
				var expected = nativeToolbar.TitleIconImageSource;
				var obsolete = new ImageSourceServiceResult(new UI.Xaml.Media.Imaging.WriteableBitmap(37, 43));
				completion.SetResult(obsolete);
				await AssertionExtensions.AssertEventually(() => obsolete.IsDisposed);
				Assert.Same(expected, nativeToolbar.TitleIconImageSource);
				Assert.False(current.IsDisposed);
			});
		}

		[Fact(DisplayName = "Replaced ToolbarItem Commands Do Not Leak")]
		public async Task ReplacedToolbarItemCommandsDoNotLeak()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Toolbar, ToolbarHandler>()));
			var item = new ToolbarItem { Text = "Item" };
			var replacedCommands = new List<WeakReference>();

			await InvokeOnMainThreadAsync(() =>
			{
				var toolbar = new Toolbar(new ContentPage()) { ToolbarItems = new[] { item } };
				var commandBar = CreateHandler<ToolbarHandler>(toolbar).PlatformView.CommandBar;

				for (int i = 0; i < 3; i++)
				{
					replacedCommands.Add(new WeakReference(((AppBarButton)commandBar.PrimaryCommands[0]).Command));
					toolbar.ToolbarItems = new[] { item };
				}
			});

			// The long-lived ToolbarItem must not keep the commands of rebuilt toolbar buttons alive
			await AssertionExtensions.WaitForGC(replacedCommands.ToArray());
			GC.KeepAlive(item);
		}

		[Fact(DisplayName = "ToolbarItem IsEnabled Updates Button After GC")]
		public async Task ToolbarItemIsEnabledUpdatesButtonAfterGC()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Toolbar, ToolbarHandler>()));
			var item = new ToolbarItem { Text = "Item" };
			AppBarButton button = null;

			await InvokeOnMainThreadAsync(() =>
			{
				var toolbar = new Toolbar(new ContentPage()) { ToolbarItems = new[] { item } };
				button = (AppBarButton)CreateHandler<ToolbarHandler>(toolbar).PlatformView.CommandBar.PrimaryCommands[0];
				Assert.True(button.IsEnabled);
			});

			for (int i = 0; i < 3; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			await InvokeOnMainThreadAsync(() =>
			{
				item.IsEnabled = false;
				Assert.False(button.IsEnabled);
				item.IsEnabled = true;
				Assert.True(button.IsEnabled);
			});
		}

		sealed class WindowsTitleIconService : IImageSourceService<IFontImageSource>
		{
			public Task<IImageSourceServiceResult<UI.Xaml.Media.ImageSource>> Result { get; set; }
			public int LoadCount { get; private set; }

			public Task<IImageSourceServiceResult<UI.Xaml.Media.ImageSource>> GetImageSourceAsync(
				IImageSource source, float scale = 1, System.Threading.CancellationToken cancellationToken = default)
			{
				LoadCount++;
				return Result;
			}
		}

		[Fact]
		public async Task TextOnlyToolbarBadgeUsesNativeLabel()
		{
			SetupBuilder();

			var item = new ToolbarItem { Text = "Notes", BadgeText = "3" };
			var navPage = new NavigationPage(new ContentPage { ToolbarItems = { item } });

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var toolbar = (Toolbar)(navPage.Window as IToolbarElement).Toolbar;
				var commandBar = ((MauiToolbar)toolbar.Handler.PlatformView).CommandBar;
				var initialButton = Assert.IsType<AppBarButton>(commandBar.PrimaryCommands[0]);

				Assert.Equal("Notes", initialButton.Label);
				Assert.Null(initialButton.Content);

				// The toolbar can rebuild its AppBarButtons while the page settles, so poll the current button.
				var button = await WaitForTextOnlyToolbarBadge(commandBar, initialButton, 3);
				Assert.Equal("Notes", button.Label);
				Assert.Null(button.Content);

				item.BadgeText = null;
				await AssertionExtensions.AssertEventually(() => button.GetFirstDescendant<InfoBadge>() is null);

				var unloaded = button.OnUnloadedAsync();
				commandBar.PrimaryCommands.RemoveAt(0);
				await unloaded;

				var loaded = button.OnLoadedAsync();
				commandBar.PrimaryCommands.Insert(0, button);
				await loaded;

				Assert.Null(button.GetFirstDescendant<InfoBadge>());
				Assert.Equal("Notes", button.Label);

				item.BadgeText = "7";
				await AssertionExtensions.AssertEventually(() =>
					button.GetFirstDescendant<InfoBadge>() is { Value: 7, ActualWidth: > 0 });
			});
		}

		static async Task<AppBarButton> WaitForTextOnlyToolbarBadge(CommandBar commandBar, AppBarButton initialButton, int expectedValue)
		{
			static bool HasBadge(AppBarButton button, int value) =>
				button.IsLoaded && button.GetFirstDescendant<InfoBadge>() is { ActualWidth: > 0 } badge && badge.Value == value;

			try
			{
				await AssertionExtensions.AssertEventually(() =>
					commandBar.PrimaryCommands.Count > 0 &&
					commandBar.PrimaryCommands[0] is AppBarButton current &&
					HasBadge(current, expectedValue));
			}
			catch (Exception ex)
			{
				static string Describe(AppBarButton button)
				{
					var badge = button.GetFirstDescendant<InfoBadge>();
					return $"IsLoaded={button.IsLoaded}, Label={button.Label}, " +
						$"Badge={(badge is null ? "none" : $"Value={badge.Value}, Visibility={badge.Visibility}, ActualWidth={badge.ActualWidth}, Parent={badge.Parent?.GetType().Name}")}";
				}

				var current = commandBar.PrimaryCommands.Count > 0 ? commandBar.PrimaryCommands[0] as AppBarButton : null;
				throw new XunitException(
					$"Text-only toolbar badge {expectedValue} was not shown. " +
					$"PrimaryCommands={commandBar.PrimaryCommands.Count}, CommandBarLoaded={commandBar.IsLoaded}, " +
					$"InitialButtonIsCurrent={ReferenceEquals(initialButton, current)}; " +
					$"initial: {Describe(initialButton)}; " +
					$"current: {(current is null ? "none" : Describe(current))}. {ex.Message}");
			}

			return (AppBarButton)commandBar.PrimaryCommands[0];
		}

		[Fact(DisplayName = "Toolbar FontImageSource icon is shown with text")]
		public async Task ToolbarFontImageSourceIconIsShownWithText()
		{
			SetupBuilder();

			var toolbarItem = new ToolbarItem()
			{
				Text = "Letter X",
				IconImageSource = new FontImageSource()
				{
					Glyph = "X",
					Color = Microsoft.Maui.Graphics.Colors.Black
				}
			};

			var navPage = new NavigationPage(new ContentPage()
			{
				ToolbarItems =
				{
					toolbarItem
				}
			});

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var toolbar = (Toolbar)(navPage.Window as IToolbarElement).Toolbar;
				var commandBar = ((MauiToolbar)toolbar.Handler.PlatformView).CommandBar;
				var button = Assert.IsType<AppBarButton>(commandBar.PrimaryCommands[0]);
				var icon = Assert.IsType<FontIcon>(button.Icon);

				Assert.Equal("Letter X", button.Label);
				Assert.Equal("X", icon.Glyph);
				Assert.Null(button.Content);
				await AssertionExtensions.AssertEventually(() => icon.ActualWidth > 0 && icon.ActualHeight > 0);

				toolbarItem.IconImageSource = new FontImageSource()
				{
					Glyph = "Z",
					Color = Microsoft.Maui.Graphics.Colors.Black
				};

				await AssertionExtensions.AssertEventually(() =>
					button.Icon is FontIcon { Glyph: "Z" } replacementIcon &&
					replacementIcon.ActualWidth > 0 &&
					replacementIcon.ActualHeight > 0);

				toolbarItem.IconImageSource = ImageSource.FromStream(() =>
					new MemoryStream(Convert.FromBase64String(TestPng)));

				var buttonWithFileImage = Assert.IsType<AppBarButton>(commandBar.PrimaryCommands[0]);
				Assert.Null(buttonWithFileImage.Icon);
				var streamImage = Assert.IsType<Microsoft.UI.Xaml.Controls.Image>(buttonWithFileImage.Content);

				await AssertionExtensions.AssertEventually(() => streamImage.Source is not null);
			});
		}

		[Fact(DisplayName = "Toolbar secondary stream image does not throw with dynamic overflow")]
		public async Task ToolbarSecondaryStreamImageDoesNotThrowWithDynamicOverflow()
		{
			SetupBuilder();

			var page = new ContentPage();
			Microsoft.Maui.Controls.PlatformConfiguration.WindowsSpecific.Page.SetToolbarDynamicOverflowEnabled(page, true);
			page.ToolbarItems.Add(new ToolbarItem
			{
				Text = "Secondary",
				Order = ToolbarItemOrder.Secondary,
				IconImageSource = ImageSource.FromStream(() => new MemoryStream(Convert.FromBase64String(TestPng)))
			});

			var navPage = new NavigationPage(page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), (handler) =>
			{
				var toolbar = (Toolbar)(navPage.Window as IToolbarElement).Toolbar;
				var commandBar = ((MauiToolbar)toolbar.Handler.PlatformView).CommandBar;
				var button = Assert.IsType<AppBarButton>(commandBar.SecondaryCommands[0]);

				Assert.Equal("Secondary", button.Label);
				Assert.Null(button.Icon);
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Toolbar Default Label Position")]
		public async Task ToolbarDefaultLabelPositionWithNoImages()
		{
			SetupBuilder();
			var item1 = new ToolbarItem() { Text = "Toolbar Item 1" };
			var item2 = new ToolbarItem() { Text = "Toolbar Item 2" };

			var navPage = new NavigationPage(new ContentPage()
			{
				ToolbarItems =
				{
					item1,
					item2
				}
			});

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), (handler) =>
			{
				var toolbar = (Toolbar)(navPage.Window as IToolbarElement).Toolbar;
				var platformCommandBar = ((MauiToolbar)toolbar.Handler.PlatformView).CommandBar;
				Assert.True(platformCommandBar.DefaultLabelPosition == CommandBarDefaultLabelPosition.Right);
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Toolbar Default Label Position with Image and Text")]
		public async Task ToolbarDefaultLabelPositionWithTextAndImages()
		{
			SetupBuilder();
			var item1 = new ToolbarItem() { IconImageSource = "red.png" };
			var item2 = new ToolbarItem() { Text = "Toolbar Item 2" };
			var item3 = new ToolbarItem() { Text = "Toolbar Item 2", IconImageSource = "red.png" };

			var navPage = new NavigationPage(new ContentPage()
			{
				ToolbarItems =
				{
					item1,
					item2,
					item3
				}
			});

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), (handler) =>
			{
				var toolbar = (Toolbar)(navPage.Window as IToolbarElement).Toolbar;
				var platformCommandBar = ((MauiToolbar)toolbar.Handler.PlatformView).CommandBar;
				Assert.True(platformCommandBar.DefaultLabelPosition == CommandBarDefaultLabelPosition.Right);
				return Task.CompletedTask;
			});
		}

		[Theory(DisplayName = "Toolbar item image icon uses IconColor only when opted in")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ToolbarItemImageIconUsesIconColorOnlyWhenOptedIn(bool optIn)
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.TintToolbarItemIcons";
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, optIn);

			try
			{
				SetupBuilder();
				var page = new ContentPage()
				{
					ToolbarItems =
					{
						new ToolbarItem() { IconImageSource = "challenges/red.png" }
					}
				};
				NavigationPage.SetIconColor(page, Graphics.Colors.Blue);
				var navPage = new NavigationPage(page);

				await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
				{
					var toolbar = (Toolbar)(navPage.Window as IToolbarElement).Toolbar;
					var commandBar = ((MauiToolbar)toolbar.Handler.PlatformView).CommandBar;
					var button = Assert.IsType<AppBarButton>(commandBar.PrimaryCommands[0]);

					if (!optIn)
					{
						Assert.Null(button.Icon);
						Assert.IsType<UI.Xaml.Controls.Image>(button.Content);
						return;
					}

					var icon = Assert.IsType<BitmapIcon>(button.Icon);
					Assert.True(icon.ShowAsMonochrome);
					var blue = Graphics.Colors.Blue.ToWindowsColor();
					Assert.Equal(blue, Assert.IsType<UI.Xaml.Media.SolidColorBrush>(icon.Foreground).Color);
					await AssertToolbarIconRendersColorAsync(icon, blue);

					// Changing IconColor can rebuild the toolbar commands.
					NavigationPage.SetIconColor(page, Graphics.Colors.Red);
					await AssertionExtensions.AssertEventually(() => commandBar.PrimaryCommands.Count == 1 &&
						commandBar.PrimaryCommands[0] is AppBarButton { Icon: BitmapIcon updated } &&
						updated.Foreground is UI.Xaml.Media.SolidColorBrush brush &&
						brush.Color == Graphics.Colors.Red.ToWindowsColor(),
						message: "The current toolbar command did not pick up the red tint.");

					NavigationPage.SetIconColor(page, null);
					await AssertionExtensions.AssertEventually(() => commandBar.PrimaryCommands.Count == 1 &&
						commandBar.PrimaryCommands[0] is AppBarButton { Icon: null, Content: UI.Xaml.Controls.Image },
						message: "The current toolbar command did not restore the untinted image.");
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		static Task AssertToolbarIconRendersColorAsync(BitmapIcon icon, global::Windows.UI.Color color)
		{
			var bitmap = new RenderTargetBitmap();
			return AssertHelpers.AssertEventually(async () =>
			{
				if (icon.ActualWidth == 0 || icon.ActualHeight == 0 || icon.XamlRoot is null)
					return false;

				await bitmap.RenderAsync(icon);
				var pixels = (await bitmap.GetPixelsAsync()).ToArray();
				for (int i = 0; i < pixels.Length; i += 4)
				{
					if (pixels[i] == color.B && pixels[i + 1] == color.G &&
						pixels[i + 2] == color.R && pixels[i + 3] == color.A)
						return true;
				}

				return false;
			}, timeout: 5000, message: "The package image did not render in the toolbar icon color.");
		}

		[Theory(DisplayName = "Tinting a Windows overflow file icon preserves its package asset")]
		[InlineData("ToolbarAssets/toolbar_icon.png", "ToolbarAssets/toolbar_icon.png")]
		[InlineData("challenges/red.png", "red.png")]
		public async Task OverflowFileIconKeepsPackageAssetWhenTintChanges(string filename, string packagePath)
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.TintToolbarItemIcons";
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, true);

			try
			{
				SetupBuilder();
				var page = new ContentPage();
				Microsoft.Maui.Controls.PlatformConfiguration.WindowsSpecific.Page.SetToolbarDynamicOverflowEnabled(page, true);
				page.ToolbarItems.Add(new ToolbarItem { Text = "Secondary", Order = ToolbarItemOrder.Secondary, IconImageSource = filename });
				NavigationPage.SetIconColor(page, Graphics.Colors.Blue);
				var navPage = new NavigationPage(page);

				await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async handler =>
				{
					var toolbar = (Toolbar)((IToolbarElement)navPage.Window).Toolbar;
					var commandBar = ((MauiToolbar)toolbar.Handler.PlatformView).CommandBar;
					Assert.True(commandBar.IsDynamicOverflowEnabled);
					var expected = new Uri("ms-appx:///" + packagePath);

					var icon = Assert.IsType<BitmapIcon>(Assert.IsType<AppBarButton>(commandBar.SecondaryCommands[0]).Icon);
					Assert.Equal(expected, icon.UriSource);
					var blue = Graphics.Colors.Blue.ToWindowsColor();
					Assert.Equal(blue, Assert.IsType<UI.Xaml.Media.SolidColorBrush>(icon.Foreground).Color);
					commandBar.IsOpen = true;
					try
					{
						await AssertToolbarIconRendersColorAsync(icon, blue);
					}
					finally
					{
						commandBar.IsOpen = false;
					}

					NavigationPage.SetIconColor(page, null);
					icon = Assert.IsType<BitmapIcon>(Assert.IsType<AppBarButton>(commandBar.SecondaryCommands[0]).Icon);
					Assert.Equal(expected, icon.UriSource);
					Assert.Same(UI.Xaml.DependencyProperty.UnsetValue, icon.ReadLocalValue(IconElement.ForegroundProperty));
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		[Fact(DisplayName = "A primary toolbar file icon still uses the registered image service when tint is enabled")]
		public async Task PrimaryFileIconKeepsRegisteredImageServiceWithTint()
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.TintToolbarItemIcons";
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, true);

			try
			{
				EnsureHandlerCreated(builder =>
				{
					builder.ConfigureImageSources(services =>
						services.AddService<IFileImageSource>(static _ => new ToolbarFileImageSourceService()));
					builder.ConfigureMauiHandlers(handlers =>
					{
						handlers.AddHandler<Toolbar, ToolbarHandler>();
						RegisterNavigationPageHandler(handlers);
					});
				});
				var page = new ContentPage();
				page.ToolbarItems.Add(new ToolbarItem { IconImageSource = "custom-toolbar-image.png" });
				NavigationPage.SetIconColor(page, Graphics.Colors.Blue);
				var navPage = new NavigationPage(page);

				await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async handler =>
				{
					var toolbar = (Toolbar)((IToolbarElement)navPage.Window).Toolbar;
					var commandBar = ((MauiToolbar)toolbar.Handler.PlatformView).CommandBar;
					var button = Assert.IsType<AppBarButton>(commandBar.PrimaryCommands[0]);
					var image = Assert.IsType<UI.Xaml.Controls.Image>(button.Content);
					await AssertHelpers.AssertEventually(() => image.Source is BitmapImage { PixelWidth: 1 }, timeout: 5000,
						message: "The primary toolbar icon did not decode the image from the registered service.");
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		[Fact]
		public void OverflowIconLookupStaysInsideAppPackage()
		{
			var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
			File.WriteAllBytes(path, []);

			try
			{
				var filename = "./" + path.Replace('\\', '/');
				Assert.False(Path.IsPathRooted(filename));

				var uri = FileImageSourceService.GetAppPackageUriForOverflow(filename, new Uri("ms-appx:///" + filename));

				Assert.Equal(FileImageSourceService.GetAppPackageUri(filename), uri);
			}
			finally
			{
				File.Delete(path);
			}
		}

		sealed class ToolbarFileImageSourceService : FileImageSourceService
		{
			public override async Task<IImageSourceServiceResult<UI.Xaml.Media.ImageSource>> GetImageSourceAsync(
				IImageSource imageSource, float scale = 1, CancellationToken cancellationToken = default)
			{
				using var stream = new MemoryStream(Convert.FromBase64String(TestPng));
				using var randomAccessStream = stream.AsRandomAccessStream();
				var image = new BitmapImage();
				await image.SetSourceAsync(randomAccessStream);
				return new ImageSourceServiceResult(image);
			}
		}

		[Fact(DisplayName = "Rooted toolbar item image loads with icon tint enabled")]
		public async Task RootedToolbarItemImageLoadsWithIconTintEnabled()
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.TintToolbarItemIcons";
			AppContext.TryGetSwitch(switchName, out var previous);
			var path = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}.png");
			AppContext.SetSwitch(switchName, true);

			try
			{
				await File.WriteAllBytesAsync(path, Convert.FromBase64String(TestPng));
				SetupBuilder();
				var page = new ContentPage();
				page.ToolbarItems.Add(new ToolbarItem { IconImageSource = path });
				NavigationPage.SetIconColor(page, Graphics.Colors.Blue);
				var navPage = new NavigationPage(page);

				await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async handler =>
				{
					var toolbar = (Toolbar)((IToolbarElement)navPage.Window).Toolbar;
					var commandBar = ((MauiToolbar)toolbar.Handler.PlatformView).CommandBar;
					var button = Assert.IsType<AppBarButton>(commandBar.PrimaryCommands[0]);
					var image = Assert.IsType<UI.Xaml.Controls.Image>(button.Content);
					await AssertHelpers.AssertEventually(() => image.Source is BitmapImage { PixelWidth: 1 }, timeout: 5000,
						message: "The rooted toolbar image did not decode from disk.");
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
				File.Delete(path);
			}
		}

		[Fact(DisplayName = "Toolbar Default Label Position With Images")]
		public async Task ToolbarDefaultLabelPositionOnlyImages()
		{
			SetupBuilder();
			var item1 = new ToolbarItem() { IconImageSource = "red.png" };
			var item2 = new ToolbarItem() { IconImageSource = "red.png" };

			var navPage = new NavigationPage(new ContentPage()
			{
				ToolbarItems =
				{
					item1,
					item2
				}
			});

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), (handler) =>
			{
				var toolbar = (Toolbar)(navPage.Window as IToolbarElement).Toolbar;
				var platformCommandBar = ((MauiToolbar)toolbar.Handler.PlatformView).CommandBar;
				Assert.True(platformCommandBar.DefaultLabelPosition == CommandBarDefaultLabelPosition.Collapsed);
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Toolbar Default Label Position Add Text to Images")]
		public async Task ToolbarDefaultLabelPositionAddText()
		{
			SetupBuilder();

			var item1 = new ToolbarItem() { IconImageSource = "red.png" };
			var item2 = new ToolbarItem() { IconImageSource = "red.png" };

			var navPage = new NavigationPage(new ContentPage()
			{
				ToolbarItems =
				{
					item1,
					item2
				}
			});

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), (handler) =>
			{
				navPage.CurrentPage.ToolbarItems[0].Text = "Toolbar Item 1";

				var toolbar = (Toolbar)(navPage.Window as IToolbarElement).Toolbar;
				var platformCommandBar = ((MauiToolbar)toolbar.Handler.PlatformView).CommandBar;
				Assert.True(platformCommandBar.DefaultLabelPosition == CommandBarDefaultLabelPosition.Right);
				return Task.CompletedTask;
			});
		}
	}
}
