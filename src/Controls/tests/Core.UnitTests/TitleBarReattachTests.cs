using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class TitleBarReattachTests : BaseTestFixture
	{
		[Fact]
		public void ReattachedBarTracksFlowDirection()
		{
			var window = new Window { Page = new ContentPage() };
			var bar = new TitleBar();
			window.TitleBar = bar;
			window.TitleBar = null;
			window.TitleBar = bar;

			bar.FlowDirection = FlowDirection.RightToLeft;
			var root = (VisualElement)((IControlTemplated)bar).TemplateRoot;
			var groups = VisualStateManager.GetVisualStateGroups(root);
			Assert.Contains(groups, group => group.CurrentState?.Name == TitleBar.TitleBarRTLState);
		}

		[Fact]
		public void ReattachedBarTracksWindowActivation()
		{
			var window = new Window { Page = new ContentPage() };
			var bar = new TitleBar();
			window.TitleBar = bar;
			window.TitleBar = null;
			window.TitleBar = bar;

			var root = (VisualElement)((IControlTemplated)bar).TemplateRoot;
			var groups = VisualStateManager.GetVisualStateGroups(root);
			IWindow windowLifecycle = window;

			windowLifecycle.Activated();
			windowLifecycle.Deactivated();
			Assert.Contains(groups, group => group.CurrentState?.Name == TitleBar.TitleBarInactiveState);

			windowLifecycle.Activated();
			Assert.Contains(groups, group => group.CurrentState?.Name == TitleBar.TitleBarActiveState);
		}
	}
}
