#nullable enable annotations
using System;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;

namespace Microsoft.Maui.DeviceTests
{
	// DIAGNOSTIC ONLY (draft PR): find which operation makes WinUI ResourceDictionary writes throw 0x8000FFFF.
	public partial class TabbedPageTests
	{
		[Fact]
		public async Task DiagnosticResourceDictionaryWriteProbe()
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			var report = new StringBuilder();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				nav.Width = nav.MinWidth = nav.MaxWidth = 900;
				await AssertEventually(() => nav.ActualWidth == 900 && nav.TopNavArea is not null);
				Probe(report, "top", nav.TopNavArea);
				Probe(report, "detached", new Microsoft.UI.Xaml.Controls.Grid());

				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				await AssertEventually(() => nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left);
				Write(report, "top after Sidebar", nav.TopNavArea, "probe-sidebar");
				Write(report, "top after Sidebar existing key", nav.TopNavArea, "TopNavigationViewItemForegroundSelectedPointerOver");
				if (nav.PaneContentGrid is { } pane)
					Write(report, "pane after Sidebar", pane, "NavigationViewSelectionIndicatorForeground");
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
				Write(report, "top after Sidebar+GC", nav.TopNavArea, "TopNavigationViewItemForegroundSelectedPointerOver");
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				await AssertEventually(() => nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top);
				Write(report, "top after Default", nav.TopNavArea, "TopNavigationViewItemForegroundSelectedPointerOver");
			});

			Assert.Fail("PROBE " + report.ToString());
		}

		static void Probe(StringBuilder report, string name, WFrameworkElement target)
		{
			Write(report, name + " plain", target, "probe-a");
			foreach (var entry in target.Resources)
				_ = entry.Key;
			Write(report, name + " after full foreach", target, "probe-b");
			foreach (var entry in target.Resources)
				break;
			Write(report, name + " after break foreach", target, "probe-c");
			Write(report, name + " after break foreach (replace)", target, "probe-a");
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			Write(report, name + " after break foreach+GC", target, "probe-d");
			var previous = target.RequestedTheme;
			target.RequestedTheme = target.ActualTheme == UI.Xaml.ElementTheme.Dark ? UI.Xaml.ElementTheme.Light : UI.Xaml.ElementTheme.Dark;
			target.RequestedTheme = previous;
			Write(report, name + " after theme toggle", target, "probe-e");
			Write(report, name + " after theme toggle (replace)", target, "probe-a");
		}

		static void Write(StringBuilder report, string name, WFrameworkElement target, string key)
		{
			try
			{
				target.Resources[key] = new WSolidColorBrush(Colors.Pink.ToWindowsColor());
				report.Append(name).Append("=ok; ");
			}
			catch (Exception ex)
			{
				report.Append(name).Append("=0x").Append(ex.HResult.ToString("X8")).Append("; ");
			}
		}
	}
}
