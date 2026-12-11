using System;
using System.Threading.Tasks;
using Xunit;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.ScrollView)]
[Collection(NestedScrollIsolationSwitchCollection.Name)]
public class ScrollableListNestedScrollTests : TestBase
{
	[Fact]
	public Task OnlyRegisteredViewIsClassifiedDuringForwarding() => InvokeOnMainThreadAsync(() =>
	{
		const string switchName = "Microsoft.Maui.RuntimeFeature.IsAndroidScrollableListNestedScrollIsolationEnabled";
		var wasEnabled = RuntimeFeature.IsAndroidScrollableListNestedScrollIsolationEnabled;
		AppContext.SetSwitch(switchName, true);

		try
		{
			using var forwardingView = new AView(MauiProgram.DefaultContext);
			using var unrelatedView = new AView(MauiProgram.DefaultContext);

			ScrollableListNestedScroll.BeginForwarding(forwardingView);
			try
			{
				Assert.True(ScrollableListNestedScroll.IsFromScrollableList(forwardingView));
				Assert.False(ScrollableListNestedScroll.IsFromScrollableList(unrelatedView));
			}
			finally
			{
				ScrollableListNestedScroll.EndForwarding();
			}

			Assert.False(ScrollableListNestedScroll.IsFromScrollableList(forwardingView));
		}
		finally
		{
			AppContext.SetSwitch(switchName, wasEnabled);
		}
	});
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class NestedScrollIsolationSwitchCollection
{
	public const string Name = "Nested scroll isolation AppContext switch";
}
