#nullable enable
using System;
using System.IO;
using System.Threading.Tasks;
using Foundation;
using WebKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class HybridWebViewTests_Interception
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task InterceptedResponseCompletingAfterStopDoesNotCallWebKit(bool stop) =>
		RunTest(async view =>
		{
			var webView = Assert.IsAssignableFrom<WKWebView>(view.Handler!.PlatformView);
			var scheme = webView.Configuration.GetUrlSchemeHandler("app");
			Assert.NotNull(scheme);
			using var request = new RecordedSchemeTask();
			using var content = new MemoryStream(new byte[] { 42 });
			var pending = new TaskCompletionSource<Stream?>(TaskCreationOptions.RunContinuationsAsynchronously);
			Task? response = null;
			view.WebResourceRequested += (_, args) =>
			{
				if (args.Uri.AbsolutePath != "/pending-interception")
					return;
				args.Handled = true;
				response = args.PlatformArgs!.SetResponseAsync(200, "OK", null, pending.Task);
			};

			scheme.StartUrlSchemeTask(webView, request);
			Assert.NotNull(response);
			Assert.Equal(1, request.Responses);
			Assert.Equal(0, request.Finishes);
			if (stop)
				scheme.StopUrlSchemeTask(webView, request);
			pending.SetResult(content);
			await response.WaitAsync(TimeSpan.FromSeconds(10));

			Assert.Equal(stop ? 0 : 1, request.Bodies);
			Assert.Equal(stop ? 0 : 1, request.Finishes);
			Assert.Equal(0, request.Failures);
		});

	sealed class RecordedSchemeTask : NSObject, IWKUrlSchemeTask
	{
		public NSUrlRequest Request { get; } = new(new NSUrl("app://0.0.0.1/pending-interception"));
		public int Responses { get; private set; }
		public int Bodies { get; private set; }
		public int Finishes { get; private set; }
		public int Failures { get; private set; }

		public void DidReceiveResponse(NSUrlResponse response) => Responses++;
		public void DidReceiveData(NSData data) => Bodies++;
		public void DidFinish() => Finishes++;
		public void DidFailWithError(NSError error) => Failures++;

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				Request.Dispose();
			base.Dispose(disposing);
		}
	}
}
