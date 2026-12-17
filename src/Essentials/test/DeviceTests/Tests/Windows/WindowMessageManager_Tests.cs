#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests.Shared
{
	[Category("Windows WindowMessageManager")]
	public class Windows_WindowMessageManager_Tests : BaseWindowMessageManager_Tests
	{
		const int MF_SYSMENU = 0x2000;
		const int MF_POPUP = 0x0010;
		const int MNC_CLOSE = 1;

		[Theory]
		[InlineData(MF_SYSMENU, true)]
		[InlineData(MF_SYSMENU | MF_POPUP, false)]
		public Task MenuCharClosesOnlySystemMenuFallback(int menuFlags, bool shouldClose) =>
			Utils.OnMainThread(async () =>
			{
				var window = new MauiWinUIWindow();
				using var manager = WindowMessageManager.Get(window);
				var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				window.Closed += (_, _) => closed.TrySetResult();
				var probeReceived = false;
				manager.WindowMessage += OnWindowMessage;
				try
				{
					window.Content = new UI.Xaml.Controls.Grid();
					window.Activate();
					Assert.True(PostMessage(window.WindowHandle, TEST_MESSAGE, IntPtr.Zero, IntPtr.Zero));
					await WaitForMessageAsync(() => probeReceived);
					Assert.True(probeReceived, "The native window procedure did not deliver the probe to MAUI.");

					// Exercise the registered message handlers without entering the native menu loop.
					var result = manager.DispatchWindowMessage(window.WindowHandle,
						PlatformMethods.MessageIds.WM_MENUCHAR, new IntPtr((menuFlags << 16) | 'S'), IntPtr.Zero);

					IntPtr? expected = shouldClose ? new IntPtr(MNC_CLOSE << 16) : null;
					Assert.Equal(expected, result);
				}
				finally
				{
					manager.WindowMessage -= OnWindowMessage;
					window.Close();
					await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
				}

				void OnWindowMessage(object? sender, WindowMessageEventArgs args)
				{
					if (args.MessageId == TEST_MESSAGE)
						probeReceived = true;
				}
			});

		[Fact]
		public Task NewWindowIsNotFound() =>
			Utils.OnMainThread(() =>
			{
				var window = new UI.Xaml.Window();
				var handle = window.GetWindowHandle();

				var allManagers = WindowMessageManager.GetAll().ToArray();
				var allHandles = allManagers.Select(m => m.WindowHandle).ToArray();

				Assert.DoesNotContain(handle, allHandles);
			});

		[Fact]
		public Task RegisteredWindowIsFound() =>
			Utils.OnMainThread(() =>
			{
				var window = new UI.Xaml.Window();
				var handle = window.GetWindowHandle();

				var manager = WindowMessageManager.Get(window);

				var allManagers = WindowMessageManager.GetAll().ToArray();
				var allHandles = allManagers.Select(m => m.WindowHandle).ToArray();

				manager.Dispose();

				Assert.Contains(handle, allHandles);
				Assert.Contains(manager, allManagers);
			});

		[Fact]
		public Task RegisteredWindowIsNotAttached() =>
			Utils.OnMainThread(() =>
			{
				var window = new UI.Xaml.Window();
				var handle = window.GetWindowHandle();

				var manager = WindowMessageManager.Get(window);

				var isAttached = manager.IsAttached;

				manager.Dispose();

				Assert.False(isAttached);
			});

		[Fact]
		public Task ClosingMauiWindowDetachesItsWindowMessageHandler() =>
			Utils.OnMainThread(async () =>
			{
				var window = new MauiWinUIWindow();
				var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				window.Closed += (_, _) => closed.TrySetResult();
				using var manager = WindowMessageManager.Get(window);
				try
				{
					window.Content = new UI.Xaml.Controls.Grid();
					window.Activate();
					Assert.True(manager.IsAttached);
				}
				finally
				{
					window.Close();
				}

				await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
				Assert.False(manager.IsAttached);
			});

		[Fact]
		public Task SubscribedWindowIsAttached() =>
			Utils.OnMainThread(() =>
			{
				var window = new UI.Xaml.Window();
				var handle = window.GetWindowHandle();

				var manager = WindowMessageManager.Get(window);
				manager.WindowMessage += OnWindowMessage;

				var isAttached = manager.IsAttached;

				manager.Dispose();

				Assert.True(isAttached);

				static void OnWindowMessage(object? sender, WindowMessageEventArgs e)
				{
				}
			});

		[Fact]
		public Task UnsubscribedWindowIsNotAttached() =>
			Utils.OnMainThread(() =>
			{
				var window = new UI.Xaml.Window();
				var handle = window.GetWindowHandle();

				var manager = WindowMessageManager.Get(window);
				manager.WindowMessage += OnWindowMessage;
				manager.WindowMessage -= OnWindowMessage;

				var isAttached = manager.IsAttached;

				manager.Dispose();

				Assert.False(isAttached);

				static void OnWindowMessage(object? sender, WindowMessageEventArgs e)
				{
				}
			});

		[Fact]
		public Task DisposedManagerIsNotFound() =>
			Utils.OnMainThread(() =>
			{
				var window = new UI.Xaml.Window();
				var handle = window.GetWindowHandle();

				var manager = WindowMessageManager.Get(window);

				manager.Dispose();

				var allManagers = WindowMessageManager.GetAll().ToArray();
				var allHandles = allManagers.Select(m => m.WindowHandle).ToArray();

				Assert.DoesNotContain(handle, allHandles);
				Assert.DoesNotContain(manager, allManagers);
			});

		[Fact]
		public Task PostingMessagesReachesEvent() =>
			Utils.OnMainThread(async () =>
			{
				var messages = new List<uint>();

				var window = new UI.Xaml.Window();

				var manager = WindowMessageManager.Get(window);
				manager.WindowMessage += OnWindowMessage;

				await PostTestMessageAsync(window);

				manager.Dispose();

				Assert.Contains(TEST_MESSAGE, messages);

				void OnWindowMessage(object? sender, WindowMessageEventArgs e)
				{
					messages.Add(e.MessageId);
				}
			});

		[Fact]
		public Task PostingMessagesToDisposedManagerDoesNotReachEvent() =>
			Utils.OnMainThread(async () =>
			{
				var messages = new List<uint>();

				var window = new UI.Xaml.Window();

				var manager = WindowMessageManager.Get(window);
				manager.WindowMessage += OnWindowMessage;
				manager.Dispose();

				await PostTestMessageAsync(window);

				Assert.DoesNotContain(TEST_MESSAGE, messages);

				void OnWindowMessage(object? sender, WindowMessageEventArgs e)
				{
					messages.Add(e.MessageId);
				}
			});

		[Fact]
		public Task PostingMessagesToUnsubscribedManagerDoesNotReachEvent() =>
			Utils.OnMainThread(async () =>
			{
				var messages = new List<uint>();

				var window = new UI.Xaml.Window();

				using var manager = WindowMessageManager.Get(window);
				manager.WindowMessage += OnWindowMessage;
				manager.WindowMessage -= OnWindowMessage;

				await PostTestMessageAsync(window);

				manager.Dispose();

				Assert.DoesNotContain(TEST_MESSAGE, messages);

				void OnWindowMessage(object? sender, WindowMessageEventArgs e)
				{
					messages.Add(e.MessageId);
				}
			});

		[Fact]
		public Task DetachingDuringMessageStillForwardsToPreviousProcedure() =>
			Utils.OnMainThread(async () =>
			{
				var window = new UI.Xaml.Window();
				var handle = window.GetWindowHandle();
				var previousProcedure = IntPtr.Zero;
				var forwarded = false;
				PlatformMethods.WindowProc forwardingProcedure = (hWnd, message, wParam, lParam) =>
				{
					if (message == TEST_MESSAGE)
					{
						forwarded = true;
						return IntPtr.Zero;
					}

					return PlatformMethods.CallWindowProc(previousProcedure, hWnd, message, wParam, lParam);
				};
				previousProcedure = PlatformMethods.SetWindowLongPtr(handle,
					PlatformMethods.WindowLongFlags.GWL_WNDPROC, forwardingProcedure);
				try
				{
					Assert.NotEqual(IntPtr.Zero, previousProcedure);
					using var manager = WindowMessageManager.Get(window);
					manager.WindowMessage += OnWindowMessage;

					await PostTestMessageAsync(window);
					await WaitForMessageAsync(() => forwarded);

					Assert.False(manager.IsAttached);
					Assert.True(forwarded);

					void OnWindowMessage(object? sender, WindowMessageEventArgs args)
					{
						if (args.MessageId == TEST_MESSAGE)
							manager.WindowMessage -= OnWindowMessage;
					}
				}
				finally
				{
					if (previousProcedure != IntPtr.Zero)
						PlatformMethods.SetWindowLongPtr(handle, PlatformMethods.WindowLongFlags.GWL_WNDPROC, previousProcedure);
					window.Close();
					GC.KeepAlive(forwardingProcedure);
				}
			});

		[Fact]
		public Task PostingMessagesToMultipleSubscribedManagerReachesEvent() =>
			Utils.OnMainThread(async () =>
			{
				var messages = new List<uint>();

				var window = new UI.Xaml.Window();

				using var manager = WindowMessageManager.Get(window);
				manager.WindowMessage += OnWindowMessage;
				manager.WindowMessage += OnWindowMessage;
				manager.WindowMessage -= OnWindowMessage;

				await PostTestMessageAsync(window);

				manager.Dispose();

				Assert.Contains(TEST_MESSAGE, messages);

				void OnWindowMessage(object? sender, WindowMessageEventArgs e)
				{
					messages.Add(e.MessageId);
				}
			});
	}
}
