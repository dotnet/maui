#if IOS || MACCATALYST
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Compatibility.Platform.iOS;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ToolbarTests
	{
		bool NativeToolbarGroupsMatch(IElementHandler handler, string firstTitle, string secondTitle, bool split)
		{
			var children = GetNativeOverflowMenu(handler)?.Children;

			if (split)
			{
				return children is [UIMenu firstSection, UIMenu secondSection] &&
					firstSection.Options.HasFlag(UIMenuOptions.DisplayInline) &&
					secondSection.Options.HasFlag(UIMenuOptions.DisplayInline) &&
					firstSection.Children is [UIAction first] && first.Title == firstTitle &&
					secondSection.Children is [UIAction second] && second.Title == secondTitle;
			}

			if (children is [UIMenu section] && section.Options.HasFlag(UIMenuOptions.DisplayInline))
				children = section.Children;

			return children is [UIAction firstAction, UIAction secondAction] &&
				firstAction.Title == firstTitle && secondAction.Title == secondTitle;
		}

		UIMenu GetNativeOverflowMenu(IElementHandler handler)
		{
			var buttons = GetPlatformToolbar(handler)?.TopItem?.RightBarButtonItems;
			var overflow = buttons?.SingleOrDefault(item => item.AccessibilityIdentifier == "SecondaryToolbarMenuButton");
			return (overflow?.CustomView as UIButton)?.Menu ?? overflow?.Menu;
		}

		string DescribeNativeOverflow(IElementHandler handler) =>
			GetNativeOverflowMenu(handler) is { } menu ? DescribeElement(menu) : "menu unavailable";

		static string DescribeElement(UIMenuElement element) => element switch
		{
			UIMenu menu => $"section ({menu.Options}) [{string.Join(", ", menu.Children.Select(DescribeElement))}]",
			UIAction action => $"action '{action.Title}'",
			_ => element.GetType().Name
		};

		object[] GetNativeOverflowIdentity(IElementHandler handler) => [GetNativeOverflowMenu(handler)];

		[Theory]
		[InlineData(false, ToolbarItemOrder.Primary, "VisibilityAction")]
		[InlineData(false, ToolbarItemOrder.Secondary, "SecondaryToolbarMenuButton")]
		[InlineData(true, ToolbarItemOrder.Primary, "VisibilityAction")]
		[InlineData(true, ToolbarItemOrder.Secondary, "SecondaryToolbarMenuButton")]
		public async Task BoundToolbarItemVisibilityUpdatesNativeBar(bool useShell, ToolbarItemOrder order, string expectedId)
		{
			SetupBuilder();
			var source = new Switch();
			var item = new ToolbarItem { Text = "Visibility action", AutomationId = "VisibilityAction", Order = order };
			item.SetBinding(ToolbarItem.IsVisibleProperty, nameof(Switch.IsToggled));
			var page = new ContentPage { Title = "Toolbar visibility", BindingContext = source, ToolbarItems = { item } };
			Page rootPage = useShell
				? new Shell { CurrentItem = page, FlyoutBehavior = FlyoutBehavior.Disabled }
				: new NavigationPage(page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(rootPage), async handler =>
			{
				await OnLoadedAsync(page);
				var navigationItem = GetPlatformToolbar(handler).TopItem;
				bool IsActionShown() =>
					navigationItem.RightBarButtonItems is [var button] && button.AccessibilityIdentifier == expectedId;
				bool IsToolbarEmpty() => navigationItem.RightBarButtonItems is null or [];

				await AssertEventually(IsToolbarEmpty);
				source.IsToggled = true;
				await AssertEventually(IsActionShown);
				source.IsToggled = false;
				await AssertEventually(IsToolbarEmpty);
				source.IsToggled = true;
				await AssertEventually(IsActionShown);
			});
		}

		[Theory(DisplayName = "Navigation and Shell Toolbar Items Use Platform Metadata")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NavigationAndShellToolbarItemsUsePlatformMetadata(bool useShell)
		{
			SetupBuilder();
			var toolbarItem = new ToolbarItem
			{
				AutomationId = "DuoToolbarItem",
				IconImageSource = "red.png",
				Text = "Toolbar Item"
			};
			var page = new ContentPage
			{
				ToolbarItems =
				{
					toolbarItem
				}
			};
			Page rootPage = useShell
				? new Shell { CurrentItem = page, FlyoutBehavior = FlyoutBehavior.Disabled }
				: new NavigationPage(page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(rootPage), async handler =>
			{
				await OnLoadedAsync(page);
				var navigationItem = GetPlatformToolbar(handler).TopItem;
				var nativeItem = Assert.Single(navigationItem.RightBarButtonItems);

				await AssertEventually(() => nativeItem.Image is not null);
				Assert.Equal(
					OperatingSystem.IsIOSVersionAtLeast(27, 1) && !OperatingSystem.IsMacCatalyst()
						? toolbarItem.Text
						: null,
					nativeItem.Title);
				Assert.Equal(toolbarItem.AutomationId, nativeItem.AccessibilityIdentifier);
			});
		}

		[Theory(DisplayName = "Primary Toolbar Item Metadata Follows Version Policy")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task PrimaryToolbarItemMetadataFollowsVersionPolicy(bool useTitleAndImage)
		{
			SetupBuilder();
			var toolbarItem = new ToolbarItem
			{
				AutomationId = "DuoToolbarItem",
				IconImageSource = "red.png",
				IsEnabled = true,
				Text = "Toolbar Item"
			};
			var page = new ContentPage
			{
				ToolbarItems =
				{
					toolbarItem
				}
			};

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), async _ =>
			{
				using var nativeItem = toolbarItem.ToUIBarButtonItem(false, false, useTitleAndImage);

				await AssertEventually(() => nativeItem.Image is not null);
				Assert.Equal(useTitleAndImage ? toolbarItem.Text : null, nativeItem.Title);
				Assert.Equal(UIBarButtonItemStyle.Plain, nativeItem.Style);
				Assert.True(nativeItem.Enabled);
				Assert.Equal(toolbarItem.AutomationId, nativeItem.AccessibilityIdentifier);
				Assert.Equal(toolbarItem.Text, nativeItem.AccessibilityLabel);

				toolbarItem.Text = "Updated";
				toolbarItem.IsEnabled = false;

				Assert.Equal(useTitleAndImage ? toolbarItem.Text : null, nativeItem.Title);
				Assert.False(nativeItem.Enabled);

				toolbarItem.IconImageSource = null;

				Assert.Null(nativeItem.Image);
				Assert.Equal(toolbarItem.Text, nativeItem.Title);
			});
		}

		[Fact(DisplayName = "Legacy Toolbar Item Keeps Text When Icon Load Fails")]
		public async Task LegacyToolbarItemKeepsTextWhenIconLoadFails()
		{
			SetupBuilder();
			var imageSource = new ControlledToolbarImageSource();
			var toolbarItem = new ToolbarItem
			{
				Text = "Toolbar Item"
			};
			var page = new ContentPage
			{
				ToolbarItems =
				{
					toolbarItem
				}
			};

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), async _ =>
			{
				using var nativeItem = toolbarItem.ToUIBarButtonItem(false, false, false);
				Assert.Equal(toolbarItem.Text, nativeItem.Title);

				toolbarItem.IconImageSource = imageSource;
				await imageSource.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
				imageSource.Complete(null);

				await AssertEventually(() => imageSource.Disposed.Task.IsCompleted);
				Assert.Equal(toolbarItem.Text, nativeItem.Title);
				Assert.Null(nativeItem.Image);
			});
		}

		[Fact(DisplayName = "Primary Toolbar Item Ignores Stale Image Loads")]
		public async Task PrimaryToolbarItemIgnoresStaleImageLoads()
		{
			SetupBuilder();
			var firstSource = new ControlledToolbarImageSource();
			var secondSource = new ControlledToolbarImageSource();
			var toolbarItem = new ToolbarItem
			{
				IconImageSource = firstSource,
				Text = "Toolbar Item"
			};
			var page = new ContentPage
			{
				ToolbarItems =
				{
					toolbarItem
				}
			};

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), async _ =>
			{
				using var nativeItem = toolbarItem.ToUIBarButtonItem(false, false, true);
				await firstSource.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

				toolbarItem.IconImageSource = secondSource;
				await secondSource.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

				var secondImage = new UIImage();
				secondSource.Complete(secondImage);
				await AssertEventually(() => ReferenceEquals(secondImage, nativeItem.Image));

				var firstImage = new UIImage();
				firstSource.Complete(firstImage);
				await firstSource.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Same(secondImage, nativeItem.Image);
			});

			await secondSource.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}

		[Fact(DisplayName = "Disposed Primary Toolbar Item Releases Late Image")]
		public async Task DisposedPrimaryToolbarItemReleasesLateImage()
		{
			SetupBuilder();
			var imageSource = new ControlledToolbarImageSource();
			var toolbarItem = new ToolbarItem
			{
				IconImageSource = imageSource,
				Text = "Toolbar Item"
			};
			var page = new ContentPage
			{
				ToolbarItems =
				{
					toolbarItem
				}
			};

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), async _ =>
			{
				var nativeItem = toolbarItem.ToUIBarButtonItem(false, false, true);
				await imageSource.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
				nativeItem.Dispose();

				imageSource.Complete(new UIImage());
				await imageSource.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(5));
			});
		}

		[Theory(DisplayName = "Navigation and Shell Secondary Toolbar Items Keep Menu Metadata")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NavigationAndShellSecondaryToolbarItemsKeepMenuMetadata(bool useShell)
		{
			SetupBuilder();
			var toolbarItem = new ToolbarItem
			{
				AutomationId = "SecondaryDuoToolbarItem",
				IconImageSource = "red.png",
				IsEnabled = true,
				Order = ToolbarItemOrder.Secondary,
				Text = "Secondary Item"
			};
			var page = new ContentPage
			{
				ToolbarItems =
				{
					toolbarItem
				}
			};
			Page rootPage = useShell
				? new Shell { CurrentItem = page, FlyoutBehavior = FlyoutBehavior.Disabled }
				: new NavigationPage(page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(rootPage), async handler =>
			{
				await OnLoadedAsync(page);
				var navigationItem = GetPlatformToolbar(handler).TopItem;
				var action = GetSecondaryAction();

				Assert.Equal(toolbarItem.Text, action.Title);
				Assert.NotNull(action.Image);
				Assert.Equal(toolbarItem.AutomationId, action.AccessibilityIdentifier);
				Assert.False(action.Attributes.HasFlag(UIMenuElementAttributes.Disabled));

				toolbarItem.Text = "Updated";
				toolbarItem.IconImageSource = null;
				toolbarItem.IsEnabled = false;

				await AssertEventually(() =>
				{
					action = GetSecondaryAction();
					return action.Title == toolbarItem.Text &&
						action.Image is null &&
						action.Attributes.HasFlag(UIMenuElementAttributes.Disabled);
				});

				Assert.Equal(toolbarItem.Text, action.Title);
				Assert.Null(action.Image);
				Assert.True(action.Attributes.HasFlag(UIMenuElementAttributes.Disabled));

				UIAction GetSecondaryAction()
				{
					var menuButton = Assert.Single(navigationItem.RightBarButtonItems);
					var menu = useShell
						? Assert.IsType<UIButton>(menuButton.CustomView).Menu
						: menuButton.Menu;

					Assert.NotNull(menu);
					return Assert.IsType<UIAction>(Assert.Single(menu.Children));
				}
			});
		}

		interface IControlledToolbarImageSource : IImageSource
		{
		}

		sealed class ControlledToolbarImageSource : ImageSource, IControlledToolbarImageSource
		{
			readonly TaskCompletionSource<IImageSourceServiceResult<UIImage>> _completion =
				new(TaskCreationOptions.RunContinuationsAsynchronously);

			public TaskCompletionSource<bool> Disposed { get; } =
				new(TaskCreationOptions.RunContinuationsAsynchronously);

			public TaskCompletionSource<bool> Started { get; } =
				new(TaskCreationOptions.RunContinuationsAsynchronously);

			public Task<IImageSourceServiceResult<UIImage>> Result => _completion.Task;

			public void Complete(UIImage image)
			{
				_completion.TrySetResult(new ImageSourceServiceResult(image, () => Disposed.TrySetResult(true)));
			}
		}

		sealed class ControlledToolbarImageSourceService : IImageSourceService<IControlledToolbarImageSource>
		{
			public Task<IImageSourceServiceResult<UIImage>> GetImageAsync(
				IImageSource imageSource,
				float scale = 1,
				CancellationToken cancellationToken = default) =>
				GetImageAsync((IControlledToolbarImageSource)imageSource, scale, cancellationToken);

			public Task<IImageSourceServiceResult<UIImage>> GetImageAsync(
				IControlledToolbarImageSource imageSource,
				float scale = 1,
				CancellationToken cancellationToken = default)
			{
				var source = Assert.IsType<ControlledToolbarImageSource>(imageSource);
				source.Started.TrySetResult(true);
				return source.Result;
			}
		}

		[Fact(DisplayName = "Empty BadgeText Updates To Indicator Badge")]
		public Task EmptyBadgeTextUpdatesToIndicatorBadge()
		{
			if (!IsBarButtonItemBadgeSupported())
				return Task.CompletedTask;

			return InvokeOnMainThreadAsync(() =>
			{
				var item = new ToolbarItem
				{
					Text = "Badge",
					BadgeText = "3"
				};

				using var barButtonItem = item.ToUIBarButtonItem(forceName: true, forcePrimary: true);

				item.BadgeText = string.Empty;

#pragma warning disable CA1416 // Validate platform compatibility
				Assert.NotNull(barButtonItem.Badge);
				Assert.Null(barButtonItem.Badge.StringValue);
#pragma warning restore CA1416
			});
		}

		static bool IsBarButtonItemBadgeSupported()
		{
#if IOS
			return OperatingSystem.IsIOSVersionAtLeast(26);
#elif MACCATALYST
			return OperatingSystem.IsMacCatalystVersionAtLeast(26);
#else
			return false;
#endif
		}
	}

	[Category(TestCategory.Toolbar)]
	[Trait(RendererHandlerVariant.NavigationViewVariantTraitName, RendererHandlerVariant.NavigationRenderer)]
	public class ToolbarNavigationRendererTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task UpdatingSecondaryToolbarItemDoesNotRestoreHiddenItem()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<Toolbar, ToolbarHandler>();
				handlers.AddHandler<NavigationPage, NavigationRenderer>();
				handlers.AddHandler<Page, PageHandler>();
				handlers.AddHandler<Window, WindowHandlerStub>();
			}));

			var itemToHide = new ToolbarItem { Text = "Hide me", Order = ToolbarItemOrder.Secondary };
			var visibleItem = new ToolbarItem { Text = "Keep me", Order = ToolbarItemOrder.Secondary };
			var page = new ContentPage { ToolbarItems = { itemToHide, visibleItem } };
			var navigationPage = new NavigationPage(page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigationPage), async _ =>
			{
				await OnLoadedAsync(page);
				var renderer = Assert.IsType<NavigationRenderer>(navigationPage.Handler);
				UIMenuElement[] GetMenuChildren() =>
					renderer.NavigationBar.TopItem?.RightBarButtonItems is [var button] ? button.Menu?.Children : null;

				await AssertEventually(() => GetMenuChildren() is { Length: 2 });
				var initialChildren = GetMenuChildren();
				Assert.Contains(initialChildren, child => child is UIAction action && action.Title == itemToHide.Text);
				Assert.Contains(initialChildren, child => child is UIAction action && action.Title == visibleItem.Text);

				itemToHide.IsVisible = false;
				await AssertEventually(() => GetMenuChildren() is [UIAction action] && action.Title == visibleItem.Text);

				visibleItem.Text = "Updated";
				await AssertEventually(() => GetMenuChildren() is { } children &&
					Array.Exists(children, child => child is UIAction action && action.Title == visibleItem.Text));

				var remainingAction = Assert.IsType<UIAction>(Assert.Single(GetMenuChildren()));
				Assert.Equal(visibleItem.Text, remainingAction.Title);
			});
		}
	}
}
#endif
