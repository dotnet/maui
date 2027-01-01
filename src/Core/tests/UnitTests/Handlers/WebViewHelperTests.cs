using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.UnitTests.Handlers
{
	[Category(TestCategory.Core)]
	public class WebViewHelperTests
	{
		[Fact]
		public void WrapInBlockScopeReturnsNullForNull()
		{
			Assert.Null(WebViewHelper.WrapInBlockScope(null));
		}

		// https://github.com/dotnet/maui/issues/42701
		[Theory]
		[InlineData("let a = 1; let b = 2; c = a + b;")]
		[InlineData("let a = 1;\nlet b = 2;\nc = a + b;")]
		[InlineData("let a = 1;\r\nlet b = 2;\r\nc = a + b;")]
		public void WrapInBlockScopeKeepsTheScriptUnchangedInsideABlock(string script)
		{
			Assert.Equal("{\n" + script + "\n}", WebViewHelper.WrapInBlockScope(script));
		}

		[Fact]
		public void WrapInBlockScopePutsTheClosingBraceOnItsOwnLineAfterATrailingComment()
		{
			var wrapped = WebViewHelper.WrapInBlockScope("result // trailing comment");

			Assert.EndsWith("// trailing comment\n}", wrapped, System.StringComparison.Ordinal);
		}
	}
}
