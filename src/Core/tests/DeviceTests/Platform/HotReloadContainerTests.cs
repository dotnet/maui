#if ANDROID || IOS || MACCATALYST
using System;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.HotReload;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.ContentView)]
	public class HotReloadContainerTests : CoreHandlerTestBase
	{
		[Fact]
		public async Task SwitchControlsReloadHandlerWithoutAffectingPlatformView()
		{
			const string switchName = "Microsoft.Maui.RuntimeFeature.IsHotReloadEnabled";
			Assert.True(AppContext.TryGetSwitch(switchName, out var hotReloadEnabled));
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new ReloadableLabel { Text = "Content" };
#if ANDROID
				using var container = new ContainerView(MauiContext);
				container.CurrentView = view;
				Assert.Same(view.Handler.PlatformView, container.MainView);
				Assert.Same(container, container.MainView.Parent);
#else
				using var container = new ContainerViewController { Context = MauiContext };
				container.CurrentView = view;
				container.LoadViewIfNeeded();
				Assert.Same(view.Handler.PlatformView, container.CurrentPlatformView);
				Assert.Same(container.View, container.CurrentPlatformView.Superview);
#endif
				Assert.Equal(hotReloadEnabled ? 1 : 0, view.ReloadHandlerAssignments);
				if (hotReloadEnabled)
					Assert.Same(container, view.ReloadHandler);
				else
					Assert.Null(view.ReloadHandler);
				container.CurrentView = null;
				view.Handler.DisconnectHandler();
			});
		}

		class ReloadableLabel : LabelStub, IHotReloadableView
		{
			IReloadHandler _reloadHandler;

			public int ReloadHandlerAssignments { get; private set; }
			public IReloadHandler ReloadHandler
			{
				get => _reloadHandler;
				set
				{
					ReloadHandlerAssignments++;
					_reloadHandler = value;
				}
			}

			public IView ReplacedView => this;
			public void TransferState(IView newView) { }
			public void Reload() { }
		}
	}
}
#endif
