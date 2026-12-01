using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class TabBarDisplayModeTests : BaseTestFixture
	{
		[Fact]
		public void ShellItemOverridesShellIncludingExplicitDefault()
		{
			var shell = new Shell();
			var tabs = new TabBar { Items = { new ShellContent { Content = new ContentPage() } } };
			shell.Items.Add(tabs);

			Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Automatic);
			Assert.Equal(TabBarDisplayMode.Automatic, Shell.GetEffectiveTabBarDisplayMode(tabs));

			var handler = new ModeReadingHandler();
			tabs.Handler = handler;
			Shell.SetTabBarDisplayMode(tabs, TabBarDisplayMode.Default);
			Assert.Equal(TabBarDisplayMode.Default, Shell.GetEffectiveTabBarDisplayMode(tabs));
			Assert.Equal(TabBarDisplayMode.Default, handler.LastMode);

			Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
			Assert.Equal(TabBarDisplayMode.Default, Shell.GetEffectiveTabBarDisplayMode(tabs));

			tabs.ClearValue(Shell.TabBarDisplayModeProperty);
			Assert.Equal(TabBarDisplayMode.Sidebar, Shell.GetEffectiveTabBarDisplayMode(tabs));
			Assert.Equal(TabBarDisplayMode.Sidebar, handler.LastMode);
		}

		[Fact]
		public void ChangingShellModeRefreshesInactiveItemsAsWell()
		{
			var shell = new Shell();
			var first = new TabBar { Items = { new ShellContent { Content = new ContentPage() } } };
			var second = new TabBar { Items = { new ShellContent { Content = new ContentPage() } } };
			shell.Items.Add(first);
			shell.Items.Add(second);
			var firstHandler = new UpdateValueTrackingHandlerStub();
			var secondHandler = new UpdateValueTrackingHandlerStub();
			first.Handler = firstHandler;
			second.Handler = secondHandler;
			firstHandler.UpdatedProperties.Clear();
			secondHandler.UpdatedProperties.Clear();

			Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);

			Assert.Contains(Shell.TabBarDisplayModeProperty.PropertyName, firstHandler.UpdatedProperties);
			Assert.Contains(Shell.TabBarDisplayModeProperty.PropertyName, secondHandler.UpdatedProperties);
		}

		[Theory]
		[InlineData(-1)]
		[InlineData(4)]
		public void InvalidModesAreRejected(int value)
		{
			var page = new TabbedPage { TabBarDisplayMode = TabBarDisplayMode.Automatic };
			var shell = new Shell();
			Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Automatic);

			page.TabBarDisplayMode = (TabBarDisplayMode)value;
			Shell.SetTabBarDisplayMode(shell, (TabBarDisplayMode)value);

			Assert.Equal(TabBarDisplayMode.Automatic, page.TabBarDisplayMode);
			Assert.Equal(TabBarDisplayMode.Automatic, Shell.GetTabBarDisplayMode(shell));
		}

		sealed class ModeReadingHandler : ElementHandlerStub
		{
			public TabBarDisplayMode LastMode { get; private set; }

			public override void UpdateValue(string property)
			{
				if (property == Shell.TabBarDisplayModeProperty.PropertyName && VirtualView is ShellItem item)
					LastMode = Shell.GetEffectiveTabBarDisplayMode(item);
			}
		}
	}
}
