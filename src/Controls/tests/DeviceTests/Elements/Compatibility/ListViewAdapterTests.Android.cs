using System.Linq;
using System.Threading.Tasks;
using Android.Views;
using IWrapperListAdapter = Android.Widget.IWrapperListAdapter;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;
using AListView = Android.Widget.ListView;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Compatibility)]
	public class ListViewAdapterTests : ControlsHandlerTestBase
	{
#pragma warning disable CS0618 // ListView and ViewCell are obsolete compatibility controls
		[Fact(DisplayName = "Rebinding a recycled ListView row reuses its separator and still re-measures the row")]
		public async Task RebindingRecycledRowReusesSeparator()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<Label, LabelHandler>();
				handlers.AddHandler<Layout, LayoutHandler>();
			}));

			var listView = new ListView(ListViewCachingStrategy.RetainElement)
			{
				ItemsSource = Enumerable.Range(0, 50).Select(i => $"Item {i}").ToArray(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return new ViewCell { View = label };
				}),
				HeightRequest = 200,
			};

			await CreateHandlerAndAddToWindow<ListViewRenderer>(listView, async handler =>
			{
				var platformListView = Assert.IsAssignableFrom<AListView>(handler.Control);
				await AssertHelpers.AssertEventually(() => platformListView.ChildCount > 0);

				var wrappedAdapter = platformListView.Adapter is IWrapperListAdapter wrapper
					? wrapper.WrappedAdapter
					: platformListView.Adapter;
				var adapter = Assert.IsAssignableFrom<ListViewAdapter>(wrappedAdapter);

				// Rows far below the visible ones, so rebinding them doesn't touch the rows on screen.
				const int first = 40;
				const int second = 41;
				var row = Assert.IsType<ConditionalFocusLayout>(adapter.GetView(first, null, platformListView));
				Assert.Equal(2, row.ChildCount);
				var separator = row.GetChildAt(1);
				LayOut(row);

				Assert.Same(row, adapter.GetView(second, row, platformListView));

				Assert.Equal(2, row.ChildCount);
				Assert.Same(separator, row.GetChildAt(1));
				Assert.Equal(ViewGroup.LayoutParams.MatchParent, separator.LayoutParameters.Width);
				Assert.Equal(1, separator.LayoutParameters.Height);
				Assert.NotNull(separator.Background);

				// Rebinding the same cell leaves the cell's content untouched, so only the adapter can request
				// the layout that replacing the separator used to request.
				LayOut(row);
				Assert.Same(row, adapter.GetView(second, row, platformListView));
				Assert.Same(separator, row.GetChildAt(1));
				Assert.True(row.IsLayoutRequested, "The recycled row must be re-measured when it is rebound");

				const int rebinds = 20;
				var peersBefore = Java.Interop.JniEnvironment.Runtime.ValueManager.GetSurfacedPeers().Count;
				for (int i = 0; i < rebinds; i++)
					adapter.GetView(i % 2 == 0 ? first : second, row, platformListView);
				var peerGrowth = Java.Interop.JniEnvironment.Runtime.ValueManager.GetSurfacedPeers().Count - peersBefore;

				// Swapping the row to another retained cell surfaces one peer for the label's platform view.
				// Replacing the separator used to surface two more (the view and its layout params) per rebind.
				Assert.True(peerGrowth < 2 * rebinds, $"Rebinding a row {rebinds} times surfaced {peerGrowth} Java peers");
				Assert.Same(separator, row.GetChildAt(1));
			});
		}
#pragma warning restore CS0618

		static void LayOut(AView view)
		{
			var widthSpec = AView.MeasureSpec.MakeMeasureSpec(500, MeasureSpecMode.Exactly);
			var heightSpec = AView.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
			view.Measure(widthSpec, heightSpec);
			view.Layout(0, 0, view.MeasuredWidth, view.MeasuredHeight);
			Assert.False(view.IsLayoutRequested);
		}
	}
}
