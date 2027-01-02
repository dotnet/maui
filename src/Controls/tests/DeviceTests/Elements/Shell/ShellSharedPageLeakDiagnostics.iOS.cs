using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	// TEMPORARY diagnostics for the shared-page Shell leak; to be removed before merge.
	public partial class ShellTests
	{
		[Theory(DisplayName = "ZZDIAG Shared Page Leak")]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		public async Task ZZDiagSharedPageLeak(int mode)
		{
			SetupBuilder(builder => builder.Services.AddSingleton<SharedShellPage>());

			var (refs, info) = await DiagRunAsync(mode);

			for (int i = 0; i < 10; i++)
			{
				await Task.Yield();
				GC.Collect();
				GC.WaitForPendingFinalizers();
				await Task.Delay(50);
			}

			var alive = refs.Where(r => r.Value.IsAlive).Select(r => r.Key).ToList();
			Assert.Fail($"DIAG mode={mode} {info} ALIVE=[{string.Join(", ", alive)}] COLLECTED=[{string.Join(", ", refs.Where(r => !r.Value.IsAlive).Select(r => r.Key))}]");
		}

		static object DiagField(object o, string name)
		{
			for (var t = o?.GetType(); t is not null; t = t.BaseType)
			{
				var f = t.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
				if (f is not null)
					return f.GetValue(o);
			}
			return null;
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		async Task<(List<KeyValuePair<string, WeakReference>>, string)> DiagRunAsync(int mode)
		{
			var refs = new List<KeyValuePair<string, WeakReference>>();
			void Add(string name, object o)
			{
				if (o is not null)
					refs.Add(new(name, new WeakReference(o)));
			}

			Page sharedPage = null;
			object firstPageHandler = null;
			object firstPageVC = null;

			var firstShell = CreateSharedPageShell();
			var firstWindow = new Window(firstShell);
			await CreateHandlerAndAddToWindow(firstWindow, async () =>
			{
				sharedPage = firstShell.CurrentPage;
				await OnLoadedAsync(sharedPage);
				firstPageHandler = sharedPage.Handler;
				firstPageVC = (sharedPage.Handler as IPlatformViewHandler)?.ViewController;

				var shellRenderer = firstShell.Handler as ShellRenderer;
				Add("Shell", firstShell);
				Add("ShellRenderer", shellRenderer);
				Add("Window", firstWindow);
				Add("WindowHandler", firstWindow.Handler);
				var itemRenderer = (shellRenderer as IShellContext)?.CurrentShellItemRenderer;
				Add("ItemRenderer", itemRenderer);
				var sectionRenderer = (itemRenderer as ShellItemRenderer)?.CurrentRenderer;
				Add("SectionRenderer", sectionRenderer);
				var rootRenderer = DiagField(sectionRenderer, "_renderer");
				Add("RootRenderer", rootRenderer);
				Add("RootTracker", DiagField(rootRenderer, "_tracker"));
				Add("FlyoutRenderer", DiagField(shellRenderer, "_flyoutRenderer"));
				Add("ShellItem", firstShell.CurrentItem);
				Add("ShellSection", firstShell.CurrentItem?.CurrentItem);
				Add("ShellContent", firstShell.CurrentItem?.CurrentItem?.CurrentItem);

#if !WINDOWS
				((IWindow)firstWindow).Destroying();
#endif
				if (mode == 1)
				{
					var flyout = DiagField(shellRenderer, "_flyoutRenderer") as UIKit.UIViewController;
					flyout?.View?.RemoveFromSuperview();
					flyout?.RemoveFromParentViewController();
					(flyout as IDisposable)?.Dispose();
				}
				else if (mode == 2)
				{
					firstShell.Handler?.DisconnectHandler();
				}
			});

			firstShell = null;
			firstWindow = null;

			var secondShell = CreateSharedPageShell();
			await CreateHandlerAndAddToWindow(new Window(secondShell), async () =>
			{
				await OnLoadedAsync(secondShell.CurrentPage);
			});

			var info = $"samePage={ReferenceEquals(sharedPage, secondShell.CurrentPage)} handlerReused={ReferenceEquals(firstPageHandler, sharedPage.Handler)} vcReused={ReferenceEquals(firstPageVC, (sharedPage.Handler as IPlatformViewHandler)?.ViewController)} parent={sharedPage.Parent?.GetType().Name}";
			firstPageHandler = null;
			firstPageVC = null;
			return (refs, info);
		}
	}
}
