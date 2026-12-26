using System;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class HybridWebViewTests : BaseTestFixture
	{
		[Theory]
		[InlineData(null, "home.html", "wwwroot", "home.html")]
		[InlineData("assets", null, "assets", "index.html")]
		[InlineData(null, null, "wwwroot", "index.html")]
		[InlineData("", "", "", "")]
		public void NullPathsUseDefaults(string root, string file, string expectedRoot, string expectedFile)
		{
			var control = new HybridWebView { HybridRoot = root, DefaultFile = file };

			Assert.Equal(root, control.HybridRoot);
			Assert.Equal(file, control.DefaultFile);

			IHybridWebView view = control;
			Assert.Equal(expectedRoot, view.HybridRoot);
			Assert.Equal(expectedFile, view.DefaultFile);
		}

		[Fact]
		public void ExplicitInterfaceInvokeTargetPropertiesReturnNullBeforeTargetIsSet()
		{
			var hybridWebView = (IHybridWebView)new HybridWebView();

			Assert.Null(hybridWebView.InvokeJavaScriptTarget);
			Assert.Null(hybridWebView.InvokeJavaScriptType);
		}

		[Fact]
		public void InvokerGetterThrowsBeforeTargetIsSet()
		{
			var hybridWebView = new HybridWebView();

			Assert.Throws<InvalidOperationException>(() => hybridWebView.Invoker);
		}
	}
}
