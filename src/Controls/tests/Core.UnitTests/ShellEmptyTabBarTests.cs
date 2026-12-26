using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ShellEmptyTabBarTests : ShellTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SelectTabBarWithoutVisibleTabs(bool addHiddenTab)
		{
			var shell = new Shell();
			var bar = new TabBar();
			var tab = new Tab { IsVisible = false };
			tab.Items.Add(new ShellContent { Content = new ContentPage() });
			if (addHiddenTab)
				bar.Items.Add(tab);

			shell.Items.Add(bar);
			shell.CurrentItem = bar;
			Assert.Same(bar, shell.CurrentItem);
			Assert.Null(bar.CurrentItem);

			if (!addHiddenTab)
				bar.Items.Add(tab);
			tab.IsVisible = true;
			Assert.Same(tab, bar.CurrentItem);
		}
	}
}
