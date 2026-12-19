using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.LifecycleEvents;
using Microsoft.UI.Xaml;
using Xunit;
using WWindow = Microsoft.UI.Xaml.Window;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Window)]
public class WindowActivationTests : ControlsHandlerTestBase
{
	const int SwMinimize = 6;
	const int SwRestore = 9;

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool ShowWindow(IntPtr window, int command);

	[Fact]
	public async Task ResumedCanDeactivateTheWindowWithoutUnbalancingActivation()
	{
		WWindow target = null;
		var active = true;
		var minimizeInResume = false;
		var resumed = 0;
		var duplicateTransitions = 0;
		var transitions = new List<string>();
		EnsureHandlerCreated(builder => builder.ConfigureLifecycleEvents(events => events.AddWindows(windows => windows
			.OnResumed(window =>
			{
				if (!ReferenceEquals(window, target))
					return;
				resumed++;
				if (minimizeInResume)
				{
					minimizeInResume = false;
					ShowWindow(WinRT.Interop.WindowNative.GetWindowHandle(window), SwMinimize);
				}
			})
			.OnActivated((window, args) =>
			{
				if (!ReferenceEquals(window, target))
					return;
				var next = args.WindowActivationState != WindowActivationState.Deactivated;
				if (next == active)
					duplicateTransitions++;
				active = next;
				transitions.Add(next ? "Activated" : "Deactivated");
			}))));

		var window = new Controls.Window(new ContentPage());
		await CreateHandlerAndAddToWindow<IWindowHandler>(window, async handler =>
		{
			await AssertHelpers.AssertEventually(() => window.IsActivated);
			target = handler.PlatformView;
			var handle = WinRT.Interop.WindowNative.GetWindowHandle(target);
			foreach (var reenter in new[] { false, true })
			{
				transitions.Clear();
				var previousResumed = resumed;
				ShowWindow(handle, SwMinimize);
				await AssertHelpers.AssertEventually(() => !active);

				minimizeInResume = reenter;
				ShowWindow(handle, SwRestore);
				await AssertHelpers.AssertEventually(() => resumed > previousResumed && transitions.Count >= (reenter ? 3 : 2));
				Assert.Equal(0, duplicateTransitions);
				Assert.Equal(active, window.IsActivated);
				if (reenter)
				{
					Assert.Equal(new[] { "Deactivated", "Activated", "Deactivated" }, transitions.Take(3));
					// WinUI can reactivate while the original restore unwinds; an explicit restore
					// must also work if the nested minimize left the window inactive.
					ShowWindow(handle, SwRestore);
					await AssertHelpers.AssertEventually(() => active && window.IsActivated);
					Assert.Equal(new[] { "Deactivated", "Activated", "Deactivated", "Activated" }, transitions);
				}
				else
					Assert.Equal(new[] { "Deactivated", "Activated" }, transitions);
			}
		});
	}
}
