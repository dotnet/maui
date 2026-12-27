using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Android.Views;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using AListView = Android.Widget.ListView;
using AView = Android.Views.View;
using IWrapperListAdapter = Android.Widget.IWrapperListAdapter;

namespace Microsoft.Maui.DeviceTests
{
#pragma warning disable CS0618 // ListView and cells are obsolete compatibility controls
	[Category(TestCategory.Compatibility)]
	public class ListViewAdapterTests : ControlsHandlerTestBase
	{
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

		[Fact(DisplayName = "Creating ListView rows doesn't create ContextActions collections for cells without context actions")]
		public async Task CreatingRowsDoesNotCreateContextActionsCollections()
		{
			SetupBuilder();

			var cells = new List<ViewCell>();
			var listView = CreateListView(cells);

			await CreateHandlerAndAddToWindow<ListViewRenderer>(listView, async handler =>
			{
				var platformListView = Assert.IsAssignableFrom<AListView>(handler.Control);
				await AssertHelpers.AssertEventually(() => platformListView.ChildCount > 0);

				var adapter = GetAdapter(platformListView);
				for (int i = 0; i < 5; i++)
					Assert.NotNull(adapter.GetView(i, null, platformListView));

				Assert.NotEmpty(cells);
				Assert.All(cells, cell =>
				{
					Assert.Null(cell.ContextActionsIfCreated);
					Assert.False(cell.HasContextActions);
				});
			});
		}

		[Fact(DisplayName = "Context actions added to a cell after its row was created still open the context menu on long press")]
		public async Task ContextActionsAddedAfterRowCreationOpenContextMenu()
		{
			SetupBuilder();

			var cells = new List<ViewCell>();
			var listView = CreateListView(cells);

			await CreateHandlerAndAddToWindow<ListViewRenderer>(listView, async handler =>
			{
				var platformListView = Assert.IsAssignableFrom<AListView>(handler.Control);
				await AssertHelpers.AssertEventually(() => platformListView.ChildCount > 0);

				var adapter = GetAdapter(platformListView);
				var position = platformListView.HeaderViewsCount;
				var row = platformListView.GetChildAt(position - platformListView.FirstVisiblePosition);
				Assert.NotNull(row);
				var cell = Assert.IsAssignableFrom<ViewCell>(listView.TemplatedItems[0]);

				// Without context actions a long press does nothing.
				Assert.False(adapter.OnItemLongClick(platformListView, row, position, position));
				Assert.Null(adapter.ActionModeContext);

				var activated = false;
				var menuItem = new MenuItem { Text = "Delete" };
				menuItem.Clicked += (_, _) => activated = true;
				cell.ContextActions.Add(menuItem);
				Assert.True(cell.HasContextActions);

				try
				{
					Assert.True(adapter.OnItemLongClick(platformListView, row, position, position));
					Assert.Same(cell, adapter.ActionModeContext);

					((IMenuItemController)adapter.ActionModeContext.ContextActions[0]).Activate();
					Assert.True(activated);
				}
				finally
				{
					adapter.CloseContextActions();
				}
			});
		}

		void SetupBuilder() =>
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<Label, LabelHandler>();
				handlers.AddHandler<Layout, LayoutHandler>();
			}));

		static ListView CreateListView(List<ViewCell> cells) =>
			new ListView(ListViewCachingStrategy.RetainElement)
			{
				ItemsSource = Enumerable.Range(0, 20).Select(i => $"Item {i}").ToArray(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					// A tap gesture is what makes the row watch for long presses itself when it has context actions.
					label.GestureRecognizers.Add(new TapGestureRecognizer());
					var cell = new ViewCell { View = label };
					cells.Add(cell);
					return cell;
				}),
				HeightRequest = 200,
			};

		static ListViewAdapter GetAdapter(AListView platformListView)
		{
			var wrappedAdapter = platformListView.Adapter is IWrapperListAdapter wrapper
				? wrapper.WrappedAdapter
				: platformListView.Adapter;
			return Assert.IsAssignableFrom<ListViewAdapter>(wrappedAdapter);
		}

		static void LayOut(AView view)
		{
			var widthSpec = AView.MeasureSpec.MakeMeasureSpec(500, MeasureSpecMode.Exactly);
			var heightSpec = AView.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
			view.Measure(widthSpec, heightSpec);
			view.Layout(0, 0, view.MeasuredWidth, view.MeasuredHeight);
			Assert.False(view.IsLayoutRequested);
		}

		sealed class Group : List<string>
		{
			public Group(string name, params string[] items) : base(items) => Name = name;

			public string Name { get; }
		}

		sealed class TemplateCounters
		{
			public int Items;
			public int Headers;
		}

		static ListView CreateGroupedListView(ListViewCachingStrategy cachingStrategy, TemplateCounters counters) =>
			new ListView(cachingStrategy)
			{
				IsGroupingEnabled = true,
				ItemsSource = new[]
				{
					new Group("A", "A0", "A1", "A2"),
					new Group("B"),
					new Group("C", "C0"),
				},
				ItemTemplate = new DataTemplate(() =>
				{
					counters.Items++;
					var cell = new TextCell();
					cell.SetBinding(TextCell.TextProperty, ".");
					return cell;
				}),
				GroupHeaderTemplate = new DataTemplate(() =>
				{
					counters.Headers++;
					var cell = new TextCell();
					cell.SetBinding(TextCell.TextProperty, nameof(Group.Name));
					return cell;
				}),
			};

		ListViewAdapter CreateAdapter(ListView listView, out AListView platformListView)
		{
			listView.ToPlatform(MauiContext);
			platformListView = new AListView(MauiContext.Context);
			return new ListViewAdapter(MauiContext.Context, platformListView, listView);
		}

		static string GetText(Cell cell) => Assert.IsType<TextCell>(cell).Text;

		// Adapter positions: 0 "A", 1 "A0", 2 "A1", 3 "A2", 4 "B" (empty), 5 "C", 6 "C0".
		[Theory]
		[InlineData(ListViewCachingStrategy.RetainElement)]
		[InlineData(ListViewCachingStrategy.RecycleElement)]
		public async Task GroupedCellLookupMapsPositionsToHeadersAndItems(ListViewCachingStrategy cachingStrategy)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var listView = CreateGroupedListView(cachingStrategy, new TemplateCounters());
				var adapter = CreateAdapter(listView, out var platformListView);

				var expected = new[] { "A", "A0", "A1", "A2", "B", "C", "C0" };
				Assert.Equal(expected.Length, adapter.Count);
				for (int i = 0; i < expected.Length; i++)
				{
					var cell = adapter.GetCellFromPosition(i, out var nextCellIsHeader);
					Assert.Equal(expected[i], GetText(cell));
					Assert.Equal(expected[i].Length == 1, cell.GetIsGroupHeader<ItemsView<Cell>, Cell>());
					Assert.Equal(i is 3 or 4, nextCellIsHeader);
				}

				Assert.Null(adapter.GetCellFromPosition(-1, out var beforeStartIsHeader));
				Assert.False(beforeStartIsHeader);
				Assert.Null(adapter.GetCellFromPosition(expected.Length, out var afterEndIsHeader));
				Assert.False(afterEndIsHeader);
				adapter.Dispose();
				platformListView.Dispose();
			});
		}

		// GetView only needs to know whether the next row is a group header. It must not inflate
		// the next row's template (a new cell per call with RecycleElement) just to find out.
		[Theory]
		[InlineData(0, 1, 0)] // header "A": inflates its header only, not row "A0"
		[InlineData(3, 0, 1)] // last row of "A": inflates "A2" only, not the header "B"
		[InlineData(6, 0, 1)] // last row of the last group
		public async Task GroupedRecycleElementGetViewInflatesOnlyTheRequestedRow(int position, int expectedHeaders, int expectedItems)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var counters = new TemplateCounters();
				var listView = CreateGroupedListView(ListViewCachingStrategy.RecycleElement, counters);
				var adapter = CreateAdapter(listView, out var platformListView);
				counters.Items = counters.Headers = 0;

				var view = adapter.GetView(position, null, platformListView);

				Assert.NotNull(view);
				Assert.Equal(expectedHeaders, counters.Headers);
				Assert.Equal(expectedItems, counters.Items);
				adapter.Dispose();
				platformListView.Dispose();
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GetCellForPositionDoesNotAllocate(bool isGroupingEnabled)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var listView = CreateGroupedListView(ListViewCachingStrategy.RetainElement, new TemplateCounters());
				if (!isGroupingEnabled)
				{
					listView.IsGroupingEnabled = false;
					listView.ItemsSource = Enumerable.Range(0, 7).Select(i => i.ToString()).ToArray();
				}

				var adapter = CreateAdapter(listView, out var platformListView);
				var count = adapter.Count;
				Assert.Equal(7, count);

				// Warm up: RetainElement creates and caches each cell on first access.
				for (int i = 0; i < count; i++)
					Assert.NotNull(adapter.GetCellFromPosition(i, out _));

				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int repeat = 0; repeat < 100; repeat++)
				{
					for (int i = 0; i < count; i++)
						adapter.GetCellFromPosition(i, out _);
				}
				long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

				Assert.Equal(0, allocated);
				GC.KeepAlive(listView);
				adapter.Dispose();
				platformListView.Dispose();
			});
		}
	}
#pragma warning restore CS0618
}
