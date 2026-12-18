using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Android.Webkit;
using Java.Interop;
using Microsoft.Maui.MauiBlazorWebView.DeviceTests.Components;
using Xunit;

namespace Microsoft.Maui.MauiBlazorWebView.DeviceTests.Elements;

public partial class BlazorWebViewTests
{
	[Fact]
	public Task MessagesAreReleasedAfterTheyAreHandled() => RunBlazorStartupTest(
		async platformWebView =>
		{
			const int clickCount = 5;

			// Every click sends an event to .NET and a render batch back to the page.
			for (var i = 1; i <= clickCount; i++)
			{
				await WebViewHelpers.ExecuteScriptAsync(platformWebView, "document.getElementById('incrementButton').click()");
				await WebViewHelpers.WaitForControlDiv(platformWebView, controlValueToWaitFor: i.ToString(CultureInfo.InvariantCulture));
			}

			var liveMessageCount = JniEnvironment.Runtime.ValueManager
				.GetSurfacedPeers()
				.Count(x => x.SurfacedPeer.TryGetTarget(out var peer) && peer is WebMessage);

			Assert.Equal(0, liveMessageCount);
		},
		componentType: typeof(TestComponent1),
		waitForReady: async platformWebView =>
		{
			await WebViewHelpers.WaitForWebViewReady(platformWebView);
			await WebViewHelpers.WaitForControlDiv(platformWebView, controlValueToWaitFor: "0");
		});
}
