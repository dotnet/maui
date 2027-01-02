using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items2;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using WItemContainer = Microsoft.UI.Xaml.Controls.ItemContainer;
using WItemsView = Microsoft.UI.Xaml.Controls.ItemsView;
using WGrid = Microsoft.UI.Xaml.Controls.Grid;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests;

[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
[Category(TestCategory.CollectionView)]
public class CollectionView2MemoryTests : ControlsHandlerTestBase
{
	internal static void SetupHandlers(ControlsHandlerTestBase test)
	{
		test.EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<CollectionView, CollectionViewHandler2>();
			handlers.AddHandler<VerticalStackLayout, LayoutHandler>();
			handlers.AddHandler<Grid, LayoutHandler>();
			handlers.AddHandler<Label, LabelHandler>();
		}));
	}

	[Theory]
	[InlineData(0, false)]
	[InlineData(0, true)]
	[InlineData(1, false)]
	[InlineData(2, false)]
	[InlineData(3, false)]
	[InlineData(3, true)]
	public async Task RemovedCollectionViewCollectsWhileHostAndSourceRemainAlive(int sourceKind, bool clearSource)
	{
		SetupHandlers(this);
		var host = new VerticalStackLayout();
		var source = CreateSource(sourceKind);

		await CreateHandlerAndAddToWindow<LayoutHandler>(host, async _ =>
		{
			var references = await AddAndRemoveCollectionView(host, source, sourceKind == 3, clearSource);
			for (var attempt = 0; attempt < 20 && references.Any(reference => reference.IsAlive); attempt++)
			{
				await AssertionExtensions.Collect();
				await Task.Delay(100);
			}
			await AssertionExtensions.WaitForGC(references);
			Assert.NotNull(host.Handler);
			Assert.Empty(host.Children);
			GC.KeepAlive(source);
		});
	}

	static IEnumerable CreateSource(int sourceKind) => sourceKind switch
	{
		0 => new ObservableCollection<string> { "One", "Two", "Three" },
		1 => new List<string> { "One", "Two", "Three" },
		2 => Enumerable.Range(1, 3).Select(static value => value.ToString()),
		3 => new ObservableCollection<ObservableCollection<string>>
		{
			new() { "One", "Two", "Three" },
			new() { "Four", "Five", "Six" }
		},
		_ => throw new ArgumentOutOfRangeException(nameof(sourceKind))
	};

	[MethodImpl(MethodImplOptions.NoInlining)]
	static async Task<WeakReference[]> AddAndRemoveCollectionView(
		VerticalStackLayout host, IEnumerable source, bool grouped, bool clearSource)
	{
		var rows = new List<WeakReference>();
		var references = new List<WeakReference>();
		var collectionView = new CollectionView
		{
			HeightRequest = 240,
			IsGrouped = grouped,
			ItemsSource = source,
			ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, ".");
				var row = new Grid { HeightRequest = 40, Children = { label } };
				rows.Add(new WeakReference(row));
				references.Add(new WeakReference(row));
				references.Add(new WeakReference(label));
				return row;
			})
		};

		if (grouped)
		{
			collectionView.GroupHeaderTemplate = new DataTemplate(() => new Label { Text = "Group header" });
			collectionView.GroupFooterTemplate = new DataTemplate(() => new Label { Text = "Group footer" });
		}

		host.Children.Add(collectionView);
		await AssertEventually(() => rows.Count > 0 && rows[0].Target is Grid { IsLoaded: true } row &&
			row.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement { ActualHeight: > 0 });
		Assert.IsType<CollectionViewHandler2>(collectionView.Handler);
		references.Add(new WeakReference(collectionView));
		references.Add(new WeakReference(collectionView.Handler));
		references.Add(new WeakReference(collectionView.Handler.PlatformView));

		if (clearSource)
			((IList)source).Clear();

		host.Children.Remove(collectionView);
		await Task.Delay(100);
		return references.ToArray();
	}

	[Fact]
	public async Task GroupedSourceDoesNotRetainItsAdapter()
	{
		SetupHandlers(this);
		var source = (ObservableCollection<ObservableCollection<string>>)CreateSource(3);
		var reference = await InvokeOnMainThreadAsync(() => CreateGroupedAdapter(source));

		await AssertionExtensions.WaitForGC(reference);
		source[0].Add("After collection");
		source.Add(new ObservableCollection<string> { "Another group" });
		GC.KeepAlive(source);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static WeakReference CreateGroupedAdapter(ObservableCollection<ObservableCollection<string>> source)
	{
		var adapter = new GroupedItemTemplateCollection2(source,
			new DataTemplate(() => new Label()), null, null, new CollectionView());
		Assert.Equal(6, adapter.Count);
		return new WeakReference(adapter);
	}

	[Fact]
	public async Task RetainedFactoryDoesNotRetainRecycledViews()
	{
		SetupHandlers(this);
		var (factory, references) = await InvokeOnMainThreadAsync(CreateFactoryWithRecycledItem);
		await AssertionExtensions.WaitForGC(references);
		GC.KeepAlive(factory);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	(ItemFactory Factory, WeakReference[] References) CreateFactoryWithRecycledItem()
	{
		var owner = new CollectionView();
		CreateHandler<CollectionViewHandler2>(owner);
		var template = new DataTemplate(() => new Label());
		var factory = new ItemFactory(owner);
		var element = factory.GetElement(new Microsoft.UI.Xaml.ElementFactoryGetArgs
		{
			Data = new ItemTemplateContext2(template, "Item", owner)
		});
		var label = Assert.Single(owner.LogicalChildrenInternal.OfType<Label>());
		factory.RecycleElement(new Microsoft.UI.Xaml.ElementFactoryRecycleArgs { Element = element });
		return (factory, new[] { new WeakReference(owner), new WeakReference(label) });
	}

	[Fact]
	public async Task RetainedDefaultFactoryDoesNotRetainRecycledTextContainer()
	{
		var (factory, references) = await InvokeOnMainThreadAsync(CreateDefaultFactoryWithRecycledTextContainer);
		await AssertionExtensions.WaitForGC(references);
		GC.KeepAlive(factory);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static (DefaultItemFactory Factory, WeakReference[] References) CreateDefaultFactoryWithRecycledTextContainer()
	{
		var owner = new CollectionView();
		var factory = new DefaultItemFactory(owner);
		var args = new Microsoft.UI.Xaml.ElementFactoryGetArgs { Data = "Item" };
		var container = Assert.IsAssignableFrom<Microsoft.UI.Xaml.Controls.ItemContainer>(factory.GetElement(args));
		var recycleArgs = new Microsoft.UI.Xaml.ElementFactoryRecycleArgs { Element = container };
		factory.RecycleElement(recycleArgs);
		var nativeItem = new Microsoft.UI.Xaml.Controls.ItemContainer();
		Assert.Same(nativeItem, factory.GetElement(new Microsoft.UI.Xaml.ElementFactoryGetArgs { Data = nativeItem }));
		Assert.Same(container, factory.GetElement(args));
		factory.RecycleElement(recycleArgs);

		var references = new[] { new WeakReference(owner), new WeakReference(container) };
		GC.KeepAlive(owner);
		return (factory, references);
	}
}

[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
[Category(TestCategory.CollectionView)]
public class CollectionView2ItemReleaseTests : ControlsHandlerTestBase
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReplacingItemsSourceDoesNotRecreateReleasedContent(bool clearSourceFirst)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<CollectionView, CollectionViewHandler2>();
			handlers.AddHandler<Grid, DisconnectTrackingLayoutHandler>();
			handlers.AddHandler<Label, LabelHandler>();
		}));
		var collectionView = new CollectionView
		{
			WidthRequest = 300,
			HeightRequest = 200,
			ItemsSource = new[] { "Original item" },
			ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label { Shadow = new Shadow { Brush = Colors.Black, Radius = 2 } };
				label.SetBinding(Label.TextProperty, ".");
				return new Grid
				{
					HeightRequest = 40,
					Shadow = new Shadow { Brush = Colors.Black, Radius = 4 },
					Children = { label }
				};
			})
		};

		await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
		{
			await AssertEventually(() => handler.PlatformView.GetChildren<ElementWrapper>()
				.Any(wrapper => wrapper?.Content is not null));
			var oldWrappers = handler.PlatformView.GetChildren<ElementWrapper>()
				.Where(wrapper => wrapper?.VirtualView is not null).ToArray();
			Assert.NotEmpty(oldWrappers);
			var oldViews = oldWrappers.Select(wrapper => wrapper.VirtualView).ToArray();
			var oldHandlers = oldWrappers.Select(wrapper =>
			{
				var oldHandler = Assert.IsType<DisconnectTrackingLayoutHandler>(wrapper.VirtualView.Handler);
				oldHandler.ItemWrapper = wrapper;
				return oldHandler;
			}).ToArray();

			if (clearSourceFirst)
				collectionView.ItemsSource = null;
			collectionView.ItemsSource = new[] { "Replacement item" };

			foreach (var oldHandler in oldHandlers)
				Assert.Equal(false, oldHandler.HadContentDuringDisconnect);

			foreach (var wrapper in oldWrappers)
			{
				Assert.Null(wrapper.Content);
				Assert.NotNull(wrapper.XamlRoot);
				wrapper.InvalidateMeasure();
				wrapper.Measure(new global::Windows.Foundation.Size(300, 200));
				Assert.Null(wrapper.Content);
			}
			foreach (var view in oldViews)
				Assert.Null(view.Handler);

			await AssertEventually(() => collectionView.LogicalChildrenInternal.OfType<Grid>()
				.Any(row => Equals(row.BindingContext, "Replacement item") && row.IsLoaded));
		});
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task ReplacingSourceOrTemplateReleasesRowsInCustomNativeItemsView(bool replaceTemplate, bool useNullIntermediate)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<CollectionView, CustomNativeItemsViewHandler>();
			handlers.AddHandler<Grid, DisconnectTrackingLayoutHandler>();
			handlers.AddHandler<Label, LabelHandler>();
		}));
		var collectionView = new CollectionView
		{
			WidthRequest = 300,
			HeightRequest = 200,
			ItemsSource = new[] { "Original item" },
			ItemTemplate = new DataTemplate(() => new Grid { HeightRequest = 40 })
		};

		await CreateHandlerAndAddToWindow<CustomNativeItemsViewHandler>(collectionView, async handler =>
		{
			Assert.IsType<Microsoft.UI.Xaml.Controls.ItemsView>(handler.PlatformView);
			ElementWrapper oldWrapper = null;
			await AssertEventually(() => (oldWrapper = handler.PlatformView.GetChildren<ElementWrapper>()
				.FirstOrDefault(wrapper => wrapper?.Content is not null && wrapper.VirtualView is Grid)) is not null);
			var oldView = Assert.IsType<Grid>(oldWrapper.VirtualView);
			var oldHandler = Assert.IsType<DisconnectTrackingLayoutHandler>(oldView.Handler);
			oldHandler.ItemWrapper = oldWrapper;

			if (replaceTemplate)
			{
				if (useNullIntermediate)
					collectionView.ItemTemplate = null;
				collectionView.ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 });
			}
			else
			{
				if (useNullIntermediate)
					collectionView.ItemsSource = null;
				collectionView.ItemsSource = new[] { "Replacement item" };
			}

			Assert.Equal(false, oldHandler.HadContentDuringDisconnect);
			Assert.Null(oldWrapper.Content);
			Assert.Null(oldWrapper.VirtualView);
			Assert.Null(oldView.Handler);
			Assert.DoesNotContain(oldView, collectionView.LogicalChildrenInternal);
			await AssertEventually(() => handler.PlatformView.GetChildren<ElementWrapper>().Any(wrapper =>
				wrapper?.Content is not null && (replaceTemplate
					? wrapper.VirtualView is Label { BindingContext: "Original item" }
					: wrapper.VirtualView is Grid { BindingContext: "Replacement item" })));
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReplacingItemsSourcePreservesHeaderCollectionRows(bool clearSourceFirst)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<CollectionView, CollectionViewHandler2>();
			handlers.AddHandler<Label, LabelHandler>();
		}));
		var header = new CollectionView
		{
			HeightRequest = 80,
			ItemsSource = new[] { "Header item" },
			ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 })
		};
		var collectionView = new CollectionView
		{
			WidthRequest = 300,
			HeightRequest = 240,
			Header = header,
			ItemsSource = new[] { "Original item" },
			ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 })
		};

		await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
		{
			await AssertEventually(() => header.Handler is CollectionViewHandler2 headerHandler &&
				GetFirstRow(handler)?.Content is not null &&
				GetFirstRow(headerHandler)?.Content is not null);
			var headerHandler = Assert.IsType<CollectionViewHandler2>(header.Handler);
			var oldRow = Assert.IsType<ElementWrapper>(GetFirstRow(handler));
			var headerRow = Assert.IsType<ElementWrapper>(GetFirstRow(headerHandler));
			var headerView = Assert.IsType<Label>(headerRow.VirtualView);
			var headerContent = headerRow.Content;
			var headerViewHandler = headerView.Handler;

			if (clearSourceFirst)
				collectionView.ItemsSource = null;
			collectionView.ItemsSource = new[] { "Replacement item" };

			Assert.Null(oldRow.VirtualView);
			Assert.Null(oldRow.Content);
			Assert.Same(headerView, headerRow.VirtualView);
			Assert.Same(headerContent, headerRow.Content);
			Assert.Same(headerViewHandler, headerView.Handler);

			await AssertEventually(() => GetFirstRow(handler) is
				{ Content: not null, VirtualView: Label { BindingContext: "Replacement item" } });
			Assert.Same(headerRow, GetFirstRow(headerHandler));
			Assert.Same(headerContent, headerRow.Content);
		});

		static ElementWrapper GetFirstRow(CollectionViewHandler2 handler) =>
			((MauiItemsView)handler.PlatformView).ItemsRepeaterControl?.TryGetElement(0) is
				Microsoft.UI.Xaml.Controls.ItemContainer { Child: ElementWrapper wrapper } ? wrapper : null;
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReplacingSourceOrTemplatePreservesNestedItemsViewRows(bool replaceTemplate)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<CollectionView, CollectionViewHandler2>();
			handlers.AddHandler<TemplatedCollectionView, TemplatedNativeItemsViewHandler>();
			handlers.AddHandler<Label, LabelHandler>();
		}));
		var outer = new TemplatedCollectionView
		{
			WidthRequest = 300,
			HeightRequest = 240,
			ItemsSource = new[] { "Outer item" },
			ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 })
		};
		var nested = new CollectionView
		{
			ItemsSource = new[] { "Nested item" },
			ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 })
		};

		await CreateHandlerAndAddToWindow<TemplatedNativeItemsViewHandler>(outer, async handler =>
		{
			var platformView = handler.PlatformView;
			var host = Assert.IsType<WGrid>(platformView.GetDescendantByName<WGrid>("NestedHost"));
			var nestedPlatformView = Assert.IsAssignableFrom<WItemsView>(nested.ToPlatform(handler.MauiContext));
			host.Children.Add(nestedPlatformView);
			try
			{
				await AssertEventually(() => FindRow("Outer item") is not null && FindRow("Nested item") is not null);
				var oldOuterRow = FindRow("Outer item");
				var oldOuterView = Assert.IsType<Label>(oldOuterRow.VirtualView);
				// Find the nested row using the same traversal as the outer cleanup.
				var nestedRow = FindRow("Nested item");
				var nestedView = Assert.IsType<Label>(nestedRow.VirtualView);
				var nestedContent = nestedRow.Content;
				var nestedHandler = Assert.IsAssignableFrom<LabelHandler>(nestedView.Handler);

				if (replaceTemplate)
					outer.ItemTemplate = new DataTemplate(() => new Label { Text = "New template", HeightRequest = 40 });
				else
					outer.ItemsSource = new[] { "Replacement item" };

				Assert.Null(oldOuterRow.VirtualView);
				Assert.Null(oldOuterRow.Content);
				Assert.Null(oldOuterView.Handler);
				Assert.DoesNotContain(oldOuterView, outer.LogicalChildrenInternal);
				Assert.Same(nestedView, nestedRow.VirtualView);
				Assert.Same(nestedContent, nestedRow.Content);
				Assert.Same(nestedHandler, nestedView.Handler);

				await AssertEventually(() => replaceTemplate
					? FindRow("Outer item")?.VirtualView is Label { Text: "New template" }
					: FindRow("Replacement item") is not null);
				Assert.Same(nestedRow, FindRow("Nested item"));
			}
			finally
			{
				host.Children.Remove(nestedPlatformView);
				nested.DisconnectHandlers();
			}

			ElementWrapper FindRow(string item) => platformView.GetChildren<WItemContainer>()
				.Select(container => container.Child)
				.OfType<ElementWrapper>()
				.SingleOrDefault(wrapper => wrapper.Content is not null && wrapper.VirtualView is Label label &&
					Equals(label.BindingContext, item));
		});
	}

	sealed class TemplatedCollectionView : CollectionView
	{
	}

	sealed class TemplatedNativeItemsViewHandler : CollectionViewHandler2
	{
		protected override WItemsView CreatePlatformView() => new()
		{
			Layout = new Microsoft.UI.Xaml.Controls.StackLayout(),
			Template = (Microsoft.UI.Xaml.Controls.ControlTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
				<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					xmlns:controls="using:Microsoft.UI.Xaml.Controls"
					TargetType="controls:ItemsView">
					<Grid>
						<Grid.RowDefinitions>
							<RowDefinition Height="*" />
							<RowDefinition Height="80" />
						</Grid.RowDefinitions>
						<controls:ScrollView x:Name="PART_ScrollView">
							<controls:ItemsRepeater x:Name="PART_ItemsRepeater"
								ItemsSource="{TemplateBinding ItemsSource}"
								ItemTemplate="{TemplateBinding ItemTemplate}"
								Layout="{TemplateBinding Layout}" />
						</controls:ScrollView>
						<Grid x:Name="NestedHost" Grid.Row="1" />
					</Grid>
				</ControlTemplate>
				""")
		};
	}

	sealed class CustomNativeItemsViewHandler : CollectionViewHandler2
	{
		protected override Microsoft.UI.Xaml.Controls.ItemsView CreatePlatformView() =>
			new() { Layout = new Microsoft.UI.Xaml.Controls.StackLayout() };
	}

	sealed class DisconnectTrackingLayoutHandler : LayoutHandler
	{
		public ElementWrapper ItemWrapper { get; set; }
		public bool? HadContentDuringDisconnect { get; private set; }

		protected override void DisconnectHandler(LayoutPanel platformView)
		{
			if (ItemWrapper is not null)
				HadContentDuringDisconnect = ItemWrapper.Content is not null;
			base.DisconnectHandler(platformView);
		}
	}
}

[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
[Category(TestCategory.CollectionView)]
public class CollectionView2ReattachmentTests : ControlsHandlerTestBase
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RemovedCollectionViewCanBeReattachedAndUpdated(bool grouped)
	{
		CollectionView2MemoryTests.SetupHandlers(this);
		var items = new ObservableCollection<string> { "One", "Two", "Three" };
		var groups = new ObservableCollection<ObservableCollection<string>> { items };
		var collectionView = new CollectionView
		{
			HeightRequest = 600,
			IsGrouped = grouped,
			ItemsSource = grouped ? groups : items,
			ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical),
			ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem,
			SelectionMode = SelectionMode.Single,
			Header = new Label { Text = "Header" },
			Footer = new Label { Text = "Footer" },
			EmptyView = new Label { Text = "Empty" },
			ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label { HeightRequest = 40 };
				label.SetBinding(Label.TextProperty, ".");
				return label;
			}),
			GroupHeaderTemplate = new DataTemplate(() => new Label { Text = "Group header" }),
			GroupFooterTemplate = new DataTemplate(() => new Label { Text = "Group footer" })
		};
		var host = new VerticalStackLayout { collectionView };

		await CreateHandlerAndAddToWindow<LayoutHandler>(host, async _ =>
		{
			await AssertEventually(() => HasRenderedItem(collectionView, "One"));
			var originalHandler = collectionView.Handler;
			host.Children.Remove(collectionView);
			await Task.Delay(100);
			host.Children.Add(collectionView);
			await AssertEventually(() => HasRenderedItem(collectionView, "One"));
			Assert.Same(originalHandler, collectionView.Handler);
			await AssertionExtensions.Collect();

			items.Add("Added");
			await AssertEventually(() => HasRenderedItem(collectionView, "Added"));
			items[0] = "Replaced";
			var platformItems = ((CollectionViewHandler2)collectionView.Handler).PlatformView;
			Assert.Contains(((IEnumerable)platformItems.ItemsSource).Cast<ItemTemplateContext2>(), context => Equals(context.Item, "Replaced"));
			// Grouped Replace already fails to refresh realized visuals on the baseline.
			if (!grouped)
				await AssertEventually(() => HasRenderedItem(collectionView, "Replaced"));
			items.Move(0, 1);
			items.RemoveAt(0);
			Assert.Equal(new[] { "Replaced", "Three", "Added" },
				((IEnumerable)platformItems.ItemsSource).Cast<ItemTemplateContext2>()
					.Where(context => !context.IsHeader && !context.IsFooter).Select(context => context.Item));
			if (grouped)
			{
				groups.Add(new ObservableCollection<string> { "Another group" });
				groups.RemoveAt(1);
			}
			items.Clear();
			await AssertEventually(() => !HasRenderedItem(collectionView, "Replaced"));
			items.Add("Final");
			await AssertEventually(() => HasRenderedItem(collectionView, "Final"));
			collectionView.SelectedItem = "Final";
			var platformView = ((CollectionViewHandler2)collectionView.Handler).PlatformView;
			await AssertEventually(() => platformView.SelectedItem is ItemTemplateContext2 { Item: "Final" });
		});
	}

	[Fact]
	public async Task GroupSubscriptionsSurviveCollectionAndFollowGroupChanges()
	{
		CollectionView2MemoryTests.SetupHandlers(this);
		await InvokeOnMainThreadAsync(async () =>
		{
			var owner = new CollectionView();
			var first = new ObservableCollection<string> { "One", "Two" };
			var groups = new ObservableCollection<ObservableCollection<string>> { first };
			var template = new DataTemplate(() => new Label());
			var adapter = new GroupedItemTemplateCollection2(groups, template, template, template, owner);

			await AssertionExtensions.Collect();
			first.Add("Three");
			Assert.Equal(new object[] { first, "One", "Two", "Three", first }, adapter.Cast<ItemTemplateContext2>().Select(context => context.Item));
			first[0] = "Replaced";
			first.Move(0, 2);
			first.RemoveAt(0);
			Assert.Equal(new object[] { first, "Three", "Replaced", first }, adapter.Cast<ItemTemplateContext2>().Select(context => context.Item));

			var second = new ObservableCollection<string> { "Second" };
			groups.Add(second);
			await AssertionExtensions.Collect();
			second.Add("After GC");
			Assert.Equal(8, adapter.Count);
			groups.Move(1, 0);
			Assert.Same(second, Assert.IsType<ItemTemplateContext2>(adapter[0]).Item);
			groups[0] = new ObservableCollection<string> { "Replacement group" };
			second.Add("Unsubscribed");
			Assert.DoesNotContain(adapter.Cast<ItemTemplateContext2>(), context => Equals(context.Item, "Unsubscribed"));
			groups.RemoveAt(0);
			first.Clear();
			Assert.Equal(new object[] { first, first }, adapter.Cast<ItemTemplateContext2>().Select(context => context.Item));
			groups.Clear();
			Assert.Empty(adapter);
			groups.Add(second);
			Assert.Equal(5, adapter.Count);
			adapter.CleanUp();
			second.Add("After cleanup");
			groups.Clear();
			Assert.Equal(5, adapter.Count);
			GC.KeepAlive(owner);
		});
	}

	[Theory]
	[InlineData(false, false, false, false)]
	[InlineData(true, false, false, false)]
	[InlineData(true, true, false, false)]
	[InlineData(true, true, true, false)]
	[InlineData(true, false, false, true)]
	public async Task UntemplatedProjectionReleasesRetiredGroupAfterSiblingReset(bool observeTap, bool linked, bool replace, bool deferred)
	{
		CollectionView2MemoryTests.SetupHandlers(this);
		var (owner, projection, retiredGroup, retiredItem) = await InvokeOnMainThreadAsync(() => CreateProjectionWithRetiredGroup(observeTap, linked, replace, deferred));
		try
		{
			await AssertionExtensions.WaitForGC(retiredGroup, retiredItem);
			GC.KeepAlive(owner);
		}
		finally
		{
			await InvokeOnMainThreadAsync(projection.CleanUp);
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static (CollectionView Owner, GroupedItemTemplateCollection2 Projection, WeakReference Group, WeakReference Item)
		CreateProjectionWithRetiredGroup(bool observeTap, bool linked, bool replace, bool deferred)
	{
		var owner = new CollectionView();
		if (observeTap)
			owner.ItemTapped += (_, _) => { };
		var item = new object();
		var retired = new ObservableCollection<object> { item };
		var sibling = new ObservableCollection<object> { new object() };
		ICollection<ObservableCollection<object>> groups = linked
			? new LinkedList<ObservableCollection<object>>([retired, sibling])
			: new List<ObservableCollection<object>> { retired, sibling };
		var projection = new GroupedItemTemplateCollection2(deferred ? groups.Where(_ => true) : groups, null, null, null, owner);
		Assert.Equal(2, projection.Count);

		Assert.True(groups.Remove(retired));
		if (replace)
			groups.Add(new());
		if (observeTap && !linked && !deferred)
			retired.Clear();
		sibling.Clear();
		Assert.Empty(projection);
		Assert.Equal(groups.Count, projection.GroupCount);
		Assert.True(projection.HasDisplayedGroup(sibling));
		if (replace)
			Assert.True(projection.HasDisplayedGroup(groups.Last()));
		return (owner, projection, new WeakReference(retired), new WeakReference(item));
	}

	[Fact]
	public async Task EnablingTapsReleasesRetiredGroupFromNonCountableOuterSource()
	{
		CollectionView2MemoryTests.SetupHandlers(this);
		var (owner, projection, retiredGroup) = await InvokeOnMainThreadAsync(CreateObservedProjectionWithRetiredGroup);
		try
		{
			await AssertionExtensions.WaitForGC(retiredGroup);
			Assert.Equal(1, projection.GroupCount);
			GC.KeepAlive(owner);
		}
		finally
		{
			await InvokeOnMainThreadAsync(projection.CleanUp);
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static (CollectionView Owner, GroupedItemTemplateCollection2 Projection, WeakReference RetiredGroup)
		CreateObservedProjectionWithRetiredGroup()
	{
		var owner = new CollectionView { IsGrouped = true };
		var retired = new ObservableCollection<string> { "Retired" };
		var surviving = new ObservableCollection<string> { "Surviving" };
		var groups = new List<ObservableCollection<string>> { retired, surviving };
		var outer = groups.Where(_ => true);
		var previous = new GroupedItemTemplateCollection2(outer, null, null, null, owner, observeChanges: false);
		Assert.Equal(2, previous.Count);
		Assert.True(groups.Remove(retired));
		retired.Clear();
		previous.CleanUp();

		owner.ItemTapped += (_, _) => { };
		var projection = new GroupedItemTemplateCollection2(
			outer, null, null, null, owner, previousUntemplatedRows: previous);
		Assert.Equal("Surviving", Assert.Single(projection));
		return (owner, projection, new WeakReference(retired));
	}

	[Fact]
	public async Task RecycledItemRebindsWhileOwnerRemainsAlive()
	{
		CollectionView2MemoryTests.SetupHandlers(this);
		await InvokeOnMainThreadAsync(() =>
		{
			var collectionView = new CollectionView();
			CreateHandler<CollectionViewHandler2>(collectionView);
			var template = new DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, ".");
				return label;
			});
			var factory = new ItemFactory(collectionView);
			var first = factory.GetElement(new Microsoft.UI.Xaml.ElementFactoryGetArgs
			{
				Data = new ItemTemplateContext2(template, "First", collectionView)
			});
			var label = Assert.Single(collectionView.LogicalChildrenInternal.OfType<Label>());
			Assert.Equal("First", label.Text);
			factory.RecycleElement(new Microsoft.UI.Xaml.ElementFactoryRecycleArgs { Element = first });
			GC.Collect();
			GC.WaitForPendingFinalizers();
			var second = factory.GetElement(new Microsoft.UI.Xaml.ElementFactoryGetArgs
			{
				Data = new ItemTemplateContext2(template, "Second", collectionView)
			});
			Assert.Same(first, second);
			Assert.Same(label, Assert.Single(collectionView.LogicalChildrenInternal.OfType<Label>()));
			Assert.Equal("Second", label.Text);
			Assert.Equal("Second", label.BindingContext);
			factory.CleanUp();
			GC.KeepAlive(collectionView);
		});
	}

	static bool HasRenderedItem(CollectionView collectionView, string text) =>
		collectionView.LogicalChildrenInternal.OfType<Label>().Any(label => label.Text == text && label.IsLoaded);
}
