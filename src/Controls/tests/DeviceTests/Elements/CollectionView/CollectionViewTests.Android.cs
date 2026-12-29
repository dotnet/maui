using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Android.Content;
using Android.Widget;
using AndroidX.Core.View;
using AndroidX.RecyclerView.Widget;
using Java.Interop;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using AInsets = AndroidX.Core.Graphics.Insets;
using AView = Android.Views.View;
using ItemViewType = Microsoft.Maui.Controls.Handlers.Items.ItemViewType;
using ScrollView = Microsoft.Maui.Controls.ScrollView;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CollectionViewTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RemainingItemsThresholdAndScrolledIndexesUseDataItems(bool hasHeaderAndFooter)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				const int itemCount = 100;
				var view = new CollectionView
				{
					ItemsSource = Enumerable.Range(0, itemCount).ToArray(),
					ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 }),
					Header = hasHeaderAndFooter ? new Label { HeightRequest = 40 } : null,
					Footer = hasHeaderAndFooter ? new Label { HeightRequest = 40 } : null,
				};
				int thresholdEvents = 0;
				view.RemainingItemsThresholdReached += (_, _) => thresholdEvents++;

				var handler = CreateHandler<CollectionViewHandler>(view);
				var recycler = handler.PlatformView;
				try
				{
					var layout = Assert.IsType<LinearLayoutManager>(recycler.GetLayoutManager());
					var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>>(recycler.GetAdapter());
					using var listener = new RecyclerViewScrollListener<ReorderableItemsView, IGroupableItemsViewSource>(view, adapter);
					ItemsViewScrolledEventArgs scrolled = null;
					void OnScrolled(object sender, ItemsViewScrolledEventArgs args) => scrolled = args;

					view.Scrolled += OnScrolled;
					listener.OnScrolled(recycler, 0, 1);
					Assert.NotNull(scrolled);
					Assert.Equal(hasHeaderAndFooter ? 0 : -1, scrolled.LastVisibleItemIndex);
					view.Scrolled -= OnScrolled;

					int rowHeight = LayoutAndGetViewHolder(recycler).ItemView.Height;
					Assert.True(rowHeight > 0);

					int headerOffset = hasHeaderAndFooter ? 1 : 0;
					int lastBeforeScroll = layout.FindLastVisibleItemPosition() - headerOffset;
					view.RemainingItemsThreshold = itemCount - 2 - lastBeforeScroll;
					listener.OnScrolled(recycler, 0, 1);
					listener.OnScrollStateChanged(recycler, RecyclerView.ScrollStateIdle);
					Assert.Equal(0, thresholdEvents);

					recycler.ScrollBy(0, rowHeight);
					int lastAtThreshold = layout.FindLastVisibleItemPosition() - headerOffset;
					Assert.Equal(lastBeforeScroll + 1, lastAtThreshold);
					listener.OnScrolled(recycler, 0, rowHeight);
					Assert.Equal(0, thresholdEvents);
					listener.OnScrollStateChanged(recycler, RecyclerView.ScrollStateIdle);
					Assert.Equal(1, thresholdEvents);

					int first = layout.FindFirstVisibleItemPosition();
					var centerView = recycler.FindChildViewUnder(recycler.Left, recycler.Height / 2);
					Assert.NotNull(centerView);
					int center = recycler.GetChildAdapterPosition(centerView!);
					scrolled = null;
					view.Scrolled += OnScrolled;
					listener.OnScrolled(recycler, 0, 1);
					Assert.NotNull(scrolled);
					Assert.Equal(Math.Max(0, first - headerOffset), scrolled.FirstVisibleItemIndex);
					Assert.Equal(center, scrolled.CenterItemIndex);
					Assert.Equal(lastAtThreshold, scrolled.LastVisibleItemIndex);

					view.Scrolled -= OnScrolled;
					view.RemainingItemsThreshold = 0;
					recycler.ScrollBy(0, rowHeight * itemCount);
					Assert.Equal(adapter.ItemCount - 1, layout.FindLastVisibleItemPosition());
					listener.OnScrolled(recycler, 0, 1);
					Assert.Equal(1, thresholdEvents);
					listener.OnScrollStateChanged(recycler, RecyclerView.ScrollStateIdle);
					Assert.Equal(2, thresholdEvents);

					scrolled = null;
					view.Scrolled += OnScrolled;
					listener.OnScrolled(recycler, 0, 1);
					Assert.NotNull(scrolled);
					Assert.Equal(itemCount - 1, scrolled.LastVisibleItemIndex);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public Task CustomLayoutManagerCanSubscribeDuringFirstVisibleItemLookup()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var view = new CollectionView { ItemsSource = new[] { "item" }, RemainingItemsThreshold = 0 };
				var handler = CreateHandler<CollectionViewHandler>(view);
				var recycler = handler.PlatformView;
				using var layout = new SubscribingScrollLayoutManager(recycler.Context);
				try
				{
					recycler.SetLayoutManager(layout);
					LayoutAndGetViewHolder(recycler);
					var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>>(recycler.GetAdapter());
					using var listener = new RecyclerViewScrollListener<ReorderableItemsView, IGroupableItemsViewSource>(view, adapter);

					int scrolledEvents = 0;
					int thresholdEvents = 0;
					view.RemainingItemsThresholdReached += (_, _) => thresholdEvents++;
					layout.BeforeFirstVisibleItemLookup = () => view.Scrolled += (_, _) =>
					{
						scrolledEvents++;
						view.RemainingItemsThreshold = -1;
					};

					listener.OnScrolled(recycler, 0, 1);
					listener.OnScrollStateChanged(recycler, RecyclerView.ScrollStateIdle);
					Assert.Equal(1, scrolledEvents);
					Assert.Equal(0, thresholdEvents);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
					recycler.SetLayoutManager(null);
				}
			});
		}

		sealed class SubscribingScrollLayoutManager(Context context) : LinearLayoutManager(context)
		{
			public Action BeforeFirstVisibleItemLookup { get; set; }

			public override int FindFirstVisibleItemPosition()
			{
				var beforeLookup = BeforeFirstVisibleItemLookup;
				BeforeFirstVisibleItemLookup = null;
				beforeLookup?.Invoke();
				return base.FindFirstVisibleItemPosition();
			}
		}

		[Fact]
		public async Task MovesDuringItemBindingKeepOrderAfterLayout()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var items = new ObservableCollection<string> { "A", "B", "C" };
				var view = new CollectionView { ItemsSource = items };
				var changedDuringLayout = false;
				view.ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 32 };
					label.SetBinding(Label.TextProperty, ".");
					label.BindingContextChanged += (_, _) =>
					{
						if (changedDuringLayout || label.BindingContext is not "A" ||
							view.Handler?.PlatformView is not RecyclerView { IsComputingLayout: true } recycler)
							return;

						changedDuringLayout = true;
						items.Move(0, 2);
						items.Move(0, 1);
						items.Insert(1, "D");

						var source = ((IItemsViewAdapter)recycler.GetAdapter()).ItemsSource;
						Assert.Equal(3, source.Count);
						Assert.Equal("A", source.GetItem(0));
					};
					return label;
				});

				var handler = CreateHandler<CollectionViewHandler>(view);
				try
				{
					var recycler = handler.PlatformView;
					LayoutAndGetViewHolder(recycler);
					Assert.True(changedDuringLayout);

					var source = ((IItemsViewAdapter)recycler.GetAdapter()).ItemsSource;
					await AssertEventually(() => source.Count == 4);
					Assert.Equal(new[] { "C", "D", "B", "A" },
						Enumerable.Range(0, source.Count).Select(i => (string)source.GetItem(i)));
					var firstHolder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(recycler));
					Assert.Equal("C", firstHolder.View.BindingContext);

					items.Move(0, 3);
					Assert.Equal("D", source.GetItem(0));
					Assert.Equal("C", source.GetItem(3));
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task GroupedItemsSourceDoesNotKeepViewAlive()
		{
			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new ObservableCollection<string> { "item" }
			};
			var references = await InvokeOnMainThreadAsync(() => CreateUnownedGroupedSource(groups));

			foreach (var reference in references)
				Assert.False(await reference.WaitForCollect(), "A long-lived group collection must not retain its view or source.");

			System.GC.KeepAlive(groups);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static System.WeakReference[] CreateUnownedGroupedSource(ObservableCollection<ObservableCollection<string>> groups)
		{
			var view = new CollectionView { IsGrouped = true, ItemsSource = groups };
			var source = new ObservableGroupedSource(view, new MockCollectionChangedNotifier());
			Assert.Equal(1, source.Count);
			return new[] { new System.WeakReference(view), new System.WeakReference(source) };
		}

		[Fact]
		public async Task OnlyRecyclerViewEnablesScrollBars()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new CollectionView
				{
					ItemsSource = new[] { "item" },
					ItemTemplate = new DataTemplate(() => new Label { Text = "item" }),
				};
				var handler = CreateHandler<CollectionViewHandler>(view);
				try
				{
					var recycler = handler.PlatformView;
					var holder = LayoutAndGetViewHolder(recycler);
					Assert.True(recycler.VerticalScrollBarEnabled);
					Assert.True(recycler.HorizontalScrollBarEnabled);
					Assert.False(holder.ItemView.VerticalScrollBarEnabled);
					Assert.False(holder.ItemView.HorizontalScrollBarEnabled);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task RebindingSelectableHolderDoesNotDuplicateSubscriptions()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new CollectionView { ItemsSource = new[] { "item" }, SelectionMode = SelectionMode.Single };
				var handler = CreateHandler<CollectionViewHandler>(view);
				var recycler = handler.PlatformView;
				var holder = (SelectableViewHolder)LayoutAndGetViewHolder(recycler);
				var adapter = recycler.GetAdapter();
				for (int i = 0; i < 10; i++)
					adapter.OnBindViewHolder(holder, 0);

				var clicked = typeof(SelectableViewHolder).GetField("Clicked",
					System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
				var handlers = (System.Delegate)clicked.GetValue(holder);
				Assert.Single(handlers.GetInvocationList());

				adapter.OnViewRecycled(holder);
				Assert.Null(clicked.GetValue(holder));
				((IElementHandler)handler).DisconnectHandler();
			});
		}

		[Fact]
		public async Task TrackingSelectableHoldersDoesNotCompareJavaPeers()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				const int holderCount = 20;
				var items = Enumerable.Range(0, holderCount).Select(i => $"Item {i}").ToArray();
				var view = new CollectionView { ItemsSource = items, SelectionMode = SelectionMode.Single };
				var handler = CreateHandler<CollectionViewHandler>(view);
				var adapter = handler.PlatformView.GetAdapter();
				var clicked = typeof(SelectableViewHolder).GetField("Clicked",
					System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
				var equalsCalls = new StrongBox<int>();
				var holders = new EqualityCountingSelectableHolder[holderCount];
				try
				{
					for (int i = 0; i < holderCount; i++)
					{
						holders[i] = new EqualityCountingSelectableHolder(
							new global::Android.Widget.TextView(MauiContext.Context), equalsCalls);
						adapter.OnBindViewHolder(holders[i], i);
					}

					equalsCalls.Value = 0;
					var last = holders[holderCount - 1];
					adapter.OnBindViewHolder(last, holderCount - 1);
					adapter.OnViewRecycled(last);
					Assert.Null(clicked.GetValue(last));
					adapter.OnBindViewHolder(last, holderCount - 1);
					Assert.Single(((System.Delegate)clicked.GetValue(last)).GetInvocationList());

					// List<T>.Contains/Remove would call Java.Lang.Object.Equals, a JNI IsSameObject call per tracked holder.
					Assert.Equal(0, equalsCalls.Value);
				}
				finally
				{
					foreach (var holder in holders)
					{
						if (holder is null)
							continue;
						adapter.OnViewRecycled(holder);
						holder.ItemView.Dispose();
						holder.Dispose();
					}
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task SelectableHoldersStaySubscribedOnceWhenRecycledOutOfOrder()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				const int holderCount = 10;
				var items = Enumerable.Range(0, holderCount).Select(i => $"Item {i}").ToArray();
				var view = new CollectionView { ItemsSource = items, SelectionMode = SelectionMode.Single };
				var otherView = new CollectionView { ItemsSource = items, SelectionMode = SelectionMode.Single };
				var handler = CreateHandler<CollectionViewHandler>(view);
				var otherHandler = CreateHandler<CollectionViewHandler>(otherView);
				var adapter = handler.PlatformView.GetAdapter();
				var otherAdapter = otherHandler.PlatformView.GetAdapter();
				var clicked = typeof(SelectableViewHolder).GetField("Clicked",
					System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
				int Subscriptions(SelectableViewHolder holder) =>
					(clicked.GetValue(holder) as System.Delegate)?.GetInvocationList().Length ?? 0;
				var equalsCalls = new StrongBox<int>();
				var holders = new EqualityCountingSelectableHolder[holderCount];
				try
				{
					for (int i = 0; i < holderCount; i++)
					{
						holders[i] = new EqualityCountingSelectableHolder(
							new global::Android.Widget.TextView(MauiContext.Context), equalsCalls);
						adapter.OnBindViewHolder(holders[i], i);
					}

					// Recycling from the front and the middle shifts the holders tracked after them.
					var recycled = new[] { 3, 0, 7, 4 };
					foreach (var index in recycled)
						adapter.OnViewRecycled(holders[index]);
					adapter.OnBindViewHolder(holders[0], 0);
					adapter.OnBindViewHolder(holders[4], 4);
					for (int i = 0; i < holderCount; i++)
					{
						if (i is not (3 or 7))
							adapter.OnBindViewHolder(holders[i], i);
					}

					for (int i = 0; i < holderCount; i++)
						Assert.Equal(i is 3 or 7 ? 0 : 1, Subscriptions(holders[i]));

					// A holder bound by a second adapter before the first recycled it is tracked by both.
					var shared = holders[5];
					otherAdapter.OnBindViewHolder(shared, 5);
					Assert.Equal(2, Subscriptions(shared));
					adapter.OnViewRecycled(shared);
					Assert.Equal(1, Subscriptions(shared));
					otherAdapter.OnBindViewHolder(shared, 5);
					Assert.Equal(1, Subscriptions(shared));
					otherAdapter.OnViewRecycled(shared);
					Assert.Equal(0, Subscriptions(shared));
					adapter.OnBindViewHolder(shared, 5);
					Assert.Equal(1, Subscriptions(shared));

					for (int i = holderCount - 1; i >= 0; i--)
						adapter.OnViewRecycled(holders[i]);
					Assert.All(holders, holder => Assert.Equal(0, Subscriptions(holder)));
				}
				finally
				{
					foreach (var holder in holders)
					{
						if (holder is null)
							continue;
						adapter.OnViewRecycled(holder);
						otherAdapter.OnViewRecycled(holder);
						holder.ItemView.Dispose();
						holder.Dispose();
					}
					((IElementHandler)handler).DisconnectHandler();
					((IElementHandler)otherHandler).DisconnectHandler();
				}
			});
		}

		sealed class EqualityCountingSelectableHolder(global::Android.Views.View view, StrongBox<int> equalsCalls)
			: SelectableViewHolder(view, isSelectionEnabled: true)
		{
			public override bool Equals(object obj)
			{
				equalsCalls.Value++;
				return base.Equals(obj);
			}

			public override int GetHashCode() => base.GetHashCode();
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ScrollToGroupAlignsEmptyHeaderAtHorizontalRtlStart(bool animate)
		{
			SetupBuilder();

			var fullGroup = new[] { "One", "Two", "Three", "Four", "Five" };
			var emptyGroup = new List<string>();
			var collectionView = CreateHorizontalGroupedCollectionView(
				new IEnumerable<string>[] { fullGroup, emptyGroup, fullGroup }, groupHeaders: true);
			collectionView.FlowDirection = FlowDirection.RightToLeft;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recycler = handler.PlatformView;
				const int headerPosition = 6;
				await AssertEventually(() => recycler.IsLaidOut && recycler.GetLayoutManager()?.FindViewByPosition(0) is not null);
				Assert.Equal(global::Android.Views.LayoutDirection.Rtl, recycler.LayoutDirection);
				Assert.Null(recycler.GetLayoutManager().FindViewByPosition(headerPosition));

				if (animate)
					collectionView.ScrollToGroup(emptyGroup, animate: true);
				else
					collectionView.ScrollToGroup(1, animate: false);

				await AssertEventually(() =>
				{
					var layout = recycler.GetLayoutManager();
					return recycler.ScrollState == RecyclerView.ScrollStateIdle &&
						layout.FindViewByPosition(headerPosition) is { } header &&
						System.Math.Abs(layout.GetDecoratedRight(header) - (recycler.Width - recycler.PaddingRight)) <= 1;
				});
			});
		}

		[Fact]
		public async Task AnimatedScrollToGroupKeepsHeaderAtStartWithMandatoryCenterSnap()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = Enumerable.Range(0, 12)
					.Select(group => new[] { $"{group}: 0", $"{group}: 1" }).ToArray(),
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = SnapPointsType.Mandatory,
					SnapPointsAlignment = SnapPointsAlignment.Center
				},
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 60, Text = "Item" }),
				GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 60, Text = "Group" })
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var recycler = Assert.IsAssignableFrom<RecyclerView>(collectionView.ToPlatform(MauiContext));
				using var host = new LinearLayout(recycler.Context);
				int viewport = (int)recycler.Context.ToPixels(240);
				host.AddView(recycler, viewport, viewport);
				try
				{
					await host.AttachAndRun(async () =>
					{
						const int groupIndex = 7;
						const int headerPosition = groupIndex * 3;
						await AssertEventually(() => recycler.IsLaidOut && recycler.GetLayoutManager()?.FindViewByPosition(0) is not null);
						var layout = recycler.GetLayoutManager();
						Assert.Equal(viewport, recycler.Height);
						Assert.Null(layout.FindViewByPosition(headerPosition));
						var snapHelper = Assert.IsType<CenterSnapHelper>(recycler.GetOnFlingListener());

						collectionView.ScrollToGroup(groupIndex);

						await AssertEventually(() =>
							recycler.ScrollState == RecyclerView.ScrollStateIdle &&
							layout.FindViewByPosition(headerPosition) is { } header &&
							System.Math.Abs(layout.GetDecoratedTop(header) - recycler.PaddingTop) <= 1,
							timeout: 5_000);

						await AssertEventually(() => snapHelper.FindSnapView(layout) is not null);
					});
				}
				finally
				{
					host.RemoveAllViews();
					collectionView.Handler?.DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task ScrollToGroupResetsMandatorySingleFlingTarget()
		{
			SetupBuilder();

			var groups = Enumerable.Range(0, 12)
				.Select(group => new[] { $"{group}: 0", $"{group}: 1" }).ToArray();
			var collectionView = new CollectionView
			{
				HeightRequest = 240,
				IsGrouped = true,
				ItemsSource = groups,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = SnapPointsType.MandatorySingle,
					SnapPointsAlignment = SnapPointsAlignment.Start
				},
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 60, Text = "Item" }),
				GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 60, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recycler = handler.PlatformView;
				await AssertEventually(() => recycler.IsLaidOut && recycler.GetLayoutManager()?.FindViewByPosition(0) is not null);
				var layout = Assert.IsType<LinearLayoutManager>(recycler.GetLayoutManager());
				var snap = Assert.IsAssignableFrom<SingleSnapHelper>(recycler.GetOnFlingListener());
				int firstTarget = snap.FindTargetSnapPosition(layout, 0, 1000);
				Assert.InRange(firstTarget, 0, 3);

				const int groupIndex = 7;
				const int headerPosition = groupIndex * 3;
				collectionView.ScrollToGroup(groupIndex, animate: false);
				await AssertEventually(() => layout.FindViewByPosition(headerPosition) is not null);

				int nextTarget = snap.FindTargetSnapPosition(layout, 0, 1000);
				Assert.InRange(nextTarget, headerPosition, headerPosition + 2);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeFocusTracksCollectionViewItemRoots(bool nativeHost)
		{
			SetupBuilder();

			var items = new List<ContentView>();
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "First", "Second" },
				ItemTemplate = new DataTemplate(() =>
				{
					var item = new ContentView { HeightRequest = 80 };
					items.Add(item);
					return item;
				})
			};
			async Task VerifyFocus()
			{
				await AssertEventually(() => items.Count >= 2 &&
					items[0].Handler?.PlatformView is AView { IsAttachedToWindow: true } &&
					items[1].Handler?.PlatformView is AView { IsAttachedToWindow: true });

				var first = items[0];
				var second = items[1];
				var firstPlatformView = first.ToPlatform();
				var secondPlatformView = second.ToPlatform();
				Assert.False(PlatformFocusTracker.IsRemembered(firstPlatformView));
				Assert.False(PlatformFocusTracker.IsRemembered(secondPlatformView));
				firstPlatformView.Focusable = secondPlatformView.Focusable = true;
				firstPlatformView.FocusableInTouchMode = secondPlatformView.FocusableInTouchMode = true;

				Assert.True(firstPlatformView.RequestFocus());
				await AssertEventually(() => first.IsFocused && !second.IsFocused);

				Assert.True(secondPlatformView.RequestFocus());
				await AssertEventually(() => second.IsFocused && !first.IsFocused);

				Assert.True(firstPlatformView.RequestFocus());
				await AssertEventually(() => first.IsFocused && !second.IsFocused);
			}

			if (nativeHost)
			{
				await InvokeOnMainThreadAsync(async () =>
				{
					var nativeCollection = collectionView.ToPlatform(MauiContext);
					using var host = new LinearLayout(nativeCollection.Context);
					var viewport = (int)nativeCollection.Context.ToPixels(200);
					host.AddView(nativeCollection, viewport, viewport);
					try
					{
						await host.AttachAndRun(VerifyFocus);
					}
					finally
					{
						host.RemoveAllViews();
						collectionView.Handler?.DisconnectHandler();
					}
				});
			}
			else
			{
				var page = new ContentPage { Content = collectionView };
				await CreateHandlerAndAddToWindow<IWindowHandler>(page, _ => VerifyFocus());
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CollectionViewLabelItemsOnlyRememberFocusableViews(bool selectable)
		{
			SetupBuilder();

			var items = new List<Label>();
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item" },
				ItemTemplate = new DataTemplate(() =>
				{
					var item = new Label { Text = "Item", IsTextSelectable = selectable, HeightRequest = 80 };
					items.Add(item);
					return item;
				})
			};
			var page = new ContentPage { Content = collectionView };
			await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
			{
				await AssertEventually(() =>
					items.Any(item => item.Handler?.PlatformView is AView { IsAttachedToWindow: true }));
				var item = items.First(item => item.Handler?.PlatformView is AView { IsAttachedToWindow: true });
				var nativeItem = item.ToPlatform();
				Assert.Equal(selectable, nativeItem.Focusable);
				Assert.Equal(selectable, PlatformFocusTracker.IsRemembered(nativeItem));
			});
		}

		[Fact]
		public async Task NativeFocusTracksNativeHostedPlainLabelItemMadeFocusableByMapper()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				var mapper = new PropertyMapper<ILabel, ILabelHandler>(LabelHandler.Mapper);
				mapper.AppendToMapping(nameof(ILabel.Text), (handler, label) =>
				{
					var focusable = !string.IsNullOrEmpty(label.Text);
					handler.PlatformView.Focusable = focusable;
					handler.PlatformView.FocusableInTouchMode = focusable;
				});
				handlers.AddHandler<Label>(_ => new LabelHandler(mapper));
				handlers.AddHandler<Entry, EntryHandler>();
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			await InvokeOnMainThreadAsync(async () =>
			{
				var items = new List<Label>();
				var collectionView = new CollectionView
				{
					ItemsSource = new[] { "Item" },
					ItemTemplate = new DataTemplate(() =>
					{
						var item = new Label { Text = string.Empty, IsTextSelectable = false, HeightRequest = 80 };
						items.Add(item);
						return item;
					})
				};
				var entry = new Entry { Text = "Entry" };
				var nativeEntry = entry.ToPlatform(MauiContext);
				var nativeCollection = collectionView.ToPlatform(MauiContext);
				using var host = new LinearLayout(nativeEntry.Context)
				{
					Orientation = global::Android.Widget.Orientation.Vertical,
					FocusableInTouchMode = true
				};
				host.AddView(nativeEntry);
				host.AddView(nativeCollection, 400, 400);

				try
				{
					await host.AttachAndRun(async () =>
					{
						await AssertEventually(() =>
							items.Any(item => item.Handler?.PlatformView is AView { IsAttachedToWindow: true }));
						var item = items.First(item =>
							item.Handler?.PlatformView is AView { IsAttachedToWindow: true });
						Assert.NotNull(item);
						var nativeItem = item.ToPlatform();
						Assert.False(nativeItem.Focusable);
						Assert.False(PlatformFocusTracker.IsRemembered(nativeItem));
						Assert.True(entry.Focus());
						await AssertEventually(() => nativeEntry.HasFocus && entry.IsFocused);

						var focusedCount = 0;
						var unfocusedCount = 0;
						item.Focused += (_, _) => focusedCount++;
						item.Unfocused += (_, _) => unfocusedCount++;
						item.Text = "Late collection focus";
						Assert.True(nativeItem.FocusableInTouchMode);
						Assert.True(nativeItem.RequestFocus());
						await AssertEventually(() =>
							nativeItem.IsFocused && item.IsFocused && !entry.IsFocused);
						Assert.Equal(1, focusedCount);
						Assert.False(PlatformFocusTracker.IsRemembered(nativeItem));

						Assert.True(nativeEntry.RequestFocus());
						await AssertEventually(() => entry.IsFocused && !item.IsFocused);
						Assert.Equal(1, unfocusedCount);
					});
				}
				finally
				{
					host.RemoveAllViews();
					collectionView.Handler?.DisconnectHandler();
					foreach (var item in items)
						item.Handler?.DisconnectHandler();
					entry.Handler?.DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical, ItemSizingStrategy.MeasureAllItems)]
		[InlineData(ItemsLayoutOrientation.Vertical, ItemSizingStrategy.MeasureFirstItem)]
		[InlineData(ItemsLayoutOrientation.Horizontal, ItemSizingStrategy.MeasureAllItems)]
		[InlineData(ItemsLayoutOrientation.Horizontal, ItemSizingStrategy.MeasureFirstItem)]
		public async Task GridItemOffsetsExcludeCrossAxisOuterSpacing(ItemsLayoutOrientation orientation, ItemSizingStrategy sizingStrategy)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new GridItemsLayout(2, orientation);
				var collectionView = new CollectionView
				{
					ItemsLayout = layout,
					ItemSizingStrategy = sizingStrategy,
					FlowDirection = FlowDirection.LeftToRight,
					ItemTemplate = new DataTemplate(() => new Grid
					{
						WidthRequest = 40,
						HeightRequest = 40
					}),
					ItemsSource = new[] { "First", "Second", "Third", "Fourth" }
				};
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recyclerView = handler.PlatformView;

				// Use exact native constraints, not the AtMost click-test helper. Keep both
				// groups visible even at high densities, with two equal cross-axis spans.
				int itemSize = (int)recyclerView.Context.ToPixels(40);
				int viewportSize = 8 * itemSize;
				void MeasureAndLayout()
				{
					int spec = AView.MeasureSpec.MakeMeasureSpec(viewportSize, global::Android.Views.MeasureSpecMode.Exactly);
					recyclerView.Measure(spec, spec);
					recyclerView.Layout(0, 0, viewportSize, viewportSize);
				}

				void AssertChildBounds(int spacing)
				{
					for (int position = 0; position < 4; position++)
					{
						var holder = recyclerView.FindViewHolderForAdapterPosition(position);
						Assert.NotNull(holder);
						var child = holder.ItemView;
						int span = position % 2;
						int group = position / 2;
						int crossStart = span == 0 ? 0 : viewportSize / 2 + spacing / 2;
						int crossEnd = span == 0 ? viewportSize / 2 - spacing / 2 : viewportSize;
						if (orientation == ItemsLayoutOrientation.Vertical && collectionView.FlowDirection == FlowDirection.RightToLeft)
						{
							(crossStart, crossEnd) = (viewportSize - crossEnd, viewportSize - crossStart);
						}
						int mainStart = group * (itemSize + spacing);

						// Raw child bounds exclude decorations: these assert flush outer edges,
						// the full inter-span/inter-group gaps, and remeasured cell dimensions.
						Assert.Equal(crossStart, orientation == ItemsLayoutOrientation.Vertical ? child.Left : child.Top);
						Assert.Equal(crossEnd, orientation == ItemsLayoutOrientation.Vertical ? child.Right : child.Bottom);
						Assert.Equal(mainStart, orientation == ItemsLayoutOrientation.Vertical ? child.Top : child.Left);
						Assert.Equal(mainStart + itemSize, orientation == ItemsLayoutOrientation.Vertical ? child.Bottom : child.Right);
					}
				}

				// Realize and verify the zero-spacing layout before changing either property.
				MeasureAndLayout();
				AssertChildBounds(0);

				// Without spacing, there is no decoration whose offsets RecyclerView would ask for every item.
				Assert.Equal(0, recyclerView.ItemDecorationCount);

				double requestedSpacing = recyclerView.Context.FromPixels(40);
				// Android truncates each half-gap separately; derive the expected pixel gap
				// from density conversion rather than assuming a dp/pixel round trip is exact.
				int expectedSpacing = 2 * (int)recyclerView.Context.ToPixels(requestedSpacing / 2);
				Assert.True(expectedSpacing > 0);
				layout.HorizontalItemSpacing = requestedSpacing;
				layout.VerticalItemSpacing = requestedSpacing;

				// Let the handler replace/invalidate its own decoration via property changes.
				// Do not construct a decoration or manually invalidate decoration/size caches.
				MeasureAndLayout();
				AssertChildBounds(expectedSpacing);
				Assert.Equal(1, recyclerView.ItemDecorationCount);

				if (orientation == ItemsLayoutOrientation.Vertical)
				{
					collectionView.FlowDirection = FlowDirection.RightToLeft;
					MeasureAndLayout();
					AssertChildBounds(expectedSpacing);

					collectionView.FlowDirection = FlowDirection.LeftToRight;
					MeasureAndLayout();
					AssertChildBounds(expectedSpacing);
				}

				// Removing the spacing again removes the decoration and its gaps.
				layout.HorizontalItemSpacing = 0;
				layout.VerticalItemSpacing = 0;
				MeasureAndLayout();
				AssertChildBounds(0);
				Assert.Equal(0, recyclerView.ItemDecorationCount);
			});
		}

		public static TheoryData<System.Type> SafeAreaItemViewTypes
		{
			get
			{
				var data = new TheoryData<System.Type>();
				data.Add(typeof(LayoutViewGroup));
				data.Add(typeof(ContentViewGroup));
				return data;
			}
		}

		[Fact]
		public async Task PushAndPopPageWithCollectionView()
		{
			NavigationPage rootPage = new NavigationPage(new ContentPage());
			ContentPage modalPage = new ContentPage();

			var collectionView = new CollectionView
			{
				ItemsSource = new string[]
				{
				  "Item 1",
				  "Item 2",
				  "Item 3",
				}
			};

			modalPage.Content = collectionView;

			SetupBuilder();

			await CreateHandlerAndAddToWindow<IWindowHandler>(rootPage,
				async (_) =>
				{
					var currentPage = (rootPage as IPageContainer<Page>).CurrentPage;

					await currentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);

					await currentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);

					// Navigate a second time
					await currentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);

					await currentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);
				});


			// Without Exceptions here, the test has passed.
			Assert.Empty((rootPage as IPageContainer<Page>).CurrentPage.Navigation.ModalStack);
		}

		[Fact]
		public async Task NullItemsSourceDisplaysHeaderFooterAndEmptyView()
		{
			SetupBuilder();

			var emptyView = new Label { Text = "Empty" };
			var header = new Label { Text = "Header" };
			var footer = new Label { Text = "Footer" };

			var collectionView = new CollectionView
			{
				ItemsSource = null,
				EmptyView = emptyView,
				Header = header,
				Footer = footer
			};

			ContentPage contentPage = new ContentPage() { Content = collectionView };

			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<IWindowHandler>(contentPage,
				async (_) =>
				{
					await WaitForUIUpdate(frame, collectionView);

					Assert.True(emptyView.Height > 0, "EmptyView should be arranged");
					Assert.True(header.Height > 0, "Header should be arranged");
					Assert.True(footer.Height > 0, "Footer should be arranged");
				});
		}

		[Fact(DisplayName = "CollectionView accessibility item count excludes Header and Footer")]
		public async Task AccessibilityItemCountExcludesHeaderAndFooter()
		{
			SetupBuilder();

			const int itemsSourceCount = 5;

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, itemsSourceCount).Select(i => $"Item {i}").ToList(),
				Header = new Label { Text = "Header" },
				Footer = new Label { Text = "Footer" }
			};

			ContentPage contentPage = new ContentPage() { Content = collectionView };

			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<IWindowHandler>(contentPage,
				async (_) =>
				{
					await WaitForUIUpdate(frame, collectionView);

					var handler = collectionView.Handler as CollectionViewHandler;
					var recyclerView = handler?.PlatformView as AndroidX.RecyclerView.Widget.RecyclerView;

					Assert.NotNull(recyclerView);

					var nodeInfo = recyclerView.CreateAccessibilityNodeInfo();
					var rowCount = nodeInfo?.GetCollectionInfo()?.RowCount ?? -1;

					Assert.Equal(itemsSourceCount, rowCount);
				});
		}

		[Fact(DisplayName = "CollectionView accessibility item count excludes Header, EmptyView and Footer")]
		public async Task AccessibilityItemCountExcludesHeaderEmptyViewAndFooter()
		{
			SetupBuilder();

			const int itemsSourceCount = 0;

			var collectionView = new CollectionView
			{
				ItemsSource = System.Array.Empty<string>(),
				Header = new Label { Text = "Header" },
				EmptyView = new Label { Text = "Empty" },
				Footer = new Label { Text = "Footer" }
			};

			ContentPage contentPage = new ContentPage() { Content = collectionView };

			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<IWindowHandler>(contentPage,
				async (_) =>
				{
					await WaitForUIUpdate(frame, collectionView);

					var handler = collectionView.Handler as CollectionViewHandler;
					var recyclerView = handler?.PlatformView as AndroidX.RecyclerView.Widget.RecyclerView;

					Assert.NotNull(recyclerView);
					Assert.IsType<EmptyViewAdapter>(recyclerView.GetAdapter());

					using var nodeInfo = recyclerView.CreateAccessibilityNodeInfo();
					var rowCount = nodeInfo?.GetCollectionInfo()?.RowCount ?? -1;

					Assert.Equal(itemsSourceCount, rowCount);
				});
		}

		[Fact]
		public async Task ReloadingItemsWithEmptyViewKeepsHeaderFooterAndItemsInPlace()
		{
			SetupBuilder();

			var header = new Label { Text = "Header" };
			var footer = new Label { Text = "Footer" };
			var emptyView = new Label { Text = "Empty" };
			var items = new[] { "Item 1", "Item 2", "Item 3" };

			var collectionView = new CollectionView
			{
				Header = header,
				Footer = footer,
				EmptyView = emptyView,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				}),
				ItemsSource = items
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recyclerView = handler.PlatformView;

				// Every reload swaps the RecyclerView between the empty view adapter and the items adapter,
				// which take their view holders from the same pool
				for (var reload = 0; reload < 30; reload++)
				{
					collectionView.ItemsSource = null;
					LayoutAndGetViewHolder(recyclerView);
					AssertShowsView(header, 0, reload);
					AssertShowsView(emptyView, 1, reload);
					AssertShowsView(footer, 2, reload);

					collectionView.ItemsSource = items;
					LayoutAndGetViewHolder(recyclerView);
					AssertShowsView(header, 0, reload);

					for (var i = 0; i < items.Length; i++)
					{
						var viewHolder = recyclerView.FindViewHolderForAdapterPosition(i + 1);
						Assert.True(viewHolder is TemplatedItemViewHolder templatedViewHolder && Equals(templatedViewHolder.View?.BindingContext, items[i]),
							$"Reload {reload}: position {i + 1} should show {items[i]}, but shows {Describe(viewHolder)}");
					}

					AssertShowsView(footer, items.Length + 1, reload);
				}

				static string Describe(global::AndroidX.RecyclerView.Widget.RecyclerView.ViewHolder viewHolder) => viewHolder switch
				{
					SimpleViewHolder s => $"{(s.View as Label)?.Text} (view type {viewHolder.ItemViewType})",
					TemplatedItemViewHolder t => $"{t.View?.BindingContext} (view type {viewHolder.ItemViewType})",
					_ => $"{viewHolder}",
				};

				void AssertShowsView(View view, int position, int reload)
				{
					var viewHolder = recyclerView.FindViewHolderForAdapterPosition(position);
					Assert.True(viewHolder is SimpleViewHolder simpleViewHolder && simpleViewHolder.View == view,
						$"Reload {reload}: position {position} should show {((Label)view).Text}, but shows {Describe(viewHolder)}");
				}
			});
		}

		[Theory]
		[InlineData(ScrollAnchorMode.None)]
		[InlineData(ScrollAnchorMode.End)]
		public async Task VerticalListInScrollViewDefersOffscreenItemsUntilAfterFirstLayout(ScrollAnchorMode anchorMode)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<ScrollView, ScrollViewHandler>();
			}));

			const int itemCount = 40;
			const double itemHeight = 60;
			var collectionView = new CollectionView
			{
				AnchorMode = anchorMode,
				ItemsSource = Enumerable.Range(0, itemCount).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { HeightRequest = itemHeight };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var below = new Label { Text = "Below the list" };
			var page = new ContentPage
			{
				Content = new ScrollView
				{
					Content = new VerticalStackLayout
					{
						Children = { new Label { Text = "Above the list", HeightRequest = 100 }, collectionView, below }
					}
				}
			};

			RecyclerView recyclerView = null;
			var firstLayoutChildCount = -1;
			double firstLayoutListHeight = -1;
			System.EventHandler<AView.LayoutChangeEventArgs> onLayout = (_, _) =>
			{
				if (firstLayoutChildCount < 0)
				{
					firstLayoutChildCount = recyclerView.ChildCount;
					firstLayoutListHeight = collectionView.Height;
				}
			};
			collectionView.HandlerChanged += (_, _) =>
			{
				if (collectionView.Handler?.PlatformView is RecyclerView platformView && recyclerView is null)
				{
					recyclerView = platformView;
					recyclerView.LayoutChange += onLayout;
				}
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
			{
				Assert.NotNull(recyclerView);
				await AssertEventually(() => recyclerView.ChildCount == itemCount);
				recyclerView.LayoutChange -= onLayout;

				// The first layout realizes only the items that can be on screen, while the page is already laid out
				// with the estimated height of the whole list. A scroll anchor positions the first layout, so it
				// keeps laying out the whole list.
				if (anchorMode == ScrollAnchorMode.None)
				{
					Assert.InRange(firstLayoutChildCount, 1, itemCount - 1);
				}
				else
				{
					Assert.Equal(itemCount, firstLayoutChildCount);
				}

				Assert.Equal(itemCount * itemHeight, firstLayoutListHeight, 1);
				Assert.Equal(0, recyclerView.ComputeVerticalScrollOffset());

				Assert.Equal(itemCount * itemHeight, collectionView.Height, 1);
				await AssertEventually(() => System.Math.Abs(recyclerView.Height - MauiContext.Context.ToPixels(collectionView.Height)) < 2);
				await AssertEventually(() => System.Math.Abs(below.Y - (collectionView.Y + collectionView.Height)) < 1);
			});
		}

		[Fact]
		public async Task ScrolledDoesNotFireWhenDeferredFirstLayoutCompletes()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			const int itemCount = 50;
			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, itemCount).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 60 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var scrolledCount = 0;
			collectionView.Scrolled += (_, _) => scrolledCount++;

			// A vertical stack measures the list with an unbounded height, so its first layout realizes only the visible part.
			var page = new ContentPage { Content = new VerticalStackLayout { Children = { collectionView } } };

			RecyclerView recyclerView = null;
			var firstLayoutChildCount = -1;
			System.EventHandler<AView.LayoutChangeEventArgs> onLayout = (_, _) =>
			{
				if (firstLayoutChildCount < 0)
				{
					firstLayoutChildCount = recyclerView.ChildCount;
				}
			};
			collectionView.HandlerChanged += (_, _) =>
			{
				if (collectionView.Handler?.PlatformView is RecyclerView platformView && recyclerView is null)
				{
					recyclerView = platformView;
					recyclerView.LayoutChange += onLayout;
				}
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
			{
				Assert.NotNull(recyclerView);
				await AssertEventually(() => recyclerView.ChildCount == itemCount);
				recyclerView.LayoutChange -= onLayout;
				await AssertEventually(() => System.Math.Abs(recyclerView.Height - MauiContext.Context.ToPixels(collectionView.Height)) < 2);

				Assert.InRange(firstLayoutChildCount, 1, itemCount - 1);
				Assert.Equal(0, scrolledCount);
			});
		}

		[Fact]
		public async Task Issue40308EmptyViewDoesNotLogImproperRequestLayoutWhenSiblingChanges()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<ScrollView, ScrollViewHandler>();
				handlers.AddHandler<BoxView, Microsoft.Maui.Controls.Handlers.BoxViewHandler>();
			}));

			var photos = new ObservableCollection<string>();
			var sibling = new Label { Text = "Sibling control" };
			var expanded = false;
			var changeLayout = new Microsoft.Maui.Controls.Button { Text = "Change sibling layout" };
			changeLayout.Clicked += (_, _) =>
			{
				expanded = !expanded;
				sibling.HeightRequest = expanded ? 100 : -1;
			};
			var collectionView = new CollectionView
			{
				ItemsSource = photos,
				HeightRequest = 180,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal) { ItemSpacing = 8 },
				EmptyView = new Label
				{
					Text = "No photo yet",
					HorizontalOptions = LayoutOptions.Center,
					VerticalOptions = LayoutOptions.Center
				},
				ItemTemplate = new DataTemplate(() =>
				{
					var image = new Image { HeightRequest = 150, WidthRequest = 150 };
					image.SetBinding(Image.SourceProperty, ".");
					return image;
				})
			};
			var page = new ContentPage
			{
				Content = new ScrollView
				{
					Content = new VerticalStackLayout
					{
						Padding = 16,
						Spacing = 12,
						Children =
						{
							changeLayout,
							sibling,
							collectionView,
							new BoxView { HeightRequest = 900, Color = Colors.LightGray },
							new Label { Text = "Scroll back up to bring the CollectionView into view again." }
						}
					}
				}
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
			{
				var recyclerView = Assert.IsType<CollectionViewHandler>(collectionView.Handler).PlatformView;
				await WaitForIssue40308Frames(recyclerView);
				var itemView = Assert.IsType<EmptyViewContentView>(
					recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView);
				Assert.True(itemView.IsAttachedToWindow);

				// View.toString() starts with the native class and instance hash, before changing bounds/flags.
				var nativeIdentity = itemView.ToString().Split(' ')[0];
				var marker = $"Issue40308-{System.Guid.NewGuid():N}";
				var arrangedDuringLayout = false;
				System.EventHandler<AView.LayoutChangeEventArgs> onLayout = (_, _) =>
				{
					arrangedDuringLayout |= itemView.IsInLayout;
				};

				recyclerView.LayoutChange += onLayout;
				try
				{
					global::Android.Util.Log.Warn("Maui40308", $"{marker}-start");
					for (var pass = 0; pass < 2; pass++)
					{
						arrangedDuringLayout = false;
						var previousY = collectionView.Y;
						((IButtonController)changeLayout).SendClicked();
						await WaitForIssue40308Frames(recyclerView);

						Assert.True(arrangedDuringLayout, "The attached EmptyView must participate in native layout.");
						Assert.NotEqual(previousY, collectionView.Y);
					}
					global::Android.Util.Log.Warn("Maui40308", $"{marker}-end");

					// Observe the real ViewRootImpl diagnostic, including requests RecyclerView may
					// intercept before they reach an ancestor RequestLayout override. Never clear logcat.
					var log = await ReadIssue40308Logcat();
					var start = log.IndexOf($"{marker}-start", System.StringComparison.Ordinal);
					var end = log.IndexOf($"{marker}-end", System.StringComparison.Ordinal);
					Assert.True(start >= 0 && end > start,
						$"Both log markers must be readable; missing/truncated logcat is not a pass.\n{log}");
					var warnings = log.Substring(start, end - start).Split('\n').Where(line =>
						line.Contains("requestLayout() improperly called", System.StringComparison.Ordinal) &&
						line.Contains(nativeIdentity, System.StringComparison.Ordinal));
					Assert.True(!warnings.Any(), string.Join("\n", warnings));
				}
				finally
				{
					recyclerView.LayoutChange -= onLayout;
				}
			});
		}

		[Fact]
		public async Task DisconnectingWhileEmptyViewLayoutIsQueuedDoesNotCrash()
		{
			SetupBuilder();

			var host = new Grid();

			await CreateHandlerAndAddToWindow<LayoutHandler>(host, async _ =>
			{
				var collectionView = new CollectionView
				{
					ItemsSource = System.Array.Empty<string>(),
					EmptyView = new Label { Text = "Empty" }
				};

				host.Add(collectionView);

				var handler = Assert.IsType<CollectionViewHandler>(collectionView.Handler);
				var platformView = handler.PlatformView;

				Assert.True(platformView.IsAttachedToWindow);
				Assert.IsType<EmptyViewAdapter>(platformView.GetAdapter());
				Assert.Null(platformView.FindViewHolderForAdapterPosition(0));

				handler.GetDesiredSize(317, 241);

				host.Remove(collectionView);
				((IElementHandler)handler).DisconnectHandler();

				Assert.Null(((IElementHandler)handler).PlatformView);

				var nextLooperTurn = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				MauiContext.Context.GetActivity().Window.DecorView.Post(() => nextLooperTurn.SetResult(true));
				await nextLooperTurn.Task.WaitAsync(System.TimeSpan.FromSeconds(5));
			});
		}

		[Fact]
		public async Task GroupedCollectionViewEmptyViewTracksOuterGroupCount()
		{
			SetupBuilder();

			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new()
			};
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				EmptyView = new Label { Text = "Empty" }
			};
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);
				Assert.IsNotType<EmptyViewAdapter>(handler.PlatformView.GetAdapter());

				groups.RemoveAt(0);
				await AssertEventually(() => handler.PlatformView.GetAdapter() is EmptyViewAdapter);

				groups.Add(new());
				await AssertEventually(() => handler.PlatformView.GetAdapter() is not EmptyViewAdapter);

				groups[0].Add("Item 1");
				await AssertEventually(() => handler.PlatformView.GetAdapter().ItemCount == 1);

				groups[0].RemoveAt(0);
				await AssertEventually(() =>
					handler.PlatformView.GetAdapter() is not EmptyViewAdapter &&
					handler.PlatformView.GetAdapter().ItemCount == 0);

				groups.Add(new() { "Item 1", "Item 2" });
				await AssertEventually(() => handler.PlatformView.GetAdapter().ItemCount == 2);

				groups.RemoveAt(1);
				await AssertEventually(() =>
					handler.PlatformView.GetAdapter() is not EmptyViewAdapter &&
					handler.PlatformView.GetAdapter().ItemCount == 0);

				groups.Add(new() { "Item 1", "Item 2" });
				await AssertEventually(() => handler.PlatformView.GetAdapter().ItemCount == 2);

				groups.RemoveAt(0);
				await AssertEventually(() =>
					handler.PlatformView.GetAdapter() is not EmptyViewAdapter &&
					handler.PlatformView.GetAdapter().ItemCount == 2);

				groups.RemoveAt(0);
				await AssertEventually(() => handler.PlatformView.GetAdapter() is EmptyViewAdapter);
			});
		}

		[Fact]
		public async Task GroupedCollectionViewWithHeaderEmptyViewTracksOuterGroupCount()
		{
			SetupBuilder();

			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new()
			};
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				GroupHeaderTemplate = new DataTemplate(() => new Label { Text = "Group" }),
				ItemsSource = groups,
				EmptyView = new Label { Text = "Empty" }
			};
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);
				await AssertEventually(() =>
				{
					var adapter = handler.PlatformView.GetAdapter();
					return adapter is not EmptyViewAdapter && adapter.ItemCount == 1;
				});

				groups.RemoveAt(0);
				await AssertEventually(() => handler.PlatformView.GetAdapter() is EmptyViewAdapter);
			});
		}

		[Fact(DisplayName = "Grouped source positions track group and item changes")]
		public async Task GroupedSourcePositionsTrackGroupAndItemChanges()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<ObservableCollection<string>>
				{
					new() { "a", "b" },
					new(),
					new() { "c" },
				};
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(() => new Label()),
					GroupFooterTemplate = new DataTemplate(() => new Label()),
				};

				using var source = new ObservableGroupedSource(collectionView, new MockCollectionChangedNotifier())
				{
					HasHeader = true,
					HasFooter = true,
				};

				AssertPositionsMatchGroups(source, groups);

				groups[0].Add("d");
				AssertPositionsMatchGroups(source, groups);

				groups[1].Insert(0, "e");
				AssertPositionsMatchGroups(source, groups);

				groups[2].RemoveAt(0);
				AssertPositionsMatchGroups(source, groups);

				groups.Add(new() { "f", "g", "h" });
				AssertPositionsMatchGroups(source, groups);

				groups.Insert(0, new() { "i" });
				AssertPositionsMatchGroups(source, groups);

				groups.Move(0, 3);
				AssertPositionsMatchGroups(source, groups);

				groups.RemoveAt(1);
				AssertPositionsMatchGroups(source, groups);

				groups[0] = new() { "j", "k", "l", "m" };
				AssertPositionsMatchGroups(source, groups);

				groups.Clear();
				AssertPositionsMatchGroups(source, groups);
			});

			static void AssertPositionsMatchGroups(ObservableGroupedSource source, IList<ObservableCollection<string>> groups)
			{
				// Each group contributes its header, its items and its footer; the source adds its own header and footer.
				var expectedCount = 2;

				foreach (var group in groups)
				{
					expectedCount += group.Count + 2;
				}

				Assert.Equal(expectedCount, source.Count);
				Assert.Equal(groups.Count, source.GroupCount);

				var position = 1;

				for (int g = 0; g < groups.Count; g++)
				{
					for (int index = 0; index < groups[g].Count + 2; index++, position++)
					{
						Assert.Equal((g, index), source.GetGroupAndIndex(position));
						Assert.Equal(index == 0, source.IsGroupHeader(position));
						Assert.Equal(index == groups[g].Count + 1, source.IsGroupFooter(position));

						var expectedItem = index == 0 || index == groups[g].Count + 1 ? (object)groups[g] : groups[g][index - 1];
						Assert.Same(expectedItem, source.GetItem(position));
					}
				}

				Assert.True(source.IsFooter(position));
			}
		}

		[Fact]
		public async Task ReorderingAcrossGroupsUpdatesWarmedGroupOffsets()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var first = new ObservableCollection<string> { "a", "b" };
				var second = new ObservableCollection<string> { "c" };
				var view = new CollectionView
				{
					IsGrouped = true,
					CanMixGroups = true,
					ItemsSource = new[] { first, second },
				};
				using var adapter = new ReorderableItemsViewAdapter<CollectionView, IGroupableItemsViewSource>(view);
				var source = adapter.ItemsSource;
				Assert.Equal(3, adapter.ItemCount);
				Assert.Equal((0, 1), source.GetGroupAndIndex(1));

				Assert.True(adapter.OnItemMove(0, 2));

				Assert.Equal(new[] { "b" }, first);
				Assert.Equal(new[] { "c", "a" }, second);
				Assert.Equal((1, 0), source.GetGroupAndIndex(1));
				Assert.Equal("c", source.GetItem(1));
				Assert.Equal("a", source.GetItem(2));
			});
		}

		[Fact]
		public async Task HeaderRefreshReadsLiveGroupSizesFromPlainLists()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a", "b" };
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new[] { first, new List<string> { "c" } },
				};
				using var adapter = new ReorderableItemsViewAdapter<CollectionView, IGroupableItemsViewSource>(view);
				Assert.Equal(3, adapter.ItemCount);

				first.RemoveAt(1);
				view.Header = "Header";

				Assert.Equal(3, adapter.ItemCount);
				Assert.Equal((1, 0), adapter.ItemsSource.GetGroupAndIndex(2));
				Assert.Equal("c", adapter.ItemsSource.GetItem(2));
			});
		}

		//src/Compatibility/Core/tests/Android/RendererTests.cs
		[Fact(DisplayName = "EmptySource should have a count of zero")]
		[Trait("Category", "CollectionView")]
		public void EmptySourceCountIsZero()
		{
			var emptySource = new EmptySource();
			var count = emptySource.Count;
			Assert.Equal(0, count);
		}

		//src/Compatibility/Core/tests/Android/ObservableItemsSourceTests.cs#L52
		[Fact(DisplayName = "CollectionView with SnapPointsType set should not crash")]
		public async Task SnapPointsDoNotCrashOnOlderAPIs()
		{
			SetupBuilder();

			var collectionView = new CollectionView();

			var itemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			{
				SnapPointsType = SnapPointsType.Mandatory
			};
			collectionView.ItemsLayout = itemsLayout;

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);

				var platformView = handler.PlatformView;

				collectionView.Handler = null;
			});
		}

		//src/Compatibility/Core/tests/Android/ObservableItemsSourceTests.cs#L52
		[Fact(DisplayName = "ObservableCollection modifications are reflected after UI thread processes them")]
		public async Task ObservableSourceItemsCountConsistent()
		{
			SetupBuilder();

			var source = new ObservableCollection<string>();
			source.Add("Item 1");
			source.Add("Item 2");
			var ois = ItemsSourceFactory.Create(source, Application.Current, new MockCollectionChangedNotifier());

			Assert.Equal(2, ois.Count);

			source.Add("Item 3");
			var count = 0;
			await InvokeOnMainThreadAsync(() =>
			{
				count = ois.Count;
				Assert.Equal(3, ois.Count);
			});
		}

		[Theory]
		[InlineData(-1)]
		[InlineData(2)]
		[InlineData(int.MaxValue)]
		public void ObservableSourceInvalidIndexReturnsNull(int index)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "First", "Second" };
			using var source = new ObservableItemsSource(items, Application.Current, new MockCollectionChangedNotifier());

			Assert.Null(source.ElementAt(index));
			Assert.Equal("First", source.ElementAt(0));
			Assert.Equal("Second", source.ElementAt(1));
		}

		[Fact]
		public async Task ObservableSourceClearedCollectionReturnsNull()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var items = new ObservableCollection<string> { "First" };
				using var source = new ObservableItemsSource(items, Application.Current, new MockCollectionChangedNotifier());
				items.Clear();

				Assert.Null(source.ElementAt(0));
				Assert.Equal(0, source.Count);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task QueuedProjectedInsertsPreserveTheRowsFromEachNotification(bool secondEditOnUIThread, bool grouped)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var items = new ProjectingNotifyingGroup();
				var owner = new CollectionView
				{
					IsGrouped = grouped,
					ItemsSource = grouped ? new[] { items } : items
				};
				owner.ItemTapped += (_, _) => { };
				var notifier = new MockCollectionChangedNotifier();
				using IItemsViewSource source = grouped
					? new ObservableGroupedSource(owner, notifier)
					: new ObservableItemsSource(items, owner, notifier);
				var survivor = source.GetItem(0);
				var worker = new System.Threading.Thread(() =>
				{
					items.InsertFirst(2);
					if (!secondEditOnUIThread)
						items.InsertFirst(3);
				});
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));
				if (secondEditOnUIThread)
					items.InsertFirst(3);

				Assert.Equal(0, notifier.InsertCount);
				if (!grouped)
				{
					Assert.Equal(2, source.Count);
					Assert.Same(survivor, source.GetItem(0));
					Assert.Null(source.GetItem(2));
				}
				await AssertEventually(() => notifier.InsertCount == 2);
				if (!grouped)
					Assert.Equal(4, source.Count);
				Assert.Equal("Item 3", source.GetItem(0).ToString());
				Assert.Equal("Item 2", source.GetItem(1).ToString());
				Assert.Same(survivor, source.GetItem(2));
				if (!grouped)
					Assert.Equal("Item 1", source.GetItem(3).ToString());
			});
		}

		[Fact]
		public Task QueuedProjectedResetReportsEmptySourceBeforeAdd()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(async () =>
			{
				var items = new ProjectingNotifyingGroup();
				var owner = new CollectionView { ItemsSource = items };
				owner.ItemTapped += (_, _) => { };
				using var source = new ObservableItemsSource(items, owner, new MockCollectionChangedNotifier());
				Assert.Equal("Item 0", source.GetItem(0).ToString());
				var changes = new List<(NotifyCollectionChangedAction Action, int Count, string First)>();
				source.CollectionItemsSourceChanged += (_, args) =>
					changes.Add((args.Action, source.Count, source.GetItem(0)?.ToString()));
				var worker = new System.Threading.Thread(() =>
				{
					items.Clear();
					items.InsertFirst(2);
				});
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));

				Assert.Empty(changes);
				await AssertEventually(() => changes.Count == 2);
				Assert.Equal((NotifyCollectionChangedAction.Reset, 0, (string)null), changes[0]);
				Assert.Equal((NotifyCollectionChangedAction.Add, 1, "Item 2"), changes[1]);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task TapOptInBeforeSourceReceivesEditDoesNotReplayTheChange(bool remove)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var items = new ProjectingNotifyingGroup();
				var view = new CollectionView
				{
					ItemsSource = items,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" })
				};
				items.CollectionChanged += (_, _) =>
				{
					if (!view.IsItemTapEnabled)
						view.ItemTapped += (_, _) => { };
				};

				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				LayoutAndGetViewHolder(platform);
				var holder = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(remove ? 1 : 0));
				var displayed = holder.View.BindingContext;
				var adapter = Assert.IsAssignableFrom<IItemsViewAdapter>(platform.GetAdapter());

				if (remove)
				{
					items.RemoveFirst();
					Assert.Equal(1, adapter.ItemsSource.Count);
					Assert.Same(displayed, adapter.ItemsSource.GetItem(0));
				}
				else
				{
					items.InsertFirst(2);
					Assert.Equal(3, adapter.ItemsSource.Count);
					Assert.Equal("Item 2", adapter.ItemsSource.GetItem(0).ToString());
					Assert.Same(displayed, adapter.ItemsSource.GetItem(1));
					Assert.Equal("Item 1", adapter.ItemsSource.GetItem(2).ToString());
				}

				items.InsertFirst(3);

				Assert.Equal(remove ? 2 : 4, adapter.ItemsSource.Count);
				Assert.Equal("Item 3", adapter.ItemsSource.GetItem(0).ToString());
				Assert.Same(displayed, adapter.ItemsSource.GetItem(remove ? 1 : 2));
			});
		}

		[Fact]
		public Task GroupedTapOptInBeforeSourceReceivesInsertDoesNotDuplicateRow()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var group = new ProjectingNotifyingGroup();
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new[] { group },
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" })
				};
				group.CollectionChanged += (_, _) =>
				{
					if (!view.IsItemTapEnabled)
						view.ItemTapped += (_, _) => { };
				};

				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				LayoutAndGetViewHolder(platform);
				Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(0));
				var source = Assert.IsAssignableFrom<IItemsViewAdapter>(platform.GetAdapter()).ItemsSource;

				group.InsertFirst(2);
				Assert.Equal(3, source.Count);
				Assert.Equal("Item 2", source.GetItem(0).ToString());
				Assert.Equal("Item 0", source.GetItem(1).ToString());
				Assert.Equal("Item 1", source.GetItem(2).ToString());

				group.InsertFirst(3);
				Assert.Equal(4, source.Count);
				Assert.Equal("Item 3", source.GetItem(0).ToString());
				Assert.Equal("Item 2", source.GetItem(1).ToString());
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task UnequalReplacementIsNotReplayedWhenTapOptInOverlaps(bool expand)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var items = new RangeNotifyingEnumerable();
				var view = new CollectionView
				{
					ItemsSource = items,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" })
				};
				items.CollectionChanged += (_, _) =>
				{
					if (!view.IsItemTapEnabled)
						view.ItemTapped += (_, _) => { };
				};

				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				LayoutAndGetViewHolder(platform);
				var source = Assert.IsAssignableFrom<IItemsViewAdapter>(platform.GetAdapter()).ItemsSource;

				items.ReplaceRange(0, expand ? 1 : 2, expand ? [2, 3] : [2]);
				Assert.Equal(expand ? 3 : 1, source.Count);
				Assert.Equal(2, source.GetItem(0));
				if (expand)
				{
					Assert.Equal(3, source.GetItem(1));
					Assert.Equal(1, source.GetItem(2));
				}

				items.ReplaceRange(0, 1, [4, 5]);
				Assert.Equal(expand ? 4 : 2, source.Count);
				Assert.Equal(4, source.GetItem(0));
				Assert.Equal(5, source.GetItem(1));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task FirstMoveAfterTapOptInKeepsProjectedOrder(bool enableInsideNotification)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var items = new ProjectingNotifyingGroup();
				for (int i = 2; i < 40; i++)
					items.Append(i);

				var view = new CollectionView
				{
					ItemsSource = items,
					ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 80, Text = "Row" })
				};
				if (enableInsideNotification)
					items.CollectionChanged += (_, _) => EnableTaps();

				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;
				Assert.Null(platform.FindViewHolderForAdapterPosition(39));
				var source = Assert.IsAssignableFrom<IItemsViewAdapter>(platform.GetAdapter()).ItemsSource;

				if (!enableInsideNotification)
					EnableTaps();
				items.Move(39, 0);

				Assert.Equal(40, source.Count);
				Assert.Equal("Item 39", source.GetItem(0).ToString());
				Assert.Same(displayed, source.GetItem(1));
				Assert.Equal("Item 38", source.GetItem(39).ToString());

				items.Move(0, 39);
				Assert.Same(displayed, source.GetItem(0));
				Assert.Equal("Item 39", source.GetItem(39).ToString());

				void EnableTaps()
				{
					if (!view.IsItemTapEnabled)
						view.ItemTapped += (_, _) => { };
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task GroupedFirstMoveKeepsProjectedSelection(bool moveSelectedRow)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var group = new ProjectingNotifyingGroup();
				group.Append(2);
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new[] { group },
					SelectionMode = SelectionMode.Multiple,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" })
				};
				view.ItemTapped += (_, _) => { };

				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var selected = holder.View.BindingContext;
				Assert.True(holder.ItemView.PerformClick());
				Assert.Same(selected, Assert.Single(view.SelectedItems));

				group.Move(moveSelectedRow ? 0 : 1, 2);

				var adapter = platform.GetAdapter();
				var source = Assert.IsAssignableFrom<IItemsViewAdapter>(adapter).ItemsSource;
				var selectedPosition = moveSelectedRow ? 2 : 0;
				Assert.Equal(moveSelectedRow ? "Item 1" : "Item 0", source.GetItem(0).ToString());
				Assert.Equal("Item 2", source.GetItem(1).ToString());
				Assert.Equal(moveSelectedRow ? "Item 0" : "Item 1", source.GetItem(2).ToString());
				Assert.Same(selected, source.GetItem(selectedPosition));
				LayoutAndGetViewHolder(platform);
				var rebound = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(selectedPosition));
				adapter.OnBindViewHolder(rebound, selectedPosition);
				Assert.Same(selected, rebound.View.BindingContext);
				Assert.True(rebound.IsSelected);
				Assert.True(rebound.ItemView.PerformClick());
				Assert.Empty(view.SelectedItems);
			});
		}

		[Fact]
		public Task GroupedSnapshotFirstReadInsideMoveDoesNotReplayIt()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var group = new ProjectingNotifyingGroup();
				group.Append(2);
				var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { group } };
				ObservableGroupedSource source = null;
				group.CollectionChanged += (_, _) =>
				{
					view.ItemTapped += (_, _) => { };
					Assert.Equal("Item 1", source.GetItem(0).ToString());
				};
				using var grouped = new ObservableGroupedSource(view, new MockCollectionChangedNotifier());
				source = grouped;

				group.Move(0, 2);

				Assert.Equal("Item 1", grouped.GetItem(0).ToString());
				Assert.Equal("Item 2", grouped.GetItem(1).ToString());
				Assert.Equal("Item 0", grouped.GetItem(2).ToString());
			});
		}

		[Fact]
		public async Task TapOptInDoesNotReplayQueuedRemovalIntoNewSnapshot()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var items = new ProjectingNotifyingGroup();
				var owner = new CollectionView();
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableItemsSource(items, owner, notifier);
				var removedItem = source.GetItem(0);
				var worker = new System.Threading.Thread(items.RemoveFirst);
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));

				Assert.Equal(0, notifier.RemoveCount);
				owner.ItemTapped += (_, _) => { };
				source.KeepDisplayedItem(0, removedItem);
				await AssertEventually(() => notifier.RemoveCount == 1);

				Assert.Equal(1, source.Count);
				Assert.Equal("Item 1", source.GetItem(0)?.ToString());
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task GroupedTapOptInDuringQueuedReplacePreservesSurvivingHolder(bool groupHeader, bool appendSibling)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(async () =>
			{
				var group = new ProjectingNotifyingGroup();
				var groups = new ObservableCollection<ProjectingNotifyingGroup> { group };
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = groupHeader ? new DataTemplate(() => new Label { Text = "Header" }) : null,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = SelectionMode.Multiple
				};
				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var adapter = platform.GetAdapter();
				var grouped = Assert.IsType<ObservableGroupedSource>(Assert.IsAssignableFrom<IItemsViewAdapter>(adapter).ItemsSource);
				var child = Assert.IsType<ObservableItemsSource>(grouped.GetGroupItemsViewSource(0));
				var applied = false;
				child.CollectionItemsSourceChanged += (_, _) => applied = true;
				LayoutAndGetViewHolder(platform);

				var worker = new System.Threading.Thread(() =>
				{
					group.ReplaceLastItem();
					if (appendSibling)
						groups.Add(new());
				});
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));
				view.ItemTapped += (_, _) => { };
				LayoutAndGetViewHolder(platform);

				var position = groupHeader ? 1 : 0;
				var holder = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(position));
				var displayed = holder.View.BindingContext;
				Assert.Equal("Item 0", displayed.ToString());
				Assert.False(applied);
				await AssertEventually(() => applied && (!appendSibling || grouped.GroupCount == 2));

				Assert.Same(displayed, grouped.GetItem(position));
				Assert.Equal("Item 2", grouped.GetItem(position + 1).ToString());
				Assert.True(holder.ItemView.PerformClick());
				Assert.Same(displayed, Assert.Single(view.SelectedItems));
				adapter.OnViewRecycled(holder);
				adapter.OnBindViewHolder(holder, position);
				Assert.Same(displayed, holder.View.BindingContext);
				Assert.True(holder.IsSelected);
				Assert.True(holder.ItemView.PerformClick());
				Assert.Empty(view.SelectedItems);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task GroupedTapOptInDuringQueuedReplaceAndMoveKeepsRowsInTheirGroups(bool moveFirstGroup)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(async () =>
			{
				var group = new ProjectingNotifyingGroup();
				var sibling = new[] { "Sibling" }.Where(_ => true);
				var groups = new ObservableCollection<System.Collections.IEnumerable> { group, sibling };
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = SelectionMode.Multiple
				};
				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var adapter = platform.GetAdapter();
				var grouped = Assert.IsType<ObservableGroupedSource>(Assert.IsAssignableFrom<IItemsViewAdapter>(adapter).ItemsSource);
				LayoutAndGetViewHolder(platform);
				var siblingHolder = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(2));
				Assert.Equal("Sibling", siblingHolder.View.BindingContext);

				var worker = new System.Threading.Thread(() =>
				{
					group.ReplaceLastItem();
					groups.Move(moveFirstGroup ? 0 : 1, moveFirstGroup ? 1 : 0);
				});
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));

				ItemTappedEventArgs tapped = null;
				view.ItemTapped += (_, args) => tapped = args;
				LayoutAndGetViewHolder(platform);
				await AssertEventually(() => !grouped.HasQueuedDeferredChanges);

				Assert.Same(sibling, grouped.GetGroup(0));
				Assert.Equal("Sibling", grouped.GetItem(0));
				Assert.Equal("Item 2", grouped.GetItem(2).ToString());
				LayoutAndGetViewHolder(platform);
				var rebound = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(2));
				Assert.Equal("Item 2", rebound.View.BindingContext.ToString());
				Assert.True(rebound.ItemView.PerformClick());
				Assert.Same(group, tapped.Group);
				Assert.Same(rebound.View.BindingContext, tapped.Item);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task TapOptInDuringFirstBindingPreservesRecycledSelection(bool grouped)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var items = new ProjectingNotifyingItemsSource();
				var view = new CollectionView
				{
					IsGrouped = grouped,
					ItemsSource = grouped ? new[] { items } : items,
					SelectionMode = SelectionMode.Multiple
				};
				void OnTap(object sender, ItemTappedEventArgs args) { }
				view.ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.BindingContextChanged += (_, _) =>
					{
						if (label.BindingContext is not null && !view.IsItemTapEnabled)
							view.ItemTapped += OnTap;
					};
					return label;
				});
				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var adapter = platform.GetAdapter();
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;
				Assert.True(view.IsItemTapEnabled);
				Assert.True(holder.ItemView.PerformClick());
				Assert.Same(displayed, Assert.Single(view.SelectedItems));

				adapter.OnViewRecycled(holder);
				adapter.OnBindViewHolder(holder, 0);

				Assert.Same(displayed, holder.View.BindingContext);
				Assert.True(holder.IsSelected);
				Assert.True(holder.ItemView.PerformClick());
				Assert.Empty(view.SelectedItems);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task FirstBindDuringQueuedEditPreservesSurvivingTappedRowOnRebind(bool insertBefore, bool enableAfterHandlerCreation)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var items = new ProjectingNotifyingGroup();
				var view = new CollectionView
				{
					ItemsSource = items,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = SelectionMode.Multiple
				};
				void OnTap(object sender, ItemTappedEventArgs args) { }
				if (!enableAfterHandlerCreation)
					view.ItemTapped += OnTap;

				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				if (enableAfterHandlerCreation)
					view.ItemTapped += OnTap;

				var adapter = platform.GetAdapter();
				var source = Assert.IsType<UngroupedItemsSource>(Assert.IsAssignableFrom<IItemsViewAdapter>(adapter).ItemsSource);
				var worker = new System.Threading.Thread(() =>
				{
					if (insertBefore)
						items.InsertFirst(2);
					else
						items.ReplaceLastItem();
				});
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));

				Assert.True(source.DeferredItemsSource.HasQueuedDeferredChanges);
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;
				Assert.Equal("Item 0", displayed.ToString());
				await AssertEventually(() => !source.DeferredItemsSource.HasQueuedDeferredChanges);

				var position = insertBefore ? 1 : 0;
				Assert.True(holder.ItemView.PerformClick());
				Assert.Same(displayed, Assert.Single(view.SelectedItems));
				adapter.OnViewRecycled(holder);
				adapter.OnBindViewHolder(holder, position);
				Assert.Same(displayed, holder.View.BindingContext);
				Assert.True(holder.IsSelected);
				Assert.True(holder.ItemView.PerformClick());
				Assert.Empty(view.SelectedItems);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LateTapOptInCannotSeedFirstBindFromQueuedProjectedInsertion(bool optOutBeforeDrain)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var items = new ProjectingNotifyingGroup();
				var view = new CollectionView
				{
					ItemsSource = items,
					ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 80, Text = "Row" })
				};
				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var adapter = Assert.IsAssignableFrom<IItemsViewAdapter>(platform.GetAdapter());
				var source = Assert.IsType<ObservableItemsSource>(Assert.IsType<UngroupedItemsSource>(adapter.ItemsSource).DeferredItemsSource);

				var worker = new System.Threading.Thread(() => items.InsertFirst(2));
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));
				Assert.True(source.HasQueuedDeferredChanges);

				var taps = new List<ItemTappedEventArgs>();
				void OnItemTapped(object sender, ItemTappedEventArgs args) => taps.Add(args);
				view.ItemTapped += OnItemTapped;
				var firstBind = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.Equal("Item 2", firstBind.View.BindingContext.ToString());
				if (optOutBeforeDrain)
					view.ItemTapped -= OnItemTapped;

				await AssertEventually(() => !source.HasQueuedDeferredChanges);
				if (optOutBeforeDrain)
					view.ItemTapped += OnItemTapped;
				LayoutAndGetViewHolder(platform);

				Assert.Equal("Item 2", source.GetItem(0).ToString());
				Assert.Equal("Item 0", source.GetItem(1).ToString());
				Assert.Equal("Item 1", source.GetItem(2).ToString());
				for (var position = 0; position < 3; position++)
				{
					var holder = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(position));
					Assert.Same(source.GetItem(position), holder.View.BindingContext);
				}

				var shifted = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(1));
				Assert.True(shifted.ItemView.PerformClick());
				await AssertEventually(() => taps.Count > 0);
				var tap = Assert.Single(taps);
				Assert.Same(shifted.View.BindingContext, tap.Item);
				Assert.Equal(1, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task GroupedFirstBindDuringQueuedInsertionUsesPreEditSnapshot(bool appendAfterHandlerCreation, bool lateOptIn)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ProjectingNotifyingGroup();
				var groups = new ObservableCollection<ProjectingNotifyingGroup>();
				if (!appendAfterHandlerCreation)
					groups.Add(group);
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = SelectionMode.Multiple
				};
				if (!lateOptIn)
					view.ItemTapped += (_, _) => { };

				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				if (lateOptIn)
					view.ItemTapped += (_, _) => { };
				if (appendAfterHandlerCreation)
					groups.Add(group);

				var adapter = platform.GetAdapter();
				var source = Assert.IsType<ObservableGroupedSource>(Assert.IsAssignableFrom<IItemsViewAdapter>(adapter).ItemsSource);
				var child = Assert.IsType<ObservableItemsSource>(source.GetGroupItemsViewSource(0));
				var worker = new System.Threading.Thread(() => group.InsertFirst(2));
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));

				Assert.True(child.HasQueuedDeferredChanges);
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;
				Assert.Equal("Item 0", displayed.ToString());
				await AssertEventually(() => !child.HasQueuedDeferredChanges);

				Assert.Equal("Item 2", child.GetItem(0).ToString());
				Assert.Same(displayed, child.GetItem(1));
				Assert.Equal("Item 1", child.GetItem(2).ToString());
				Assert.True(holder.ItemView.PerformClick());
				Assert.Same(displayed, Assert.Single(view.SelectedItems));
				adapter.OnViewRecycled(holder);
				adapter.OnBindViewHolder(holder, 1);
				Assert.Same(displayed, holder.View.BindingContext);
				Assert.True(holder.IsSelected);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task GroupedFirstBindAfterQueuedInsertionDoesNotOverwriteSnapshot(bool optInAfterBinding, bool optOutBeforeDrain)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ProjectingNotifyingGroup();
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new[] { group },
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" })
				};
				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var adapter = platform.GetAdapter();
				var source = Assert.IsType<ObservableGroupedSource>(Assert.IsAssignableFrom<IItemsViewAdapter>(adapter).ItemsSource);
				var child = Assert.IsType<ObservableItemsSource>(source.GetGroupItemsViewSource(0));
				var worker = new System.Threading.Thread(() => group.InsertFirst(2));
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));

				System.EventHandler<ItemTappedEventArgs> observer = (_, _) => { };
				if (!optInAfterBinding)
					view.ItemTapped += observer;
				Assert.True(child.HasQueuedDeferredChanges);
				LayoutAndGetViewHolder(platform);
				if (optInAfterBinding)
					view.ItemTapped += observer;
				if (optOutBeforeDrain)
				{
					view.ItemTapped -= observer;
					var refreshed = false;
					using var resetObserver = new PoolResetObserver(() => refreshed = true, _ => { });
					adapter.RegisterAdapterDataObserver(resetObserver);
					try
					{
						await AssertEventually(() => !child.HasQueuedDeferredChanges);
						Assert.True(refreshed, "Rows bound before the queued insertion still need to be rebound after opting out.");
					}
					finally
					{
						adapter.UnregisterAdapterDataObserver(resetObserver);
					}
				}
				else
					await AssertEventually(() => !child.HasQueuedDeferredChanges);

				Assert.Equal("Item 2", child.GetItem(0).ToString());
				Assert.Equal("Item 0", child.GetItem(1).ToString());
				Assert.Equal("Item 1", child.GetItem(2).ToString());
				var rebound = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				if (optOutBeforeDrain)
				{
					Assert.Equal("Item 2", rebound.View.BindingContext.ToString());
					var shifted = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(1));
					Assert.Equal("Item 0", shifted.View.BindingContext.ToString());
				}
				else
					Assert.Same(child.GetItem(0), rebound.View.BindingContext);
			});
		}

		[Fact]
		public async Task NativeRefreshReadsDeferredReplacementAfterNotificationsResume()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var items = new ProjectingNotifyingGroup();
				var view = new CollectionView
				{
					ItemsSource = items,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" })
				};
				var taps = new List<ItemTappedEventArgs>();
				view.ItemTapped += (_, args) => taps.Add(args);
				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var adapter = platform.GetAdapter();
				var source = Assert.IsType<UngroupedItemsSource>(Assert.IsAssignableFrom<IItemsViewAdapter>(adapter).ItemsSource);
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.Equal("Item 0", holder.View.BindingContext.ToString());

				source.DeferredItemsSource.ObserveChanges = false;
				items.ReplaceFirstItem(2);
				source.DeferredItemsSource.ObserveChanges = true;
				adapter.NotifyDataSetChanged();
				holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;
				Assert.Equal("Item 2", displayed.ToString());
				Assert.True(holder.ItemView.PerformClick());
				await AssertEventually(() => taps.Count > 0);
				Assert.Same(displayed, Assert.Single(taps).Item);
			});
		}

		[Fact]
		public async Task TapOptInDuringQueuedRemovalPreservesSurvivingHolderOnRebind()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var items = new ProjectingNotifyingGroup();
				var view = new CollectionView
				{
					ItemsSource = items,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = SelectionMode.Multiple
				};
				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var adapter = platform.GetAdapter();
				var source = Assert.IsType<UngroupedItemsSource>(Assert.IsAssignableFrom<IItemsViewAdapter>(adapter).ItemsSource);
				var applied = false;
				source.DeferredItemsSource.CollectionItemsSourceChanged += (_, _) => applied = true;
				var removedHolder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var removed = removedHolder.View.BindingContext;
				var holder = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(1));
				var displayed = holder.View.BindingContext;
				var worker = new System.Threading.Thread(items.RemoveFirst);
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));

				Assert.False(applied);
				view.ItemTapped += (_, _) => { };
				await AssertEventually(() => applied);

				var reboundItem = source.DeferredItemsSource.GetItem(0);
				Assert.Same(displayed, reboundItem);
				Assert.NotSame(removed, reboundItem);
				Assert.True(holder.ItemView.PerformClick());
				Assert.Same(displayed, Assert.Single(view.SelectedItems));
				adapter.OnViewRecycled(holder);
				adapter.OnBindViewHolder(holder, 0);
				Assert.Same(displayed, holder.View.BindingContext);
				Assert.True(holder.IsSelected);
				Assert.True(holder.ItemView.PerformClick());
				Assert.Empty(view.SelectedItems);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task QueuedOuterInsertsKeepTheSelectedProjectedRow(bool secondEditOnUIThread)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var groups = new ObservableCollection<System.Collections.IEnumerable> { new ProjectingNotifyingGroup() };
				var owner = new CollectionView { IsGrouped = true, ItemsSource = groups, SelectionMode = SelectionMode.Multiple };
				owner.ItemTapped += (_, _) => { };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(owner, notifier);
				var selected = source.GetItem(0);
				owner.SelectedItems.Add(selected);
				var worker = new System.Threading.Thread(() =>
				{
					groups.Insert(0, new[] { "First" });
					if (!secondEditOnUIThread)
						groups.Insert(0, new[] { "Second" });
				});
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));
				if (secondEditOnUIThread)
					groups.Insert(0, new[] { "Second" });

				Assert.Equal(0, notifier.InsertCount);
				await AssertEventually(() => notifier.InsertCount == 2);
				Assert.Equal("Second", source.GetItem(0));
				Assert.Equal("First", source.GetItem(1));
				Assert.Same(selected, source.GetItem(2));
			});
		}

		[Fact]
		public async Task QueuedOuterRemovalsKeepAppliedGroupHeadersBetweenUpdates()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var last = new[] { "Last" };
				var groups = new ObservableCollection<string[]> { new[] { "First" }, new[] { "Middle" }, last };
				var owner = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(() => new Label())
				};
				using var source = new ObservableGroupedSource(owner, new MockCollectionChangedNotifier());
				Task<(int Count, object Header, int Position)> betweenRemovals = null;
				var worker = new System.Threading.Thread(() =>
				{
					groups.RemoveAt(0);
					betweenRemovals = owner.Dispatcher.DispatchAsync(() =>
						(source.GroupCount, source.GetItem(2), source.GetGroupHeaderPosition(1, null)));
					groups.RemoveAt(0);
				});
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));

				var (count, header, position) = await betweenRemovals.WaitAsync(System.TimeSpan.FromSeconds(5));
				Assert.Equal(2, count);
				Assert.Same(last, header);
				Assert.Equal(2, position);
				await AssertEventually(() => source.GroupCount == 1);
				Assert.Same(last, source.GetItem(0));
			});
		}

		[Fact]
		public async Task QueuedSiblingResetBeforeOuterPrependPreservesUnchangedDeferredSelection()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var sibling = new ObservableCollection<string> { "Sibling" };
				var groups = new ObservableCollection<System.Collections.IEnumerable> { new ProjectingNotifyingGroup(), sibling };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = SelectionMode.Multiple
				};
				collectionView.ItemTapped += (_, _) => { };

				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var selected = holder.View.BindingContext;
				Assert.True(holder.ItemView.PerformClick());
				Assert.Same(selected, Assert.Single(collectionView.SelectedItems));

				var worker = new System.Threading.Thread(() =>
				{
					sibling.Clear();
					groups.Insert(0, new[] { "Prefix" });
				});
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));

				var adapter = platform.GetAdapter();
				var source = Assert.IsType<ObservableGroupedSource>(Assert.IsAssignableFrom<IItemsViewAdapter>(adapter).ItemsSource);
				await AssertEventually(() => source.GroupCount == 3 && adapter.ItemCount == 3);
				LayoutAndGetViewHolder(platform);
				var rebound = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(1));
				Assert.Same(selected, rebound.View.BindingContext);
				Assert.True(rebound.IsSelected);
				Assert.True(rebound.ItemView.PerformClick());
				Assert.Empty(collectionView.SelectedItems);
			});
		}

		[Fact(DisplayName = "CollectionView with SelectionMode None should not have click listeners")]
		public async Task SelectionModeNoneDoesNotSetClickListeners()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = SelectionMode.None
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var viewHolder = LayoutAndGetViewHolder(handler.PlatformView);

				Assert.False(viewHolder.ItemView.HasOnClickListeners,
					"Items should not have click listeners when SelectionMode is None");
			});
		}

		[Fact(DisplayName = "CollectionView SelectionMode Single → None removes click listeners")]
		public async Task SelectionModeSingleToNoneRemovesClickListeners()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = SelectionMode.Single
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var viewHolder = LayoutAndGetViewHolder(handler.PlatformView);

				Assert.True(viewHolder.ItemView.HasOnClickListeners,
					"Items should have click listeners when SelectionMode is Single");

				collectionView.SelectionMode = SelectionMode.None;

				Assert.False(viewHolder.ItemView.HasOnClickListeners,
					"Items should not have click listeners after changing SelectionMode to None");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReleasingFrameworkClickRestoresCustomRowClickPolicy(bool tapOnly)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, InitiallyClickableRowCollectionViewHandler>();
			}));

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item" },
				ItemTemplate = new DataTemplate(() => new Label()),
				SelectionMode = tapOnly ? SelectionMode.None : SelectionMode.Single,
				ItemTappedCommand = tapOnly ? new Command(() => { }) : null
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<InitiallyClickableRowCollectionViewHandler>(collectionView);
				var row = LayoutAndGetViewHolder(handler.PlatformView).ItemView;
				Assert.True(row.Clickable);
				Assert.True(row.HasOnClickListeners);

				if (tapOnly)
					collectionView.ItemTappedCommand = null;
				else
					collectionView.SelectionMode = SelectionMode.None;

				Assert.False(row.HasOnClickListeners);
				Assert.Equal(tapOnly, row.Clickable);
			});
		}

		class InitiallyClickableRowCollectionViewHandler : CollectionViewHandler
		{
			protected override ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource> CreateAdapter() =>
				new(VirtualView, (_, context) => new ItemContentView(context) { Clickable = true });
		}

		[Fact(DisplayName = "CollectionView SelectionMode None → Single attaches click listeners")]
		public async Task SelectionModeNoneToSingleAttachesClickListeners()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = SelectionMode.None
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var viewHolder = LayoutAndGetViewHolder(handler.PlatformView);

				Assert.False(viewHolder.ItemView.HasOnClickListeners,
					"Items should not have click listeners when SelectionMode is None");

				collectionView.SelectionMode = SelectionMode.Single;

				Assert.True(viewHolder.ItemView.HasOnClickListeners,
					"Items should have click listeners after changing SelectionMode from None to Single");
			});
		}

		[Fact(DisplayName = "ItemTapped makes items clickable with touch feedback in SelectionMode None, until the last handler is removed")]
		public async Task ItemTappedTogglesClickabilityAndTouchFeedbackInSelectionModeNone()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = SelectionMode.None
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var itemView = LayoutAndGetViewHolder(handler.PlatformView).ItemView;

				Assert.False(itemView.Clickable);
				Assert.Null(itemView.Foreground);

				var taps = 0;
				void OnItemTapped(object sender, ItemTappedEventArgs e) => taps++;
				collectionView.ItemTapped += OnItemTapped;

				Assert.True(itemView.HasOnClickListeners);
				Assert.True(itemView.Clickable);
				Assert.NotNull(itemView.Foreground);

				itemView.PerformClick();
				Assert.Equal(1, taps);
				Assert.Null(collectionView.SelectedItem);

				collectionView.ItemTapped -= OnItemTapped;

				Assert.False(itemView.HasOnClickListeners);
				Assert.False(itemView.Clickable);
				Assert.Null(itemView.Foreground);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task TapOptOutDuringBindingClearsRowClickability(bool recycle, bool useCommand)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				const string optOutItem = "Opt out";
				var view = new CollectionView
				{
					ItemsSource = new[] { "Keep taps enabled", optOutItem },
					SelectionMode = SelectionMode.None
				};
				void OnTap(object sender, ItemTappedEventArgs args) { }
				if (useCommand)
					view.ItemTappedCommand = new Command(() => { });
				else
					view.ItemTapped += OnTap;

				view.ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.BindingContextChanged += (_, _) =>
					{
						if (!Equals(label.BindingContext, optOutItem))
							return;

						if (useCommand)
							view.ItemTappedCommand = null;
						else
							view.ItemTapped -= OnTap;
					};
					return label;
				});
				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var adapter = platform.GetAdapter();
				var holder = adapter.OnCreateViewHolder(platform, adapter.GetItemViewType(1));
				if (recycle)
				{
					adapter.OnBindViewHolder(holder, 0);
					Assert.True(holder.ItemView.Clickable);
					adapter.OnViewRecycled(holder);
				}

				adapter.OnBindViewHolder(holder, 1);

				Assert.False(view.IsItemTapEnabled);
				Assert.False(holder.ItemView.Clickable);
				Assert.False(holder.ItemView.HasOnClickListeners);
				using var nodeInfo = holder.ItemView.CreateAccessibilityNodeInfo();
				Assert.DoesNotContain(nodeInfo.ActionList, action =>
					action.Id == AndroidX.Core.View.Accessibility.AccessibilityNodeInfoCompat.ActionClick);
				adapter.OnViewRecycled(holder);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TapOnlyRowUpdatesClickabilityWhenBindingChangesIsEnabled(bool initiallyEnabled)
		{
			SetupBuilder();
			const string item = "Item";
			var taps = 0;
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { item },
				SelectionMode = SelectionMode.None,
				IsEnabled = initiallyEnabled,
				ItemTappedCommand = new Command(() => taps++)
			};
			collectionView.ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label { Text = item };
				label.BindingContextChanged += (_, _) =>
				{
					if (Equals(label.BindingContext, item))
						collectionView.IsEnabled = !initiallyEnabled;
				};
				return label;
			});

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.FindViewHolderForAdapterPosition(0)?.ItemView.IsAttachedToWindow == true);
				var row = Assert.IsAssignableFrom<SelectableViewHolder>(platform.FindViewHolderForAdapterPosition(0)).ItemView;
				var enabledAfterBinding = !initiallyEnabled;
				Assert.True(collectionView.IsEnabled == enabledAfterBinding, "The binding must change CollectionView.IsEnabled.");
				Assert.True(row.Clickable == enabledAfterBinding, "The bound native row must honor the new enabled state.");
				Assert.True(row.HasOnClickListeners == enabledAfterBinding, "The native listener must follow row clickability.");
				using var nodeInfo = row.CreateAccessibilityNodeInfo();
				var action = global::Android.Views.Accessibility.Action.Click;
				if (enabledAfterBinding)
					Assert.Contains(nodeInfo.ActionList, candidate => candidate.Id == (int)action);
				else
					Assert.DoesNotContain(nodeInfo.ActionList, candidate => candidate.Id == (int)action);
				Assert.Equal(enabledAfterBinding, row.PerformAccessibilityAction(action, null));
				Assert.Equal(enabledAfterBinding ? 1 : 0, taps);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TapOnlyRowsAreClickableOnlyWhileCollectionViewIsEnabled(bool initiallyEnabled)
		{
			SetupBuilder();
			var taps = 0;
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item" },
				SelectionMode = SelectionMode.None,
				IsEnabled = initiallyEnabled,
				ItemTappedCommand = new Command(() => taps++)
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var row = LayoutAndGetViewHolder(handler.PlatformView).ItemView;
				Assert.Equal(initiallyEnabled, row.Clickable);
				Assert.Equal(initiallyEnabled, row.HasOnClickListeners);

				collectionView.IsEnabled = true;
				Assert.True(row.Clickable);
				Assert.True(row.PerformClick());
				Assert.Equal(1, taps);

				collectionView.IsEnabled = false;
				Assert.False(row.Clickable);
				Assert.False(row.HasOnClickListeners);
				Assert.False(row.PerformClick());
				using var nodeInfo = row.CreateAccessibilityNodeInfo();
				Assert.DoesNotContain(nodeInfo.ActionList, action =>
					action.Id == AndroidX.Core.View.Accessibility.AccessibilityNodeInfoCompat.ActionClick);
				Assert.Equal(1, taps);

				var adapter = handler.PlatformView.GetAdapter();
				var newHolder = adapter.OnCreateViewHolder(handler.PlatformView, adapter.GetItemViewType(0));
				adapter.OnBindViewHolder(newHolder, 0);
				Assert.False(newHolder.ItemView.Clickable);
				Assert.False(newHolder.ItemView.HasOnClickListeners);
				adapter.OnViewRecycled(newHolder);
			});
		}

		[Fact]
		public async Task CollectionViewUsesInheritedIsEnabledMappingWithoutTapObservers()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView { ItemsSource = new[] { "Item" } };
				var mapper = SelectableItemsViewHandler<ReorderableItemsView>.SelectableItemsViewMapper;
				var oldChain = mapper.Chained;
				var parent = new PropertyMapper<IView, CollectionViewHandler>(oldChain)
				{
					[nameof(IView.IsEnabled)] = (handler, view) =>
					{
						ViewHandler.ViewMapper.UpdateProperty(handler, view, nameof(IView.IsEnabled));
						handler.PlatformView.Alpha = view.IsEnabled ? 1f : 0.5f;
					},
				};
				try
				{
					mapper.Chained = [parent];
					var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;

					collectionView.IsEnabled = false;
					Assert.False(platform.Enabled);
					Assert.Equal(0.5f, platform.Alpha);

					collectionView.IsEnabled = true;
					Assert.True(platform.Enabled);
					Assert.Equal(1f, platform.Alpha);
				}
				finally
				{
					mapper.Chained = oldChain;
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task RemovingItemTappedPreservesAppClickListener(bool templated, bool replaceFrameworkListener)
		{
			SetupBuilder();
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1" },
				ItemTemplate = templated ? new DataTemplate(() => new Label { Text = "Item 1" }) : null,
				SelectionMode = SelectionMode.None
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var view = LayoutAndGetViewHolder(handler.PlatformView).ItemView;
				using var listener = new TestRowClickListener();
				void OnItemTapped(object sender, ItemTappedEventArgs args) { }

				if (!replaceFrameworkListener)
					view.SetOnClickListener(listener);

				collectionView.ItemTapped += OnItemTapped;
				Assert.True(view.HasOnClickListeners);

				if (replaceFrameworkListener)
					view.SetOnClickListener(listener);

				collectionView.ItemTapped -= OnItemTapped;
				Assert.True(view.Clickable);
				Assert.True(view.PerformClick());
				Assert.Equal(1, listener.ClickCount);
				Assert.Null(collectionView.SelectedItem);

				view.SetOnClickListener(null);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DisablingTapInputPreservesAppClickListenerOnCustomHolder(bool replaceFrameworkListener)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				using var view = new global::Android.Widget.TextView(global::Android.App.Application.Context);
				using var holder = new TestSelectableHolder(view);
				using var listener = new TestRowClickListener();

				if (!replaceFrameworkListener)
					view.SetOnClickListener(listener);

				holder.UpdateClickListener(true, enableTapFeedback: true);
				if (replaceFrameworkListener)
					view.SetOnClickListener(listener);

				holder.UpdateClickListener(false);
				Assert.True(view.Clickable);
				Assert.True(view.PerformClick());
				Assert.Equal(1, listener.ClickCount);

				view.SetOnClickListener(null);
			});
		}

		[Fact]
		public Task DisablingSelectionAtHolderConstructionClearsExistingRowListener() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var view = new ItemContentView(global::Android.App.Application.Context);
				using var listener = new TestRowClickListener();
				view.SetOnClickListener(listener);
				Assert.True(view.Clickable);
				Assert.True(view.HasOnClickListeners);

				using var holder = new TemplatedItemViewHolder(view, new DataTemplate(() => new Label()), isSelectionEnabled: false);

				Assert.False(view.Clickable);
				Assert.False(view.HasOnClickListeners);
				Assert.False(view.PerformClick());
				Assert.Equal(0, listener.ClickCount);
			});

		[Fact]
		public Task EnablingSelectionAtHolderConstructionMakesExistingRowListenerClickable() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var view = new ItemContentView(global::Android.App.Application.Context);
				using var listener = new TestRowClickListener();
				view.SetOnClickListener(listener);
				view.Clickable = false;

				using var holder = new TemplatedItemViewHolder(view, new DataTemplate(() => new Label()), isSelectionEnabled: true);

				Assert.True(view.Clickable);
				Assert.Same(listener, view.ClickListener);
				Assert.True(view.PerformClick());
				Assert.Equal(1, listener.ClickCount);
				view.SetOnClickListener(null);
			});

		[Fact]
		public Task TapOnlyConstructionPreservesAnAppListenersClickOptOut()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, InitiallyNonClickableRowCollectionViewHandler>();
			}));

			var collection = new CollectionView
			{
				ItemsSource = new[] { "Row" },
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemTappedCommand = new Command(() => { })
			};
			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<InitiallyNonClickableRowCollectionViewHandler>(collection);
				var row = Assert.IsType<ItemContentView>(LayoutAndGetViewHolder(handler.PlatformView).ItemView);
				var listener = Assert.IsType<TestRowClickListener>(row.ClickListener);
				Assert.False(row.Clickable);

				collection.ItemTappedCommand = null;

				Assert.False(row.Clickable);
				Assert.Same(listener, row.ClickListener);
			});
		}

		class InitiallyNonClickableRowCollectionViewHandler : CollectionViewHandler
		{
			protected override ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource> CreateAdapter() =>
				new(VirtualView, (_, context) =>
				{
					var row = new ItemContentView(context);
					row.SetOnClickListener(new TestRowClickListener());
					row.Clickable = false;
					return row;
				});
		}

		sealed class TestSelectableHolder(global::Android.Views.View view, bool isSelectionEnabled = false) : SelectableViewHolder(view, isSelectionEnabled)
		{
		}

		sealed class TestRowClickListener(System.Action<AView> onClick = null) : Java.Lang.Object, AView.IOnClickListener
		{
			public int ClickCount { get; private set; }

			public void OnClick(AView view)
			{
				ClickCount++;
				onClick?.Invoke(view);
			}
		}

		[Fact]
		public async Task UnselectedTouchFeedbackRequiresOptingInToItemTapped()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = SelectionMode.Single
			};
			collectionView.SelectionChanged += (s, e) => collectionView.SelectedItem = null;

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var itemView = LayoutAndGetViewHolder(handler.PlatformView).ItemView;

				Assert.True(itemView.Clickable);
				Assert.Null(itemView.Foreground);

				var original = new global::Android.Graphics.Drawables.ColorDrawable(global::Android.Graphics.Color.Red);
				itemView.Foreground = original;
				void OnItemTapped(object sender, ItemTappedEventArgs args) { }
				collectionView.ItemTapped += OnItemTapped;

				var ripple = itemView.Foreground;
				Assert.NotNull(ripple);
				Assert.NotSame(original, ripple);

				itemView.PerformClick();

				Assert.Null(collectionView.SelectedItem);
				Assert.Same(ripple, itemView.Foreground);

				collectionView.ItemTapped -= OnItemTapped;
				Assert.True(itemView.Clickable);
				Assert.Same(original, itemView.Foreground);
			});
		}

		[Fact]
		public async Task GroupedTapCapturesTheFilteredPositionBeforeSelectionChangesTheSource()
		{
			SetupBuilder();
			var firstGroup = new[] { "A" };
			var tappedGroup = new[] { "B" };
			var collectionView = new CollectionView
			{
				ItemsSource = new object[] { "ignored", firstGroup, tappedGroup },
				IsGrouped = true,
				SelectionMode = SelectionMode.Single
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) =>
			{
				Assert.Null(collectionView.ItemsSource);
				taps.Add(args);
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var platform = handler.PlatformView;
				LayoutAndGetViewHolder(platform);
				collectionView.SelectionChanged += (_, _) => collectionView.ItemsSource = null;

				var holder = platform.FindViewHolderForAdapterPosition(1);
				Assert.NotNull(holder);
				Assert.True(holder.ItemView.PerformClick());

				Assert.Null(collectionView.ItemsSource);
				var tap = Assert.Single(taps);
				Assert.Equal("B", tap.Item);
				Assert.Same(tappedGroup, tap.Group);
				Assert.Equal(3, tap.ItemIndex);
			});
		}

		[Fact]
		public async Task GroupedTapUsesTheMaterializedGroupFromTheAdapter()
		{
			SetupBuilder();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = Enumerable.Range(0, 2).Select(_ => new[] { new object() })
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				LayoutAndGetViewHolder(platform);
				var holder = platform.FindViewHolderForAdapterPosition(1);
				Assert.NotNull(holder);
				Assert.True(holder.ItemView.PerformClick());

				var tap = Assert.Single(taps);
				Assert.Same(tap.Item, Assert.Single(Assert.IsType<object[]>(tap.Group)));
				Assert.Equal(3, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(SelectionMode.None, false, false)]
		[InlineData(SelectionMode.Single, false, false)]
		[InlineData(SelectionMode.Multiple, false, false)]
		[InlineData(SelectionMode.None, true, false)]
		[InlineData(SelectionMode.Multiple, false, true)]
		public async Task TapReportsTheDisplayedItemFromNotifyingEnumerable(
			SelectionMode selectionMode, bool observeAfterBinding, bool grouped)
		{
			SetupBuilder();
			var source = new ProjectingNotifyingItemsSource();
			object commandItem = null;
			var command = new Command(item => commandItem = item);
			var collectionView = new CollectionView
			{
				IsGrouped = grouped,
				ItemsSource = grouped ? new[] { source } : source,
				ItemTemplate = new DataTemplate(() => new Label()),
				SelectionMode = selectionMode,
				ItemTappedCommand = observeAfterBinding ? null : command
			};
			ItemTappedEventArgs tap = null;
			void OnTap(object sender, ItemTappedEventArgs args) => tap = args;
			if (!observeAfterBinding)
				collectionView.ItemTapped += OnTap;

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;

				if (observeAfterBinding)
				{
					collectionView.ItemTapped += OnTap;
					collectionView.ItemTappedCommand = command;
				}

				Assert.True(holder.ItemView.PerformClick());
				Assert.NotNull(tap);
				Assert.Same(displayed, tap.Item);
				Assert.Same(displayed, commandItem);
				if (grouped)
					Assert.Same(source, tap.Group);
				if (selectionMode == SelectionMode.Single)
					Assert.Same(displayed, collectionView.SelectedItem);
				else if (selectionMode == SelectionMode.Multiple)
					Assert.Same(displayed, Assert.Single(collectionView.SelectedItems));

				platform.GetAdapter().OnViewRecycled(holder);
				Assert.False(holder.HasBoundItem);
			});
		}

		[Theory]
		[InlineData(SelectionMode.None, false, false, false)]
		[InlineData(SelectionMode.None, true, false, false)]
		[InlineData(SelectionMode.Multiple, true, false, false)]
		[InlineData(SelectionMode.Multiple, true, true, false)]
		[InlineData(SelectionMode.Multiple, true, true, true)]
		public async Task DeferredGroupSnapshotReuseAfterSiblingAppendRequiresTapOptIn(
			SelectionMode selectionMode, bool observeTap, bool indexless, bool notifying)
		{
			SetupBuilder();
			System.Collections.IEnumerable group = notifying
				? new ProjectingNotifyingItemsSource()
				: Enumerable.Range(0, 1).Select(_ => new object());
			var groups = new OuterGroupCollection { IndexlessAdd = indexless };
			groups.Add(group);
			object commandItem = null;
			ItemTappedEventArgs tap = null;
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
				SelectionMode = selectionMode
			};
			if (observeTap)
			{
				collectionView.ItemTappedCommand = new Command(item => commandItem = item);
				collectionView.ItemTapped += (_, args) => tap = args;
			}

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;
				if (selectionMode == SelectionMode.Multiple)
					Assert.True(holder.ItemView.PerformClick());
				groups.Add(new[] { new object() });

				Assert.Equal(2, platform.GetAdapter().ItemCount);
				Assert.Same(holder, platform.FindViewHolderForAdapterPosition(0));
				Assert.Same(displayed, holder.View.BindingContext);
				if (observeTap)
				{
					if (selectionMode != SelectionMode.Multiple)
						Assert.True(holder.ItemView.PerformClick());
					Assert.NotNull(tap);
					Assert.Same(displayed, tap.Item);
					Assert.Same(displayed, commandItem);
					Assert.Same(group, tap.Group);
					Assert.Equal(1, tap.ItemIndex);
				}
				if (selectionMode == SelectionMode.Multiple)
					Assert.Same(displayed, Assert.Single(collectionView.SelectedItems));

				var adapter = platform.GetAdapter();
				var rebound = Assert.IsType<TemplatedItemViewHolder>(
					adapter.OnCreateViewHolder(platform, adapter.GetItemViewType(0)));
				adapter.OnBindViewHolder(rebound, 0);
				if (observeTap)
					Assert.Same(displayed, rebound.View.BindingContext);
				else
					Assert.NotSame(displayed, rebound.View.BindingContext);
				Assert.Equal(selectionMode == SelectionMode.Multiple, rebound.IsSelected);
				adapter.OnViewRecycled(rebound);

				if (indexless)
				{
					adapter.NotifyItemChanged(0);
					var visibleRebound = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
					Assert.Same(displayed, visibleRebound.View.BindingContext);
					Assert.True(visibleRebound.IsSelected);
					Assert.True(visibleRebound.ItemView.PerformClick());
					Assert.Empty(collectionView.SelectedItems);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupedSingleSelectionUsesFirstMatchingPosition(bool observeTaps)
		{
			SetupBuilder();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { new[] { "A", "A" }.Where(_ => true) },
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
				SelectionMode = SelectionMode.Single,
				SelectedItem = "A"
			};
			if (observeTaps)
				collectionView.ItemTapped += (_, _) => { };

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var adapter = platform.GetAdapter();
				var holder = Assert.IsType<TemplatedItemViewHolder>(
					adapter.OnCreateViewHolder(platform, adapter.GetItemViewType(0)));
				for (int position = 0; position < 2; position++)
				{
					adapter.OnBindViewHolder(holder, position);
					Assert.Equal("A", holder.View.BindingContext);
					Assert.Equal(position == 0, holder.IsSelected);
				}
				adapter.OnViewRecycled(holder);
			});
		}

		[Fact]
		public Task GroupedDeferredSingleSelectionSkipsNonGroupEntries()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new object[] { "Ignored", new[] { "A" }.Where(_ => true) },
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = SelectionMode.Single,
					SelectedItem = "A"
				};
				collectionView.ItemTapped += (_, _) => { };
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.True(holder.IsSelected);

				collectionView.SelectedItem = "Missing";

				Assert.False(holder.IsSelected);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupedDeferredSelectionSurvivesRebindingAfterLateOptInOrAnIndexedEdit(bool lateOptIn)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var group = new ProjectingNotifyingGroup();
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new[] { group },
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = SelectionMode.Multiple
				};
				object tappedItem = null;
				void OnTap(object sender, ItemTappedEventArgs args) => tappedItem = args.Item;
				if (!lateOptIn)
					collectionView.ItemTapped += OnTap;

				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				if (lateOptIn)
				{
					Assert.True(holder.HasBoundItem);
					Assert.Same(holder.View.BindingContext, holder.BoundItem);
					collectionView.ItemTapped += OnTap;
					holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				}

				Assert.True(holder.ItemView.PerformClick());
				var selected = Assert.Single(collectionView.SelectedItems);
				Assert.Same(holder.View.BindingContext, tappedItem);
				if (!lateOptIn)
					group.ReplaceLastItem();
				platform.GetAdapter().NotifyItemChanged(0);

				holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.Same(selected, holder.View.BindingContext);
				Assert.True(holder.IsSelected);
				Assert.True(holder.ItemView.PerformClick());
				Assert.Empty(collectionView.SelectedItems);
			});
		}

		[Fact]
		public Task ReboxedNotifyingGroupPreservesSelectionAfterOuterInsert()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<ReboxedNotifyingGroup> { new(new ProjectingNotifyingGroup()) };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = SelectionMode.Multiple
				};
				collectionView.ItemTapped += (_, _) => { };

				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.True(holder.ItemView.PerformClick());
				var selected = Assert.Single(collectionView.SelectedItems);

				groups.Add(new(new ProjectingNotifyingGroup()));
				var adapter = platform.GetAdapter();
				adapter.OnViewRecycled(holder);
				adapter.OnBindViewHolder(holder, 0);

				Assert.Same(selected, holder.View.BindingContext);
				Assert.True(holder.IsSelected);
				Assert.True(holder.ItemView.PerformClick());
				Assert.Empty(collectionView.SelectedItems);
			});
		}

		readonly struct ReboxedNotifyingGroup(ProjectingNotifyingGroup group) : System.Collections.IEnumerable, System.Collections.Specialized.INotifyCollectionChanged
		{
			public event System.Collections.Specialized.NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => group.CollectionChanged += value;
				remove => group.CollectionChanged -= value;
			}

			public System.Collections.IEnumerator GetEnumerator() => group.GetEnumerator();
		}

		[Fact]
		public Task BindingAfterLiveCountGroupEnumeratesItOnlyOnce()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var group = new ProjectingNotifyingGroup();
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new System.Collections.IEnumerable[] { group, new[] { "Last" } }
				};
				var handler = CreateHandler<CollectionViewHandler>(view);
				var recycler = handler.PlatformView;
				var adapter = recycler.GetAdapter();
				var holder = adapter.OnCreateViewHolder(recycler, adapter.GetItemViewType(2));
				var previousEnumerations = group.Enumerations;

				adapter.OnBindViewHolder(holder, 2);

				Assert.Equal("Last", Assert.IsType<TextViewHolder>(holder).TextView.Text);
				Assert.Equal(1, group.Enumerations - previousEnumerations);
				adapter.OnViewRecycled(holder);
			});
		}

		[Theory]
		[InlineData(SelectionMode.None)]
		[InlineData(SelectionMode.Multiple)]
		public Task BindingObservedDeferredGroupReusesCachedOffset(SelectionMode mode)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var group = new ProjectingNotifyingGroup();
				var view = new CollectionView
				{
					IsGrouped = true,
					SelectionMode = mode,
					ItemsSource = new System.Collections.IEnumerable[] { group, new ProjectingNotifyingGroup() }
				};
				view.ItemTapped += (_, _) => { };
				var recycler = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var adapter = recycler.GetAdapter();
				var holder = adapter.OnCreateViewHolder(recycler, adapter.GetItemViewType(2));
				adapter.OnBindViewHolder(holder, 2);
				var previousEnumerations = group.Enumerations;

				adapter.OnBindViewHolder(holder, 3);

				var textHolder = Assert.IsType<TextViewHolder>(holder);
				Assert.Equal("Item 1", textHolder.TextView.Text);
				Assert.False(textHolder.IsSelected);
				Assert.Equal(previousEnumerations, group.Enumerations);
				adapter.OnViewRecycled(holder);
			});
		}

		[Fact]
		public Task ReplacingDeferredGroupItemTranslatesPositionOnce()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var preceding = new ProjectingNotifyingGroup();
				var edited = new ProjectingNotifyingGroup();
				var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { preceding, edited } };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(view, notifier) { HasHeader = true };
				var invalidated = new List<(int Position, int Count)>();
				source.ItemsInvalidating += (position, count) => invalidated.Add((position, count));
				var previousEnumerations = preceding.Enumerations;

				edited.ReplaceLastItem();

				Assert.Equal(1, preceding.Enumerations - previousEnumerations);
				Assert.Equal((4, 1), Assert.Single(invalidated));
				Assert.Equal(4, notifier.ChangedPosition);
			});
		}

		[Theory]
		[InlineData(1)]
		[InlineData(2)]
		public Task RemovingIndexedDeferredGroupItemsTranslatesPositionOnce(int count)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var preceding = new ProjectingNotifyingGroup();
				var edited = new RangeNotifyingEnumerable();
				var view = new CollectionView { IsGrouped = true, ItemsSource = new System.Collections.IEnumerable[] { preceding, edited } };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(view, notifier) { HasHeader = true };
				var invalidated = new List<(int Position, int Count)>();
				source.ItemsInvalidating += (position, invalidatedCount) => invalidated.Add((position, invalidatedCount));
				var previousEnumerations = preceding.Enumerations;

				edited.RemoveRange(0, count);

				Assert.Equal(1, preceding.Enumerations - previousEnumerations);
				Assert.Equal((3, count), Assert.Single(invalidated));
				Assert.Equal((3, count), notifier.RemovedPositionAndCount);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MovingIndexedDeferredGroupItemsTranslatesPositionOnce(bool observeTaps)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var preceding = new ProjectingNotifyingGroup();
				var edited = new RangeMovingEnumerable();
				var view = new CollectionView { IsGrouped = true, ItemsSource = new System.Collections.IEnumerable[] { preceding, edited } };
				if (observeTaps)
					view.ItemTapped += (_, _) => { };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(view, notifier) { HasHeader = true };
				var invalidated = new List<(int Position, int Count)>();
				source.ItemsInvalidating += (position, count) => invalidated.Add((position, count));
				var previousEnumerations = preceding.Enumerations;

				edited.MoveFirstTwoToEnd();

				Assert.Equal(1, preceding.Enumerations - previousEnumerations);
				Assert.Equal((3, 3), Assert.Single(invalidated));
				Assert.Equal((3, 3), notifier.ChangedRange);
			});
		}

		sealed class RangeNotifyingEnumerable : System.Collections.IEnumerable, System.Collections.Specialized.INotifyCollectionChanged
		{
			readonly List<int> _items = [0, 1];

			public event System.Collections.Specialized.NotifyCollectionChangedEventHandler CollectionChanged;

			public void RemoveRange(int index, int count)
			{
				var removed = _items.GetRange(index, count);
				_items.RemoveRange(index, count);
				CollectionChanged?.Invoke(this, new(System.Collections.Specialized.NotifyCollectionChangedAction.Remove, removed, index));
			}

			public void ReplaceRange(int index, int count, int[] replacement)
			{
				var removed = _items.GetRange(index, count);
				_items.RemoveRange(index, count);
				_items.InsertRange(index, replacement);
				CollectionChanged?.Invoke(this, new(System.Collections.Specialized.NotifyCollectionChangedAction.Replace, replacement, removed, index));
			}

			public System.Collections.IEnumerator GetEnumerator() => _items.GetEnumerator();
		}

		sealed class ProjectingNotifyingGroup : System.Collections.IEnumerable, System.Collections.Specialized.INotifyCollectionChanged
		{
			readonly ObservableCollection<int> _items = new() { 0, 1 };
			public int Enumerations { get; private set; }

			public event System.Collections.Specialized.NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => _items.CollectionChanged += value;
				remove => _items.CollectionChanged -= value;
			}

			public void ReplaceLastItem() => _items[1]++;

			public void ReplaceFirstItem(int item) => _items[0] = item;

			public void InsertFirst(int item) => _items.Insert(0, item);

			public void Append(int item) => _items.Add(item);

			public void Move(int from, int to) => _items.Move(from, to);

			public void RemoveFirst() => _items.RemoveAt(0);

			public void Clear() => _items.Clear();

			public System.Collections.IEnumerator GetEnumerator()
			{
				Enumerations++;
				return _items.Select(item => new ProjectedGroupRow(item)).GetEnumerator();
			}

			sealed class ProjectedGroupRow(int item)
			{
				public override string ToString() => $"Item {item}";
			}
		}

		[Fact]
		public async Task TapOptInBeforeRebindDoesNotRestoreTheReplacedRow()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var items = new ProjectingNotifyingGroup();
				var view = new CollectionView
				{
					ItemsSource = items,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" })
				};
				var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var oldItem = holder.View.BindingContext;
				var taps = new List<object>();

				items.ReplaceFirstItem(2);
				Assert.Same(oldItem, holder.View.BindingContext);
				view.ItemTapped += (_, args) => taps.Add(args.Item);
				platform.GetAdapter().OnBindViewHolder(holder, 0);

				var replacement = holder.View.BindingContext;
				Assert.Equal("Item 2", replacement.ToString());
				Assert.True(holder.ItemView.PerformClick());
				Assert.Same(replacement, Assert.Single(taps));
			});
		}

		[Fact]
		public async Task GroupedSiblingResetPreservesUnchangedDeferredSelection()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var deferred = new ProjectingNotifyingGroup();
				var sibling = new ObservableCollection<object> { new object() };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new ObservableCollection<System.Collections.IEnumerable> { deferred, sibling },
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = SelectionMode.Multiple
				};
				collectionView.ItemTapped += (_, _) => { };

				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;
				Assert.True(holder.ItemView.PerformClick());

				sibling.Clear();

				holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				platform.GetAdapter().OnBindViewHolder(holder, 0);
				Assert.Same(displayed, holder.View.BindingContext);
				Assert.True(holder.IsSelected);
				Assert.True(holder.ItemView.PerformClick());
				Assert.Empty(collectionView.SelectedItems);
			});
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		public async Task UngroupedDeferredSingleSelectionKeepsClickedPositionAfterRebind(int clickedPosition)
		{
			SetupBuilder();
			var collectionView = new CollectionView
			{
				ItemsSource = new NotifyingDuplicateItems(),
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
				SelectionMode = SelectionMode.Single,
				SelectedItem = "A"
			};
			var tappedPosition = -1;
			collectionView.ItemTapped += (_, args) => tappedPosition = args.ItemIndex;

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var first = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var second = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(1));
				Assert.True(first.IsSelected);
				Assert.False(second.IsSelected);

				Assert.True((clickedPosition == 0 ? first : second).ItemView.PerformClick());
				Assert.Equal(clickedPosition, tappedPosition);
				Assert.Equal(clickedPosition == 0, first.IsSelected);
				Assert.Equal(clickedPosition == 1, second.IsSelected);
				platform.GetAdapter().OnBindViewHolder(first, 0);
				platform.GetAdapter().OnBindViewHolder(second, 1);
				Assert.Equal(clickedPosition == 0, first.IsSelected);
				Assert.Equal(clickedPosition == 1, second.IsSelected);
			});
		}

		[Theory]
		[InlineData(SelectionMode.Multiple, false)]
		[InlineData(SelectionMode.Multiple, true)]
		[InlineData(SelectionMode.Single, true)]
		public async Task UngroupedDeferredSelectionKeepsIdentityAfterRecycling(SelectionMode selectionMode, bool subscribeAfterLayout)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					ItemsSource = new ProjectingNotifyingItemsSource(),
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = selectionMode
				};
				void OnTap(object sender, ItemTappedEventArgs args) { }
				if (!subscribeAfterLayout)
					collectionView.ItemTapped += OnTap;

				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var adapter = platform.GetAdapter();
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;
				if (subscribeAfterLayout)
					collectionView.ItemTapped += OnTap;
				Assert.True(holder.ItemView.PerformClick());
				Assert.Same(displayed, selectionMode == SelectionMode.Single
					? collectionView.SelectedItem
					: Assert.Single(collectionView.SelectedItems));
				adapter.OnViewRecycled(holder);

				adapter.OnBindViewHolder(holder, 0);
				Assert.Same(displayed, holder.View.BindingContext);
				Assert.True(holder.IsSelected);
				if (selectionMode == SelectionMode.Multiple)
				{
					Assert.True(holder.ItemView.PerformClick());
					Assert.Empty(collectionView.SelectedItems);
				}
				adapter.OnViewRecycled(holder);
			});
		}

		sealed class NotifyingDuplicateItems : System.Collections.IEnumerable, System.Collections.Specialized.INotifyCollectionChanged
		{
			readonly ObservableCollection<string> _items = new() { "A", "A" };

			public event System.Collections.Specialized.NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => _items.CollectionChanged += value;
				remove => _items.CollectionChanged -= value;
			}

			public System.Collections.IEnumerator GetEnumerator() => _items.GetEnumerator();
		}

		sealed class OuterGroupCollection : ObservableCollection<System.Collections.IEnumerable>
		{
			public bool IndexlessAdd { get; init; }

			protected override void OnCollectionChanged(System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
			{
				if (IndexlessAdd && e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add)
					e = new(e.Action, e.NewItems);

				base.OnCollectionChanged(e);
			}
		}

		[Fact]
		public async Task GroupedTapOptInAfterSiblingAppendRebindsDeferredSelection()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var group = Enumerable.Range(0, 1).Select(_ => new object());
				var groups = new ObservableCollection<System.Collections.IEnumerable> { group };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
					SelectionMode = SelectionMode.Multiple
				};
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var original = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = original.View.BindingContext;
				groups.Add(new[] { new object() });
				var unchanged = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.Same(displayed, unchanged.View.BindingContext);

				ItemTappedEventArgs tap = null;
				collectionView.ItemTapped += (_, args) => tap = args;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.NotSame(displayed, holder.View.BindingContext);
				Assert.True(holder.ItemView.PerformClick());
				var selected = Assert.Single(collectionView.SelectedItems);
				Assert.Same(holder.View.BindingContext, tap.Item);
				Assert.Same(tap.Item, selected);

				platform.GetAdapter().NotifyItemChanged(0);
				var rebound = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.Same(selected, rebound.View.BindingContext);
				Assert.True(rebound.IsSelected);
				Assert.True(rebound.ItemView.PerformClick());
				Assert.Empty(collectionView.SelectedItems);
			});
		}

		[Fact]
		public async Task MovingDeferredGroupWithoutTapOptInRefreshesItsItems()
		{
			SetupBuilder();
			var original = new object();
			var selected = new object();
			var replacement = new object();
			var backing = new[] { selected, original };
			var groups = new ObservableCollection<System.Collections.IEnumerable>
			{
				backing.Where(_ => true),
				new[] { new object() }
			};
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
				SelectionMode = SelectionMode.Single,
				SelectedItem = selected
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.Same(selected, holder.View.BindingContext);
				Assert.True(holder.IsSelected);

				backing[1] = replacement;
				groups.Move(0, 1);

				var adapter = platform.GetAdapter();
				var rebound = Assert.IsType<TemplatedItemViewHolder>(
					adapter.OnCreateViewHolder(platform, adapter.GetItemViewType(2)));
				adapter.OnBindViewHolder(rebound, 2);
				Assert.Same(replacement, rebound.View.BindingContext);
				adapter.OnViewRecycled(rebound);
			});
		}

		[Fact]
		public Task GroupedTapOptOutKeepsProjectedSelectionsWithoutRepeatedGroupSearches()
		{
			SetupBuilder();
			const int unselectedCount = 100;
			const int selectedCount = 20;
			int comparisons = 0;
			var groups = new ObservableCollection<System.Collections.IEnumerable>
			{
				Enumerable.Range(0, unselectedCount).Select(_ => new ComparisonCountingItem(() => comparisons++)),
				Enumerable.Range(0, selectedCount).Select(_ => new object())
			};
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				SelectionMode = SelectionMode.Multiple
			};
			void OnTap(object sender, ItemTappedEventArgs args) { }
			collectionView.ItemTapped += OnTap;

			return InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var source = Assert.IsType<ObservableGroupedSource>(
					Assert.IsAssignableFrom<IItemsViewAdapter>(platform.GetAdapter()).ItemsSource);
				for (int i = 0; i < selectedCount; i++)
					collectionView.SelectedItems.Add(source.GetItem(unselectedCount + i));

				collectionView.ItemTapped -= OnTap;
				comparisons = 0;
				groups.Add(new[] { new object() });

				Assert.InRange(comparisons, 0, unselectedCount);
				for (int i = 0; i < selectedCount; i++)
					Assert.Same(collectionView.SelectedItems[i], source.GetItem(unselectedCount + i));
			});
		}

		sealed class ComparisonCountingItem(System.Action compare, int? hashCode = null)
		{
			public override bool Equals(object obj)
			{
				compare();
				return ReferenceEquals(this, obj);
			}

			public override int GetHashCode() => hashCode ?? RuntimeHelpers.GetHashCode(this);
		}

		[Fact]
		public async Task RemovingFirstDeferredGroupOccurrenceKeepsTheSurvivingItemSelectedAndTappable()
		{
			SetupBuilder();
			var group = Enumerable.Range(0, 1).Select(_ => new object());
			var groups = new ObservableCollection<System.Collections.IEnumerable> { group, group };
			var taps = new List<ItemTappedEventArgs>();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
				SelectionMode = SelectionMode.Single
			};
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				platform.SetItemAnimator(null);
				var first = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var second = Assert.IsType<TemplatedItemViewHolder>(platform.FindViewHolderForAdapterPosition(1));
				var survivingItem = second.View.BindingContext;
				Assert.NotSame(first.View.BindingContext, survivingItem);
				Assert.True(second.ItemView.PerformClick());
				Assert.Same(survivingItem, collectionView.SelectedItem);
				taps.Clear();

				groups.RemoveAt(0);
				var adapter = platform.GetAdapter();
				Assert.Equal(1, adapter.ItemCount);
				var rebound = Assert.IsType<TemplatedItemViewHolder>(
					adapter.OnCreateViewHolder(platform, adapter.GetItemViewType(0)));
				adapter.OnBindViewHolder(rebound, 0);
				Assert.Same(survivingItem, rebound.View.BindingContext);
				Assert.True(rebound.IsSelected);
				adapter.OnViewRecycled(rebound);

				var visible = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.Same(survivingItem, visible.View.BindingContext);
				Assert.True(visible.IsSelected);
				Assert.True(visible.ItemView.PerformClick());
				Assert.Same(survivingItem, collectionView.SelectedItem);
				var tap = Assert.Single(taps);
				Assert.Same(survivingItem, tap.Item);
				Assert.Same(group, tap.Group);
				Assert.Equal(1, tap.ItemIndex);
			});
		}

		[Fact]
		public async Task SelectionWithoutTapObserverKeepsLegacySourceLookup()
		{
			SetupBuilder();
			var collectionView = new CollectionView
			{
				ItemsSource = new ProjectingNotifyingItemsSource(),
				ItemTemplate = new DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;

				Assert.True(holder.ItemView.PerformClick());
				Assert.NotSame(displayed, collectionView.SelectedItem);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RemovingTapObserverKeepsDisplayedDeferredSelectionUntilDeselected(bool clearFromMaui)
		{
			SetupBuilder();
			var collectionView = new CollectionView
			{
				ItemsSource = new ProjectingNotifyingItemsSource(),
				ItemTemplate = new DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Multiple
			};
			void OnTap(object sender, ItemTappedEventArgs args) { }
			collectionView.ItemTapped += OnTap;

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;

				Assert.True(holder.ItemView.PerformClick());
				Assert.Same(displayed, Assert.Single(collectionView.SelectedItems));
				Assert.True(holder.IsSelected);

				collectionView.ItemTapped -= OnTap;
				if (clearFromMaui)
					collectionView.SelectedItems.Clear();
				else
					Assert.True(holder.ItemView.PerformClick());
				Assert.Empty(collectionView.SelectedItems);
				Assert.False(holder.IsSelected);

				var adapter = platform.GetAdapter();
				adapter.OnViewRecycled(holder);
				adapter.OnBindViewHolder(holder, 0);
				Assert.NotSame(displayed, holder.View.BindingContext);
				Assert.True(holder.ItemView.PerformClick());
				Assert.NotSame(displayed, Assert.Single(collectionView.SelectedItems));
				adapter.OnViewRecycled(holder);
			});
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, false)]
		[InlineData(true, true)]
		public async Task RemovingTapObserverKeepsSelectedGroupSnapshotAfterSiblingAppend(bool selectWithTap, bool initiallyEmpty)
		{
			SetupBuilder();
			var deferred = Enumerable.Range(0, 1).Select(_ => new object());
			var groups = new ObservableCollection<System.Collections.IEnumerable>();
			if (!initiallyEmpty)
				groups.Add(deferred);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				EmptyView = "Empty",
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
				SelectionMode = SelectionMode.Multiple
			};
			void OnTap(object sender, ItemTappedEventArgs args) { }
			if (!initiallyEmpty)
				collectionView.ItemTapped += OnTap;

			await InvokeOnMainThreadAsync(async () =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				if (initiallyEmpty)
				{
					Assert.IsType<EmptyViewAdapter>(platform.GetAdapter());
					collectionView.ItemTapped += OnTap;
					groups.Add(deferred);
					await AssertEventually(() => platform.GetAdapter() is not EmptyViewAdapter);
				}

				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;
				if (selectWithTap)
					Assert.True(holder.ItemView.PerformClick());
				else
					collectionView.SelectedItems.Add(displayed);
				Assert.Same(displayed, Assert.Single(collectionView.SelectedItems));

				collectionView.ItemTapped -= OnTap;
				groups.Add(new[] { new object() });

				var rebound = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				platform.GetAdapter().OnBindViewHolder(rebound, 0);
				Assert.Same(displayed, rebound.View.BindingContext);
				Assert.True(rebound.IsSelected);
				if (selectWithTap)
					Assert.True(rebound.ItemView.PerformClick());
				else
					collectionView.SelectedItems.Clear();
				Assert.Empty(collectionView.SelectedItems);

				groups.Add(new[] { new object() });
				rebound = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				platform.GetAdapter().OnBindViewHolder(rebound, 0);
				Assert.NotSame(displayed, rebound.View.BindingContext);
				Assert.False(rebound.IsSelected);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public Task RemovingTapObserverReleasesUnselectedObservableGroupSnapshot(bool selectRow, bool queueChange)
		{
			SetupBuilder();
			var group = new ProjectingNotifyingGroup();
			var collection = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { group },
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
				SelectionMode = selectRow ? SelectionMode.Multiple : SelectionMode.None,
				ItemTappedCommand = new Command(() => { })
			};
			return InvokeOnMainThreadAsync(async () =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collection).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var adapter = platform.GetAdapter();
				var source = Assert.IsType<ObservableGroupedSource>(Assert.IsAssignableFrom<IItemsViewAdapter>(adapter).ItemsSource);
				var child = Assert.IsType<ObservableItemsSource>(source.GetGroupItemsViewSource(0));
				var displayed = holder.View.BindingContext;
				Assert.Same(displayed, source.GetItem(0));
				if (selectRow)
				{
					Assert.True(holder.ItemView.PerformClick());
					Assert.Same(displayed, Assert.Single(collection.SelectedItems));
				}
				if (queueChange)
				{
					var worker = new System.Threading.Thread(() => group.Append(2));
					worker.Start();
					Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));
					Assert.True(child.HasQueuedDeferredChanges);
				}

				collection.ItemTappedCommand = null;
				if (queueChange)
				{
					Assert.Equal(2, source.Count);
					Assert.Same(displayed, source.GetItem(0));
					await AssertEventually(() => child.DeferredGroupSnapshot is null);
					Assert.Equal(3, source.Count);
				}
				adapter.OnViewRecycled(holder);
				if (selectRow)
				{
					Assert.Same(displayed, source.GetItem(0));
					collection.SelectedItems.Clear();
				}

				Assert.Null(child.DeferredGroupSnapshot);
				Assert.NotSame(displayed, source.GetItem(0));
				Assert.Equal(displayed.ToString(), source.GetItem(0).ToString());
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task UngroupedTapOptOutKeepsAppliedRowsUntilQueuedChangesDrain(bool resetFirst)
		{
			SetupBuilder();
			var items = new ProjectingNotifyingGroup();
			var collection = new CollectionView
			{
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
				ItemTappedCommand = new Command(() => { })
			};

			return InvokeOnMainThreadAsync(async () =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collection).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var source = Assert.IsType<UngroupedItemsSource>(
					Assert.IsAssignableFrom<IItemsViewAdapter>(platform.GetAdapter()).ItemsSource).DeferredItemsSource;
				var displayed = holder.View.BindingContext;
				Assert.Same(displayed, source.GetItem(0));
				var appliedCounts = new List<int>();
				source.CollectionItemsSourceChanged += (_, _) => appliedCounts.Add(source.Count);

				var worker = new System.Threading.Thread(() =>
				{
					if (resetFirst)
						items.Clear();
					else
						items.InsertFirst(2);
					items.InsertFirst(3);
				});
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));
				Assert.True(source.HasQueuedDeferredChanges);

				collection.ItemTappedCommand = null;
				Assert.Equal(2, source.Count);
				Assert.Same(displayed, source.GetItem(0));

				await AssertEventually(() => !source.HasQueuedDeferredChanges);
				Assert.Equal(resetFirst ? new[] { 0, 1 } : new[] { 3, 4 }, appliedCounts);
				Assert.Null(source.DeferredGroupSnapshot);
				Assert.Equal(resetFirst ? 1 : 4, source.Count);
				Assert.Equal("Item 3", source.GetItem(0).ToString());
			});
		}

		[Fact]
		public async Task RemovingGroupsBetweenChildDrainsDoesNotRetainTheRetiredSource()
		{
			SetupBuilder();
			var (view, platform, retired, removed) = await InvokeOnMainThreadAsync(QueueGroupRemovalBetweenChildDrains);
			Assert.True(await removed.WaitAsync(System.TimeSpan.FromSeconds(10)));
			Assert.False(await retired.WaitForCollect(), "The attached adapter must not retain the removed child source.");
			System.GC.KeepAlive(platform);
			System.GC.KeepAlive(view);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		(CollectionView View, RecyclerView Platform, System.WeakReference Retired, Task<bool> Removed)
			QueueGroupRemovalBetweenChildDrains()
		{
			var first = new ProjectingNotifyingGroup();
			var second = new ProjectingNotifyingGroup();
			var groups = new ObservableCollection<System.Collections.IEnumerable> { first, second, new[] { "Remaining" } };
			var view = new CollectionView { IsGrouped = true, ItemsSource = groups };
			var platform = CreateHandler<CollectionViewHandler>(view).PlatformView;
			var adapter = Assert.IsAssignableFrom<IItemsViewAdapter>(platform.GetAdapter());
			var source = Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
			var retired = new System.WeakReference(source.GetGroupItemsViewSource(0));
			var removed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

			AppendOnWorker(first);
			Assert.True(view.Dispatcher.Dispatch(() =>
			{
				var drained = source.GetGroupItemsViewSource(0) is ObservableItemsSource
					{ HasQueuedDeferredChanges: false, DeferredGroupSnapshot: null } &&
					source.GetGroupItemsViewSource(1) is ObservableItemsSource { HasQueuedDeferredChanges: true };
				groups.RemoveAt(0);
				groups.RemoveAt(0);
				removed.SetResult(drained && source.GroupCount == 1);
			}));
			AppendOnWorker(second);
			view.ItemTapped += (_, _) => { };
			return (view, platform, retired, removed.Task);

			static void AppendOnWorker(ProjectingNotifyingGroup group)
			{
				var worker = new System.Threading.Thread(() => group.Append(2));
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(10)));
			}
		}

		[Fact]
		public Task SelectionChangesAfterTapOptOutDoNotScanOffscreenSelectionsForEachHolder()
		{
			SetupBuilder();
			const int firstOffscreenPosition = 32;
			int comparisons = 0;
			var offscreenItems = Enumerable.Range(0, 128)
				.Select(i => new ComparisonCountingItem(() => comparisons++, i)).ToArray();
			var collectionView = new CollectionView
			{
				ItemsSource = new ProjectingNotifyingItemsSource(trailingItems:
					Enumerable.Range(1, firstOffscreenPosition - 1).Select(_ => new object()).Concat(offscreenItems)),
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40, Text = "Row" }),
				SelectionMode = SelectionMode.Multiple
			};
			void OnTap(object sender, ItemTappedEventArgs args) { }
			collectionView.ItemTapped += OnTap;

			return InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.True(holder.HasBoundItem);
				Assert.True(platform.ChildCount > 1);
				Assert.Null(platform.FindViewHolderForAdapterPosition(firstOffscreenPosition));
				var displayed = holder.View.BindingContext;
				collectionView.UpdateSelectedItems(offscreenItems[..^1]);
				collectionView.ItemTapped -= OnTap;

				var adapter = Assert.IsAssignableFrom<IItemsViewAdapter>(platform.GetAdapter());
				var source = Assert.IsType<UngroupedItemsSource>(adapter.ItemsSource).DeferredItemsSource;
				Assert.NotNull(source);
				source.ReleaseDeferredItems();
				Assert.NotSame(displayed, source.GetItem(0));

				comparisons = 0;
				collectionView.SelectedItems.Add(offscreenItems[^1]);
				Assert.InRange(comparisons, 0, platform.ChildCount * 2);
				Assert.False(holder.IsSelected);

				collectionView.SelectedItems.Add(displayed);
				Assert.True(holder.IsSelected);
				Assert.True(holder.ItemView.PerformClick());
				Assert.Equal(offscreenItems.Length, collectionView.SelectedItems.Count);
			});
		}

		[Fact]
		public async Task BoundNullItemIsNotSelectedWithoutASingleSelection()
		{
			SetupBuilder();
			var collectionView = new CollectionView
			{
				ItemsSource = new ProjectingNotifyingItemsSource(yieldNull: true),
				ItemTemplate = new DataTemplate(() => new Label { Text = "Null row" }),
				SelectionMode = SelectionMode.Single
			};
			collectionView.ItemTapped += (_, _) => { };

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));

				Assert.True(holder.HasBoundItem);
				Assert.Null(holder.BoundItem);
				Assert.Null(collectionView.SelectedItem);
				Assert.False(holder.IsSelected);
				Assert.False(holder.ItemView.Activated);
				Assert.False(holder.View.IsItemSelected);
			});
		}

		[Fact]
		public async Task TapOptInDoesNotRestoreTheOrderBeforeARangeMove()
		{
			SetupBuilder();
			var items = new RangeMovingEnumerable();
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30, Text = "Row" })
			};
			var taps = new List<ItemTappedEventArgs>();

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CollectionViewHandler>(collectionView).PlatformView;
				var first = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				Assert.Equal("A", first.View.BindingContext.ToString());
				items.MoveFirstTwoToEnd();
				Assert.Equal("A", first.View.BindingContext.ToString());
				collectionView.ItemTapped += (_, args) => taps.Add(args);

				platform.GetAdapter().OnBindViewHolder(first, 0);
				Assert.Equal("C", first.View.BindingContext.ToString());
				Assert.True(first.ItemView.PerformClick());
				var tap = Assert.Single(taps);
				Assert.Same(first.View.BindingContext, tap.Item);
				Assert.Equal(0, tap.ItemIndex);
			});
		}

		sealed class RangeMovingEnumerable : System.Collections.IEnumerable, System.Collections.Specialized.INotifyCollectionChanged
		{
			string[] _items = ["A", "B", "C"];
			public event System.Collections.Specialized.NotifyCollectionChangedEventHandler CollectionChanged;

			public System.Collections.IEnumerator GetEnumerator() =>
				_items.Select(item => new ProjectedRow(item)).GetEnumerator();

			public void MoveFirstTwoToEnd()
			{
				_items = ["C", "A", "B"];
				CollectionChanged?.Invoke(this,
					new(System.Collections.Specialized.NotifyCollectionChangedAction.Move, new[] { "A", "B" }, 1, 0));
			}

			sealed class ProjectedRow(string value)
			{
				public override string ToString() => value;
			}
		}

		sealed class ProjectingNotifyingItemsSource(bool yieldNull = false, IEnumerable<object> trailingItems = null) : System.Collections.IEnumerable, System.Collections.Specialized.INotifyCollectionChanged
		{
			public event System.Collections.Specialized.NotifyCollectionChangedEventHandler CollectionChanged;

			public System.Collections.IEnumerator GetEnumerator()
			{
				yield return yieldNull ? null : new object();
				if (trailingItems is not null)
				{
					foreach (var item in trailingItems)
						yield return item;
				}
			}

			public void NotifyReset() =>
				CollectionChanged?.Invoke(this, new(System.Collections.Specialized.NotifyCollectionChangedAction.Reset));
		}

		[Fact(DisplayName = "Rebinding a visible item does not report its next tap twice")]
		public async Task RebindingAVisibleItemDoesNotDuplicateTaps()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = SelectionMode.None
			};
			var taps = new List<object>();
			collectionView.ItemTapped += (s, e) => taps.Add(e.Item);

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var viewHolder = LayoutAndGetViewHolder(handler.PlatformView);

				// RecyclerView rebinds visible holders in place, without recycling them, when an item changes
				handler.PlatformView.GetAdapter().OnBindViewHolder(viewHolder, 0);
				handler.PlatformView.GetAdapter().OnBindViewHolder(viewHolder, 0);

				viewHolder.ItemView.PerformClick();

				Assert.Equal(new object[] { "Item 1" }, taps);
			});
		}

		[Fact]
		public async Task RebindingPreservesSelectionOrderForHolderClickSubscribers()
		{
			SetupBuilder();
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "A", "B" },
				SelectedItem = "B",
				SelectionMode = SelectionMode.Single
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var holder = Assert.IsAssignableFrom<SelectableViewHolder>(LayoutAndGetViewHolder(handler.PlatformView));
				var selectionsAtClick = new List<object>();
				holder.Clicked += (_, _) => selectionsAtClick.Add(collectionView.SelectedItem);
				Assert.Equal("B", collectionView.SelectedItem);

				handler.PlatformView.GetAdapter().OnBindViewHolder(holder, 0);
				Assert.True(holder.ItemView.PerformClick());

				Assert.Equal("A", Assert.Single(selectionsAtClick));
			});
		}

		[Fact]
		public async Task ItemTappedDoesNotFireWhenSelectionDisconnectsHandler()
		{
			SetupBuilder();
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "A" },
				SelectionMode = SelectionMode.Single
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await InvokeOnMainThreadAsync(() =>
			{
				IElementHandler handler = CreateHandler<CollectionViewHandler>(collectionView);
				var platform = Assert.IsAssignableFrom<RecyclerView>(handler.PlatformView);
				var holder = LayoutAndGetViewHolder(platform);
				collectionView.SelectionChanged += (_, _) => handler.DisconnectHandler();

				Assert.True(holder.ItemView.PerformClick());
				Assert.Null(handler.PlatformView);
				Assert.Equal("A", collectionView.SelectedItem);
				Assert.Empty(taps);
			});
		}

		[Fact]
		public async Task DisconnectHandlerAllowsRemovingLastItemTappedSubscription()
		{
			SetupBuilder();
			var collectionView = new CollectionView { ItemsSource = new[] { "Item" } };
			void OnTap(object sender, ItemTappedEventArgs args)
			{
			}
			collectionView.ItemTapped += OnTap;

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var elementHandler = (IElementHandler)handler;
				var row = LayoutAndGetViewHolder(handler.PlatformView).ItemView;
				Assert.True(row.HasOnClickListeners);
				collectionView.HandlerChanging += (_, args) =>
				{
					if (args.NewHandler is null)
						collectionView.ItemTapped -= OnTap;
				};

				elementHandler.DisconnectHandler();

				Assert.Null(collectionView.Handler);
				Assert.Null(elementHandler.PlatformView);
				Assert.False(collectionView.IsItemTapEnabled);
			});
		}

		[Theory]
		[InlineData(false, SelectionMode.Single)]
		[InlineData(true, SelectionMode.None)]
		public async Task AdapterIsSelectionEnabledOverrideIsRespected(bool enabled, SelectionMode selectionMode)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterCommonHandlers(handlers);
					handlers.AddHandler<CollectionView, ClickPolicyCollectionViewHandler>();
				});
			});

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = selectionMode
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<ClickPolicyCollectionViewHandler>(collectionView);
				var viewHolder = Assert.IsAssignableFrom<SelectableViewHolder>(LayoutAndGetViewHolder(handler.PlatformView));
				var holderClicks = 0;
				viewHolder.Clicked += (_, _) => holderClicks++;

				handler.PlatformView.GetAdapter().OnBindViewHolder(viewHolder, 0);
				if (!enabled)
					collectionView.SelectionMode = SelectionMode.Multiple;

				Assert.Equal(enabled, viewHolder.ItemView.HasOnClickListeners);
				Assert.Equal(enabled, viewHolder.ItemView.Clickable);
				Assert.Equal(enabled, viewHolder.ItemView.PerformClick());
				Assert.Equal(enabled ? 1 : 0, holderClicks);
				Assert.Null(collectionView.SelectedItem);

				var taps = new List<ItemTappedEventArgs>();
				void OnTap(object sender, ItemTappedEventArgs args) => taps.Add(args);
				collectionView.ItemTapped += OnTap;
				Assert.Equal(enabled, viewHolder.ItemView.HasOnClickListeners);
				Assert.Equal(enabled, viewHolder.ItemView.Clickable);
				handler.PlatformView.GetAdapter().OnBindViewHolder(viewHolder, 0);

				Assert.Equal(enabled, viewHolder.ItemView.HasOnClickListeners);
				Assert.Equal(enabled, viewHolder.ItemView.Clickable);
				Assert.Equal(enabled, viewHolder.ItemView.PerformClick());
				Assert.Equal(enabled ? 2 : 0, holderClicks);
				Assert.Null(collectionView.SelectedItem);
				Assert.Empty(collectionView.SelectedItems);
				Assert.False(viewHolder.IsSelected);
				if (enabled)
					Assert.Equal("Item 1", Assert.Single(taps).Item);
				else
					Assert.Empty(taps);

				collectionView.ItemTapped -= OnTap;
				Assert.Equal(enabled, viewHolder.ItemView.PerformClick());
				Assert.Equal(enabled ? 3 : 0, holderClicks);
			});
		}

		class ClickPolicyCollectionViewHandler : CollectionViewHandler
		{
			protected override ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource> CreateAdapter() =>
				new ClickPolicyAdapter(VirtualView);

			class ClickPolicyAdapter : ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>
			{
				readonly bool _enabled;

				public ClickPolicyAdapter(ReorderableItemsView itemsView) : base(itemsView)
				{
					_enabled = itemsView.SelectionMode == SelectionMode.None;
				}

				protected override bool IsSelectionEnabled(global::Android.Views.ViewGroup parent, int viewType) => _enabled;
			}
		}

		[Fact]
		public async Task RefreshingItemTappedPreservesExplicitHolderSelectionOptOut()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CustomRowCollectionViewHandler>();
			}));

			var itemsView = new CollectionView
			{
				ItemsSource = new[] { "Item" },
				ItemTemplate = new DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CustomRowCollectionViewHandler>(itemsView);
				var view = LayoutAndGetViewHolder(handler.PlatformView).ItemView;
				var taps = 0;
				Assert.False(view.PerformClick());
				Assert.Null(itemsView.SelectedItem);

				itemsView.ItemTapped += (_, _) => taps++;
				Assert.False(view.PerformClick());
				Assert.False(view.Clickable);
				Assert.Null(itemsView.SelectedItem);
				Assert.Equal(0, taps);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RefreshingItemTappedDoesNotChangeCustomNativeClickOwnership(bool hasAppListener)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CustomRowCollectionViewHandler>();
			}));

			var itemsView = new CollectionView
			{
				ItemsSource = new[] { "Item" },
				SelectionMode = SelectionMode.None
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CustomRowCollectionViewHandler>(itemsView);
				var holder = Assert.IsAssignableFrom<SelectableViewHolder>(LayoutAndGetViewHolder(handler.PlatformView));
				var view = holder.ItemView;
				using var listener = new TestRowClickListener();
				var holderClicks = 0;
				holder.Clicked += (_, _) => holderClicks++;
				var taps = 0;
				void OnTap(object sender, ItemTappedEventArgs args) => taps++;

				Assert.True(view.PerformClick());
				Assert.Equal(1, holderClicks);
				if (hasAppListener)
					view.SetOnClickListener(listener);

				itemsView.ItemTapped += OnTap;
				handler.PlatformView.GetAdapter().OnBindViewHolder(holder, 0);
				Assert.True(view.PerformClick());
				Assert.Equal(hasAppListener ? 0 : 1, taps);

				itemsView.ItemTapped -= OnTap;
				handler.PlatformView.GetAdapter().OnBindViewHolder(holder, 0);
				Assert.True(view.Clickable);
				Assert.True(view.PerformClick());
				Assert.Equal(hasAppListener ? 2 : 0, listener.ClickCount);
				Assert.Equal(hasAppListener ? 1 : 3, holderClicks);
				Assert.Equal(hasAppListener ? 0 : 1, taps);
				if (hasAppListener)
					view.SetOnClickListener(null);
			});
		}

		[Fact]
		public async Task CustomTemplatedHolderTapReportsItsDisplayedDeferredItem()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CustomTemplatedRowCollectionViewHandler>();
			}));

			object commandItem = null;
			ItemTappedEventArgs tap = null;
			var collectionView = new CollectionView
			{
				ItemsSource = new ProjectingNotifyingItemsSource(),
				ItemTemplate = new DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var platform = CreateHandler<CustomTemplatedRowCollectionViewHandler>(collectionView).PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(LayoutAndGetViewHolder(platform));
				var displayed = holder.View.BindingContext;
				Assert.NotNull(displayed);
				var row = Assert.IsType<ItemContentView>(holder.ItemView);
				using var listener = new TestRowClickListener(holder.OnClick);
				row.SetOnClickListener(listener);
				try
				{
					collectionView.ItemTapped += (_, args) => tap = args;
					collectionView.ItemTappedCommand = new Command(item => commandItem = item);

					Assert.Same(listener, row.ClickListener);
					Assert.True(row.PerformClick());
					Assert.Equal(1, listener.ClickCount);
					Assert.NotNull(tap);
					Assert.Same(displayed, tap.Item);
					Assert.Same(displayed, commandItem);
					Assert.Same(displayed, collectionView.SelectedItem);
				}
				finally
				{
					row.SetOnClickListener(holder);
				}
			});
		}

		class CustomTemplatedRowCollectionViewHandler : CollectionViewHandler
		{
			protected override ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource> CreateAdapter() =>
				new CustomTemplatedRowAdapter(VirtualView);

			class CustomTemplatedRowAdapter(ReorderableItemsView itemsView) : ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>(itemsView)
			{
				public override RecyclerView.ViewHolder OnCreateViewHolder(global::Android.Views.ViewGroup parent, int viewType) =>
					new TemplatedItemViewHolder(new ItemContentView(parent.Context), ItemsView.ItemTemplate, isSelectionEnabled: true);
			}
		}

		class CustomRowCollectionViewHandler : CollectionViewHandler
		{
			protected override ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource> CreateAdapter() =>
				new CustomRowAdapter(VirtualView);

			class CustomRowAdapter(ReorderableItemsView itemsView) : ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>(itemsView)
			{
				public override RecyclerView.ViewHolder OnCreateViewHolder(global::Android.Views.ViewGroup parent, int viewType) =>
					ItemsView.ItemTemplate is { } template
						? new TemplatedItemViewHolder(new ItemContentView(parent.Context), template, isSelectionEnabled: false)
						: new TestSelectableHolder(new TextView(parent.Context) { Text = "Item" }, isSelectionEnabled: true);
			}
		}

		[Fact]
		public async Task SelectionModeRefreshesCustomViewHolderClickListener()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CustomRowCollectionViewHandler>();
			}));

			var itemsView = new CollectionView
			{
				ItemsSource = new[] { "Item" },
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CustomRowCollectionViewHandler>(itemsView);
				var holder = Assert.IsAssignableFrom<SelectableViewHolder>(LayoutAndGetViewHolder(handler.PlatformView));
				var clicks = 0;
				holder.Clicked += (_, _) => clicks++;
				Assert.False(holder.ItemView.PerformClick());

				itemsView.SelectionMode = SelectionMode.Single;
				Assert.True(holder.ItemView.PerformClick());
				Assert.Equal("Item", itemsView.SelectedItem);
				Assert.Equal(1, clicks);

				holder.ItemView.SetOnClickListener(null);
				itemsView.SelectionMode = SelectionMode.Multiple;
				Assert.True(holder.ItemView.PerformClick());
				Assert.Equal("Item", Assert.Single(itemsView.SelectedItems));
				Assert.Equal(2, clicks);

				using var listener = new TestRowClickListener();
				holder.ItemView.SetOnClickListener(listener);
				itemsView.SelectionMode = SelectionMode.Single;
				Assert.True(holder.ItemView.PerformClick());
				Assert.Equal(1, listener.ClickCount);
				Assert.Equal(2, clicks);

				itemsView.SelectionMode = SelectionMode.None;
				Assert.False(holder.ItemView.HasOnClickListeners);
				Assert.False(holder.ItemView.Clickable);
				Assert.False(holder.ItemView.PerformClick());
				Assert.Equal(1, listener.ClickCount);
				Assert.Equal(2, clicks);
			});
		}

		[Fact(DisplayName = "CollectionView SelectionMode Single → Multiple keeps click listeners")]
		public async Task SelectionModeSingleToMultipleKeepsClickListeners()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = SelectionMode.Single
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var viewHolder = LayoutAndGetViewHolder(handler.PlatformView);

				Assert.True(viewHolder.ItemView.HasOnClickListeners,
					"Items should have click listeners when SelectionMode is Single");
				viewHolder.ItemView.Clickable = false;

				collectionView.SelectionMode = SelectionMode.Multiple;

				Assert.True(viewHolder.ItemView.Clickable);
				Assert.True(viewHolder.ItemView.HasOnClickListeners,
					"Items should still have click listeners after changing SelectionMode from Single to Multiple");
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(true, false, true)]
		public async Task SelectionOnlyBindingPreservesCustomRowClickOptOut(bool optOutAtCreation, bool keepListener, bool keepClickable)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, BindingClickOptOutCollectionViewHandler>();
			}));

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Unavailable" },
				ItemTemplate = new DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single
			};
			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<BindingClickOptOutCollectionViewHandler>(collectionView);
				handler.OptOutAtCreation = optOutAtCreation;
				handler.KeepListener = keepListener;
				handler.KeepClickable = keepClickable;
				var platform = handler.PlatformView;
				var holder = LayoutAndGetViewHolder(platform);
				Assert.Equal(keepClickable, holder.ItemView.Clickable);
				Assert.Equal(keepListener, holder.ItemView.HasOnClickListeners);
				platform.GetAdapter().OnBindViewHolder(holder, 0);
				Assert.Equal(keepClickable, holder.ItemView.Clickable);
				Assert.Equal(keepListener, holder.ItemView.HasOnClickListeners);
				if (!keepListener)
					Assert.False(holder.ItemView.PerformClick());
				Assert.Null(collectionView.SelectedItem);

				if (keepClickable)
				{
					collectionView.SelectionMode = SelectionMode.Multiple;
					Assert.True(holder.ItemView.HasOnClickListeners);

					holder.ItemView.SetOnClickListener(null);
					platform.GetAdapter().OnBindViewHolder(holder, 0);
					Assert.False(holder.ItemView.PerformClick());
					Assert.Empty(collectionView.SelectedItems);
				}
			});
		}

		class BindingClickOptOutCollectionViewHandler : CollectionViewHandler
		{
			internal bool OptOutAtCreation { get; set; }
			internal bool KeepListener { get; set; }
			internal bool KeepClickable { get; set; }

			protected override ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource> CreateAdapter() =>
				new BindingClickOptOutAdapter(this);

			class BindingClickOptOutAdapter(BindingClickOptOutCollectionViewHandler handler) : ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>(handler.VirtualView)
			{
				public override RecyclerView.ViewHolder OnCreateViewHolder(global::Android.Views.ViewGroup parent, int viewType)
				{
					var holder = base.OnCreateViewHolder(parent, viewType);
					if (handler.OptOutAtCreation)
						DisableClick(holder);
					return holder;
				}

				protected override void BindTemplatedItemViewHolder(TemplatedItemViewHolder holder, object context)
				{
					base.BindTemplatedItemViewHolder(holder, context);
					if (!handler.OptOutAtCreation)
						DisableClick(holder);
				}

				void DisableClick(RecyclerView.ViewHolder holder)
				{
					if (!handler.KeepListener)
						holder.ItemView.SetOnClickListener(null);
					if (!handler.KeepClickable)
						holder.ItemView.Clickable = false;
				}
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OnlySelectionModeChangeRestoresRemovedClickListener(bool rebind)
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item" },
				SelectionMode = SelectionMode.Single
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var platform = handler.PlatformView;
				var holder = Assert.IsAssignableFrom<SelectableViewHolder>(LayoutAndGetViewHolder(platform));
				var row = holder.ItemView;
				Assert.True(row.HasOnClickListeners);

				var clicks = 0;
				holder.Clicked += (_, _) => clicks++;
				row.SetOnClickListener(null);
				Assert.False(row.HasOnClickListeners);
				Assert.True(row.Clickable);

				if (rebind)
				{
					platform.GetAdapter().OnBindViewHolder(holder, 0);
					Assert.True(row.Clickable);
					Assert.False(row.PerformClick());
					Assert.Equal(0, clicks);
					Assert.Null(collectionView.SelectedItem);
					return;
				}

				collectionView.SelectionMode = SelectionMode.Multiple;
				Assert.True(row.PerformClick());
				Assert.Equal(1, clicks);
				Assert.Equal("Item", Assert.Single(collectionView.SelectedItems));
			});
		}

		[Theory(DisplayName = "Recycled CollectionView items show the selection of the item they are bound to")]
		[InlineData(SelectionMode.Single, false)]
		[InlineData(SelectionMode.Multiple, false)]
		[InlineData(SelectionMode.Single, true)]
		[InlineData(SelectionMode.Multiple, true)]
		public async Task RecycledItemsShowTheirOwnSelection(SelectionMode selectionMode, bool templateColorsSelection)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var items = Enumerable.Range(0, 60).Select(i => $"Item {i}").ToArray();
				var collectionView = new CollectionView
				{
					SelectionMode = selectionMode,
					ItemTemplate = new DataTemplate(() =>
					{
						var label = new Label { HeightRequest = 40 };
						label.SetBinding(Label.TextProperty, ".");

						if (templateColorsSelection)
						{
							var selected = new VisualState { Name = VisualStateManager.CommonStates.Selected };
							selected.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Orange });
							var commonStates = new VisualStateGroup { Name = nameof(VisualStateManager.CommonStates) };
							commonStates.States.Add(new VisualState { Name = VisualStateManager.CommonStates.Normal });
							commonStates.States.Add(selected);
							VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList { commonStates });
						}

						return label;
					}),
					ItemsSource = items
				};
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recyclerView = handler.PlatformView;
				int itemSize = (int)recyclerView.Context.ToPixels(40);

				// Five rows fit, so scrolling binds recycled rows to other items.
				recyclerView.Measure(
					AView.MeasureSpec.MakeMeasureSpec(4 * itemSize, global::Android.Views.MeasureSpecMode.Exactly),
					AView.MeasureSpec.MakeMeasureSpec(5 * itemSize, global::Android.Views.MeasureSpecMode.Exactly));
				recyclerView.Layout(0, 0, 4 * itemSize, 5 * itemSize);

				var rowsBound = new HashSet<global::AndroidX.RecyclerView.Widget.RecyclerView.ViewHolder>();

				void AssertSelection(params string[] selectedItems)
				{
					Assert.True(recyclerView.ChildCount > 0);

					for (int i = 0; i < recyclerView.ChildCount; i++)
					{
						var holder = (TemplatedItemViewHolder)recyclerView.GetChildViewHolder(recyclerView.GetChildAt(i));
						rowsBound.Add(holder);
						var item = items[holder.BindingAdapterPosition];
						bool isSelected = selectedItems.Contains(item);

						Assert.True(isSelected == holder.IsSelected, $"{item}: IsSelected should be {isSelected}");
						Assert.True(isSelected == holder.ItemView.Activated, $"{item}: Activated should be {isSelected}");
						Assert.True(isSelected == holder.ItemView.Selected, $"{item}: Selected should be {isSelected}");
						Assert.True(isSelected == holder.View.IsItemSelected, $"{item}: IsItemSelected should be {isSelected}");

						// The item view shows the default selection color, unless the template's visual states color the selection.
						bool showsDefaultColor = isSelected && !templateColorsSelection;
						Assert.True(showsDefaultColor == holder.ItemView.Background is not null, $"{item}: default selection color should be shown: {showsDefaultColor}");

						if (templateColorsSelection)
						{
							var state = VisualStateManager.GetVisualStateGroups(holder.View)[0].CurrentState;
							Assert.Equal(isSelected ? VisualStateManager.CommonStates.Selected : VisualStateManager.CommonStates.Normal, state?.Name);
							Assert.Equal(isSelected ? Colors.Orange : null, holder.View.BackgroundColor);
						}
					}
				}

				void ScrollRows(int rows, params string[] selectedItems)
				{
					// Three rows at a time: rows that leave the view are recycled and bound to the items that come into it.
					for (int scrolled = 0; scrolled < System.Math.Abs(rows); scrolled += 3)
					{
						recyclerView.ScrollBy(0, System.Math.Sign(rows) * 3 * itemSize);
						AssertSelection(selectedItems);
					}
				}

				AssertSelection();

				if (selectionMode == SelectionMode.Single)
				{
					collectionView.SelectedItem = items[1];
					AssertSelection(items[1]);

					// Rows that were bound to the selected item are bound to unselected ones, and the other way round.
					ScrollRows(30, items[1]);
					ScrollRows(-30, items[1]);

					// The selection changes while the selected item is out of view.
					ScrollRows(30, items[1]);
					collectionView.SelectedItem = items[31];
					AssertSelection(items[31]);
					ScrollRows(-30, items[31]);
					ScrollRows(30, items[31]);

					collectionView.SelectedItem = null;
					AssertSelection();
					ScrollRows(-30);
				}
				else
				{
					collectionView.SelectedItems = new List<object> { items[1], items[3] };
					AssertSelection(items[1], items[3]);

					ScrollRows(30, items[1], items[3]);
					collectionView.SelectedItems.Remove(items[1]);
					collectionView.SelectedItems.Add(items[32]);
					AssertSelection(items[3], items[32]);
					ScrollRows(-30, items[3], items[32]);
					ScrollRows(30, items[3], items[32]);

					collectionView.SelectedItems.Clear();
					AssertSelection();
					ScrollRows(-30);
				}

				// Turning selection off clears the selection of the rows in view, and recycled rows stay unselected.
				if (selectionMode == SelectionMode.Single)
				{
					collectionView.SelectedItem = items[1];
				}
				else
				{
					collectionView.SelectedItems.Add(items[1]);
				}

				AssertSelection(items[1]);
				collectionView.SelectionMode = SelectionMode.None;
				AssertSelection();
				ScrollRows(30);
				ScrollRows(-30);

				// Far fewer rows were created than items were shown, so the checks covered recycled rows.
				Assert.True(rowsBound.Count < 30, $"Expected recycled rows, but {rowsBound.Count} rows were created");
			});
		}

		[Fact]
		public Task SelectionKeepsAllocationBudget()
		{
			SetupBuilder();

			return InvokeOnMainThreadAsync(() =>
			{
				const int iterations = 100;
				// Only the selection path runs here, so unrelated bind-path changes do not count against the budget.
				const int reselectBudget = 216;
				var view = new CollectionView
				{
					ItemsSource = new[] { "Selected", "Unselected" },
					SelectionMode = SelectionMode.Single,
					SelectedItem = "Selected"
				};
				var handler = CreateHandler<CollectionViewHandler>(view);
				var recycler = handler.PlatformView;
				var adapter = recycler.GetAdapter();
				var holder = (SelectableViewHolder)LayoutAndGetViewHolder(recycler);

				double Measure(string scenario, Action prepare, Action operation)
				{
					for (var i = 0; i < iterations; i++)
					{
						prepare();
						operation();
					}

					long minAllocated = long.MaxValue;
					for (var sample = 0; sample < 3; sample++)
					{
						long allocated = 0;
						long refs = 0;
						for (var i = 0; i < iterations; i++)
						{
							prepare();
							var refsBefore = JniRuntime.CurrentRuntime.GlobalReferenceCount;
							var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
							operation();
							allocated += GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
							refs += JniRuntime.CurrentRuntime.GlobalReferenceCount - refsBefore;
						}

						minAllocated = Math.Min(minAllocated, allocated);
						global::Android.Util.Log.Info("SelectionAllocations", $"{scenario}: {allocated / (double)iterations} B/op; {refs / (double)iterations} net JNI global refs/op");
					}

					return minAllocated / (double)iterations;
				}

				try
				{
					Assert.True(holder.IsSelected);
					holder.UpdateIsSelected(false);
					Assert.False(holder.ItemView.Activated);
					Assert.Null(holder.ItemView.Background);
					holder.UpdateIsSelected(true);
					Assert.True(holder.ItemView.Activated);
					var background = Assert.IsType<global::Android.Graphics.Drawables.StateListDrawable>(holder.ItemView.Background);
					Assert.IsType<global::Android.Graphics.Drawables.ColorDrawable>(background.Current);

					var bytesPerReselect = Measure("deselect/reselect", static () => { }, () =>
					{
						holder.UpdateIsSelected(false);
						holder.UpdateIsSelected(true);
					});
					Measure("bind selected", () => adapter.OnBindViewHolder(holder, 1), () => adapter.OnBindViewHolder(holder, 0));
					Assert.True(holder.IsSelected);
					Assert.NotNull(holder.ItemView.Background);
					Assert.True(bytesPerReselect <= reselectBudget, $"Deselecting and reselecting a row allocated {bytesPerReselect} B/op.");
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact(DisplayName = "Selected CollectionView item follows changes to its visual state groups")]
		public async Task SelectedItemFollowsVisualStateGroupChanges()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				static VisualStateGroupList SelectedStateGroups(BindableProperty property, object value)
				{
					var selected = new VisualState { Name = VisualStateManager.CommonStates.Selected };
					selected.Setters.Add(new Setter { Property = property, Value = value });
					var commonStates = new VisualStateGroup { Name = nameof(VisualStateManager.CommonStates) };
					commonStates.States.Add(new VisualState { Name = VisualStateManager.CommonStates.Normal });
					commonStates.States.Add(selected);
					return new VisualStateGroupList { commonStates };
				}

				var items = new ObservableCollection<string> { "Item 0", "Item 1", "Item 2" };
				var collectionView = new CollectionView
				{
					SelectionMode = SelectionMode.Single,
					ItemTemplate = new DataTemplate(() =>
					{
						var label = new Label { HeightRequest = 40 };
						label.SetBinding(Label.TextProperty, ".");
						VisualStateManager.SetVisualStateGroups(label, SelectedStateGroups(VisualElement.BackgroundColorProperty, Colors.Orange));
						return label;
					}),
					ItemsSource = items
				};
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recyclerView = handler.PlatformView;
				// Without change animations, RecyclerView rebinds a changed item to the holder that shows it.
				recyclerView.SetItemAnimator(null);
				int itemSize = (int)recyclerView.Context.ToPixels(40);

				void MeasureAndLayout()
				{
					recyclerView.Measure(
						AView.MeasureSpec.MakeMeasureSpec(4 * itemSize, global::Android.Views.MeasureSpecMode.Exactly),
						AView.MeasureSpec.MakeMeasureSpec(5 * itemSize, global::Android.Views.MeasureSpecMode.Exactly));
					recyclerView.Layout(0, 0, 4 * itemSize, 5 * itemSize);
				}

				MeasureAndLayout();
				collectionView.SelectedItem = items[1];

				var holder = (TemplatedItemViewHolder)recyclerView.FindViewHolderForAdapterPosition(1);
				Assert.True(holder.IsSelected);
				Assert.True(holder.View.IsItemSelected);
				Assert.Equal(Colors.Orange, holder.View.BackgroundColor);
				// The template colors the selection, so the item view doesn't show the default selection color.
				Assert.Null(holder.ItemView.Background);

				// New visual state groups apply the Selected state of the item at once.
				VisualStateManager.SetVisualStateGroups(holder.View, SelectedStateGroups(Label.TextColorProperty, Colors.Red));
				Assert.Equal(VisualStateManager.CommonStates.Selected, VisualStateManager.GetVisualStateGroups(holder.View)[0].CurrentState?.Name);
				Assert.Equal(Colors.Red, ((Label)holder.View).TextColor);

				// The new groups don't color the selection, so binding the item again shows the default selection color.
				recyclerView.GetAdapter().NotifyItemChanged(1);
				MeasureAndLayout();

				Assert.Same(holder, recyclerView.FindViewHolderForAdapterPosition(1));
				Assert.True(holder.IsSelected);
				Assert.True(holder.ItemView.Activated);
				Assert.True(holder.View.IsItemSelected);
				Assert.NotNull(holder.ItemView.Background);

				// Deselecting clears the default selection color.
				collectionView.SelectedItem = null;
				Assert.False(holder.IsSelected);
				Assert.False(holder.ItemView.Activated);
				Assert.Null(holder.ItemView.Background);
			});
		}

		[Theory(DisplayName = "CollectionView linear item spacing changes between zero and non-zero")]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task LinearItemSpacingChangesBetweenZeroAndNonZero(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new LinearItemsLayout(orientation);
				var collectionView = new CollectionView
				{
					ItemsLayout = layout,
					ItemTemplate = new DataTemplate(() => new Grid
					{
						WidthRequest = 40,
						HeightRequest = 40
					}),
					ItemsSource = new[] { "First", "Second", "Third" }
				};
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recyclerView = handler.PlatformView;

				int itemSize = (int)recyclerView.Context.ToPixels(40);
				int viewportSize = 8 * itemSize;
				void MeasureAndLayout()
				{
					int spec = AView.MeasureSpec.MakeMeasureSpec(viewportSize, global::Android.Views.MeasureSpecMode.Exactly);
					recyclerView.Measure(spec, spec);
					recyclerView.Layout(0, 0, viewportSize, viewportSize);
				}

				void AssertItems(int spacing)
				{
					for (int position = 0; position < 3; position++)
					{
						var holder = recyclerView.FindViewHolderForAdapterPosition(position);
						Assert.NotNull(holder);
						var child = holder.ItemView;
						int start = position * (itemSize + spacing);

						Assert.Equal(start, orientation == ItemsLayoutOrientation.Vertical ? child.Top : child.Left);
						Assert.Equal(start + itemSize, orientation == ItemsLayoutOrientation.Vertical ? child.Bottom : child.Right);
					}
				}

				// Without spacing, there is no decoration whose offsets RecyclerView would ask for every item.
				MeasureAndLayout();
				Assert.Equal(0, recyclerView.ItemDecorationCount);
				AssertItems(0);

				double requestedSpacing = recyclerView.Context.FromPixels(40);
				// Android truncates each half-gap separately.
				int expectedSpacing = 2 * (int)recyclerView.Context.ToPixels(requestedSpacing / 2);
				Assert.True(expectedSpacing > 0);

				layout.ItemSpacing = requestedSpacing;
				MeasureAndLayout();
				Assert.Equal(1, recyclerView.ItemDecorationCount);
				AssertItems(expectedSpacing);

				layout.ItemSpacing = 0;
				MeasureAndLayout();
				Assert.Equal(0, recyclerView.ItemDecorationCount);
				AssertItems(0);

				layout.ItemSpacing = requestedSpacing;
				MeasureAndLayout();
				Assert.Equal(1, recyclerView.ItemDecorationCount);
				AssertItems(expectedSpacing);
			});
		}

		[Theory]
		[MemberData(nameof(SafeAreaItemViewTypes))]
		public async Task RecyclerItemWithoutExplicitSafeAreaEdgesDoesNotUseInsetListener(System.Type itemViewType)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new Grid();
				var root = CreateRecyclerSafeAreaHierarchy(itemViewType, layout, out var itemView, out _);

				try
				{
					Assert.False(((ISafeAreaView2)layout).HasExplicitSafeAreaEdges);
					Assert.False(MauiWindowInsetListener.ShouldSetMauiWindowInsetListener(itemView));
					Assert.False(MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(itemView, MauiContext.Context));
					Assert.Null(MauiWindowInsetListener.FindListenerForView(itemView));
				}
				finally
				{
					MauiWindowInsetListener.RemoveViewWithLocalListener(root);
				}
			});
		}

		[Theory]
		[MemberData(nameof(SafeAreaItemViewTypes))]
		public async Task RecyclerItemWithExplicitSafeAreaEdgesUsesInsetListener(System.Type itemViewType)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new Grid
				{
					SafeAreaEdges = SafeAreaEdges.None
				};
				var root = CreateRecyclerSafeAreaHierarchy(itemViewType, layout, out var itemView, out var listener);

				try
				{
					Assert.True(((ISafeAreaView2)layout).HasExplicitSafeAreaEdges);
					Assert.True(MauiWindowInsetListener.ShouldSetMauiWindowInsetListener(itemView));
					Assert.True(MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(itemView, MauiContext.Context));
					Assert.Same(listener, MauiWindowInsetListener.FindListenerForView(itemView));
				}
				finally
				{
					MauiWindowInsetListener.RemoveViewWithLocalListener(root);
				}
			});
		}

		[Theory]
		[MemberData(nameof(SafeAreaItemViewTypes))]
		public async Task RecyclerEmptyViewWithoutExplicitSafeAreaEdgesUsesInsetListener(System.Type itemViewType)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new Grid();
				var root = CreateRecyclerSafeAreaHierarchy(itemViewType, layout, out var itemView, out var listener, wrapInEmptyView: true);

				try
				{
					Assert.False(((ISafeAreaView2)layout).HasExplicitSafeAreaEdges);
					Assert.True(MauiWindowInsetListener.ShouldSetMauiWindowInsetListener(itemView));
					Assert.True(MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(itemView, MauiContext.Context));
					Assert.Same(listener, MauiWindowInsetListener.FindListenerForView(itemView));
				}
				finally
				{
					MauiWindowInsetListener.RemoveViewWithLocalListener(root);
				}
			});
		}

		[Theory]
		[MemberData(nameof(SafeAreaItemViewTypes))]
		public async Task RecyclerItemSafeAreaRefreshAttachesWhenSafeAreaEdgesBecomesExplicit(System.Type itemViewType)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new Grid();
				var root = CreateRecyclerSafeAreaHierarchy(itemViewType, layout, out var itemView, out var listener);

				try
				{
					Assert.False(MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(itemView, MauiContext.Context));

					layout.SafeAreaEdges = SafeAreaEdges.None;

					Assert.True(MauiWindowInsetListenerExtensions.RefreshMauiWindowInsetListener(itemView, MauiContext.Context));
					Assert.Same(listener, MauiWindowInsetListener.FindListenerForView(itemView));
				}
				finally
				{
					MauiWindowInsetListener.RemoveViewWithLocalListener(root);
				}
			});
		}

		[Theory]
		[MemberData(nameof(SafeAreaItemViewTypes))]
		public async Task RecyclerItemSafeAreaRefreshResetsWhenSafeAreaEdgesIsCleared(System.Type itemViewType)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new Grid
				{
					SafeAreaEdges = SafeAreaEdges.All
				};
				var root = CreateRecyclerSafeAreaHierarchy(itemViewType, layout, out var itemView, out _);

				try
				{
					itemView.SetPadding(1, 2, 3, 4);
					Assert.True(MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(itemView, MauiContext.Context));

					var insets = new WindowInsetsCompat.Builder()
						.SetInsets(WindowInsetsCompat.Type.SystemBars(), AInsets.Of(0, 20, 0, 0))
						.Build();
					((IHandleWindowInsets)itemView).HandleWindowInsets(itemView, insets);
					Assert.NotEqual(2, itemView.PaddingTop);

					layout.ClearValue(Layout.SafeAreaEdgesProperty);

					Assert.False(((ISafeAreaView2)layout).HasExplicitSafeAreaEdges);
					Assert.False(MauiWindowInsetListenerExtensions.RefreshMauiWindowInsetListener(itemView, MauiContext.Context));
					Assert.Null(MauiWindowInsetListener.FindListenerForView(itemView));
					Assert.Equal(1, itemView.PaddingLeft);
					Assert.Equal(2, itemView.PaddingTop);
					Assert.Equal(3, itemView.PaddingRight);
					Assert.Equal(4, itemView.PaddingBottom);
				}
				finally
				{
					MauiWindowInsetListener.RemoveViewWithLocalListener(root);
				}
			});
		}

		[Fact]
		public async Task RecyclerItemSafeAreaEdgesChangeThroughHandlerAppliesAndResetsPadding()
		{
			SetupBuilder();

			Grid itemLayout = null;
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1" },
				ItemTemplate = new DataTemplate(() =>
				{
					itemLayout = new Grid
					{
						HeightRequest = 60,
						WidthRequest = 60
					};
					itemLayout.Add(new Label { Text = "Item 1" });
					return itemLayout;
				}),
				HeightRequest = 120,
				WidthRequest = 120
			};
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);
				_ = LayoutAndGetViewHolder(handler.PlatformView);

				Assert.NotNull(itemLayout);
				var itemPlatformView = Assert.IsType<LayoutViewGroup>(itemLayout.ToPlatform());
				Assert.NotNull(MauiWindowInsetListener.FindRegisteredListenerForView(itemPlatformView));
				Assert.False(((ISafeAreaView2)itemLayout).HasExplicitSafeAreaEdges);
				Assert.Null(MauiWindowInsetListener.FindListenerForView(itemPlatformView));

				itemPlatformView.SetPadding(1, 2, 3, 4);
				var insets = CreateLeftSystemBarInsetOverlapping(itemPlatformView, 20);

				ViewCompat.DispatchApplyWindowInsets(itemPlatformView, insets);
				Assert.Equal(1, itemPlatformView.PaddingLeft);

				itemLayout.SafeAreaEdges = SafeAreaEdges.All;

				Assert.True(((ISafeAreaView2)itemLayout).HasExplicitSafeAreaEdges);
				Assert.NotNull(MauiWindowInsetListener.FindListenerForView(itemPlatformView));

				ViewCompat.DispatchApplyWindowInsets(itemPlatformView, insets);
				Assert.NotEqual(1, itemPlatformView.PaddingLeft);

				itemLayout.ClearValue(Layout.SafeAreaEdgesProperty);

				Assert.False(((ISafeAreaView2)itemLayout).HasExplicitSafeAreaEdges);
				Assert.Null(MauiWindowInsetListener.FindListenerForView(itemPlatformView));
				Assert.Equal(1, itemPlatformView.PaddingLeft);
				Assert.Equal(2, itemPlatformView.PaddingTop);
				Assert.Equal(3, itemPlatformView.PaddingRight);
				Assert.Equal(4, itemPlatformView.PaddingBottom);

				ViewCompat.DispatchApplyWindowInsets(itemPlatformView, insets);
				Assert.Equal(1, itemPlatformView.PaddingLeft);
			});
		}

		[Fact(DisplayName = "Grouped CollectionView header rebind does not grow logical children")]
		public async Task GroupHeaderRebindDoesNotGrowLogicalChildren()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = new[]
				{
					new List<string> { "Item 1", "Item 2" },
					new List<string> { "Item 3", "Item 4" },
				}
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var viewHolder = LayoutAndGetViewHolder(handler.PlatformView);
				var adapter = handler.PlatformView.GetAdapter();
				var initialCount = ((IElementController)collectionView).LogicalChildren.Count;

				for (var n = 0; n < 5; n++)
				{
					adapter.OnViewRecycled(viewHolder);
					adapter.OnBindViewHolder(viewHolder, 0);
					Assert.Equal(initialCount, ((IElementController)collectionView).LogicalChildren.Count);
				}
			});
		}

		[Fact(DisplayName = "Grouped CollectionView footer rebind does not grow logical children")]
		public async Task GroupFooterRebindDoesNotGrowLogicalChildren()
		{
			const int footerPosition = 2;

			SetupBuilder();

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				GroupFooterTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = new[]
				{
					new List<string> { "Item 1", "Item 2" },
					new List<string> { "Item 3", "Item 4" },
				}
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var adapter = handler.PlatformView.GetAdapter();
				var footerViewType = adapter.GetItemViewType(footerPosition);
				Assert.Equal(Microsoft.Maui.Controls.Handlers.Items.ItemViewType.GroupFooter, footerViewType);
				var footerHolder = adapter.OnCreateViewHolder(handler.PlatformView, footerViewType);

				adapter.OnBindViewHolder(footerHolder, footerPosition);
				var initialCount = ((IElementController)collectionView).LogicalChildren.Count;

				for (var n = 0; n < 5; n++)
				{
					adapter.OnViewRecycled(footerHolder);
					adapter.OnBindViewHolder(footerHolder, footerPosition);
					Assert.Equal(initialCount, ((IElementController)collectionView).LogicalChildren.Count);
				}
			});
		}

		[Theory(DisplayName = "Android recycling retains parenting unless legacy child events are requested")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ScrolledOutItemViewsStayLogicalChildrenWhilePooled(bool keepParented)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView>(_ => new RecyclingCollectionViewHandler(keepParented));
			}));

			var itemViews = new List<Label>();
			var bindings = 0;
			var collectionView = CreateRecyclingCollectionView(itemViews, () => bindings++);
			var layout = new Grid { HeightRequest = 300, WidthRequest = 300 };
			layout.Add(collectionView);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var recyclerView = await GetLaidOutRecyclerView(Assert.IsType<RecyclingCollectionViewHandler>(collectionView.Handler));
				Assert.Equal(keepParented, Assert.IsAssignableFrom<IItemViewRecycling>(recyclerView).KeepItemViewsParented);
				recyclerView.GetLayoutManager().ItemPrefetchEnabled = false;

				var initialItemViews = itemViews.Count;
				var initialBindings = bindings;
				var added = 0;
				var removed = 0;
				collectionView.ChildAdded += (_, _) => added++;
				collectionView.ChildRemoved += (_, _) => removed++;

				ScrollByHalfItems(recyclerView, 40);

				// Holders were bound again, but only the views of new holders joined the logical tree
				var newItemViews = itemViews.Count - initialItemViews;
				Assert.True(bindings - initialBindings > newItemViews);
				if (keepParented)
				{
					Assert.Equal(newItemViews, added);
					Assert.Equal(0, removed);
					Assert.All(itemViews, view => Assert.Same(collectionView, view.Parent));
				}
				else
				{
					Assert.True(removed > 0);
					Assert.True(added > newItemViews);
				}
			});
		}

		[Fact(DisplayName = "Item views leave the logical tree when RecyclerView releases them from its pool")]
		public async Task ItemViewsLeaveLogicalTreeWhenReleasedFromPool()
		{
			SetupBuilder();

			var collectionView = CreateRecyclingCollectionView(new List<Label>());
			var layout = new Grid { HeightRequest = 300, WidthRequest = 300 };
			layout.Add(collectionView);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var recyclerView = await GetLaidOutRecyclerView(collectionView);
				recyclerView.GetLayoutManager().ItemPrefetchEnabled = false;
				var pool = recyclerView.GetRecycledViewPool();

				// A full pool discards the holders it's given. Without a cache, every scrolled-out holder goes there.
				pool.Clear();
				pool.SetMaxRecycledViews(Microsoft.Maui.Controls.Handlers.Items.ItemViewType.TemplatedItem, 0);
				recyclerView.SetItemViewCacheSize(0);
				ScrollByHalfItems(recyclerView, 40);
				AssertOnlyAttachedItemViewsAreLogicalChildren(collectionView, recyclerView);

				// Pooled holders keep their views parented until the pool releases them
				pool.SetMaxRecycledViews(Microsoft.Maui.Controls.Handlers.Items.ItemViewType.TemplatedItem, 5);
				layout.HeightRequest = 100;
				await AssertEventually(() => recyclerView.ChildCount <= 3);
				Assert.True(collectionView.LogicalChildrenInternal.Count > recyclerView.ChildCount);

				pool.Clear();
				AssertOnlyAttachedItemViewsAreLogicalChildren(collectionView, recyclerView);
			});
		}

		[Fact]
		public Task ShrinkingPopulatedPoolReleasesItemViews() =>
			WithPopulatedRecyclingPool((collectionView, _, recyclerView, pool, pooledViews) =>
			{
				pool.SetMaxRecycledViews(Microsoft.Maui.Controls.Handlers.Items.ItemViewType.TemplatedItem, 0);
				Assert.Equal(0, pool.GetRecycledViewCount(Microsoft.Maui.Controls.Handlers.Items.ItemViewType.TemplatedItem));
				AssertOnlyAttachedItemViewsAreLogicalChildren(collectionView, recyclerView);
				Assert.All(pooledViews, view => Assert.Null(view.Parent));
				return Task.CompletedTask;
			});

		[Fact]
		public Task ReplacingRecycledViewPoolRestoresLegacyItemLifecycle() =>
			WithPopulatedRecyclingPool((collectionView, _, recyclerView, _, pooledViews) =>
			{
				var replacementPool = new RecyclerView.RecycledViewPool();
				recyclerView.SetRecycledViewPool(replacementPool);
				Assert.All(pooledViews, view => Assert.Null(view.Parent));

				var removed = 0;
				collectionView.ChildRemoved += (_, _) => removed++;
				ScrollByHalfItems(recyclerView, 5);
				Assert.True(removed > 0);
				replacementPool.SetMaxRecycledViews(Microsoft.Maui.Controls.Handlers.Items.ItemViewType.TemplatedItem, 0);
				AssertOnlyAttachedItemViewsAreLogicalChildren(collectionView, recyclerView);
				return Task.CompletedTask;
			});

		[Fact]
		public Task ClearingItemsSourceReleasesPooledItemViews() =>
			WithPopulatedRecyclingPool(async (collectionView, data, recyclerView, _, pooledViews) =>
			{
				var adapter = recyclerView.GetAdapter();
				data.Clear();
				await AssertEventually(() => collectionView.LogicalChildrenInternal.Count == 0);
				Assert.Same(adapter, recyclerView.GetAdapter());
				Assert.All(pooledViews, view => Assert.Null(view.Parent));
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RemovingLastItemReleasesPooledItemViews(bool withHeaderAndFooter) =>
			WithPopulatedRecyclingPool(async (collectionView, data, recyclerView, pool, pooledViews) =>
			{
				var adapter = recyclerView.GetAdapter();
				data.RemoveAt(0);
				while (data.Count > 1)
				{
					data.RemoveAt(data.Count - 1);
				}

				Assert.All(pooledViews, view => Assert.Same(collectionView, view.Parent));

				data.RemoveAt(0);

				Assert.Equal(0, pool.GetRecycledViewCount(Microsoft.Maui.Controls.Handlers.Items.ItemViewType.TemplatedItem));
				Assert.All(pooledViews, view => Assert.Null(view.Parent));
				await AssertEventually(() => collectionView.LogicalChildrenInternal.All(view =>
					withHeaderAndFooter && (Equals(view.BindingContext, collectionView.Header)
						|| Equals(view.BindingContext, collectionView.Footer))));
				Assert.Same(adapter, recyclerView.GetAdapter());
				Assert.Equal(withHeaderAndFooter ? 2 : 0, adapter.ItemCount);
			}, withHeaderAndFooter);

		async Task WithPopulatedRecyclingPool(
			System.Func<CollectionView, ObservableCollection<string>, RecyclerView, RecyclerView.RecycledViewPool, Element[], Task> verify,
			bool withHeaderAndFooter = false)
		{
			SetupBuilder();

			var data = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(n => $"Item {n}"));
			var collectionView = CreateRecyclingCollectionView(new List<Label>());
			collectionView.ItemsSource = data;
			if (withHeaderAndFooter)
			{
				collectionView.Header = "Header";
				collectionView.HeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 50 });
				collectionView.Footer = "Footer";
				collectionView.FooterTemplate = new DataTemplate(() => new Label { HeightRequest = 50 });
			}

			var layout = new Grid { HeightRequest = 300, WidthRequest = 300 };
			layout.Add(collectionView);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var recyclerView = await GetLaidOutRecyclerView(collectionView);
				var pool = recyclerView.GetRecycledViewPool();
				recyclerView.GetLayoutManager().ItemPrefetchEnabled = false;
				recyclerView.SetItemViewCacheSize(0);
				layout.HeightRequest = 100;
				await AssertEventually(() => recyclerView.ChildCount <= 3 && pool.GetRecycledViewCount(Microsoft.Maui.Controls.Handlers.Items.ItemViewType.TemplatedItem) > 0);
				var pooledViews = collectionView.LogicalChildrenInternal.Except(GetAttachedItemViews(recyclerView)).ToArray();
				Assert.NotEmpty(pooledViews);
				Assert.True(recyclerView.IsAttachedToWindow);

				await verify(collectionView, data, recyclerView, pool, pooledViews);
			});
		}

		[Fact(DisplayName = "Detaching RecyclerView from the window keeps displayed and cached item views parented")]
		public async Task DetachingFromWindowKeepsDisplayedAndCachedItemViewsParented()
		{
			SetupBuilder();

			var collectionView = CreateRecyclingCollectionView(new List<Label>());
			var layout = new Grid { HeightRequest = 300, WidthRequest = 300 };
			layout.Add(collectionView);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var recyclerView = await GetLaidOutRecyclerView(collectionView);
				recyclerView.GetLayoutManager().ItemPrefetchEnabled = false;

				// RecyclerView caches the last holders scrolled out and shows them again without binding them
				ScrollByHalfItems(recyclerView, 6);

				// When it's detached, RecyclerView releases its children and the cached holders too
				var parent = (global::Android.Views.ViewGroup)recyclerView.Parent;
				var index = parent.IndexOfChild(recyclerView);
				parent.RemoveViewAt(index);
				Assert.False(recyclerView.IsAttachedToWindow);
				AssertAttachedItemViewsAreLogicalChildren(collectionView, recyclerView);

				parent.AddView(recyclerView, index);
				await AssertEventually(() => recyclerView.IsAttachedToWindow && !recyclerView.IsLayoutRequested);

				for (var step = 0; step < 6; step++)
				{
					ScrollByHalfItems(recyclerView, -1);
					AssertAttachedItemViewsAreLogicalChildren(collectionView, recyclerView);
				}
			});
		}

		[Fact(DisplayName = "The view of a removed item leaves the logical tree")]
		public async Task RemovedItemViewLeavesLogicalTree()
		{
			SetupBuilder();

			var data = new ObservableCollection<string>(Enumerable.Range(0, 20).Select(n => $"Item {n}"));
			var collectionView = CreateRecyclingCollectionView(new List<Label>());
			collectionView.ItemsSource = data;
			var layout = new Grid { HeightRequest = 300, WidthRequest = 300 };
			layout.Add(collectionView);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				await GetLaidOutRecyclerView(collectionView);
				var removedView = collectionView.LogicalChildrenInternal.Single(child => Equals(child.BindingContext, data[0]));

				data.RemoveAt(0);

				await AssertEventually(() => removedView.Parent is null);
			});
		}

		[Fact(DisplayName = "Binding a holder to a different template removes its old view from the logical tree")]
		public async Task TemplateChangeRemovesOldViewFromLogicalTree()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				GroupHeaderTemplate = new GroupNameTemplateSelector
				{
					GroupA = new DataTemplate(() => new Label { HeightRequest = 30 }),
					OtherGroups = new DataTemplate(() => new Label { HeightRequest = 40 }),
				},
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = new[]
				{
					new NamedGroup("A") { "Item 1", "Item 2" },
					new NamedGroup("B") { "Item 3", "Item 4" },
				}
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);
				var adapter = handler.PlatformView.GetAdapter();
				var holder = Assert.IsType<TemplatedItemViewHolder>(adapter.OnCreateViewHolder(handler.PlatformView, Microsoft.Maui.Controls.Handlers.Items.ItemViewType.GroupHeader));

				adapter.OnBindViewHolder(holder, 0);
				var groupAHeader = holder.View;
				Assert.Same(collectionView, groupAHeader.Parent);

				// Position 3 is the header of group B
				adapter.OnBindViewHolder(holder, 3);
				Assert.NotSame(groupAHeader, holder.View);
				Assert.Null(groupAHeader.Parent);
				Assert.Same(collectionView, holder.View.Parent);
			});
		}

		[Fact(DisplayName = "A holder bound by another CollectionView moves its view to that CollectionView's logical children")]
		public async Task HolderBoundByAnotherCollectionViewMovesItsView()
		{
			SetupBuilder();

			var itemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 });
			var first = new CollectionView { ItemTemplate = itemTemplate, ItemsSource = new[] { "Item 1", "Item 2" } };
			var second = new CollectionView { ItemTemplate = itemTemplate, ItemsSource = new[] { "Item 3", "Item 4" } };

			await InvokeOnMainThreadAsync(() =>
			{
				var firstRecyclerView = CreateHandler<CollectionViewHandler>(first).PlatformView;
				var secondRecyclerView = CreateHandler<CollectionViewHandler>(second).PlatformView;
				var firstAdapter = firstRecyclerView.GetAdapter();
				var holder = Assert.IsType<TemplatedItemViewHolder>(firstAdapter.OnCreateViewHolder(firstRecyclerView, Microsoft.Maui.Controls.Handlers.Items.ItemViewType.TemplatedItem));

				firstAdapter.OnBindViewHolder(holder, 0);
				var view = holder.View;
				Assert.Same(first, view.Parent);

				// RecyclerViews that share a pool can bind each other's holders
				secondRecyclerView.GetAdapter().OnBindViewHolder(holder, 0);

				Assert.Same(view, holder.View);
				Assert.Same(second, view.Parent);
				Assert.DoesNotContain(view, first.LogicalChildrenInternal);
			});
		}

		[Fact(DisplayName = "Pooled item views don't keep a removed CollectionView alive")]
		public async Task PooledItemViewsDoNotLeak()
		{
			SetupBuilder();

			var references = await CreateScrollAndRemoveCollectionViewAsync();

			await AssertionExtensions.WaitForGC([.. references]);
		}

		// Keeps the CollectionView and its item views out of the test method's frame; see
		// CreateAndTeardownCollectionViewWithItemsSourceAsync.
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		async Task<List<System.WeakReference>> CreateScrollAndRemoveCollectionViewAsync()
		{
			var references = new List<System.WeakReference>();
			var itemViews = new List<Label>();
			var collectionView = CreateRecyclingCollectionView(itemViews);
			var layout = new Grid { HeightRequest = 300, WidthRequest = 300 };
			layout.Add(collectionView);
			var navPage = new NavigationPage(new ContentPage { Title = "Page 1" });

			await CreateHandlerAndAddToWindow<IWindowHandler>(navPage, async _ =>
			{
				await navPage.PushAsync(new ContentPage { Content = layout });
				var recyclerView = await GetLaidOutRecyclerView(collectionView);

				ScrollByHalfItems(recyclerView, 40);

				// The views of pooled holders are still logical children of the CollectionView
				Assert.True(recyclerView.GetRecycledViewPool().GetRecycledViewCount(Microsoft.Maui.Controls.Handlers.Items.ItemViewType.TemplatedItem) > 0);
				Assert.All(itemViews, view => Assert.Same(collectionView, view.Parent));

				references.Add(new(collectionView));
				references.Add(new(collectionView.Handler));
				references.Add(new(recyclerView));
				foreach (var view in itemViews)
				{
					references.Add(new(view));
					references.Add(new(view.Handler));
				}

				await navPage.PopAsync();
			});

			return references;
		}

		[Fact(DisplayName = "Mapping a CollectionView for the first time builds its adapter once")]
		public async Task InitialMappingKeepsTheItemsSourceAdapter()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new CollectionView
				{
					ItemsSource = new[] { "first", "second" },
					ItemTemplate = new DataTemplate(() => new Label()),
					ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical),
					ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem,
					Header = "Header",
					Footer = "Footer",
					SelectionMode = SelectionMode.Single,
					CanReorderItems = true,
				};

				var handler = CreateHandler<AdapterTrackingCollectionViewHandler>(view);
				try
				{
					var recycler = handler.PlatformView;
					var adapter = Assert.Single(handler.CreatedAdapters);
					Assert.Same(adapter, recycler.GetAdapter());

					// The header, the two items and the footer
					Assert.Equal(4, adapter.ItemCount);

					// Mappings the app appends to the framework's see the adapter that stays in use
					Assert.Equal(AdapterTrackingCollectionViewHandler.TrackedKeys.Length, handler.AdaptersSeenByAppMappings.Count);
					Assert.All(handler.AdaptersSeenByAppMappings, seen => Assert.Same(adapter, seen.Adapter));

					// After connecting, changes replace the adapter as before
					view.Footer = "Changed footer";
					Assert.Equal(2, handler.CreatedAdapters.Count);
					view.ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems;
					Assert.Equal(3, handler.CreatedAdapters.Count);
					view.ItemsLayout = LinearItemsLayout.Horizontal;
					Assert.Equal(4, handler.CreatedAdapters.Count);
					view.ItemsSource = new[] { "one", "two", "three" };
					Assert.Equal(5, handler.CreatedAdapters.Count);
					Assert.Same(handler.CreatedAdapters[^1], recycler.GetAdapter());
					Assert.Equal(5, recycler.GetAdapter().ItemCount);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact(DisplayName = "Mapping a grouped CollectionView for the first time builds its grouped adapter once")]
		public async Task InitialMappingKeepsTheGroupedItemsSourceAdapter()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new[] { new NamedGroup("A") { "a1", "a2" }, new NamedGroup("B") { "b1" } },
					ItemTemplate = new DataTemplate(() => new Label()),
					GroupHeaderTemplate = new DataTemplate(() => new Label()),
					GroupFooterTemplate = new DataTemplate(() => new Label()),
				};

				var handler = CreateHandler<AdapterTrackingCollectionViewHandler>(view);
				try
				{
					var adapter = Assert.Single(handler.CreatedAdapters);
					Assert.Same(adapter, handler.PlatformView.GetAdapter());

					// Two groups with a header and a footer each, and three items
					Assert.Equal(7, adapter.ItemCount);
					Assert.All(handler.AdaptersSeenByAppMappings, seen => Assert.Same(adapter, seen.Adapter));

					view.IsGrouped = false;
					Assert.Equal(2, handler.CreatedAdapters.Count);
					Assert.Equal(2, handler.PlatformView.GetAdapter().ItemCount);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact(DisplayName = "A property changed while a CollectionView is mapped for the first time rebuilds its adapter")]
		public async Task PropertyChangedWhileConnectingRebuildsAdapter()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new CollectionView { ItemsSource = new[] { "old" }, ItemTemplate = new DataTemplate(() => new Label()) };
				var replacementSource = new[] { "first", "second", "third" };
				var replacementTemplate = new DataTemplate(() => new Label());
				var handler = CreateConfiguredHandler<AdapterTrackingCollectionViewHandler>(view, h => h.WhenItemsSourceMapped = _ =>
				{
					// Once, from an app mapping, while the remaining properties are still to be mapped
					h.WhenItemsSourceMapped = null;
					view.ItemsSource = replacementSource;
					view.ItemTemplate = replacementTemplate;
				});

				try
				{
					var recycler = handler.PlatformView;
					Assert.True(handler.CreatedAdapters.Count > 1);
					Assert.Same(handler.CreatedAdapters[^1], recycler.GetAdapter());
					Assert.Equal(3, recycler.GetAdapter().ItemCount);
					Assert.Same(recycler.GetAdapter(), handler.AdaptersSeenByAppMappings[^1].Adapter);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact(DisplayName = "A mapping that asks for a new CollectionView adapter while connecting gets one")]
		public async Task ExplicitAdapterUpdateWhileConnectingRebuildsAdapter()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new CollectionView { ItemsSource = new[] { "first", "second" } };
				var handler = CreateConfiguredHandler<AdapterTrackingCollectionViewHandler>(view, h => h.CustomOptionOnMapping = 42);
				try
				{
					// The app's own mapping changed what its adapter is built from and asked for a new one
					Assert.Equal(2, handler.CreatedAdapters.Count);
					Assert.Same(handler.CreatedAdapters[^1], handler.PlatformView.GetAdapter());
					Assert.Equal(42, handler.CustomOptionOfLastAdapter);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact(DisplayName = "A reused CollectionView handler builds an adapter for its new view")]
		public async Task ReusedHandlerBuildsAdapterForNewView()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var first = new CollectionView { ItemsSource = new[] { "old" } };
				var handler = CreateHandler<AdapterTrackingCollectionViewHandler>(first);
				try
				{
					var recycler = handler.PlatformView;
					var oldAdapter = recycler.GetAdapter();
					var replacement = new CollectionView
					{
						ItemsSource = new[] { "first", "second" },
						ItemTemplate = new DataTemplate(() => new Label()),
						Header = "Header",
					};

					((IElementHandler)handler).SetVirtualView(replacement);

					Assert.Same(recycler, handler.PlatformView);
					Assert.NotSame(oldAdapter, recycler.GetAdapter());
					Assert.Same(handler.CreatedAdapters[^1], recycler.GetAdapter());
					Assert.Same(recycler.GetAdapter(), handler.AdaptersSeenByAppMappings[^1].Adapter);
					Assert.Equal(3, recycler.GetAdapter().ItemCount);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact(DisplayName = "A CollectionView doesn't keep an items source it replaced after connecting alive")]
		public async Task ReplacedItemsSourceIsCollected()
		{
			SetupBuilder();

			var (view, handler, oldItemsSource) = await InvokeOnMainThreadAsync(ConnectAndReplaceItemsSource);
			try
			{
				await AssertionExtensions.WaitForGC(oldItemsSource);
			}
			finally
			{
				await InvokeOnMainThreadAsync(() => ((IElementHandler)handler).DisconnectHandler());
			}

			System.GC.KeepAlive(view);
		}

		// Keeps the replaced items source out of the test method's frame
		[MethodImpl(MethodImplOptions.NoInlining)]
		(CollectionView View, CollectionViewHandler Handler, System.WeakReference OldItemsSource) ConnectAndReplaceItemsSource()
		{
			var oldItemsSource = new[] { "old" };
			var view = new CollectionView { ItemsSource = oldItemsSource, ItemTemplate = new DataTemplate(() => new Label()) };
			var handler = CreateHandler<CollectionViewHandler>(view);
			var oldAdapter = handler.PlatformView.GetAdapter();

			view.ItemsSource = new[] { "first", "second" };

			Assert.NotSame(oldAdapter, handler.PlatformView.GetAdapter());
			Assert.Equal(2, handler.PlatformView.GetAdapter().ItemCount);
			return (view, handler, new System.WeakReference(oldItemsSource));
		}

		THandler CreateConfiguredHandler<THandler>(CollectionView view, System.Action<THandler> configure)
			where THandler : IElementHandler, new()
		{
			var handler = new THandler();
			configure(handler);
			InitializeViewHandler(view, handler, MauiContext);
			return handler;
		}

		class AdapterTrackingCollectionViewHandler : CollectionViewHandler
		{
			internal static readonly string[] TrackedKeys =
			{
				ItemsView.ItemsSourceProperty.PropertyName,
				ItemsView.ItemTemplateProperty.PropertyName,
				StructuredItemsView.HeaderProperty.PropertyName,
				StructuredItemsView.FooterProperty.PropertyName,
				StructuredItemsView.ItemsLayoutProperty.PropertyName,
				StructuredItemsView.ItemSizingStrategyProperty.PropertyName,
				SelectableItemsView.SelectionModeProperty.PropertyName,
				GroupableItemsView.IsGroupedProperty.PropertyName,
				GroupableItemsView.GroupHeaderTemplateProperty.PropertyName,
				GroupableItemsView.GroupFooterTemplateProperty.PropertyName,
				ReorderableItemsView.CanReorderItemsProperty.PropertyName,
			};

			static readonly PropertyMapper<CollectionView, AdapterTrackingCollectionViewHandler> AppMapper = CreateAppMapper();

			static PropertyMapper<CollectionView, AdapterTrackingCollectionViewHandler> CreateAppMapper()
			{
				var mapper = new PropertyMapper<CollectionView, AdapterTrackingCollectionViewHandler>(Mapper)
				{
					["CustomAdapterOption"] = (handler, _) =>
					{
						if (handler.CustomOptionOnMapping is int option)
						{
							handler._customOption = option;
							((IMauiRecyclerView<ReorderableItemsView>)handler.PlatformView).UpdateAdapter();
						}
					},
				};

				foreach (var key in TrackedKeys)
				{
					mapper.AppendToMapping(key, (handler, view) =>
					{
						handler.AdaptersSeenByAppMappings.Add((key, handler.PlatformView.GetAdapter()));
						if (key == ItemsView.ItemsSourceProperty.PropertyName)
						{
							handler.WhenItemsSourceMapped?.Invoke(view);
						}
					});
				}

				return mapper;
			}

			int _customOption;

			public AdapterTrackingCollectionViewHandler() : base(AppMapper)
			{
			}

			public List<(string Key, RecyclerView.Adapter Adapter)> AdaptersSeenByAppMappings { get; } = new();

			public List<RecyclerView.Adapter> CreatedAdapters { get; } = new();

			public System.Action<CollectionView> WhenItemsSourceMapped { get; set; }

			public int? CustomOptionOnMapping { get; set; }

			public int CustomOptionOfLastAdapter { get; private set; }

			protected override ReorderableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource> CreateAdapter()
			{
				var adapter = base.CreateAdapter();
				CreatedAdapters.Add(adapter);
				CustomOptionOfLastAdapter = _customOption;
				return adapter;
			}
		}

		[Fact(DisplayName = "CollectionView header content update preserves adapter")]
		public async Task HeaderContentUpdatePreservesAdapter()
		{
			var headerTemplate = new DataTemplate(() => new Label());

			var collectionView = new CollectionView
			{
				HeaderTemplate = headerTemplate,
				Header = "Header 1",
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { "Item 1", "Item 2" }
			};

			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var adapterBefore = handler.PlatformView.GetAdapter();

				collectionView.Header = "Header 2";

				Assert.Same(adapterBefore, handler.PlatformView.GetAdapter());
			});
		}

		[Fact(DisplayName = "CollectionView footer content update preserves adapter")]
		public async Task FooterContentUpdatePreservesAdapter()
		{
			var footerTemplate = new DataTemplate(() => new Label());

			var collectionView = new CollectionView
			{
				FooterTemplate = footerTemplate,
				Footer = "Footer 1",
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { "Item 1", "Item 2" }
			};

			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var adapterBefore = handler.PlatformView.GetAdapter();

				collectionView.Footer = "Footer 2";

				Assert.Same(adapterBefore, handler.PlatformView.GetAdapter());
			});
		}

		[Fact(DisplayName = "CollectionView header template change recreates adapter")]
		public async Task HeaderTemplateChangeRecreatesAdapter()
		{
			var collectionView = new CollectionView
			{
				HeaderTemplate = new DataTemplate(() => new Label()),
				Header = "Header",
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { "Item 1", "Item 2" }
			};

			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var adapterBefore = handler.PlatformView.GetAdapter();

				collectionView.HeaderTemplate = new DataTemplate(() => new Label());

				Assert.NotSame(adapterBefore, handler.PlatformView.GetAdapter());
			});
		}

		[Fact(DisplayName = "CollectionView footer template change recreates adapter")]
		public async Task FooterTemplateChangeRecreatesAdapter()
		{
			var collectionView = new CollectionView
			{
				FooterTemplate = new DataTemplate(() => new Label()),
				Footer = "Footer",
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { "Item 1", "Item 2" }
			};

			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var adapterBefore = handler.PlatformView.GetAdapter();

				collectionView.FooterTemplate = new DataTemplate(() => new Label());

				Assert.NotSame(adapterBefore, handler.PlatformView.GetAdapter());
			});
		}

		[Fact(DisplayName = "CollectionView with preconfigured HeaderTemplate does not treat initial mapper pass as a template change")]
		public async Task PreconfiguredHeaderTemplateSeedsBaselineOnConnect()
		{
			// Regression test: HeaderProperty and HeaderTemplateProperty share the same mapper action, so a
			// CollectionView that already has a HeaderTemplate set before the handler connects must not be
			// treated as a "template change" on the very first mapper pass (there's no prior snapshot yet).
			var headerTemplate = new DataTemplate(() => new Label());

			var collectionView = new CollectionView
			{
				HeaderTemplate = headerTemplate,
				Header = "Header",
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { "Item 1", "Item 2" }
			};

			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var handlerType = typeof(StructuredItemsViewHandler<ReorderableItemsView>);
				var seenField = handlerType.GetField("_headerTemplateSeen", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
				var lastTemplateField = handlerType.GetField("_lastHeaderTemplate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

				Assert.NotNull(seenField);
				Assert.NotNull(lastTemplateField);
				Assert.True((bool)seenField.GetValue(handler));
				Assert.Same(headerTemplate, lastTemplateField.GetValue(handler));
			});
		}

		[Fact]
		public async Task GroupHeaderPositionUsesOriginalSourceIndexes()
		{
			SetupBuilder();
			var first = new[] { "One", "Two" };
			var second = new[] { "Three" };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new object[] { first, null, "Not a group", second },
				GroupHeaderTemplate = new DataTemplate(() => new Label())
			};

			await InvokeOnMainThreadAsync(() =>
			{
				using var source = new ObservableGroupedSource(collectionView, new MockCollectionChangedNotifier()) { HasHeader = true };
				Assert.Equal(4, source.GetGroupHeaderPosition(3, null));
				Assert.Equal(4, source.GetGroupHeaderPosition(null, second));
				Assert.Equal(-1, source.GetGroupHeaderPosition(1, null));
				Assert.Equal(-1, source.GetGroupHeaderPosition(2, null));
			});
		}

		class MockCollectionChangedNotifier : ICollectionChangedNotifier
		{
			public int InsertCount;
			public int RemoveCount;
			public int? ChangedPosition;
			public (int Position, int Count)? ChangedRange;
			public (int Position, int Count)? RemovedPositionAndCount;

			public void NotifyDataSetChanged()
			{
			}

			public void NotifyItemChanged(IItemsViewSource source, int startIndex)
			{
				ChangedPosition = startIndex;
			}

			public void NotifyItemInserted(IItemsViewSource source, int startIndex)
			{
				InsertCount += 1;
			}

			public void NotifyItemMoved(IItemsViewSource source, int fromPosition, int toPosition)
			{
			}

			public void NotifyItemRangeChanged(IItemsViewSource source, int start, int count)
			{
				ChangedRange = (start, count);
			}

			public void NotifyItemRangeInserted(IItemsViewSource source, int startIndex, int count)
			{
			}

			public void NotifyItemRangeRemoved(IItemsViewSource source, int startIndex, int count)
			{
				RemovedPositionAndCount = (startIndex, count);
			}

			public void NotifyItemRemoved(IItemsViewSource source, int startIndex)
			{
				RemovedPositionAndCount = (startIndex, 1);
				RemoveCount += 1;
			}
		}

		// Forces the RecyclerView to measure and lay itself out at 500×500 dp, then
		// returns the ViewHolder at position 0. Centralises boilerplate shared by all
		// click-listener tests so each test stays focused on its assertion.
		static global::AndroidX.RecyclerView.Widget.RecyclerView.ViewHolder LayoutAndGetViewHolder(
			global::AndroidX.RecyclerView.Widget.RecyclerView recyclerView)
		{
			recyclerView.Measure(
				global::Android.Views.View.MeasureSpec.MakeMeasureSpec(500, global::Android.Views.MeasureSpecMode.AtMost),
				global::Android.Views.View.MeasureSpec.MakeMeasureSpec(500, global::Android.Views.MeasureSpecMode.AtMost));
			recyclerView.Layout(0, 0, 500, 500);

			var viewHolder = recyclerView.FindViewHolderForAdapterPosition(0);
			Assert.NotNull(viewHolder);
			return viewHolder!;
		}

		static CollectionView CreateRecyclingCollectionView(List<Label> itemViews, System.Action bound = null) =>
			new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 100).Select(n => $"Item {n}").ToList(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 50 };
					label.SetBinding(Label.TextProperty, ".");
					if (bound is not null)
					{
						label.BindingContextChanged += (_, _) => bound();
					}

					itemViews.Add(label);
					return label;
				})
			};

		sealed class RecyclingCollectionViewHandler(bool keepParented) : CollectionViewHandler
		{
			protected override RecyclerView CreatePlatformView()
			{
				const string switchName = "Microsoft.Maui.RuntimeFeature.UseLegacyAndroidItemViewLifecycle";
				System.AppContext.TryGetSwitch(switchName, out var previousValue);
				System.AppContext.SetSwitch(switchName, !keepParented);
				try
				{
					return base.CreatePlatformView();
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
				}
			}
		}

		static Task<RecyclerView> GetLaidOutRecyclerView(CollectionView collectionView) =>
			GetLaidOutRecyclerView(Assert.IsType<CollectionViewHandler>(collectionView.Handler));

		static async Task<RecyclerView> GetLaidOutRecyclerView(CollectionViewHandler handler)
		{
			var recyclerView = handler.PlatformView;
			await AssertEventually(() => recyclerView.IsAttachedToWindow && recyclerView.ChildCount > 2);

			// Let the initial layout passes settle
			await WaitForIssue40308Frames(recyclerView);
			return recyclerView;
		}

		// Scrolls by half an item (50) per step, so each step recycles and binds at most one holder
		static void ScrollByHalfItems(RecyclerView recyclerView, int steps)
		{
			var step = (int)recyclerView.Context.ToPixels(25) * System.Math.Sign(steps);
			for (var n = 0; n < System.Math.Abs(steps); n++)
			{
				recyclerView.ScrollBy(0, step);
			}
		}

		static List<Element> GetAttachedItemViews(RecyclerView recyclerView)
		{
			var views = new List<Element>();
			for (var n = 0; n < recyclerView.ChildCount; n++)
			{
				var holder = recyclerView.GetChildViewHolder(recyclerView.GetChildAt(n));
				views.Add(Assert.IsType<TemplatedItemViewHolder>(holder).View);
			}

			return views;
		}

		static void AssertAttachedItemViewsAreLogicalChildren(CollectionView collectionView, RecyclerView recyclerView)
		{
			Assert.All(GetAttachedItemViews(recyclerView), view => Assert.Same(collectionView, view.Parent));
		}

		static void AssertOnlyAttachedItemViewsAreLogicalChildren(CollectionView collectionView, RecyclerView recyclerView)
		{
			var attached = GetAttachedItemViews(recyclerView);
			Assert.Equal(attached.Count, collectionView.LogicalChildrenInternal.Count);
			Assert.All(collectionView.LogicalChildrenInternal, child => Assert.Contains(child, attached));
		}

		class NamedGroup : List<string>
		{
			public NamedGroup(string name) => Name = name;

			public string Name { get; }
		}

		class GroupNameTemplateSelector : DataTemplateSelector
		{
			public DataTemplate GroupA { get; set; }

			public DataTemplate OtherGroups { get; set; }

			protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
				((NamedGroup)item).Name == "A" ? GroupA : OtherGroups;
		}

		Rect GetCollectionViewCellBounds(IView cellContent)
		{
			if (!cellContent.ToPlatform().IsLoaded())
			{
				throw new System.Exception("The cell is not in the visual tree");
			}

			return cellContent.ToPlatform().GetParentOfType<ItemContentView>().GetBoundingBox();
		}

		FrameLayout CreateRecyclerSafeAreaHierarchy(System.Type itemViewType, ICrossPlatformLayout layout, out AView itemView, out MauiWindowInsetListener listener, bool wrapInEmptyView = false)
		{
			var context = MauiContext.Context;
			var root = new FrameLayout(context);
			var recyclerView = new TestRecyclerView(context);
			itemView = CreateSafeAreaItemView(itemViewType, context, layout);

			root.AddView(recyclerView);

			if (wrapInEmptyView)
			{
				var emptyView = new TestRecyclerEmptyView(context);
				recyclerView.AddView(emptyView);
				emptyView.AddView(itemView);
			}
			else
			{
				recyclerView.AddView(itemView);
			}

			listener = MauiWindowInsetListener.RegisterParentForChildViews(root);

			return root;
		}

		static AView CreateSafeAreaItemView(System.Type itemViewType, Context context, ICrossPlatformLayout layout)
		{
			AView itemView = itemViewType == typeof(LayoutViewGroup)
				? new LayoutViewGroup(context)
				: itemViewType == typeof(ContentViewGroup)
					? new ContentViewGroup(context)
					: throw new System.ArgumentOutOfRangeException(nameof(itemViewType), itemViewType, null);

			((ICrossPlatformLayoutBacking)itemView).CrossPlatformLayout = layout;
			return itemView;
		}

		static WindowInsetsCompat CreateLeftSystemBarInsetOverlapping(AView view, int overlap)
		{
			var location = new int[2];
			view.GetLocationOnScreen(location);
			var leftInset = System.Math.Max(overlap, location[0] + overlap);

			return new WindowInsetsCompat.Builder()
				.SetInsets(WindowInsetsCompat.Type.SystemBars(), AInsets.Of(leftInset, 0, 0, 0))
				.Build();
		}

		class TestRecyclerView : FrameLayout, IMauiRecyclerView
		{
			public TestRecyclerView(Context context) : base(context)
			{
			}
		}

		static async Task WaitForIssue40308Frames(AView view)
		{
			// Include subsequent traversals and requests posted by RequestLayoutIfNeeded.
			for (var frame = 0; frame < 6; frame++)
			{
				var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				using var callback = new Java.Lang.Runnable(() => view.Post(() => completed.TrySetResult(true)));
				view.PostOnAnimation(callback);
				await completed.Task.WaitAsync(System.TimeSpan.FromSeconds(5));
			}
		}

		static Task<string> ReadIssue40308Logcat() => Task.Run(async () =>
		{
			// Android permits reading this app's own logs without READ_LOGS or adb privileges.
			using var builder = new Java.Lang.ProcessBuilder("/system/bin/logcat", "-d", "-b", "main",
				"-v", "raw", $"--pid={(global::Android.OS.Process.MyPid())}", "*:W");
			builder.RedirectErrorStream(true);
			using var process = builder.Start();
			try
			{
				using var reader = new System.IO.StreamReader(process.InputStream);
				return await reader.ReadToEndAsync().WaitAsync(System.TimeSpan.FromSeconds(5));
			}
			finally
			{
				process.Destroy();
			}
		});

		class TestRecyclerEmptyView : FrameLayout, IMauiRecyclerViewEmptyView
		{
			public TestRecyclerEmptyView(Context context) : base(context)
			{
			}
		}

		public static TheoryData<bool, bool, bool, bool> GroupedSourceLayouts
		{
			get
			{
				var data = new TheoryData<bool, bool, bool, bool>();

				foreach (var header in new[] { false, true })
					foreach (var footer in new[] { false, true })
						foreach (var groupHeader in new[] { false, true })
							foreach (var groupFooter in new[] { false, true })
								data.Add(header, footer, groupHeader, groupFooter);

				return data;
			}
		}

		[Theory(DisplayName = "ObservableGroupedSource resolves every position to the group that owns it")]
		[MemberData(nameof(GroupedSourceLayouts))]
		public async Task GroupedSourceGetGroupAndIndexMatchesGroupContents(bool hasHeader, bool hasFooter, bool hasGroupHeader, bool hasGroupFooter)
		{
			SetupBuilder();

			// Uneven sizes and an empty group in the middle: the previous position-by-position walk
			// returned the empty group's index for positions that belong to the group after it.
			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new ObservableCollection<string> { "0.0", "0.1", "0.2" },
				new ObservableCollection<string>(),
				new ObservableCollection<string> { "2.0" },
				new ObservableCollection<string> { "3.0", "3.1", "3.2", "3.3", "3.4" },
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = hasGroupHeader ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = hasGroupFooter ? new DataTemplate(() => new Label()) : null,
				};

				// The adapter flips these from the ItemsView's Header/Footer; set them directly here.
				var source = new ObservableGroupedSource(collectionView, new MockCollectionChangedNotifier())
				{
					HasHeader = hasHeader,
					HasFooter = hasFooter
				};

				var expected = ExpectedGroupedPositions(groups, hasHeader, hasFooter, hasGroupHeader, hasGroupFooter);

				Assert.Equal(expected.Count, source.Count);

				for (int position = 0; position < expected.Count; position++)
				{
					var (expectedGroup, expectedIndex, expectedItem, isGroupHeader, isGroupFooter) = expected[position];

					if (source.IsHeader(position) || source.IsFooter(position))
					{
						continue;
					}

					var (group, index) = source.GetGroupAndIndex(position);

					Assert.True(expectedGroup == group && expectedIndex == index,
						$"Position {position}: expected ({expectedGroup}, {expectedIndex}) but got ({group}, {index})");
					Assert.Equal(isGroupHeader, source.IsGroupHeader(position));
					Assert.Equal(isGroupFooter, source.IsGroupFooter(position));
					Assert.Same(expectedItem, source.GetItem(position));
				}
			});
		}

		// Brute-force reference: lays the adapter positions out in order, exactly as the RecyclerView sees them.
		static List<(int group, int index, object item, bool isGroupHeader, bool isGroupFooter)> ExpectedGroupedPositions(
			IList<ObservableCollection<string>> groups, bool hasHeader, bool hasFooter, bool hasGroupHeader, bool hasGroupFooter)
		{
			var positions = new List<(int, int, object, bool, bool)>();

			if (hasHeader)
			{
				positions.Add((0, 0, null, false, false));
			}

			for (int g = 0; g < groups.Count; g++)
			{
				var index = 0;

				if (hasGroupHeader)
				{
					positions.Add((g, index++, groups[g], true, false));
				}

				foreach (var item in groups[g])
				{
					positions.Add((g, index++, item, false, false));
				}

				if (hasGroupFooter)
				{
					positions.Add((g, index, groups[g], false, true));
				}
			}

			if (hasFooter)
			{
				positions.Add((0, 0, null, false, false));
			}

			return positions;
		}

		public static TheoryData<bool, bool, bool, bool, int> SpanLookupLayouts
		{
			get
			{
				var data = new TheoryData<bool, bool, bool, bool, int>();

				foreach (var grouped in new[] { false, true })
					foreach (var header in new[] { false, true })
						foreach (var footer in new[] { false, true })
							foreach (var groupHeaderFooter in new[] { false, true })
								foreach (var span in new[] { 1, 2, 3, 4 })
									data.Add(grouped, header, footer, groupHeaderFooter, span);

				return data;
			}
		}

		[Theory(DisplayName = "GridLayoutSpanSizeLookup answers span index and row exactly like GridLayoutManager's greedy assignment")]
		[MemberData(nameof(SpanLookupLayouts))]
		public async Task GridSpanLookupMatchesGreedySpanAssignment(bool grouped, bool hasHeader, bool hasFooter, bool hasGroupHeaderFooter, int span)
		{
			SetupBuilder();

			// Uneven group sizes (including an empty one) so runs end mid-row and rows straddle full-span items.
			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new ObservableCollection<string>(Enumerable.Range(0, 7).Select(i => $"0.{i}")),
				new ObservableCollection<string>(),
				new ObservableCollection<string> { "2.0" },
				new ObservableCollection<string>(Enumerable.Range(0, 10).Select(i => $"3.{i}")),
			};

			var collectionView = new CollectionView
			{
				IsGrouped = grouped,
				ItemsSource = grouped ? groups : groups.SelectMany(g => g).ToList(),
				ItemsLayout = new GridItemsLayout(span, ItemsLayoutOrientation.Vertical),
				Header = hasHeader ? "Header" : null,
				Footer = hasFooter ? "Footer" : null,
				GroupHeaderTemplate = hasGroupHeaderFooter ? new DataTemplate(() => new Label()) : null,
				GroupFooterTemplate = hasGroupHeaderFooter ? new DataTemplate(() => new Label()) : null,
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var layoutManager = Assert.IsType<GridLayoutManager>(handler.PlatformView.GetLayoutManager());
				var lookup = layoutManager.GetSpanSizeLookup();
				var itemCount = handler.PlatformView.GetAdapter().ItemCount;

				Assert.True(itemCount > 0);

				// Reference: the greedy assignment GridLayoutManager performs from GetSpanSize alone.
				var spanUsed = 0;
				var row = 0;

				for (int position = 0; position < itemCount; position++)
				{
					var size = lookup.GetSpanSize(position);

					if (spanUsed + size > span)
					{
						spanUsed = 0;
						row++;
					}

					Assert.True(lookup.GetSpanIndex(position, span) == spanUsed,
						$"span index at {position}: expected {spanUsed}, got {lookup.GetSpanIndex(position, span)}");
					Assert.True(lookup.GetSpanGroupIndex(position, span) == row,
						$"row at {position}: expected {row}, got {lookup.GetSpanGroupIndex(position, span)}");

					spanUsed += size;

					if (spanUsed == span)
					{
						spanUsed = 0;
						row++;
					}
				}

				collectionView.Handler = null;
			});
		}

		[Fact(DisplayName = "GridLayoutSpanSizeLookup follows data changes made to a grouped source")]
		public async Task GridSpanLookupTracksGroupedSourceChanges()
		{
			SetupBuilder();

			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new ObservableCollection<string> { "0.0", "0.1", "0.2" },
				new ObservableCollection<string> { "1.0", "1.1" },
			};

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical),
				GroupHeaderTemplate = new DataTemplate(() => new Label()),
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var lookup = ((GridLayoutManager)handler.PlatformView.GetLayoutManager()).GetSpanSizeLookup();

				// [H0][0.0 0.1][0.2 _][H1][1.0 1.1] → position 4 (H1) is on row 3
				Assert.Equal(3, lookup.GetSpanGroupIndex(4, 2));

				groups[0].Add("0.3");
				await Task.Yield();

				// [H0][0.0 0.1][0.2 0.3][H1][1.0 1.1] → H1 moved to position 5, still row 3; 0.3 at position 4, span index 1
				Assert.Equal(3, lookup.GetSpanGroupIndex(5, 2));
				Assert.Equal(1, lookup.GetSpanIndex(4, 2));

				groups.Insert(0, new ObservableCollection<string> { "n.0" });
				await Task.Yield();

				// [Hn][n.0 _][H0]... → H0 at position 2, row 2
				Assert.Equal(2, lookup.GetSpanGroupIndex(2, 2));

				collectionView.Handler = null;
			});
		}
	}
}
