using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation.Collections;
using Xunit;
using NativeAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WAppBarButton = Microsoft.UI.Xaml.Controls.AppBarButton;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WNavigationViewItem = Microsoft.UI.Xaml.Controls.NavigationViewItem;
using WWindow = Microsoft.UI.Xaml.Window;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ControlsHandlerTestBase
	{
		[DllImport("user32.dll", ExactSpelling = true)]
		[return: MarshalAs(UnmanagedType.Bool)]
		static unsafe extern bool IsWindow(IntPtr windowHandle);

		Task SetupWindowForTests<THandler>(IWindow window, Func<Task> runTests, IMauiContext mauiContext = null)
			where THandler : class, IElementHandler
		{
			mauiContext ??= MauiContext;
			return InvokeOnMainThreadAsync(async () =>
			{
				var applicationContext = mauiContext.MakeApplicationScope(UI.Xaml.Application.Current);
				var drainShellRendering = window.Content is Shell;

				var appStub = new MauiAppNewWindowStub(window);
				UI.Xaml.Application.Current.SetApplicationHandler(appStub, applicationContext);
				WWindow newWindow = null;
				IntPtr windowHandle = IntPtr.Zero;
				MauiContext windowContext = null;
				var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				void OnClosed(object sender, UI.Xaml.WindowEventArgs args) => closed.TrySetResult();
				try
				{
					ApplicationExtensions.CreatePlatformWindow(UI.Xaml.Application.Current, appStub, new Handlers.OpenWindowRequest());
					newWindow = window.Handler.PlatformView as WWindow;
					windowContext = window.Handler.MauiContext as MauiContext;
					if (newWindow is not null)
					{
						windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(newWindow);
						Assert.NotEqual(IntPtr.Zero, windowHandle);
						newWindow.Closed += OnClosed;
					}
					await runTests.Invoke();
				}
				finally
				{
					windowContext ??= window.Handler?.MauiContext as MauiContext;
					try
					{
						if (newWindow is not null)
						{
							try
							{
								// Tab selection and layout also queue native rendering callbacks outside overflow tests.
								if (drainShellRendering && !closed.Task.IsCompleted)
									await DrainShellRenderingAsync();
							}
							finally
							{
								// Close even when the rendering wait fails, while the handler and scope are still alive.
								if (!closed.Task.IsCompleted)
									newWindow.Close();
								await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
								await AssertHelpers.AssertEventually(() =>
								{
									// SAFETY: IsWindow only queries whether the handle value identifies a live window.
									unsafe
									{
										return !IsWindow(windowHandle);
									}
								},
									timeout: 5000,
									message: $"Owned native HWND 0x{windowHandle.ToInt64():X} remained alive after window closure.");
								Console.WriteLine($"WINDOW_NATIVE_DESTROYED: process={Environment.ProcessId}, hwnd=0x{windowHandle.ToInt64():X}");
							}
						}
					}
					finally
					{
						try
						{
							if (newWindow is not null)
								newWindow.Closed -= OnClosed;
						}
						finally
						{
							try
							{
								window.Handler?.DisconnectHandler();
							}
							finally
							{
								try
								{
									windowContext?.DisposeWindowScope();
								}
								finally
								{
									appStub.Handler?.DisconnectHandler();
								}
							}
						}
					}
				}
			});
		}

		static async Task DrainShellRenderingAsync()
		{
			var rendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var frames = 0;
			void OnRendering(object sender, object args)
			{
				// A rendering callback can queue work for the following frame.
				if (++frames == 2)
					rendered.TrySetResult();
			}

			UI.Xaml.Media.CompositionTarget.Rendering += OnRendering;
			try
			{
				await rendered.Task.WaitAsync(TimeSpan.FromSeconds(5));
			}
			finally
			{
				UI.Xaml.Media.CompositionTarget.Rendering -= OnRendering;
			}
		}

		protected IEnumerable<WNavigationViewItem> GetNavigationViewItems(MauiNavigationView navigationView)
		{
			if (navigationView.MenuItems?.Count > 0)
			{
				foreach (var menuItem in navigationView.MenuItems)
				{
					if (menuItem is WNavigationViewItem item)
						yield return item;
				}
			}
			else if (navigationView.MenuItemsSource != null && navigationView.TopNavMenuItemsHost != null)
			{
				var itemCount = navigationView.TopNavMenuItemsHost.ItemsSourceView.Count;
				for (int i = 0; i < itemCount; i++)
				{
					UI.Xaml.UIElement uIElement = navigationView.TopNavMenuItemsHost.TryGetElement(i);

					if (uIElement is WNavigationViewItem item)
						yield return item;
				}
			}
		}

		protected double DistanceYFromTheBottomOfTheAppTitleBar(IElement element)
		{
			var handler = element.Handler;
			var rootManager = handler.MauiContext.GetNavigationRootManager();
			var position = element.GetLocationRelativeTo(rootManager.AppTitleBar);
			var distance = rootManager.AppTitleBar.ActualHeight - position.Value.Y;
			return distance;
		}

		MauiNavigationView GetMauiNavigationView(NavigationRootManager navigationRootManager)
		{
			return (navigationRootManager.RootView as WindowRootView).NavigationViewControl;
		}

		protected WindowRootView GetWindowRootView(IElementHandler handler)
		{
			return handler.MauiContext.GetNavigationRootManager().RootView as WindowRootView;
		}

		protected MauiNavigationView GetMauiNavigationView(IMauiContext mauiContext)
		{
			return GetMauiNavigationView(mauiContext.GetNavigationRootManager());
		}

		protected bool IsBackButtonVisible(IElementHandler handler) =>
			IsBackButtonVisible(handler.MauiContext);

		bool IsBackButtonVisible(IMauiContext mauiContext)
		{
			var navView = GetMauiNavigationView(mauiContext);
			return navView.IsBackButtonVisible == UI.Xaml.Controls.NavigationViewBackButtonVisible.Visible;
		}

		public bool IsNavigationBarVisible(IElementHandler handler) =>
			IsNavigationBarVisible(handler.MauiContext);

		public bool IsNavigationBarVisible(IMauiContext mauiContext)
		{
			var header = GetPlatformToolbar(mauiContext);
			return header?.Visibility == UI.Xaml.Visibility.Visible;
		}

		protected MauiToolbar GetPlatformToolbar(IMauiContext mauiContext)
		{
			var navView = (RootNavigationView)GetMauiNavigationView(mauiContext);
			if (navView.PaneDisplayMode == NavigationViewPaneDisplayMode.Top)
				return (MauiToolbar)navView.PaneFooter;

			return (MauiToolbar)navView.Header;
		}

		protected MauiToolbar GetPlatformToolbar(IElementHandler handler) =>
			GetPlatformToolbar(handler.MauiContext);

		protected Size GetTitleViewExpectedSize(IElementHandler handler)
		{
			var headerView = GetPlatformToolbar(handler.MauiContext);
			return new Size(headerView.ActualWidth, headerView.ActualHeight);
		}

		public bool ToolbarItemsMatch(
			IElementHandler handler,
			params ToolbarItem[] toolbarItems)
		{
			var primaryToolbarItems = toolbarItems.Where(x => x.Order != ToolbarItemOrder.Secondary).ToArray();
			var secondaryToolbarItems = toolbarItems.Where(x => x.Order == ToolbarItemOrder.Secondary).ToArray();

			var navView = (RootNavigationView)GetMauiNavigationView(handler.MauiContext);
			MauiToolbar windowHeader = (MauiToolbar)navView.Header;

			ValidateCommandBarCommands(windowHeader?.CommandBar?.PrimaryCommands, primaryToolbarItems);
			ValidateCommandBarCommands(windowHeader?.CommandBar?.SecondaryCommands, secondaryToolbarItems);

			void ValidateCommandBarCommands(IObservableVector<ICommandBarElement> commands, ToolbarItem[] orderToolbarItems)
			{
				if (orderToolbarItems.Length == 0)
				{
					Assert.True(commands is null || commands.Count == 0);
					return;
				}

				Assert.NotNull(commands);
				Assert.Equal(orderToolbarItems.Length, commands.Count);
				for (var i = 0; i < toolbarItems.Length; i++)
				{
					ToolbarItem toolbarItem = orderToolbarItems[i];
					var command = ((WAppBarButton)commands[i]);
					Assert.Equal(toolbarItem, command.DataContext);
				}
			}

			return true;
		}

		protected FrameworkElement GetTitleView(IElementHandler handler)
		{
			var toolbar = GetPlatformToolbar(handler);
			return (FrameworkElement)toolbar.TitleView;
		}

		protected string GetToolbarTitle(IElementHandler handler) =>
			GetPlatformToolbar(handler).Title;
	}
}
