using System;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.HotReload;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class HotReloadableViewTests : BaseTestFixture
	{
		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void LegacyReloadAndStateTransferRespectSwitch(bool isPage, bool enabled)
		{
			const string switchName = "Microsoft.Maui.RuntimeFeature.IsHotReloadEnabled";
			var previousEnabled = !AppContext.TryGetSwitch(switchName, out var value) || value;
			var previousProvider = DispatcherProvider.Current;
			var dispatches = 0;
			DispatcherProviderStubOptions.InvokeOnMainThread = action =>
			{
				dispatches++;
				action();
			};
			using var provider = new DispatcherProviderStub();
			DispatcherProvider.SetCurrent(provider);
			try
			{
				AppContext.SetSwitch(switchName, enabled);
				var sourceContext = new object();
				var targetContext = new object();
				VisualElement source = isPage
					? new ContentPage { BindingContext = sourceContext }
					: new ContentView { BindingContext = sourceContext };
				var target = new ContentView { BindingContext = targetContext };
				var reloadable = (IHotReloadableView)source;
				var handler = new ReloadHandler();
				reloadable.ReloadHandler = handler;

				reloadable.TransferState(target);
				Assert.Same(enabled ? sourceContext : targetContext, target.BindingContext);

				dispatches = 0;
				reloadable.Reload();
				Assert.Equal(enabled ? 1 : 0, dispatches);
				Assert.Equal(enabled ? 1 : 0, handler.ReloadCount);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previousEnabled);
				DispatcherProvider.SetCurrent(previousProvider);
				DispatcherProviderStubOptions.InvokeOnMainThread = null;
			}
		}

		sealed class ReloadHandler : IReloadHandler
		{
			public int ReloadCount { get; private set; }

			public void Reload() => ReloadCount++;
		}
	}
}
