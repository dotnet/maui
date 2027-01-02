using System;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ShellSharedPageLeakTests : ShellTestBase
	{
		class SharedPage : ContentPage
		{
		}

		class CountedPageA : ContentPage
		{
			public static int Created;
			public CountedPageA() => Created++;
		}

		class CountedPageB : ContentPage
		{
		}

		[Fact]
		public void DestroyedWindowReleasesShellWhenPageIsSharedAcrossWindows()
		{
			var services = new ServiceCollection();
			services.AddSingleton<SharedPage>();
			var provider = services.BuildServiceProvider();
			var page = provider.GetRequiredService<SharedPage>();

			CreateAndDestroyWindow(provider, page, out var shellRef, out var windowRef);

			var second = CreateWindowWithSharedPage(provider, out var secondShell);
			((IWindow)second).Created();
			Assert.Same(page, GetShellPage(secondShell));

			AssertCollected(shellRef);
			AssertCollected(windowRef);
			GC.KeepAlive(second);
			GC.KeepAlive(page);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void CreateAndDestroyWindow(IServiceProvider provider, Page page, out WeakReference shellRef, out WeakReference windowRef)
		{
			var window = CreateWindowWithSharedPage(provider, out var shell);
			((IWindow)window).Created();
			Assert.Same(page, GetShellPage(shell));
			shellRef = new WeakReference(shell);
			windowRef = new WeakReference(window);
			((IWindow)window).Destroying();
		}

		[Fact]
		public void PageIsReusedWhenSwitchingTabsAndBackInSingleWindow()
		{
			CountedPageA.Created = 0;
			var services = new ServiceCollection();
			services.AddTransient<CountedPageA>();
			services.AddTransient<CountedPageB>();
			var provider = services.BuildServiceProvider();

			var handler = CreateHandler(provider);
			var shell = new Shell();
			var tabBar = new TabBar();
			tabBar.Items.Add(new ShellContent { ContentTemplate = new DataTemplate(typeof(CountedPageA)) });
			tabBar.Items.Add(new ShellContent { ContentTemplate = new DataTemplate(typeof(CountedPageB)) });
			shell.Items.Add(tabBar);
			var window = new Window(shell);
			shell.Handler = handler;
			handler.ClearReceivedCalls();
			((IWindow)window).Created();

			var first = GetShellPage(shell);
			var item = shell.CurrentItem;
			item.CurrentItem = item.Items[1];
			GetShellPage(shell);
			item.CurrentItem = item.Items[0];
			var again = GetShellPage(shell);

			Assert.True(ReferenceEquals(first, again), $"created={CountedPageA.Created}");
			Assert.Equal(1, CountedPageA.Created);
		}

		[Fact]
		public void RepeatedDestroyAndCreateDoesNotDuplicateCurrentPageSubscriptions()
		{
			var services = new ServiceCollection();
			services.AddSingleton<SharedPage>();
			var provider = services.BuildServiceProvider();
			var page = provider.GetRequiredService<SharedPage>();

			var window = CreateWindowWithSharedPage(provider, out var shell);
			GetShellPage(shell);
			((IWindow)window).Created();
			var afterFirst = CountHandlersOwnedBy(page, shell);

			for (int i = 0; i < 3; i++)
			{
				((IWindow)window).Destroying();
				((IWindow)window).Created();
			}

			var afterRepeated = CountHandlersOwnedBy(page, shell);

			Assert.True(afterFirst > 0);
			Assert.Equal(afterFirst, afterRepeated);

			((IWindow)window).Destroying();
			Assert.Equal(0, CountHandlersOwnedBy(page, shell));

			((IWindow)window).Created();
			Assert.Equal(afterFirst, CountHandlersOwnedBy(page, shell));
		}

		[Fact]
		public void ReplacingWindowRootMovesCurrentPageTrackingOffAndBackOntoShell()
		{
			var page = new ContentPage();
			var shell = new Shell();
			shell.Items.Add(new ShellContent { Content = page });
			var window = new Window(shell);
			((IWindow)window).Created();

			var itemHandler = Substitute.For<IViewHandler>();
			shell.CurrentItem.Handler = itemHandler;
			itemHandler.ClearReceivedCalls();
			Shell.SetTabBarIsVisible(page, false);
			itemHandler.Received().UpdateValue(Shell.TabBarIsVisibleProperty.PropertyName);

			window.Page = new ContentPage();
			Assert.Equal(0, CountHandlersOwnedBy(page, shell));
			Shell.SetTabBarIsVisible(page, true);

			window.Page = shell;
			Assert.Same(page, shell.CurrentPage);
			itemHandler.ClearReceivedCalls();
			Shell.SetTabBarIsVisible(page, false);
			itemHandler.Received().UpdateValue(Shell.TabBarIsVisibleProperty.PropertyName);
		}

		[Fact]
		public void ReplacingTemplatedServicePageWithExplicitContentKeepsNewCurrentPage()
		{
			var services = new ServiceCollection();
			services.AddSingleton<SharedPage>();
			using var provider = services.BuildServiceProvider();
			var window = CreateWindowWithSharedPage(provider, out var shell);
			var oldPage = GetShellPage(shell);
			var content = shell.CurrentItem.CurrentItem.CurrentItem;
			var replacement = new ContentPage();

			content.ContentTemplate = null;
			content.Content = replacement;

			Assert.Null(oldPage.Parent);
			Assert.Same(content, replacement.Parent);
			Assert.Same(replacement, shell.CurrentPage);
			GC.KeepAlive(window);
		}

		[Fact]
		public void ShellHandlerChangeAfterWindowDestroyDoesNotRestoreToolbarTracking()
		{
			var services = new ServiceCollection();
			services.AddSingleton<SharedPage>();
			using var provider = services.BuildServiceProvider();
			var window = CreateWindowWithSharedPage(provider, out var shell);
			var page = GetShellPage(shell);
			var toolbar = Assert.IsType<ShellToolbar>(shell.Toolbar);
			var toolbarItem = new ToolbarItem { Text = "Shared" };
			page.ToolbarItems.Add(toolbarItem);
			((IWindow)window).Created();
			Assert.Same(page, toolbar.CurrentPage);
			Assert.Contains(toolbarItem, toolbar.ToolbarItems);

			((IWindow)window).Destroying();
			shell.Handler = null;

			Assert.Same(page, shell.CurrentPage);
			Assert.Null(toolbar.CurrentPage);
			Assert.Empty(toolbar.ToolbarItems);
			Assert.Equal(0, CountHandlersOwnedBy(page, toolbar));

			shell.Handler = CreateHandler(provider);
			((IWindow)window).Created();
			Assert.Same(page, toolbar.CurrentPage);
			Assert.Contains(toolbarItem, toolbar.ToolbarItems);
		}

		[Fact]
		public void TransferringBusyPageRaisesDisappearingInFirstWindow()
		{
			var services = new ServiceCollection();
			services.AddSingleton<SharedPage>();
			using var provider = services.BuildServiceProvider();
			var page = provider.GetRequiredService<SharedPage>();
			var appeared = false;
			page.Appearing += (_, _) => appeared = true;
			var first = CreateWindowWithSharedPage(provider, out var firstShell);
			var second = CreateWindowWithSharedPage(provider, out var secondShell);
			var app = new Application();
			app.AddWindow(first);
			app.AddWindow(second);
			((IWindow)first).Created();
			((IWindow)second).Created();
			Assert.Same(page, GetShellPage(firstShell));
			page.SendAppearing();
			Assert.True(appeared);
			page.IsBusy = true;
			var disappearing = 0;
			page.Disappearing += (_, _) =>
			{
				Assert.Same(first, page.Window);
				disappearing++;
			};

			Assert.Same(page, GetShellPage(secondShell));
			Assert.Equal(1, disappearing);
			Assert.Null(firstShell.CurrentPage);
			Assert.Same(second, page.Window);
		}

		[Fact]
		public void SwitchingTabsAfterPageTransferUntracksSharedPage()
		{
			var services = new ServiceCollection();
			services.AddSingleton<SharedPage>();
			using var provider = services.BuildServiceProvider();
			var first = CreateWindowWithSharedPage(provider, out var firstShell);
			var second = CreateWindowWithSharedPage(provider, out var secondShell);
			var tabBar = firstShell.CurrentItem;
			var nextPage = new ContentPage();
			tabBar.Items.Add(new ShellContent { Content = nextPage });
			((IWindow)first).Created();
			((IWindow)second).Created();
			var sharedPage = GetShellPage(firstShell);
			var tracker = new ToolbarTracker { Target = firstShell };
			var changes = 0;
			tracker.CollectionChanged += (_, _) => changes++;

			sharedPage.ToolbarItems.Add(new ToolbarItem());
			Assert.Equal(1, changes);
			Assert.Same(sharedPage, GetShellPage(secondShell));
			Assert.Null(firstShell.CurrentPage);

			tabBar.CurrentItem = tabBar.Items[1];
			Assert.Same(nextPage, firstShell.CurrentPage);
			changes = 0;
			sharedPage.ToolbarItems.Add(new ToolbarItem());
			Assert.Equal(0, changes);
			nextPage.ToolbarItems.Add(new ToolbarItem());
			Assert.Equal(1, changes);
		}

		[Fact]
		public void PageSharedByTwoLiveWindowsKeepsWorkingAfterOneIsDestroyed()
		{
			var services = new ServiceCollection();
			services.AddSingleton<SharedPage>();
			var provider = services.BuildServiceProvider();
			var page = provider.GetRequiredService<SharedPage>();

			var first = CreateWindowWithSharedPage(provider, out var firstShell);
			var second = CreateWindowWithSharedPage(provider, out var secondShell);
			((IWindow)first).Created();
			((IWindow)second).Created();

			Assert.Same(page, GetShellPage(firstShell));
			Assert.Same(page, GetShellPage(secondShell));
			var firstContent = firstShell.CurrentItem.CurrentItem.CurrentItem;
			var secondContent = secondShell.CurrentItem.CurrentItem.CurrentItem;
			Assert.Null(firstShell.CurrentPage);
			Assert.Null(firstShell.CurrentItem.CurrentItem.DisplayedPage);
			Assert.DoesNotContain(page, firstContent.LogicalChildrenInternal);
			Assert.Same(secondContent, page.Parent);
			Assert.Same(page, secondShell.CurrentPage);
			var pageHandler = CreateHandler(provider);
			page.Handler = pageHandler;
			var secondHandlers = CountHandlersOwnedBy(page, secondShell);
			Assert.True(secondHandlers > 0);

			((IWindow)first).Destroying();
			// Windows disconnects the closed root's visual tree during Destroying.
			firstShell.DisconnectHandlers();

			Assert.Equal(0, CountHandlersOwnedBy(page, firstShell));
			Assert.Equal(secondHandlers, CountHandlersOwnedBy(page, secondShell));
			pageHandler.DidNotReceive().DisconnectHandler();
			Assert.Same(page, secondShell.CurrentPage);

			page.Title = "Updated";
			Assert.Equal("Updated", page.Title);
		}

		static int CountHandlersOwnedBy(BindableObject source, object owner)
		{
			var field = typeof(BindableObject).GetField(nameof(BindableObject.PropertyChanged), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			var handler = (Delegate)field?.GetValue(source);
			return handler is null ? 0 : handler.GetInvocationList().Count(d => ReferenceEquals(d.Target, owner));
		}

		static IViewHandler CreateHandler(IServiceProvider services)
		{
			var mauiContext = Substitute.For<IMauiContext>();
			mauiContext.Services.Returns(services);
			var handler = Substitute.For<IViewHandler>();
			handler.MauiContext.Returns(mauiContext);
			return handler;
		}

		static Page GetShellPage(Shell shell) =>
			((IShellContentController)shell.CurrentItem.CurrentItem.CurrentItem).GetOrCreateContent();

		static Window CreateWindowWithSharedPage(IServiceProvider services, out Shell shell)
		{
			var mauiContext = Substitute.For<IMauiContext>();
			mauiContext.Services.Returns(services);
			var handler = Substitute.For<IViewHandler>();
			handler.MauiContext.Returns(mauiContext);

			shell = new Shell();
			shell.Items.Add(new ShellContent { ContentTemplate = new DataTemplate(typeof(SharedPage)) });
			var window = new Window(shell);
			shell.Handler = handler;
			handler.ClearReceivedCalls();
			return window;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void AssertCollected(WeakReference reference)
		{
			for (int i = 0; i < 5 && reference.IsAlive; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			Assert.False(reference.IsAlive);
		}
	}
}
