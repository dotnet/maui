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
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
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
		public async Task SynchronousGroupHeaderLookupDoesNotAllocateReplayCallback()
		{
			SetupBuilder();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { new[] { "Item" } },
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
						await AssertEventually(() => recycler.IsAttachedToWindow && recycler.IsLaidOut &&
							recycler.GetLayoutManager()?.FindViewByPosition(0) is not null);
						var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>>(recycler.GetAdapter());
						Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
						Assert.False(adapter.CollectionChangedDispatcher.HasPendingChanges);
						var scrollHandler = Assert.IsAssignableFrom<IGroupHeaderScrollHandler>(collectionView.Handler);

						// An absent group exercises replay bookkeeping without triggering native scrolling.
						const int missingGroup = 1;
						Assert.False(scrollHandler.TryScrollToGroupHeader(missingGroup, null, animate: false));
						for (int i = 0; i < 64; i++)
							scrollHandler.TryScrollToGroupHeader(missingGroup, null, animate: false);

						long start = GC.GetAllocatedBytesForCurrentThread();
						for (int i = 0; i < 256; i++)
							scrollHandler.TryScrollToGroupHeader(missingGroup, null, animate: false);
						long allocated = GC.GetAllocatedBytesForCurrentThread() - start;

						Assert.InRange(allocated, 0, 512);
					});
				}
				finally
				{
					host.RemoveAllViews();
					collectionView.Handler?.DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ScrollToGroupResolvesHeaderAfterPendingCollectionChanges(bool appendGroup)
		{
			SetupBuilder();
			var first = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => $"First {i}"));
			var second = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => $"Second {i}"));
			var groups = new ObservableCollection<ObservableCollection<string>> { first };
			if (!appendGroup)
				groups.Add(second);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				AnchorMode = ScrollAnchorMode.None,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView,
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 60, Text = "Item" }),
				GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 60, Text = "Group" })
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var recycler = Assert.IsAssignableFrom<RecyclerView>(collectionView.ToPlatform(MauiContext));
				using var host = new LinearLayout(recycler.Context);
				var viewport = (int)recycler.Context.ToPixels(240);
				host.AddView(recycler, viewport, viewport);
				try
				{
					await host.AttachAndRun(async () =>
					{
						var layout = recycler.GetLayoutManager();
						await AssertEventually(() => recycler.IsLaidOut && layout.FindViewByPosition(0) is not null);
						Task.Run(() => first[0] = "Replacement").GetAwaiter().GetResult();
						if (appendGroup)
						{
							groups.Add(second);
							collectionView.ScrollToGroup(second, animate: false);
						}
						else
						{
							first.Add("Added item");
							collectionView.ScrollToGroup(1, animate: false);
						}

						var headerPosition = first.Count + 1;
						await AssertEventually(() => layout.FindViewByPosition(headerPosition) is { } header &&
							Math.Abs(layout.GetDecoratedTop(header) - recycler.PaddingTop) <= 1);
					});
				}
				finally
				{
					host.RemoveAllViews();
					collectionView.Handler?.DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ScrollToGroupCanUseLiveLookupInAnEarlierRootSubscriber(bool changesGroupOrdinal)
		{
			SetupBuilder();
			var first = new ObservableCollection<string>(Enumerable.Repeat("first", 100));
			var second = new ObservableCollection<string>(Enumerable.Repeat("second", 100));
			var replacement = new ObservableCollection<string>(Enumerable.Repeat("replacement", 100));
			var groups = new ObservableCollection<object> { first, second };
			if (changesGroupOrdinal)
				groups.Insert(0, "Not a group");
			var view = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				AnchorMode = ScrollAnchorMode.None,
				ItemsUpdatingScrollMode = changesGroupOrdinal ? ItemsUpdatingScrollMode.KeepScrollOffset : ItemsUpdatingScrollMode.KeepItemsInView,
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 60 }),
				GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 60 })
			};
			await InvokeOnMainThreadAsync(async () =>
			{
				MauiRecyclerView<ReorderableItemsView, GroupableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>, IGroupableItemsViewSource> recycler = null;
				bool? jumpRequested = null;
				groups.CollectionChanged += (_, _) =>
				{
					view.ScrollToGroup(changesGroupOrdinal ? first : replacement, animate: false);
					jumpRequested = recycler.ScrollHelper.IsJumpPending;
				};

				const string switchName = ObservableGroupedSource.LiveGroupedRootLookupSwitch;
				AppContext.TryGetSwitch(switchName, out var previous);
				AppContext.SetSwitch(switchName, true);
				try
				{
					recycler = Assert.IsAssignableFrom<MauiRecyclerView<ReorderableItemsView, GroupableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>, IGroupableItemsViewSource>>(view.ToPlatform(MauiContext));
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}

				using var host = new LinearLayout(recycler.Context);
				var viewport = (int)recycler.Context.ToPixels(240);
				host.AddView(recycler, viewport, viewport);
				try
				{
					await host.AttachAndRun(async () =>
					{
						var layout = Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager());
						await AssertEventually(() => recycler.IsLaidOut && layout.FindViewByPosition(0) is not null);
						var initialPosition = changesGroupOrdinal ? 25 : 101;
						layout.ScrollToPositionWithOffset(initialPosition, 0);
						await AssertEventually(() => layout.FindFirstVisibleItemPosition() == initialPosition && !recycler.HasPendingAdapterUpdates);
						groups[0] = replacement;
						Assert.Equal(!changesGroupOrdinal, jumpRequested);
						if (changesGroupOrdinal)
							await AssertEventually(() => recycler.GetAdapter()?.ItemCount == 303 && !recycler.HasPendingAdapterUpdates);
						else
							await AssertEventually(() => layout.FindFirstVisibleItemPosition() == 0);
					});
				}
				finally
				{
					host.RemoveAllViews();
					view.Handler?.DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(true, false, true)]
		[InlineData(true, false, true, true)]
		public async Task ScrollToGroupFollowsHeaderMovedByInsertionObserver(bool indexed, bool removeFirstGroup,
			bool repeated = false, bool mixedRoot = false)
		{
			SetupBuilder();
			var first = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => $"First {i}"));
			var second = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => $"Second {i}"));
			var groups = new ObservableCollection<object> { first, second };
			if (repeated)
				groups.Add(second);
			if (mixedRoot)
				groups.Insert(0, "Not a group");
			var firstGroupIndex = mixedRoot ? 1 : 0;
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				AnchorMode = ScrollAnchorMode.None,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 60 }),
				GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 60 })
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var recycler = Assert.IsAssignableFrom<RecyclerView>(collectionView.ToPlatform(MauiContext));
				using var host = new LinearLayout(recycler.Context);
				var viewport = (int)recycler.Context.ToPixels(240);
				host.AddView(recycler, viewport, viewport);
				try
				{
					await host.AttachAndRun(async () =>
					{
						var layout = Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager());
						await AssertEventually(() => recycler.IsLaidOut && layout.FindViewByPosition(0) is not null);
						layout.ScrollToPositionWithOffset(25, 0);
						await AssertEventually(() => layout.FindFirstVisibleItemPosition() == 25);

						var adapter = Assert.IsAssignableFrom<RecyclerView.Adapter>(recycler.GetAdapter());
						using var observer = new FirstInsertionObserver(() =>
						{
							if (removeFirstGroup)
								groups.RemoveAt(firstGroupIndex);
							else
								groups.Move(firstGroupIndex, groups.Count - 1);
						});
						adapter.RegisterAdapterDataObserver(observer);
						try
						{
							Task.Run(() => first[0] = "Replacement").GetAwaiter().GetResult();
							first.Add("Added item");
							Assert.Equal(repeated ? 303 : 202, adapter.ItemCount);
							if (indexed)
								collectionView.ScrollToGroup(firstGroupIndex + (repeated ? 2 : 1), animate: false);
							else
								collectionView.ScrollToGroup(second, animate: false);

							await AssertEventually(() => ReferenceEquals(groups[firstGroupIndex], second) &&
								adapter.ItemCount == (removeFirstGroup ? 101 : repeated ? 304 : 203) &&
								layout.FindViewByPosition(repeated ? 101 : 0) is { } header &&
								Math.Abs(layout.GetDecoratedTop(header) - recycler.PaddingTop) <= 1);
						}
						finally
						{
							adapter.UnregisterAdapterDataObserver(observer);
						}
					});
				}
				finally
				{
					host.RemoveAllViews();
					collectionView.Handler?.DisconnectHandler();
				}
			});
		}

		sealed class FirstInsertionObserver(Action callback) : RecyclerView.AdapterDataObserver
		{
			Action _callback = callback;

			public override void OnItemRangeInserted(int positionStart, int itemCount)
			{
				var onInsert = _callback;
				_callback = null;
				onInsert?.Invoke();
			}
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

				collectionView.SelectionMode = SelectionMode.Multiple;

				Assert.True(viewHolder.ItemView.HasOnClickListeners,
					"Items should still have click listeners after changing SelectionMode from Single to Multiple");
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
			SetupBuilder();

			var itemViews = new List<Label>();
			var bindings = 0;
			var collectionView = CreateRecyclingCollectionView(itemViews, () => bindings++);
			await CreateRecyclingHandler(collectionView, keepParented);
			var layout = new Grid { HeightRequest = 300, WidthRequest = 300 };
			layout.Add(collectionView);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var recyclerView = await GetLaidOutRecyclerView(collectionView);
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
		public void GroupMovePreparationDoesNotAllocateDeliveryCallback()
		{
			var group = new ObservableCollection<string> { "item" };
			var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { group } };
			var source = new ObservableGroupedSource(view, new MockCollectionChangedNotifier());
			try
			{
				var move = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, (object)group, 0, 0);
				Action deliver = static () => { };
				Assert.Same(deliver, source.PrepareGroupChange(move, deferred: false, deliver));
				for (int i = 0; i < 64; i++)
					source.PrepareGroupChange(move, deferred: false, deliver);

				long start = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 256; i++)
					source.PrepareGroupChange(move, deferred: false, deliver);
				long allocated = GC.GetAllocatedBytesForCurrentThread() - start;

				Assert.InRange(allocated, 0, 512);
			}
			finally
			{
				source.Dispose();
			}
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

			public void NotifyDataSetChanged(bool itemsInserted = false)
			{
			}

			public void NotifyItemChanged(IItemsViewSource source, int startIndex)
			{
			}

			public void NotifyItemInserted(IItemsViewSource source, int startIndex)
			{
				InsertCount += 1;
			}

			public void NotifyItemMoved(IItemsViewSource source, int fromPosition, int toPosition)
			{
			}

			public void NotifyItemRangeChanged(IItemsViewSource source, int start, int end)
			{
			}

			public void NotifyItemRangeInserted(IItemsViewSource source, int startIndex, int count)
			{
			}

			public void NotifyItemRangeRemoved(IItemsViewSource source, int startIndex, int count)
			{
			}

			public void NotifyItemRemoved(IItemsViewSource source, int startIndex)
			{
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

		Task CreateRecyclingHandler(CollectionView collectionView, bool keepParented) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string switchName = "Microsoft.Maui.RuntimeFeature.UseLegacyAndroidItemViewLifecycle";
				System.AppContext.TryGetSwitch(switchName, out var previousValue);
				System.AppContext.SetSwitch(switchName, !keepParented);
				try
				{
					CreateHandler<CollectionViewHandler>(collectionView);
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
				}
			});

		static async Task<RecyclerView> GetLaidOutRecyclerView(CollectionView collectionView)
		{
			var recyclerView = Assert.IsType<CollectionViewHandler>(collectionView.Handler).PlatformView;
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
