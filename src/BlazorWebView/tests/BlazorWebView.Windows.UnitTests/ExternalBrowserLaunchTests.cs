extern alias winforms;
extern alias wpf;

using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using WinFormsWebView2Manager = winforms::Microsoft.AspNetCore.Components.WebView.WebView2.WebView2WebViewManager;
using WpfWebView2Manager = wpf::Microsoft.AspNetCore.Components.WebView.WebView2.WebView2WebViewManager;

namespace Microsoft.AspNetCore.Components.WebView.Windows.UnitTests;

public sealed class ExternalBrowserLaunchTests
{
	[Theory]
	[InlineData("https://example.com/path")]
	[InlineData("tel:+15551234")]
	[InlineData("mailto:user@example.com")]
	public void OrdinaryExternalUriCreatesShellExecuteStartInfo(string rawUri)
	{
		var uri = new Uri(rawUri, UriKind.Absolute);

		AssertStartInfoForBothHosts(uri, expectedFileName: uri.AbsoluteUri);
	}

	[Theory]
	[InlineData("myapp:note/%22Release%20Notes%22", "myapp:note/%22Release%20Notes%22")]
	[InlineData("https://example.com/search?q=%22hello%20world%22&tab=all#section-%22overview%201%22", "https://example.com/search?q=%22hello%20world%22&tab=all#section-%22overview%201%22")]
	[InlineData("mailto:user@example.com?subject=%22Weekly%20Update%22", "mailto:user@example.com?subject=%22Weekly%20Update%22")]
	[InlineData("https://example.com/docs/getting started?filter=\"v1 0\"", "https://example.com/docs/getting%20started?filter=%22v1%200%22")]
	[InlineData("https://example.com/search?tag=C%23%20%26%20.NET", "https://example.com/search?tag=C%23%20%26%20.NET")]
	public void ExternalUriPreservesPercentEncodedCharacters(string rawUri, string expectedFileName)
	{
		var uri = new Uri(rawUri, UriKind.Absolute);

		Assert.NotEqual(uri.ToString(), uri.AbsoluteUri);

		foreach (var startInfo in CreateStartInfosForBothHosts(uri))
		{
			Assert.True(startInfo.UseShellExecute);
			Assert.Equal(expectedFileName, startInfo.FileName);
			Assert.Equal(uri.AbsoluteUri, startInfo.FileName);
			Assert.Equal(string.Empty, startInfo.Arguments);
		}
	}

	[Theory]
	[InlineData("/relative/path")]
	[InlineData("relative/path")]
	[InlineData("")]
	public void RelativeUriIsNotLaunchedExternally(string relativeUri)
	{
		var uri = new Uri(relativeUri, UriKind.Relative);

		Assert.False(WinFormsWebView2Manager.TryCreateExternalBrowserProcessStartInfo(uri, out var winFormsStartInfo));
		Assert.Null(winFormsStartInfo);

		Assert.False(WpfWebView2Manager.TryCreateExternalBrowserProcessStartInfo(uri, out var wpfStartInfo));
		Assert.Null(wpfStartInfo);

		var winFormsException = Record.Exception(() => WinFormsWebView2Manager.LaunchExternalBrowserProcess(uri));
		Assert.Null(winFormsException);

		var wpfException = Record.Exception(() => WpfWebView2Manager.LaunchExternalBrowserProcess(uri));
		Assert.Null(wpfException);
	}

	[Fact]
	public void NullUriReturnsFalse()
	{
		Assert.False(WinFormsWebView2Manager.TryCreateExternalBrowserProcessStartInfo(null, out var winFormsStartInfo));
		Assert.Null(winFormsStartInfo);

		Assert.False(WpfWebView2Manager.TryCreateExternalBrowserProcessStartInfo(null, out var wpfStartInfo));
		Assert.Null(wpfStartInfo);
	}

	[Fact]
	public void LaunchExternalBrowserProcessSwallowsWin32Exception()
	{
		var missingFilePath = Path.Combine(
			Path.GetTempPath(),
			$"maui-nonexistent-{Guid.NewGuid():N}",
			"missing.html");
		var uri = new Uri(missingFilePath, UriKind.Absolute);

		foreach (var startInfo in CreateStartInfosForBothHosts(uri))
		{
			Assert.Throws<System.ComponentModel.Win32Exception>(() =>
			{
				using var process = Process.Start(startInfo);
			});
		}

		var winFormsException = Record.Exception(() => WinFormsWebView2Manager.LaunchExternalBrowserProcess(uri));
		Assert.Null(winFormsException);

		var wpfException = Record.Exception(() => WpfWebView2Manager.LaunchExternalBrowserProcess(uri));
		Assert.Null(wpfException);
	}

	private static void AssertStartInfoForBothHosts(Uri uri, string expectedFileName)
	{
		foreach (var startInfo in CreateStartInfosForBothHosts(uri))
		{
			Assert.True(startInfo.UseShellExecute);
			Assert.Equal(expectedFileName, startInfo.FileName);
			Assert.Equal(string.Empty, startInfo.Arguments);
		}
	}

	private static ProcessStartInfo[] CreateStartInfosForBothHosts(Uri uri)
	{
		Assert.True(WinFormsWebView2Manager.TryCreateExternalBrowserProcessStartInfo(uri, out var winFormsStartInfo));
		Assert.NotNull(winFormsStartInfo);

		Assert.True(WpfWebView2Manager.TryCreateExternalBrowserProcessStartInfo(uri, out var wpfStartInfo));
		Assert.NotNull(wpfStartInfo);

		return [winFormsStartInfo, wpfStartInfo];
	}
}
