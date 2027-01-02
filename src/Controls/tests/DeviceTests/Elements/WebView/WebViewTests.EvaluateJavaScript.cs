using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WebViewTests
	{
		// https://github.com/dotnet/maui/issues/42701
		[Fact(DisplayName = "Evaluating JavaScript that declares the same let names again returns its result")]
		public async Task EvaluateJavaScriptCanRedeclareTopLevelLetBindings()
		{
			SetupBuilder();
			var webView = new WebView
			{
				WidthRequest = 100,
				HeightRequest = 100,
				Source = new HtmlWebViewSource { Html = "<html><body>Evaluate</body></html>" }
			};
			var navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
			webView.Navigated += (_, e) => navigated.TrySetResult(e.Result);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));

				Assert.Equal("xy", await webView.EvaluateJavaScriptAsync("let a = 'x'; let b = 'y'; c = a + b;"));
				Assert.Equal("xy", await webView.EvaluateJavaScriptAsync("let a = 'x';\nlet b = 'y';\nc = a + b;"));
				Assert.Equal("xy", await webView.EvaluateJavaScriptAsync("let a = 'x';\r\nlet b = 'y';\r\nc = a + b;"));
			});
		}

		[Fact(DisplayName = "Evaluating JavaScript that ends with a line comment returns its result")]
		public async Task EvaluateJavaScriptEndingWithLineComment()
		{
			SetupBuilder();
			var webView = new WebView
			{
				WidthRequest = 100,
				HeightRequest = 100,
				Source = new HtmlWebViewSource { Html = "<html><body>Evaluate</body></html>" }
			};
			var navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
			webView.Navigated += (_, e) => navigated.TrySetResult(e.Result);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));

				Assert.Equal("ok", await webView.EvaluateJavaScriptAsync("// leading comment\nconst result = 'ok';\nresult // trailing comment"));
			});
		}
	}
}
